package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.LobbyPlayer;
import forge.deck.Deck;
import forge.game.GameType;
import forge.game.player.RegisteredPlayer;
import forge.gamemodes.match.HostedMatch;
import forge.gui.GuiBase;
import forge.interfaces.IGameController;
import forge.localinstance.properties.ForgePreferences.FPref;
import forge.model.FModel;
import forge.player.GamePlayerUtil;
import forge.util.storage.IStorage;

import java.io.File;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * Battle for the Planes engine server.
 *
 * Runs the Forge rules engine with no window and waits for the Unity client on
 * 127.0.0.1:7777 (local machine only). Protocol: see protocol/README.md.
 *
 * Usage: java -jar planes-server.jar [--port 7777] [--forge-dir path/to/forge/forge-gui]
 */
public final class PlanesServer {
    public static final String PROTOCOL_VERSION = "0.2";
    public static final String DISCLAIMER = "Battle for the Planes is unofficial Fan Content permitted under the Fan Content Policy. "
            + "Not approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the Coast. "
            + "©Wizards of the Coast LLC.";

    private PlanesServer() { }

    public static void main(String[] args) throws Exception {
        System.setProperty("java.awt.headless", "true");
        int port = 7777;
        String forgeDir = null;
        String autoTest = null;
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--port" -> port = Integer.parseInt(args[++i]);
                case "--forge-dir" -> forgeDir = args[++i];
                default -> System.err.println("Unknown argument: " + args[i]);
            }
        }
        String assets = findForgeDir(forgeDir);
        log("Forge data folder: " + new File(assets).getAbsolutePath());
        GuiBase.setInterface(new PlanesGuiBase(assets));
        log("Loading the card database (this takes a little while)...");
        FModel.initialize(null, prefs -> {
            prefs.setPref(FPref.PLAYER_NAME, "You");
            // Mark playable cards ("actionable") so the client can make them glow.
            prefs.setPref(FPref.UI_SHOW_ACTIONABLE_HIGHLIGHTS, "true");
            // The Unity client does all audio; the engine must stay silent.
            prefs.setPref(FPref.UI_ENABLE_SOUNDS, "false");
            prefs.setPref(FPref.UI_ENABLE_MUSIC, "false");
            // Choices from the library, graveyard, exile or command zone ("search your library for a card")
            // come to the client as a list dialog. With this on, Forge would instead wait for a click on
            // the card itself in that zone, which the client doesn't show, so the game would get stuck.
            prefs.setPref(FPref.UI_SELECT_FROM_CARD_DISPLAYS, "false");
            return null;
        });
        log("Card database loaded. " + precons().size() + " Commander precon decks available.");

        try (ServerSocket server = new ServerSocket(port, 1, InetAddress.getLoopbackAddress())) {
            // The Unity client waits for this exact line when it starts the server itself.
            System.out.println("PLANES_SERVER_READY " + port);
            System.out.flush();
            while (true) {
                Socket s = server.accept();
                log("Client connected from " + s.getRemoteSocketAddress());
                new Session(new Connection(s)).run();
                log("Client disconnected; waiting for the next one.");
            }
        }
    }

    /** Finds forge-gui (the folder holding "res"): explicit flag, then next to the jar, then the repo layout. */
    static String findForgeDir(String explicit) {
        List<String> candidates = new ArrayList<>();
        if (explicit != null) {
            candidates.add(explicit);
        }
        candidates.add("forge/forge-gui");
        candidates.add("../forge/forge-gui");
        candidates.add("../../forge/forge-gui");
        for (String c : candidates) {
            File res = new File(c, "res/cardsfolder");
            if (res.isDirectory()) {
                String p = new File(c).getAbsolutePath().replace('\\', '/');
                return p.endsWith("/") ? p : p + "/";
            }
        }
        throw new IllegalStateException("Could not find Forge's data folder (forge/forge-gui/res). "
                + "Run from the repository folder, or pass --forge-dir <path to forge/forge-gui>.");
    }

    static IStorage<Deck> precons() {
        return FModel.getDecks().getCommanderPrecons();
    }

    static void log(String s) {
        System.out.println("[planes] " + s);
        System.out.flush();
    }

    /** One client connection: a small request loop. */
    static final class Session {
        private final Connection conn;
        private BridgeGuiGame gui;
        private HostedMatch match;

        Session(Connection conn) {
            this.conn = conn;
        }

        void run() {
            JsonObject msg;
            while ((msg = conn.read()) != null) {
                String type = msg.has("type") ? msg.get("type").getAsString() : "";
                try {
                    switch (type) {
                        case "hello" -> welcome();
                        case "list_decks" -> listDecks();
                        case "get_deck" -> getDeck(msg);
                        case "save_deck" -> saveDeck(msg);
                        case "clone_deck" -> cloneDeck(msg);
                        case "delete_deck" -> deleteDeck(msg);
                        case "start_game" -> startGame(msg);
                        case "action" -> {
                            if (gui != null) gui.onAction(msg);
                            else conn.send(Messages.error("No game in progress"));
                        }
                        case "answer" -> {
                            if (gui != null) gui.onAnswer(msg);
                        }
                        case "ping" -> conn.send(Messages.of("pong"));
                        default -> conn.send(Messages.error("Unknown message type: " + type));
                    }
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error(ex.toString()));
                }
            }
            endGame();
        }

        private void welcome() {
            JsonObject o = Messages.of("welcome");
            o.addProperty("protocol", PROTOCOL_VERSION);
            o.addProperty("server", "Battle for the Planes engine (Forge " + forge.util.BuildInfo.getVersionString() + ")");
            o.addProperty("disclaimer", DISCLAIMER);
            conn.send(o);
        }

        private void listDecks() {
            JsonObject o = Messages.of("decks");
            o.add("decks", DeckLibrary.listAll());
            conn.send(o);
        }

        private static String str(JsonObject msg, String key) {
            return msg.has(key) && !msg.get(key).isJsonNull() ? msg.get(key).getAsString() : null;
        }

        private void deckError(String message, List<String> warnings) {
            JsonObject o = Messages.of("deck_error");
            o.addProperty("message", message);
            JsonArray w = new JsonArray();
            if (warnings != null) {
                warnings.forEach(w::add);
            }
            o.add("warnings", w);
            conn.send(o);
        }

        private void getDeck(JsonObject msg) {
            String id = str(msg, "id");
            Deck d = DeckLibrary.find(id);
            if (d == null) {
                deckError("Deck not found: " + id, null);
                return;
            }
            JsonObject o = Messages.of("deck");
            o.add("deck", DeckLibrary.details(id, d, id.startsWith(DeckLibrary.MINE) ? "custom" : "precon"));
            conn.send(o);
        }

        /** Creates or updates one of my decks from decklist text. "id" (optional) is the deck being edited. */
        private void saveDeck(JsonObject msg) {
            String oldId = str(msg, "id");
            String oldName = oldId != null && oldId.startsWith(DeckLibrary.MINE) ? oldId.substring(DeckLibrary.MINE.length()) : null;
            DeckLibrary.ParseResult r = DeckLibrary.parse(str(msg, "name"), str(msg, "text"));
            if (r.deck == null) {
                deckError(r.error, r.warnings);
                return;
            }
            String name = DeckLibrary.freeName(r.deck.getName(), oldName);
            Deck d = new Deck(r.deck, name);
            if (oldName != null && !oldName.equals(name)) {
                DeckLibrary.delete(oldName);
            }
            DeckLibrary.save(d);
            sendSaved(DeckLibrary.MINE + name, d, r.warnings);
        }

        private void cloneDeck(JsonObject msg) {
            String id = str(msg, "id");
            Deck src = DeckLibrary.find(id);
            if (src == null) {
                deckError("Deck not found: " + id, null);
                return;
            }
            String wanted = str(msg, "name");
            String name = DeckLibrary.freeName(wanted != null ? wanted : src.getName() + " (copy)", null);
            Deck d = new Deck(src, name);
            DeckLibrary.save(d);
            sendSaved(DeckLibrary.MINE + name, d, List.of());
        }

        private void deleteDeck(JsonObject msg) {
            String id = str(msg, "id");
            if (id == null || !id.startsWith(DeckLibrary.MINE)) {
                deckError("Only your own decks can be deleted.", null);
                return;
            }
            DeckLibrary.delete(id.substring(DeckLibrary.MINE.length()));
            JsonObject o = Messages.of("deck_deleted");
            o.addProperty("id", id);
            conn.send(o);
            listDecks();
        }

        private void sendSaved(String id, Deck d, List<String> warnings) {
            JsonObject o = Messages.of("deck_saved");
            o.add("deck", DeckLibrary.details(id, d, "custom"));
            JsonArray w = new JsonArray();
            warnings.forEach(w::add);
            o.add("warnings", w);
            conn.send(o);
            listDecks();
        }

        private Deck pickDeck(String id, Random rnd) {
            Deck d = DeckLibrary.find(id);
            if (d != null) {
                return d;
            }
            IStorage<Deck> decks = precons();
            List<String> names = new ArrayList<>(decks.getItemNames());
            return decks.get(names.get(rnd.nextInt(names.size())));
        }

        private void startGame(JsonObject msg) {
            endGame();
            Random rnd = new Random();
            String yourDeckName = msg.has("deck") && !msg.get("deck").isJsonNull() ? msg.get("deck").getAsString() : null;
            String aiDeckName = msg.has("opponentDeck") && !msg.get("opponentDeck").isJsonNull() ? msg.get("opponentDeck").getAsString() : null;
            Deck yours = pickDeck(yourDeckName, rnd);
            Deck theirs = pickDeck(aiDeckName, rnd);

            RegisteredPlayer human = RegisteredPlayer.forCommander(yours);
            human.setPlayer(GamePlayerUtil.getGuiPlayer());
            RegisteredPlayer ai = RegisteredPlayer.forCommander(theirs);
            LobbyPlayer aiPlayer = GamePlayerUtil.createAiPlayer("Forge AI");
            ai.setPlayer(aiPlayer);

            gui = new BridgeGuiGame(conn);
            match = GuiBase.getInterface().hostMatch();
            log("Starting Commander: " + yours.getName() + " (you) vs " + theirs.getName() + " (AI)");
            JsonObject starting = Messages.of("game_starting");
            starting.addProperty("yourDeck", yours.getName());
            starting.addProperty("opponentDeck", theirs.getName());
            // every card (name + printing) in both decks, so the client can fetch their art before play
            starting.add("yourCards", cardList(yours));
            starting.add("opponentCards", cardList(theirs));
            conn.send(starting);
            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            Thread t = new Thread(() -> {
                try {
                    // The variant must be listed as "applied" too: Forge only runs the Commander-specific rules
                    // (a commander that died or was exiled may go to the command zone, and others) when it is.
                    m.startMatch(GameType.Commander, java.util.EnumSet.of(GameType.Commander), List.of(human, ai), human, g);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
        }

        private JsonArray cardList(Deck d) {
            JsonArray a = new JsonArray();
            java.util.Set<String> seen = new java.util.HashSet<>();
            List<forge.item.PaperCard> cards = new ArrayList<>(DeckLibrary.commanders(d));
            for (java.util.Map.Entry<forge.item.PaperCard, Integer> e : d.getMain()) {
                cards.add(e.getKey());
            }
            for (forge.item.PaperCard c : cards) {
                if (!seen.add(c.getName() + "|" + c.getEdition())) {
                    continue;
                }
                JsonObject o = new JsonObject();
                o.addProperty("name", c.getName());
                o.addProperty("set", c.getEdition());
                a.add(o);
            }
            return a;
        }

        private void endGame() {
            if (gui != null) {
                IGameController ctl = gui.getGameController();
                gui.onDisconnect();
                if (match != null && match.getGame() != null && !match.getGame().isGameOver() && ctl != null) {
                    try {
                        ctl.concede();
                    } catch (RuntimeException ignored) {
                    }
                }
            }
            gui = null;
            match = null;
        }
    }
}
