package planes.server;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.TreeMap;
import java.util.TreeSet;

import com.google.common.collect.Lists;
import com.google.common.eventbus.Subscribe;

import forge.ai.LobbyPlayerAi;
import forge.StaticData;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameLogEntry;
import forge.game.GameRules;
import forge.game.GameStage;
import forge.game.GameState;
import forge.game.GameType;
import forge.game.Match;
import forge.game.card.Card;
import forge.game.card.CardView;
import forge.game.event.GameEventSpellAbilityCast;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.player.RegisteredPlayer;
import forge.game.spellability.StackItemView;
import forge.game.zone.ZoneType;
import forge.gui.GuiBase;
import forge.localinstance.properties.ForgePreferences.FPref;
import forge.model.FModel;
import forge.util.MyRandom;
import planes.server.ai.BotLogic;
import planes.server.ai.BotPlayers;
import planes.server.ai.FreedCards;

/**
 * The bot card bench: checks that the bot plays a card well before the card loses its "AI:RemoveDeck:All" flag.
 *
 * Each scenario (resources/planes/ai/bench/*.txt) sets up a board on which the card is the right play, lets two
 * bots play from there (the opponent is a bot too, so it attacks and blocks), and then checks what happened: did
 * the bot cast the card, on what, and how did the turn end. A scenario runs several times with different random
 * seeds, and passes only if every run passes. A card passes when all of its scenarios pass.
 *
 * Usage, from the repository folder after build-server:
 *   java -cp server/target/planes-server.jar planes.server.BotBench [options] [bench file names...]
 *     --runs N           runs per scenario (default 5)
 *     --flatmc           with Flat Monte Carlo on, as in a real game (default: the plain heuristics)
 *     --baseline         Forge's own logic and the card's flag left as it is, to compare
 *     --forge-logic      Forge's own logic with the card's flag cleared: what unflagging alone would do
 *     --only TEXT        only scenarios whose title contains TEXT
 *     --verbose          print the game log of failed runs
 *     --report FILE      also write the results as Markdown
 *     --forge-dir DIR    Forge's data folder (forge/forge-gui), found by itself from the repository folder
 *
 * Scenario format: see the comment at the top of resources/planes/ai/bench/tap-or-untap.txt.
 */
public final class BotBench {

    /** The bench as it was before every step had random numbers of its own, to compare. */
    private static final boolean ONE_STREAM = Boolean.getBoolean("planes.bench.onestream");

    private static final String BENCH_DIR = "/planes/ai/bench/";
    /** The bench files in the jar (a jar can't be listed portably, so they are named here). */
    static final String[] BENCH_FILES = { "tap-or-untap.txt", "change-targets.txt", "choose-source.txt", "name-card.txt", "exchange-control.txt", "prevent-damage.txt", "regenerate.txt", "choose-color.txt", "protection.txt", "gain-control.txt", "choose-type.txt", "charm.txt", "zone-moves.txt", "damage.txt", "destroy.txt", "draw.txt", "pump.txt", "counter.txt", "edict.txt", "discard.txt", "loselife.txt", "sweep.txt", "gainlife.txt", "dig.txt", "tap.txt", "breakthrough.txt", "sim-combat.txt", "never-stuck.txt", "general.txt" };

    private int runs = 5;
    private boolean flatMc;
    private boolean baseline;
    private boolean forgeLogic;
    private boolean verbose;
    private String only;
    private String report;

