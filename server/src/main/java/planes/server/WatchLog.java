package planes.server;

import forge.game.Game;
import forge.game.GameLogEntry;
import forge.game.GameLogEntryType;
import forge.game.GameOutcome;
import forge.game.card.Card;
import forge.game.card.CardView;
import forge.game.event.GameEvent;
import forge.game.event.GameEventLandPlayed;
import forge.game.event.GameEventMulligan;
import forge.game.event.GameEventSpellAbilityCast;
import forge.game.event.GameEventSpellResolved;
import forge.game.player.Player;
import forge.game.player.PlayerView;
import forge.game.spellability.StackItemView;
import forge.game.zone.ZoneType;
import forge.localinstance.properties.ForgeConstants;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardOpenOption;
import java.time.LocalDateTime;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.EnumSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

/**
 * The record of one AI vs AI game, written when it ends (or is stopped): who played what, the result, what
 * each AI cast and activated, the cards each still held at the end, and Forge's own play-by-play.
 *
 * Every game gets its own text file, and one line is added to results.tsv (a table that opens in Excel),
 * both in the "ai-vs-ai" folder beside the engine's decks: %APPDATA%\BattleForThePlanes\engine\Forge\ai-vs-ai.
 */
final class WatchLog {
    /** One seat at the table. */
    record Seat(String name, String profile, String deck) { }

    private static final DateTimeFormatter STAMP = DateTimeFormatter.ofPattern("yyyy-MM-dd_HH-mm-ss");
    private static final DateTimeFormatter WHEN = DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss");
    /** Forge's play-by-play, without mana and phase noise. */
    private static final Set<GameLogEntryType> PLAY_BY_PLAY = EnumSet.of(GameLogEntryType.GAME_OUTCOME,
            GameLogEntryType.TURN, GameLogEntryType.MULLIGAN, GameLogEntryType.ZONE_CHANGE, GameLogEntryType.PLAYER_CONTROL,
            GameLogEntryType.DAMAGE, GameLogEntryType.LIFE, GameLogEntryType.LAND, GameLogEntryType.DISCARD,
            GameLogEntryType.COMBAT, GameLogEntryType.INFORMATION, GameLogEntryType.STACK_RESOLVE,
            GameLogEntryType.STACK_ADD, GameLogEntryType.EFFECT_REPLACED);

    private final String gameType;
    private final List<Seat> seats;
    private final LocalDateTime started = LocalDateTime.now();
    private final long startMillis = System.currentTimeMillis();
    /** Per player name: card name -> times cast (spells) */
    private final Map<String, Map<String, Integer>> spells = new LinkedHashMap<>();
    /** Per player name: card name -> times an ability of it went on the stack (activated or triggered) */
    private final Map<String, Map<String, Integer>> abilities = new LinkedHashMap<>();
    private final Map<String, Integer> mulligans = new LinkedHashMap<>();
    private final Map<String, Integer> fizzled = new TreeMap<>();
    /** What Forge printed about its AI during the game: warnings (often naming a card it has no logic for) and errors. */
    private final Map<String, Integer> engineNotes = new LinkedHashMap<>();
    private volatile boolean written;

    /** The game being logged; Forge's console warnings go to it. */
    private static volatile WatchLog current;
    private static boolean teeInstalled;

    WatchLog(String gameType, List<Seat> seats) {
        this.gameType = gameType;
        this.seats = seats;
        for (Seat s : seats) {
            spells.put(s.name(), new TreeMap<>());
            abilities.put(s.name(), new TreeMap<>());
        }
        installTee();
        current = this;
    }

    // ------------------------------------------------------------------ Forge's console warnings

    /**
     * Forge's AI writes to the console when it meets a card it has no special logic for ("Warning: default
     * ... implementation of confirmAction is used by <card>"), and prints the errors it recovers from. Those are
     * exactly the cards worth a look, so while a watched game runs they are copied into its log too.
     */
    private static synchronized void installTee() {
        if (teeInstalled) {
            return;
        }
        teeInstalled = true;
        System.setOut(new java.io.PrintStream(new LineTee(System.out), true, StandardCharsets.UTF_8));
        System.setErr(new java.io.PrintStream(new LineTee(System.err), true, StandardCharsets.UTF_8));
    }

    private static final class LineTee extends java.io.OutputStream {
        private final java.io.PrintStream out;
        private final java.io.ByteArrayOutputStream line = new java.io.ByteArrayOutputStream();

        LineTee(java.io.PrintStream out) {
            this.out = out;
        }

        @Override
        public synchronized void write(int b) {
            out.write(b);
            if (b == '\n') {
                String text = line.toString(StandardCharsets.UTF_8).trim();
                line.reset();
                WatchLog log = current;
                if (log != null && !text.isEmpty()) {
                    log.consoleLine(text);
                }
            } else if (line.size() < 2000) {
                line.write(b);
            }
        }

        @Override
        public synchronized void write(byte[] b, int off, int len) {
            for (int i = off; i < off + len; i++) {
                write(b[i]);
            }
        }

