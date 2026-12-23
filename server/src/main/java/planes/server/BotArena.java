package planes.server;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardOpenOption;
import java.util.ArrayList;
import java.util.EnumSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

import com.google.common.collect.Lists;
import com.google.gson.Gson;
import com.google.gson.JsonObject;

import forge.LobbyPlayer;
import forge.ai.simulation.FlatMonteCarloStats;
import forge.deck.Deck;
import forge.game.Game;
import forge.game.GameEndReason;
import forge.game.GameLogEntry;
import forge.game.GameRules;
import forge.game.GameType;
import forge.game.Match;
import forge.game.player.Player;
import forge.game.player.RegisteredPlayer;
import forge.game.zone.ZoneType;
import forge.gamemodes.match.HostedMatch;
import forge.gui.GuiBase;
import forge.localinstance.properties.ForgePreferences.FPref;
import forge.model.FModel;
import forge.util.MyRandom;
import planes.server.ai.BotLogic;
import planes.server.ai.PlaySense;

/**
 * The bot arena: whole AI vs AI games without a window, for measuring how well the bots play and whether a change to
 * them wins more. Each game also gets a list of likely misplays (see {@link ArenaWatch}).
 *
 * The games come from a file with one JSON object per line (tools/arena.py writes it and sums up the results):
 *   {"id":"0001","kind":"commander"|"constructed","deckA":"precon:Name","deckB":"precon:Name","first":0|1,"seed":7,
 *    "armA":{"senses":"all"|"none"|"name,name","skill":"veteran","style":"balanced"},"armB":{...}}
 * An arm may also have "props" (Forge AI settings by AiProps name) and "max" (false: Forge's desktop search strength off).
 * Several arenas can share one file and one output folder: each game is claimed by the first that gets to it, and a
 * game with a result is not played again, so a run that was stopped goes on where it was.
 *
 *   java -cp server/target/planes-server.jar planes.server.BotArena --games FILE --out FOLDER [--minutes 15] [--forge-dir DIR]
 *   java -cp server/target/planes-server.jar planes.server.BotArena --decks FILE      (lists every deck with its tier)
 */
public final class BotArena {
    private static final Gson GSON = new Gson();
    private static final int MAX_TURNS = 80;

    private BotArena() { }