    public static void main(final String[] args) throws Exception {
        final BotBench bench = new BotBench();
        String forgeDir = null;
        final List<String> files = new ArrayList<>();
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--runs" -> bench.runs = Integer.parseInt(args[++i]);
                case "--flatmc" -> bench.flatMc = true;
                case "--baseline" -> bench.baseline = true;
                case "--forge-logic" -> bench.forgeLogic = true;
                case "--verbose" -> bench.verbose = true;
                case "--only" -> bench.only = args[++i];
                case "--report" -> bench.report = args[++i];
                case "--forge-dir" -> forgeDir = args[++i];
                default -> files.add(args[i]);
            }
        }
        final String assets = PlanesServer.findForgeDir(forgeDir);
        GuiBase.setInterface(new PlanesGuiBase(assets));
        System.out.println("Loading the card database...");
        FModel.initialize(null, prefs -> {
            prefs.setPref(FPref.UI_ENABLE_SOUNDS, "false");
            prefs.setPref(FPref.UI_ENABLE_MUSIC, "false");
            prefs.setPref(FPref.LOAD_CARD_SCRIPTS_LAZILY, "true");
            prefs.setPref(FPref.UI_LANGUAGE, "en-US");
            return null;
        });
        if (!bench.baseline && !bench.forgeLogic) {
            BotLogic.install();
        }
        final List<Scenario> scenarios = new ArrayList<>();
        for (String f : files.isEmpty() ? List.of(BENCH_FILES) : files) {
            scenarios.addAll(Scenario.parseAll(f, readBench(f)));
        }
        // Forge runs a game on a thread whose name starts with "Game"; elsewhere it hands the work to another thread
        final int[] failed = { -1 };
        final Thread t = new Thread(() -> {
            try {
                failed[0] = bench.run(scenarios);
            } catch (IOException ex) {
                ex.printStackTrace();
            }
        }, "Game-bench");
        t.start();
        t.join();
        System.exit(failed[0] == 0 ? 0 : 1);
    }

    private static List<String> readBench(final String name) throws IOException {
        final File f = new File(name);
        if (f.isFile()) {
            return Files.readAllLines(f.toPath(), StandardCharsets.UTF_8);
        }
        try (InputStream in = BotBench.class.getResourceAsStream(BENCH_DIR + name)) {
            if (in == null) {
                throw new IOException("No bench file " + name);
            }
            return new BufferedReader(new InputStreamReader(in, StandardCharsets.UTF_8)).lines().toList();
        }
    }

    // ------------------------------------------------------------------------------------------------ running

    /** @return the number of scenarios that failed */
    int run(final List<Scenario> scenarios) throws IOException {
        final Map<String, List<String>> cardFailures = new TreeMap<>();
        final Set<String> cards = new TreeSet<>();
        final List<String> lines = new ArrayList<>();
        int failedScenarios = 0;
        int ran = 0;
        for (Scenario s : scenarios) {
            if (only != null && !s.title.toLowerCase(Locale.ROOT).contains(only.toLowerCase(Locale.ROOT))) {
                continue;
            }
            ran++;
            cards.addAll(s.cards);
            if (!baseline) {
                FreedCards.setFlags(s.cards, false); // the card under test plays as if it were freed
            }
            int passes = 0;
            String firstFailure = null;
            for (int r = 0; r < runs; r++) {
                final RunResult res = runOnce(s, 1000L + r * 7919L);
                if (res.failure == null) {
                    passes++;
                } else if (firstFailure == null) {
                    firstFailure = res.failure;
                    if (verbose) {
                        System.out.println("  --- game log of the failed run (seed " + (1000L + r * 7919L) + ")");
                        res.log.forEach(l -> System.out.println("    " + l));
                    }
                }
            }
            final boolean pass = passes == runs;
            final String line = (pass ? "PASS " : "FAIL ") + passes + "/" + runs + "  " + s.title
                    + (pass ? "" : "\n       " + firstFailure);
            System.out.println(line);
            lines.add(line);
            if (!pass) {
                failedScenarios++;
                for (String c : s.cards) {
                    cardFailures.computeIfAbsent(c, k -> new ArrayList<>()).add(s.title);
                }
            }
        }
        final List<String> passed = new ArrayList<>();
        for (String c : cards) {
            if (!cardFailures.containsKey(c)) {
                passed.add(c);
            }
        }
        System.out.println();
        System.out.println(ran + " scenarios, " + (ran - failedScenarios) + " passed. Cards: " + passed.size() + " of "
                + cards.size() + " pass" + (baseline ? " (baseline: Forge's own logic, flags kept)" : forgeLogic ? " (Forge's own logic, flags cleared)" : "") + (flatMc ? " (Flat MC on)" : ""));
        System.out.println("Cards that pass: " + String.join(", ", passed));
        if (!cardFailures.isEmpty()) {
            System.out.println("Cards that fail: " + String.join(", ", cardFailures.keySet()));
        }
        if (report != null) {
            final StringBuilder md = new StringBuilder("# Bot card bench\n\n");
            md.append("Mode: ").append(baseline ? "baseline (Forge's own logic, flags kept)"
                    : forgeLogic ? "Forge's own logic, flags cleared" : "Battle for the Planes bot logic")
                    .append(flatMc ? ", Flat Monte Carlo on" : ", heuristics").append(", ").append(runs).append(" runs per scenario\n\n");
            md.append("| Result | Scenario |\n|---|---|\n");
            for (String l : lines) {
                final String[] parts = l.split("\n");
                md.append("| ").append(parts[0], 0, parts[0].indexOf("  ")).append(" | ")
                        .append(parts[0].substring(parts[0].indexOf("  ") + 2).replace("|", "\\|"));
                if (parts.length > 1) {
                    md.append("<br>").append(parts[1].trim().replace("|", "\\|"));
                }
                md.append(" |\n");
            }
            md.append("\nCards that pass (").append(passed.size()).append("): ").append(String.join(", ", passed)).append("\n");
            if (!cardFailures.isEmpty()) {
                md.append("\nCards that fail (").append(cardFailures.size()).append("): ")
                        .append(String.join(", ", cardFailures.keySet())).append("\n");
            }
            Files.writeString(new File(report).toPath(), md.toString(), StandardCharsets.UTF_8);
        }
        return failedScenarios;
    }

    private static final class RunResult {
        String failure;
        List<String> log = new ArrayList<>();
    }

    /** What the bots cast or activated during a run. */
    static final class Recorder {
        final List<Play> plays = new ArrayList<>();
        long seed;
        Game game;

        /**
         * Fresh random numbers for every step, the same ones in the game with the card and the game without it. With
         * one stream for the whole game, casting anything at all shifted every later roll, and a spell that did nothing
         * (Pale Moon) "won" the bot 164 points because it happened to block well.
         */
        @Subscribe
        public void onPhase(final forge.game.event.GameEventTurnPhase ev) {
            if (!ONE_STREAM) {
                MyRandom.setRandom(new Random((seed * 1_000L + game.getPhaseHandler().getTurn()) * 31L + ev.phase().ordinal()));
            }
        }

        @Subscribe
        public void onCast(final GameEventSpellAbilityCast ev) {
            final StackItemView si = ev.si();
            final Play p = new Play();
            p.player = si.getActivatingPlayer() == null ? "?" : si.getActivatingPlayer().getName();
            p.card = si.getSourceCard() == null ? "?" : si.getSourceCard().getName();
            for (StackItemView s = si; s != null; s = s.getSubInstance()) {
                if (s.getTargetStackItems() != null) {
                    for (StackItemView t : s.getTargetStackItems()) {
                        if (t.getSourceCard() != null) {
                            p.targets.add(t.getSourceCard().getName());
                        }
                    }
                }
                if (s.getTargetCards() != null) {
                    for (CardView c : s.getTargetCards()) {
                        p.targets.add(c.getName());
                    }
                }
            }
            p.trigger = si.isTrigger();
            plays.add(p);
        }
    }

    static final class Play {
        String player, card;
        boolean trigger;
        final List<String> targets = new ArrayList<>();

        @Override
        public String toString() {
            return player + ": " + card + (targets.isEmpty() ? "" : " -> " + String.join(", ", targets));
        }
    }

    private RunResult runOnce(final Scenario s, final long seed) {
        final RunResult res = new RunResult();
        final Played with = play(s, seed, s.boardLines(), res);
        if (with.game == null) {
            return res;
        }
        if (res.failure == null) {
            res.failure = s.check(with.game, with.ai, with.opp, with.rec);
        }
        if (res.failure == null && s.improves != null) {
            // the same board and seed without the card: playing it has to leave the bot better off than not having it
            final Played without = play(s, seed, s.boardLinesWithout(), new RunResult());
            if (without.game == null) {
                res.failure = "crashed without the card";
            } else {
                        final int a = score(with), b = score(without), body = body(with, s);
                if (Boolean.getBoolean("planes.bench.scores")) {
                    System.out.println("  scores " + s.title + " seed " + seed + ": with " + a + " body " + body + " without " + b
                            + "   [with: " + with.rec.plays + "] [without: " + without.rec.plays + "]");
                }
                // half of the card's own body may count: a permanent that only sits there passes if it hurts nothing
                if (a - body / 2 - b < s.improves) {
                    res.failure = "expected \"improves " + s.improves + "\": the bot ends at " + a + " with the card"
                            + (body != 0 ? " (" + body + " of it the card itself, half of which counts)" : "") + " and " + b
                            + " without it";
                }
            }
        }
        if (res.failure != null) {
            res.failure += "   [bot plays: " + with.rec.plays + "]";
            for (GameLogEntry e : Lists.reverse(with.game.getGameLog().getLogEntries(null))) {
                res.log.add(e.type() + ": " + e.message());
            }
        }
        return res;
    }

    private static int score(final Played p) {
        try {
            if (p.game.isGameOver()) {
                return p.ai.isInGame() || p.game.getOutcome() != null && p.game.getOutcome().isWinner(p.ai.getLobbyPlayer())
                        ? 100000 : -100000;
            }
            return new forge.ai.simulation.GameStateEvaluator().getScoreForGameState(p.game, p.ai).value;
        } catch (RuntimeException ex) {
            return Integer.MIN_VALUE / 2;
        }
    }

    /** What Forge's evaluation gives the cards under test themselves, where they are on the bot's battlefield. */
    private static int body(final Played p, final Scenario s) {
        if (p.game.isGameOver()) {
            return 0;
        }
        int v = 0;
        final forge.ai.simulation.GameStateEvaluator eval = new forge.ai.simulation.GameStateEvaluator();
        for (Card c : p.ai.getCardsIn(ZoneType.Battlefield)) {
            if (s.cards.contains(c.getName())) {
                v += eval.evalCard(p.game, p.ai, c);
            }
        }
        return v;
    }

    private static final class Played {
        Game game;
        Player ai, opp;
        final Recorder rec = new Recorder();
    }

    private Played play(final Scenario s, final long seed, final List<String> lines, final RunResult res) {
        final Played out = new Played();
        MyRandom.setRandom(new Random(seed));
        final Game game = newGame(s);
        out.game = game;
        final Recorder rec = out.rec;
        try {
            for (String c : s.allCardNames()) {
                StaticData.instance().attemptToLoadCard(c);
            }
            final GameState state = new GameState();
            state.parse(lines);
            state.applyToGame(game);
            resick(game, lines);
            // the active player gets priority in the starting step, as after any step begins (with a spell put on
            // the stack, its caster has it already)
            if (game.getStack().isEmpty()) {
                game.getPhaseHandler().resetPriority();
            }
            game.getPhaseHandler().onStackResolved();
            rec.seed = seed;
            rec.game = game;
            game.subscribeToEvents(rec);
            if (verbose && res.log.isEmpty()) {
                res.log.add("decisions at the start: " + explain(game, s));
            }

            final Player ai = game.getPlayers().get(1);
            final Player opp = game.getPlayers().get(0);
            out.ai = ai;
            out.opp = opp;
            if (opp.getController() instanceof planes.server.ai.BotPlayers.Controller c) {
                // the boards were drawn up against an opponent that plays as Forge does: one that keeps its Hill Giant at
                // home at 4 life is not there to be beaten (Bronze Tablet)
                c.setSenses(Set.of());
            }
            final Player untilPlayer = "human".equals(s.untilPlayer) ? opp : ai;
            final PhaseType untilPhase = PhaseType.smartValueOf(s.untilPhase);
            final PhaseType startPhase = game.getPhaseHandler().getPhase();
            final Player startPlayer = game.getPhaseHandler().getPlayerTurn();
            boolean left = false;
            int seen = 0;
            PhaseType lastPh = startPhase;
            Player lastTurn = startPlayer;
            for (int i = 0; i < 8000 && !game.isGameOver(); i++) {
                game.getPhaseHandler().mainLoopStep();
                final PhaseType ph = game.getPhaseHandler().getPhase();
                final Player turn = game.getPhaseHandler().getPlayerTurn();
                if (ph != startPhase || turn != startPlayer) {
                    left = true;
                }
                final boolean entered = ph != lastPh || turn != lastTurn;
                lastPh = ph;
                lastTurn = turn;
                if (left && ph == untilPhase && turn == untilPlayer && entered && ++seen >= s.untilCount) {
                    break;
                }
            }
        } catch (RuntimeException | AssertionError ex) {
            res.failure = "crashed: " + ex;
            if (verbose) {
                ex.printStackTrace(System.out);
            }
        }
        return out;
    }

    /**
     * "Memnite|SummonSick": the board's default removesummoningsickness=true took it away again after GameState had
     * set it, so a creature meant only as fodder attacked (and won the game the card was to win).
     */
    private static void resick(final Game game, final List<String> lines) {
        for (String l : lines) {
            final boolean ai = l.startsWith("aibattlefield="), human = l.startsWith("humanbattlefield=");
            if (!ai && !human) {
                continue;
            }
            final Player p = game.getPlayers().get(ai ? 1 : 0);
            final java.util.Set<Card> done = new java.util.HashSet<>();
            for (String spec : l.substring(l.indexOf('=') + 1).split(";")) {
                if (!spec.contains("|SummonSick")) {
                    continue;
                }
                final String name = spec.split("\\|")[0].trim();
                for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                    if (c.getName().equals(name) && done.add(c)) {
                        c.setSickness(true);
                        break;
                    }
                }
            }
        }
    }

    /** What the bot's AI says about each ability of the scenario's cards on the starting board ("why didn't it cast"). */
    private static String explain(final Game game, final Scenario s) {
        final Player ai = game.getPlayers().get(1);
        final List<String> out = new ArrayList<>();
        for (Card c : game.getCardsIn(java.util.EnumSet.of(ZoneType.Hand, ZoneType.Battlefield))) {
            if (!s.cards.contains(c.getName()) || c.getController() != ai) {
                continue;
            }
            for (forge.game.spellability.SpellAbility sa : c.getAllPossibleAbilities(ai, true)) {
                try {
                    sa.setActivatingPlayer(ai);
                    out.add(c.getName() + " [" + sa.getDescription() + "]: "
                            + ((forge.ai.PlayerControllerAi) ai.getController()).getAi().canPlaySa(sa));
                } catch (RuntimeException ex) {
                    out.add(c.getName() + ": " + ex);
                }
            }
        }
        try {
            out.add("first choice: " + ((forge.ai.PlayerControllerAi) ai.getController()).getAi().chooseSpellAbilityToPlay());
        } catch (RuntimeException ex) {
            out.add("first choice: " + ex);
        }
        return out.toString();
    }

    /** The bot under test: the plain one, or one of the personalities players meet (personality=gambler). */
    private LobbyPlayerAi tested(final Scenario s) {
        if (baseline || forgeLogic) {
            return new LobbyPlayerAi("Bot", null);
        }
        if (s.personality == null) {
            return new BotPlayers.Bot("Bot");
        }
        final AiSkill.Level level = AiSkill.level(AiSkill.DEFAULT_LEVEL);
        return AiSkill.player("Bot", 0, AiSkill.ensureProfile(level, s.personality), level, s.personality);
    }

    private Game newGame(final Scenario s) {
        final List<RegisteredPlayer> players = Lists.newArrayList();
        players.add(new RegisteredPlayer(new Deck()).setPlayer(baseline || forgeLogic ? new LobbyPlayerAi("Opponent", null) : new BotPlayers.Bot("Opponent")));
        players.add(new RegisteredPlayer(new Deck()).setPlayer(tested(s)));
        final GameRules rules = new GameRules(GameType.Constructed);
        final Match match = new Match(rules, players, "Bench");
        final Game game = new Game(players, rules, match);
        game.AI_FLAT_MONTE_CARLO = flatMc;
        game.setAge(GameStage.Play);
        return game;
    }

    // ------------------------------------------------------------------------------------------------ scenarios

    static final class Scenario {
        String file, title;
        /** One of {@link AiPersonality}'s, or null. */
        String personality;
        final Set<String> cards = new LinkedHashSet<>();
        final Map<String, String> board = new LinkedHashMap<>();
        final List<String> expects = new ArrayList<>();
        String untilPlayer = "ai", untilPhase = "CLEANUP";
        /** until=ai:END_OF_TURN:2 stops the second time that step comes (a drawback paid next turn shows up). */
        int untilCount = 1;
        /**
         * expect=improves N: the bot ends at least N points better (Forge's board evaluation) than without the card, not
         * counting more than half of the card's own body on the battlefield.
         */
        Integer improves;

        static List<Scenario> parseAll(final String file, final List<String> lines) {
            final List<Scenario> list = new ArrayList<>();
            Scenario cur = null;
            for (String raw : lines) {
                final String line = raw.trim();
                if (line.isEmpty() || line.startsWith("#")) {
                    continue;
                }
                if (line.startsWith("[") && line.endsWith("]")) {
                    cur = new Scenario();
                    cur.file = file;
                    cur.title = line.substring(1, line.length() - 1).trim();
                    list.add(cur);
                    continue;
                }
                if (cur == null) {
                    throw new IllegalArgumentException(file + ": a line before the first [scenario]: " + line);
                }
                final int eq = line.indexOf('=');
                if (eq < 0) {
                    throw new IllegalArgumentException(file + ": not key=value: " + line);
                }
                final String key = line.substring(0, eq).trim().toLowerCase(Locale.ROOT);
                final String value = line.substring(eq + 1).trim();
                switch (key) {
                    case "cards" -> {
                        for (String c : value.split(";")) {
                            cur.cards.add(c.trim());
                        }
                    }
                    case "expect" -> {
                        if (value.startsWith("improves")) {
                            final String n = value.substring("improves".length()).trim();
                            cur.improves = n.isEmpty() ? 10 : Integer.parseInt(n);
                        } else {
                            cur.expects.add(value);
                        }
                    }
                    case "personality" -> cur.personality = value;
                    case "until" -> {
                        final String[] pp = value.split(":");
                        cur.untilPlayer = pp[0].trim().toLowerCase(Locale.ROOT);
                        cur.untilPhase = pp[1].trim().toUpperCase(Locale.ROOT);
                        cur.untilCount = pp.length > 2 ? Integer.parseInt(pp[2].trim()) : 1;
                    }
                    default -> cur.board.put(key, value);
                }
            }
            return list;
        }

        /** The board as GameState lines, with a default library so nobody loses by drawing from an empty one. */
        List<String> boardLines() {
            final List<String> out = new ArrayList<>();
            board.putIfAbsent("humanlibrary", filler());
            board.putIfAbsent("ailibrary", filler());
            board.putIfAbsent("turn", "3");
            board.putIfAbsent("humanlife", "20");
            board.putIfAbsent("ailife", "20");
            board.putIfAbsent("removesummoningsickness", "true");
            board.forEach((k, v) -> out.add(k + "=" + v));
            return out;
        }

        /** The board without the cards under test, in the bot's hand and on its battlefield. */
        List<String> boardLinesWithout() {
            final List<String> out = new ArrayList<>();
            for (String l : boardLines()) {
                final int eq = l.indexOf('=');
                final String k = l.substring(0, eq);
                if (k.equals("aihand") || k.equals("aibattlefield")) {
                    final List<String> keep = new ArrayList<>();
                    for (String c : l.substring(eq + 1).split(";")) {
                        if (!cards.contains(c.split("\\|")[0].trim())) {
                            keep.add(c);
                        }
                    }
                    l = k + "=" + String.join(";", keep);
                }
                out.add(l);
            }
            // in exile, the cards still count in the deck statistics that Forge's evaluation values the mana base by
            final List<String> exiled = new ArrayList<>(cards);
            boolean had = false;
            for (int i = 0; i < out.size(); i++) {
                if (out.get(i).startsWith("aiexile=")) {
                    final String v = out.get(i).substring("aiexile=".length());
                    out.set(i, "aiexile=" + (v.isEmpty() ? "" : v + ";") + String.join(";", exiled));
                    had = true;
                }
            }
            if (!had) {
                out.add("aiexile=" + String.join(";", exiled));
            }
            return out;
        }

        private static String filler() {
            // too expensive to cast in a scenario, so drawing it changes nothing
            return String.join(";", java.util.Collections.nCopies(8, "Darksteel Colossus"));
        }

        Set<String> allCardNames() {
            final Set<String> names = new LinkedHashSet<>();
            board.forEach((k, v) -> {
                if (k.endsWith("battlefield") || k.endsWith("hand") || k.endsWith("graveyard") || k.endsWith("library")
                        || k.endsWith("exile") || k.endsWith("command")) {
                    for (String c : v.split(";")) {
                        final String n = c.split("\\|")[0].trim();
                        if (!n.isEmpty() && !n.startsWith("t:") && !n.startsWith("T:")) {
                            names.add(n);
                        }
                    }
                }
            });
            names.add("Darksteel Colossus");
            return names;
        }

        /** @return null if every expectation holds, else what went wrong */
        String check(final Game game, final Player ai, final Player opp, final Recorder rec) {
            for (String e : expects) {
                final String problem = checkOne(e, game, ai, opp, rec);
                if (problem != null) {
                    return "expected \"" + e + "\": " + problem;
                }
            }
            return null;
        }

        private String checkOne(final String e, final Game game, final Player ai, final Player opp, final Recorder rec) {
            final String[] w = e.split("\\s+", 2);
            final String verb = w[0].toLowerCase(Locale.ROOT);
            final String arg = w.length > 1 ? w[1].trim() : "";
            switch (verb) {
                case "cast": {
                    // cast CARD [-> TARGET]
                    final String[] parts = arg.split("->");
                    final String card = parts[0].trim();
                    final String target = parts.length > 1 ? parts[1].trim() : null;
                    boolean castAtAll = false;
                    for (Play p : rec.plays) {
                        if (p.player.equals(ai.getName()) && p.card.equals(card)) {
                            castAtAll = true;
                            if (target == null || matchesTarget(p, target)) {
                                return null;
                            }
                        }
                    }
                    return castAtAll ? "the bot cast it on something else" : "the bot never cast it";
                }
                case "nocast": {
                    for (Play p : rec.plays) {
                        if (p.player.equals(ai.getName()) && p.card.equals(arg)) {
                            return "the bot cast it (" + p + ")";
                        }
                    }
                    return null;
                }
                case "tapped":
                case "untapped": {
                    final Card c = find(game, arg);
                    if (c == null) {
                        return "no " + arg + " on the battlefield";
                    }
                    return c.isTapped() == verb.equals("tapped") ? null : arg + " is " + (c.isTapped() ? "tapped" : "untapped");
                }
                case "life": {
                    // life human <= 3
                    final String[] p = arg.split("\\s+");
                    final Player who = p[0].equalsIgnoreCase("human") || p[0].equalsIgnoreCase("opponent") ? opp : ai;
                    final int n = Integer.parseInt(p[2]);
                    final int life = who.getLife();
                    final boolean ok = switch (p[1]) {
                        case "<=" -> life <= n;
                        case ">=" -> life >= n;
                        case "<" -> life < n;
                        case ">" -> life > n;
                        case "=", "==" -> life == n;
                        default -> throw new IllegalArgumentException("bad comparison in " + e);
                    };
                    return ok ? null : (who == ai ? "the bot" : "the opponent") + " is at " + life;
                }
                case "zone": {
                    // zone CARD Graveyard
                    final int sp = arg.lastIndexOf(' ');
                    final String name = arg.substring(0, sp).trim();
                    final ZoneType z = ZoneType.smartValueOf(arg.substring(sp + 1).trim());
                    for (Card c : game.getCardsIn(z)) {
                        if (c.getName().equals(name)) {
                            return null;
                        }
                    }
                    return name + " is not in " + z;
                }
                case "named": {
                    // named CARD: the bot chose that card name
                    final String needle = ai.getName() + " names " + arg + " (";
                    for (forge.game.GameLogEntry le : game.getGameLog().getLogEntries(null)) {
                        if (le.message().contains(needle)) {
                            return null;
                        }
                    }
                    for (forge.game.GameLogEntry le : game.getGameLog().getLogEntries(null)) {
                        if (le.message().contains(ai.getName() + " names ")) {
                            return "it named something else (" + le.message() + ")";
                        }
                    }
                    return "the bot named nothing";
                }
                case "controller": {
                    // controller CARD ai|human
                    final int sp = arg.lastIndexOf(' ');
                    final String name = arg.substring(0, sp).trim();
                    final String who = arg.substring(sp + 1).trim();
                    final Player expected = who.equalsIgnoreCase("ai") || who.equalsIgnoreCase("bot") ? ai : opp;
                    final Card c = find(game, name);
                    if (c == null) {
                        return "no " + name + " on the battlefield";
                    }
                    return c.getController() == expected ? null : name + " is controlled by " + c.getController().getName();
                }
                case "color": {
                    // color CARD Red: the color chosen for that permanent
                    final int sp = arg.lastIndexOf(' ');
                    final String name = arg.substring(0, sp).trim();
                    final String color = arg.substring(sp + 1).trim();
                    final Card c = find(game, name);
                    if (c == null) {
                        return "no " + name + " on the battlefield";
                    }
                    final String chosen = c.getChosenColor();
                    return color.equalsIgnoreCase(chosen) ? null : name + " has " + chosen + " chosen";
                }
                case "hand": {
                    // hand human|ai op N
                    final String[] p = arg.split("\\s+");
                    final Player who = p[0].equalsIgnoreCase("human") || p[0].equalsIgnoreCase("opponent") ? opp : ai;
                    final int n = Integer.parseInt(p[2]);
                    final int size = who.getCardsIn(ZoneType.Hand).size();
                    final boolean ok = switch (p[1]) {
                        case "<=" -> size <= n;
                        case ">=" -> size >= n;
                        case "<" -> size < n;
                        case ">" -> size > n;
                        case "=", "==" -> size == n;
                        default -> throw new IllegalArgumentException("bad comparison in " + e);
                    };
                    return ok ? null : (who == ai ? "the bot" : "the opponent") + " has " + size + " cards in hand";
                }
                default:
                    throw new IllegalArgumentException("Unknown expectation: " + e);
            }
        }

        private static boolean matchesTarget(final Play p, final String target) {
            return p.targets.contains(target);
        }

        /** A card on the battlefield by name (scenarios give each card that a check names a name of its own). */
        private static Card find(final Game game, final String ref) {
            for (Card c : game.getCardsIn(ZoneType.Battlefield)) {
                if (c.getName().equals(ref)) {
                    return c;
                }
            }
            return null;
        }
    }
}