        @Override
        public void flush() {
            out.flush();
        }
    }

    /** "Warning: default (ie. inherited from base class) implementation of confirmAction is used by Some Card for forge.ai.ability.PermanentCreatureAi." */
    private static final java.util.regex.Pattern FALLBACK =
            java.util.regex.Pattern.compile("implementation of (\\w+) is used by (.+?) for (?:[\\w.]*\\.)?(\\w+)\\.");

    /** Not synchronized on the log itself: the console's lock and the log's must never wait on each other. */
    private void consoleLine(String text) {
        if (written) {
            return;
        }
        String note = null;
        if (text.startsWith("Warning:")) {
            java.util.regex.Matcher m = FALLBACK.matcher(text);
            note = m.find() ? m.group(2).trim() + ":  no logic of its own for \"" + m.group(1) + "\" (falls back to " + m.group(3) + ")"
                    : text.substring("Warning:".length()).trim();
        } else if (text.matches("^([a-z0-9_$]+\\.)+[A-Za-z0-9_$]*(Exception|Error)\\b.*")) {
            note = "Engine error: " + text;
        }
        if (note != null) {
            synchronized (engineNotes) {
                if (engineNotes.size() < 300 || engineNotes.containsKey(note)) {
                    bump(engineNotes, note);
                }
            }
        }
    }

    static File folder() {
        return new File(ForgeConstants.USER_DIR, "ai-vs-ai");
    }

    /** Called on the game thread for every event. */
    synchronized void onEvent(GameEvent ev) {
        try {
            if (ev instanceof GameEventSpellAbilityCast c && c.si() != null) {
                StackItemView si = c.si();
                String who = name(si.getActivatingPlayer());
                CardView src = si.getSourceCard();
                if (who == null || src == null) {
                    return;
                }
                boolean ability = si.isAbility() || si.isTrigger();
                bump((ability ? abilities : spells).computeIfAbsent(who, k -> new TreeMap<>()), src.getName());
            } else if (ev instanceof GameEventLandPlayed l) {
                String who = name(l.player());
                if (who != null && l.land() != null) {
                    bump(spells.computeIfAbsent(who, k -> new TreeMap<>()), l.land().getName() + " (land)");
                }
            } else if (ev instanceof GameEventMulligan m) {
                String who = name(m.player());
                if (who != null) {
                    bump(mulligans, who);
                }
            } else if (ev instanceof GameEventSpellResolved r && r.hasFizzled() && r.spell() != null && r.spell().getHostCard() != null) {
                bump(fizzled, r.spell().getHostCard().getName());
            }
        } catch (RuntimeException ignored) {
            // a log line is never worth stopping the game for
        }
    }

    private static String name(PlayerView p) {
        return p == null ? null : p.getName();
    }

    private static void bump(Map<String, Integer> m, String key) {
        m.merge(key, 1, Integer::sum);
    }