    public static void main(final String[] args) throws Exception {
        String games = null, out = null, forgeDir = null, decks = null;
        int minutes = 15;
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--games" -> games = args[++i];
                case "--out" -> out = args[++i];
                case "--decks" -> decks = args[++i];
                case "--minutes" -> minutes = Integer.parseInt(args[++i]);
                case "--forge-dir" -> forgeDir = args[++i];
                default -> throw new IllegalArgumentException("Unknown argument: " + args[i]);
            }
        }
        GuiBase.setInterface(new PlanesGuiBase(PlanesServer.findForgeDir(forgeDir)));
        FModel.initialize(null, prefs -> {
            prefs.setPref(FPref.UI_ENABLE_SOUNDS, "false");
            prefs.setPref(FPref.UI_ENABLE_MUSIC, "false");
            prefs.setPref(FPref.UI_LANGUAGE, "en-US");
            return null;
        });
        BotLogic.install();
        if (decks != null) {
            listDecks(Path.of(decks));
            System.exit(0);
        }
        final Path folder = Path.of(out);
        Files.createDirectories(folder.resolve("claims"));
        Files.createDirectories(folder.resolve("logs"));
        for (String line : Files.readAllLines(Path.of(games), StandardCharsets.UTF_8)) {
            if (line.isBlank()) {
                continue;
            }
            if (Files.exists(folder.resolve("STOP"))) {
                System.out.println("STOP file found; no more games.");
                break;
            }
            final JsonObject spec = GSON.fromJson(line, JsonObject.class);
            final String id = spec.get("id").getAsString();
            try {
                Files.createFile(folder.resolve("claims").resolve(id));
            } catch (java.nio.file.FileAlreadyExistsException ex) {
                continue; // another arena has it, or had it
            }
            JsonObject result;
            try {
                result = play(spec, minutes, folder.resolve("logs").resolve(id + ".txt"));
            } catch (Exception ex) {
                ex.printStackTrace();
                result = spec.deepCopy();
                result.addProperty("result", "error");
                result.addProperty("error", ex.toString());
            }
            Files.writeString(folder.resolve("results-" + ProcessHandle.current().pid() + ".jsonl"), GSON.toJson(result) + "\n",
                    StandardCharsets.UTF_8, StandardOpenOption.CREATE, StandardOpenOption.APPEND);
            System.out.println("GAME " + id + " " + result.get("result") + " turns=" + result.get("turns") + " s=" + result.get("seconds"));
        }
        System.exit(0);
    }

    private static void listDecks(final Path file) throws IOException {
        final StringBuilder b = new StringBuilder();
        for (boolean commander : new boolean[] {true, false}) {
            final DeckPower.Pool p = commander ? DeckPower.commanderPool() : DeckPower.duelPool();
            for (int i = 0; i < p.decks.size(); i++) {
                final DeckPower.Rating r = p.ratings.get(i);
                final JsonObject o = new JsonObject();
                o.addProperty("id", p.ids.get(i));
                o.addProperty("kind", commander ? "commander" : "constructed");
                o.addProperty("tier", r.tier);
                o.addProperty("style", r.style);
                o.addProperty("aiUnfit", r.aiUnfit);
                final com.google.gson.JsonArray names = new com.google.gson.JsonArray();
                for (java.util.Map.Entry<forge.item.PaperCard, Integer> e : p.decks.get(i).getMain()) {
                    names.add(e.getValue() + " " + e.getKey().getName());
                }
                o.add("cards", names);
                b.append(GSON.toJson(o)).append('\n');
            }
        }
        Files.writeString(file, b.toString(), StandardCharsets.UTF_8);
    }

    private static Deck deck(final String id) {
        final Deck d = id.startsWith(DeckPower.DUEL) ? DeckPower.duel(id.substring(DeckPower.DUEL.length())) : DeckLibrary.find(id);
        if (d == null) {
            throw new IllegalArgumentException("No deck " + id);
        }
        return d;
    }

    /** A bot at a skill level and style, with the given senses, that reports to the watcher. */
    static final class ArenaPlayer extends planes.server.ai.BotPlayers.Bot {
        private final int slipPercent;
        private final String personality;
        private final ArenaWatch watch;
        private final Set<PlaySense> senses;
        /** The seat that starts the game. */
        private final int first;
        /** Forge's desktop search strength on or off for this bot; null as in a normal game. */
        private final Boolean max;

        ArenaPlayer(final String name, final JsonObject arm, final Deck deck, final ArenaWatch watch, final int first) {
            super(name);
            final AiSkill.Level level = AiSkill.find(arm.get("skill").getAsString());
            String style = AiSkill.normalizeStyle(arm.has("style") ? arm.get("style").getAsString() : AiSkill.AUTO);
            if (AiSkill.AUTO.equals(style)) {
                style = DeckPower.rate(deck).style;
            }
            this.slipPercent = level.slipPercent;
            this.personality = AiPersonality.is(style) ? style : null;
            this.watch = watch;
            this.senses = PlaySense.parse(arm.get("senses").getAsString());
            this.first = first;
            this.max = arm.has("max") ? arm.get("max").getAsBoolean() : null;
            final java.util.Map<forge.ai.AiProps, String> props = new java.util.EnumMap<>(forge.ai.AiProps.class);
            if (arm.has("props")) {
                arm.getAsJsonObject("props").entrySet().forEach(e -> props.put(forge.ai.AiProps.valueOf(e.getKey()), e.getValue().getAsString()));
            }
            setAiProfile(AiSkill.variant(AiSkill.ensureProfile(level, style), props));
        }

        @Override
        public Player createIngamePlayer(final Game game, final int id) {
            final Player ai = new Player(getName(), game, id);
            ai.setFirstController(new ArenaController(game, ai, this));
            return ai;
        }
    }

    private static final class ArenaController extends AiSkill.SkilledController {
        private final ArenaPlayer seat;

        ArenaController(final Game game, final Player p, final ArenaPlayer seat) {
            super(game, p, seat, seat.slipPercent, seat.personality == null ? null : new AiPersonality.Mind(seat.personality));
            this.seat = seat;
            setSenses(seat.senses);
            if (seat.slipPercent > 0) {
                repairsOnly(); // as in a normal game
            }
            if (seat.max != null) {
                getAi().setFlatMonteCarloMaxOverride(seat.max);
            }
        }

        private boolean real() {
            return !getGame().isSimulationCopy() && getGame() == seat.watch.game;
        }

        @Override
        public Player chooseStartingPlayer(final boolean isFirstGame) {
            return getGame().getPlayers().get(seat.first);
        }

        @Override
        public List<forge.game.spellability.SpellAbility> chooseSpellAbilityToPlay() {
            final List<forge.game.spellability.SpellAbility> plays = super.chooseSpellAbilityToPlay();
            if (real()) {
                seat.watch.chose(getPlayer(), getAi(), plays);
            }
            return plays;
        }

        @Override
        public void declareAttackers(final Player attacker, final forge.game.combat.Combat combat) {
            super.declareAttackers(attacker, combat);
            if (real()) {
                seat.watch.attacked(attacker, combat);
            }
        }

        @Override
        public void declareBlockers(final Player defender, final forge.game.combat.Combat combat) {
            super.declareBlockers(defender, combat);
            if (real()) {
                seat.watch.blocked(defender, combat);
            }
        }
    }

    private static JsonObject play(final JsonObject spec, final int minutes, final Path logFile) throws Exception {
        final boolean commander = "commander".equals(spec.get("kind").getAsString());
        final Deck a = deck(spec.get("deckA").getAsString()), b = deck(spec.get("deckB").getAsString());
        final int first = spec.get("first").getAsInt();
        final ArenaWatch watch = new ArenaWatch();
        final List<RegisteredPlayer> seats = new ArrayList<>();
        for (int i = 0; i < 2; i++) {
            final Deck d = i == 0 ? a : b;
            final LobbyPlayer lp = new ArenaPlayer(i == 0 ? "Bot A" : "Bot B", spec.getAsJsonObject(i == 0 ? "armA" : "armB"), d, watch, first);
            final RegisteredPlayer rp = commander ? RegisteredPlayer.forCommander(d) : new RegisteredPlayer(d);
            rp.setPlayer(lp);
            seats.add(rp);
        }
        MyRandom.setRandom(new Random(spec.get("seed").getAsLong()));
        final GameRules rules = HostedMatch.getDefaultRules(commander ? GameType.Commander : GameType.Constructed);
        rules.setGamesPerMatch(1);
        if (commander) {
            rules.setAppliedVariants(EnumSet.of(GameType.Commander));
        }
        final Match match = new Match(rules, seats, "Arena");
        final Game game = match.createGame();
        // as HostedMatch sets a game up on a PC
        game.AI_TIMEOUT = FModel.getPreferences().getPrefInt(FPref.MATCH_AI_TIMEOUT);
        game.AI_FLAT_MONTE_CARLO = FModel.getPreferences().getPrefBoolean(FPref.MATCH_AI_FLAT_MONTE_CARLO);
        game.AI_FLAT_MONTE_CARLO_MAX = true;
        watch.start(game);
        FlatMonteCarloStats.reset();
        PlaySense.resetCounts();

        final long t0 = System.nanoTime();
        final Throwable[] crash = { null };
        final Thread t = new Thread(null, () -> {
            try {
                match.startGame(game);
            } catch (Throwable ex) {
                crash[0] = ex;
                ex.printStackTrace();
            }
        }, "Game-arena", 256L << 20);
        t.setDaemon(true);
        t.start();
        String stopped = null;
        while (t.isAlive()) {
            t.join(1000);
            if (!t.isAlive()) {
                break;
            }
            final long s = (System.nanoTime() - t0) / 1_000_000_000L;
            if (stopped == null && (s > minutes * 60L || game.getPhaseHandler().getTurn() > MAX_TURNS)) {
                stopped = s > minutes * 60L ? "time" : "turns";
                game.setGameOver(GameEndReason.Draw);
            } else if (s > minutes * 60L + 90) {
                final StringBuilder at = new StringBuilder("stuck at:");
                for (StackTraceElement e : t.getStackTrace()) {
                    at.append("\n    ").append(e);
                }
                System.err.println(at);
                t.interrupt();
                stopped = "stuck";
                break;
            }
        }
        final JsonObject o = spec.deepCopy();
        o.addProperty("seconds", Math.round((System.nanoTime() - t0) / 1e9));
        o.addProperty("turns", game.getPhaseHandler().getTurn());
        String result = "draw";
        if (crash[0] != null) {
            result = "crash";
            o.addProperty("error", crash[0].toString());
        } else if (stopped != null) {
            result = "stopped-" + stopped;
        } else if (game.getOutcome() != null && !game.getOutcome().isDraw()) {
            result = "Bot A".equals(game.getOutcome().getWinningLobbyPlayer().getName()) ? "A" : "B";
        }
        o.addProperty("result", result);
        if (game.getOutcome() != null) {
            o.addProperty("how", String.valueOf(game.getOutcome().getWinCondition()));
        }
        int i = 0;
        for (Player p : game.getRegisteredPlayers()) {
            final JsonObject end = new JsonObject();
            end.addProperty("life", p.getLife());
            end.addProperty("hand", p.getCardsIn(ZoneType.Hand).size());
            end.addProperty("lands", (int) p.getLandsInPlay().size());
            o.add(i++ == 0 ? "endA" : "endB", end);
        }
        watch.report(o);
        o.add("sensesUsed", GSON.toJsonTree(PlaySense.counts()));
        o.add("senseNotes", GSON.toJsonTree(PlaySense.notes()));
        final StringBuilder log = new StringBuilder(GSON.toJson(spec)).append('\n');
        for (GameLogEntry e : Lists.reverse(game.getGameLog().getLogEntries(null))) {
            log.append(e.type()).append(": ").append(e.message()).append('\n');
        }
        log.append(FlatMonteCarloStats.summary()).append('\n');
        Files.writeString(logFile, log.toString(), StandardCharsets.UTF_8);
        return o;
    }
}
