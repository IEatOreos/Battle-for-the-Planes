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
import forge.item.PaperCard;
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
    public static final String PROTOCOL_VERSION = "0.1";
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
            JsonArray arr = new JsonArray();
            IStorage<Deck> decks = precons();
            for (String name : decks.getItemNames()) {
                Deck d = decks.get(name);
                JsonObject e = new JsonObject();
                e.addProperty("name", name);
                JsonArray cmd = new JsonArray();
                if (d != null && d.getCommanders() != null) {
                    for (PaperCard pc : d.getCommanders()) {
                        cmd.add(pc.getName());
                    }
                }
                e.add("commanders", cmd);
                arr.add(e);
            }
            o.add("decks", arr);
            conn.send(o);
        }

        private Deck pickDeck(String name, Random rnd) {
            IStorage<Deck> decks = precons();
            if (name != null && !name.isEmpty() && decks.contains(name)) {
                return decks.get(name);
            }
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
            conn.send(starting);
            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            Thread t = new Thread(() -> {
                try {
                    m.startMatch(GameType.Commander, null, List.of(human, ai), human, g);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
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