    /**
     * Writes the log once. "stopped" is true when the game was ended before anyone won.
     * Returns the file written, or null.
     */
    synchronized File write(Game game, boolean stopped) {
        if (written || game == null) {
            return null;
        }
        written = true;
        try {
            File dir = folder();
            dir.mkdirs();
            String fileName = STAMP.format(started) + "  " + safe(seats.get(0).deck()) + "  vs  " + safe(seats.get(1).deck()) + ".txt";
            File file = new File(dir, fileName);

            GameOutcome outcome = game.getOutcome();
            int turns = game.getPhaseHandler() == null ? 0 : game.getPhaseHandler().getTurn();
            String winner;
            String result;
            if (stopped || outcome == null) {
                winner = "";
                result = "Stopped before the end, on turn " + turns;
            } else if (outcome.isDraw()) {
                winner = "draw";
                result = "A draw after " + outcome.getLastTurnNumber() + " turns";
            } else {
                winner = outcome.getWinningLobbyPlayer() == null ? "?" : outcome.getWinningLobbyPlayer().getName();
                turns = outcome.getLastTurnNumber();
                result = winner + " won on turn " + turns + " (" + outcome.getWinCondition() + ")";
            }
            long secs = (System.currentTimeMillis() - startMillis) / 1000;

            StringBuilder sb = new StringBuilder();
            String nl = System.lineSeparator();
            sb.append("Battle for the Planes - AI vs AI game").append(nl);
            sb.append("Started   ").append(WHEN.format(started)).append("   ").append(gameType).append(nl);
            for (int i = 0; i < seats.size(); i++) {
                Seat s = seats.get(i);
                sb.append("Seat ").append(i + 1).append("    ").append(s.name()).append("  (AI ").append(s.profile())
                        .append(")  playing  ").append(s.deck()).append(nl);
            }
            sb.append("Result    ").append(result).append(nl);
            sb.append("Length    ").append(secs / 60).append("m ").append(secs % 60).append("s of watching").append(nl);
            if (!mulligans.isEmpty()) {
                sb.append("Mulligans ");
                mulligans.forEach((k, v) -> sb.append(k).append(" x").append(v).append("   "));
                sb.append(nl);
            }

            section(sb, "What each AI cast and played", nl);
            for (Seat s : seats) {
                sb.append(s.name()).append(":").append(nl);
                listCounts(sb, spells.get(s.name()), nl, "(nothing)");
            }
            section(sb, "Abilities each AI used (activated and triggered)", nl);
            for (Seat s : seats) {
                sb.append(s.name()).append(":").append(nl);
                listCounts(sb, abilities.get(s.name()), nl, "(none)");
            }
            if (!fizzled.isEmpty()) {
                section(sb, "Spells that fizzled (all their targets were gone)", nl);
                listCounts(sb, fizzled, nl, "");
            }

            Map<String, Integer> notes;
            synchronized (engineNotes) {
                notes = new LinkedHashMap<>(engineNotes);
            }
            if (!notes.isEmpty()) {
                section(sb, "Forge's notes about its AI (cards it has no special logic for, errors it recovered from)", nl);
                notes.forEach((k, v) -> sb.append("  ").append(v).append("x  ").append(k).append(nl));
            }

            section(sb, "Still in hand at the end (cards an AI held but never played)", nl);
            for (Player p : game.getRegisteredPlayers()) {
                sb.append(p.getName()).append(":").append(nl);
                listCards(sb, p.getCardsIn(ZoneType.Hand), nl);
            }
            section(sb, "On the battlefield at the end", nl);
            for (Player p : game.getRegisteredPlayers()) {
                sb.append(p.getName()).append(" (life ").append(p.getLife()).append("):").append(nl);
                listCards(sb, p.getCardsIn(ZoneType.Battlefield), nl);
            }

            section(sb, "Play by play (Forge's game log)", nl);
            for (GameLogEntry e : game.getGameLog().getAllEntries()) {
                if (!PLAY_BY_PLAY.contains(e.type())) {
                    continue;
                }
                if (e.type() == GameLogEntryType.TURN) {
                    sb.append(nl).append("--- ").append(e.message()).append(" ---").append(nl);
                } else {
                    sb.append("  ").append(e.message()).append(nl);
                }
            }
            Files.writeString(file.toPath(), sb.toString(), StandardCharsets.UTF_8);
            if (current == this) {
                current = null;
            }

            appendResult(dir, winner, turns, secs, file.getName(), stopped);
            PlanesServer.log("AI vs AI log written: " + file.getAbsolutePath());
            return file;
        } catch (IOException | RuntimeException ex) {
            ex.printStackTrace();
            return null;
        }
    }

    private void appendResult(File dir, String winner, int turns, long secs, String logName, boolean stopped) throws IOException {
        File table = new File(dir, "results.tsv");
        StringBuilder line = new StringBuilder();
        String nl = System.lineSeparator();
        if (!table.exists()) {
            line.append("started\tformat\tseat 1\tseat 1 AI\tseat 1 deck\tseat 2\tseat 2 AI\tseat 2 deck\twinner\tturns\tseconds\tlog").append(nl);
        }
        line.append(WHEN.format(started)).append('\t').append(gameType);
        for (Seat s : seats) {
            line.append('\t').append(tsv(s.name())).append('\t').append(tsv(s.profile())).append('\t').append(tsv(s.deck()));
        }
        line.append('\t').append(stopped ? "(stopped)" : tsv(winner)).append('\t').append(turns).append('\t').append(secs)
                .append('\t').append(tsv(logName)).append(nl);
        Files.writeString(table.toPath(), line.toString(), StandardCharsets.UTF_8,
                StandardOpenOption.CREATE, StandardOpenOption.APPEND);
    }

    private static void section(StringBuilder sb, String title, String nl) {
        sb.append(nl).append("== ").append(title).append(" ==").append(nl);
    }

    private static void listCounts(StringBuilder sb, Map<String, Integer> counts, String nl, String none) {
        if (counts == null || counts.isEmpty()) {
            if (!none.isEmpty()) {
                sb.append("  ").append(none).append(nl);
            }
            return;
        }
        List<Map.Entry<String, Integer>> list = new ArrayList<>(counts.entrySet());
        list.sort(Map.Entry.<String, Integer>comparingByValue().reversed().thenComparing(Map.Entry.comparingByKey()));
        for (Map.Entry<String, Integer> e : list) {
            sb.append("  ").append(e.getValue()).append("x  ").append(e.getKey()).append(nl);
        }
    }

    private static void listCards(StringBuilder sb, Iterable<Card> cards, String nl) {
        Map<String, Integer> counts = new TreeMap<>(Comparator.naturalOrder());
        for (Card c : cards) {
            bump(counts, c.isFaceDown() ? "(face-down card)" : c.getName() + (c.isToken() ? " (token)" : ""));
        }
        listCounts(sb, counts, nl, "(none)");
    }

    private static String safe(String s) {
        String t = s == null ? "deck" : s.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_").trim();
        return t.length() > 60 ? t.substring(0, 60) : t;
    }

    private static String tsv(String s) {
        return s == null ? "" : s.replace('\t', ' ').replace('\n', ' ').replace('\r', ' ');
    }
}
