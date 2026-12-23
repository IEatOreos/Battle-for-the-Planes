package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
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
    public static final String PROTOCOL_VERSION = "0.4";
    public static final String DISCLAIMER = "Battle for the Planes is unofficial Fan Content permitted under the Fan Content Policy. "
            + "Not approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the Coast. "
            + "©Wizards of the Coast LLC.";

    private PlanesServer() { }

    public static void main(String[] args) throws Exception {
        System.setProperty("java.awt.headless", "true");
        int port = 7777;
        String forgeDir = null;
        String autoTest = null;
        String rateDecks = null;
        for (int i = 0; i < args.length; i++) {
            switch (args[i]) {
                case "--port" -> port = Integer.parseInt(args[++i]);
                case "--forge-dir" -> forgeDir = args[++i];
                case "--rate-decks" -> rateDecks = args[++i];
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
        if (rateDecks != null) {
            // for tuning the deck power ratings: write every pool deck's rating and stop
            DeckPower.writeTable(new File(rateDecks));
            log("Deck ratings written to " + new File(rateDecks).getAbsolutePath());
            System.exit(0);
        }
        DeckPower.warmUp();
        // our bot logic for effect types Forge plays badly, and the cards it frees (server/.../planes/server/ai)
        planes.server.ai.BotLogic.install();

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
        private DeckEditor editor; // the deck open in the deck editor, if any
        /** The client's number for the editor it opened ("session" in editor_open), echoed in every editor
         *  answer so a late answer meant for an editor that was closed is told apart. */
        private JsonElement editorSession;

        Session(Connection conn) {
            this.conn = conn;
        }

        void run() {
            JsonObject msg;
            while ((msg = conn.read()) != null) {
                String type = msg.has("type") ? msg.get("type").getAsString() : "";
                final JsonObject cur = msg;
                try {
                    switch (type) {
                        case "hello" -> welcome();
                        case "list_decks" -> listDecks();
                        case "get_deck" -> getDeck(msg);
                        case "save_deck" -> saveDeck(msg);
                        case "clone_deck" -> cloneDeck(msg);
                        case "delete_deck" -> deleteDeck(msg);
                        case "reset_account" -> resetAccount();
                        case "card_search" -> cardSearch(msg);
                        case "card_printings" -> cardPrintings(msg);
                        case "card_sets" -> cardSets();
                        case "pack_sets" -> packSets(msg);
                        case "open_pack" -> openPack(msg);
                        case "set_info" -> setInfo(msg);
                        case "collection" -> {
                            PlayerCollection.set(msg);
                            if (editor != null) sendEditor(null);
                            listDecks();
                        }
                        case "card_pictures" -> cardPictures();
                        case "editor_open" -> editorOpen(msg);
                        case "editor_op" -> editorOp(msg);
                        case "editor_save" -> editorSave(msg);
                        case "editor_text" -> editorText();
                        case "editor_close" -> {
                            editor = null;
                            editorSession = null;
                        }
                        case "debug_fail_writes" -> {
                            if (DeckLibrary.testHooks()) {
                                DeckLibrary.failWrites = msg.has("n") ? msg.get("n").getAsInt() : 1;
                            } else {
                                conn.send(Messages.error("Test hooks are off"));
                            }
                        }
                        case "debug_deck_files" -> {
                            if (DeckLibrary.testHooks()) {
                                JsonObject o = Messages.of("deck_files");
                                JsonArray c = new JsonArray();
                                DeckLibrary.filesOnDisk(DeckLibrary.COMMANDER).forEach(c::add);
                                JsonArray k = new JsonArray();
                                DeckLibrary.filesOnDisk(DeckLibrary.CONSTRUCTED).forEach(k::add);
                                o.add("commander", c);
                                o.add("constructed", k);
                                conn.send(o);
                            } else {
                                conn.send(Messages.error("Test hooks are off"));
                            }
                        }
                        case "debug_state" -> {
                            // review sandbox only: lay out the table from Forge's game-state text (a fixture)
                            if (DeckLibrary.testHooks() && gui != null) {
                                gui.debugState(str(msg, "text"));
                            } else {
                                conn.send(Messages.error(gui == null ? "No game in progress" : "Test hooks are off"));
                            }
                        }
                        case "debug_library" -> {
                            // review sandbox only: the ids of the cards at the bottom of your library, bottom last (the
                            // recorder checks the cards sent to the bottom from the opening hand are the ones chosen)
                            if (DeckLibrary.testHooks() && gui != null) {
                                gui.debugLibrary();
                            } else {
                                conn.send(Messages.error(gui == null ? "No game in progress" : "Test hooks are off"));
                            }
                        }
                        case "ai_options" -> conn.send(AiOpponent.options());
                        case "deck_power" -> conn.send(DeckPower.listJson());
                        case "start_game" -> startGame(msg);
                        case "limited_options" -> conn.send(LimitedEvents.options());
                        case "limited_list" -> conn.send(LimitedEvents.list());
                        case "limited_new" -> limited(() -> LimitedEvents.create(str(cur, "kind"), str(cur, "set"), str(cur, "cube"), strings(cur, "players")));
                        case "limited_get" -> limited(() -> {
                            LimitedEvents.Run r = LimitedEvents.load(str(cur, "id"));
                            if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
                            return r;
                        });
                        case "limited_pick" -> limited(() -> LimitedEvents.pick(str(cur, "id"), cur.has("index") ? cur.get("index").getAsInt() : -1));
                        case "limited_deck" -> limited(() -> LimitedEvents.setDeck(str(cur, "id"),
                                cur.has("main") && cur.get("main").isJsonArray() ? cur.getAsJsonArray("main") : null,
                                cur.has("lands") && cur.get("lands").isJsonObject() ? cur.getAsJsonObject("lands") : null));
                        case "limited_autobuild" -> limited(() -> LimitedEvents.autoBuild(str(cur, "id")));
                        case "limited_result" -> limited(() -> LimitedEvents.result(str(cur, "id"),
                                cur.has("game") ? cur.get("game").getAsInt() : -1, cur.has("won") && cur.get("won").getAsBoolean()));
                        case "limited_finish" -> limited(() -> LimitedEvents.finish(str(cur, "id")));
                        case "limited_drop" -> {
                            LimitedEvents.drop(str(msg, "id"));
                            JsonObject o = Messages.of("limited_dropped");
                            o.addProperty("id", str(msg, "id"));
                            conn.send(o);
                        }
                        case "watch_game" -> watchGame(msg);
                        case "watch_stop" -> {
                            if (gui != null && gui.isWatching()) {
                                endGame();
                                JsonObject o = Messages.of("watch_stopped");
                                o.addProperty("logFolder", WatchLog.folder().getAbsolutePath());
                                conn.send(o);
                            }
                        }
                        case "watch_speed" -> {
                            if (gui != null && gui.isWatching()) {
                                gui.setWatchSpeed(msg.has("speed") ? msg.get("speed").getAsInt() : 1);
                            }
                        }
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

        /** A limited event step: answers "limited" with the run, or "limited_error" saying what went wrong. */
        private void limited(java.util.function.Supplier<LimitedEvents.Run> step) {
            try {
                conn.send(LimitedEvents.message(step.get()));
            } catch (IllegalArgumentException | IllegalStateException ex) {
                JsonObject o = Messages.of("limited_error");
                o.addProperty("message", ex.getMessage());
                conn.send(o);
            }
        }

        private void welcome() {
            JsonObject o = Messages.of("welcome");
            o.addProperty("protocol", PROTOCOL_VERSION);
            o.addProperty("server", "Battle for the Planes engine (Forge " + forge.util.BuildInfo.getVersionString() + ")");
            o.addProperty("disclaimer", DISCLAIMER);
            JsonArray formats = new JsonArray();
            DeckLibrary.constructedFormats().forEach(formats::add);
            o.add("constructedFormats", formats);
            conn.send(o);
        }

        private void listDecks() {
            JsonObject o = Messages.of("decks");
            o.add("decks", DeckLibrary.listAll());
            conn.send(o);
        }

        /** A list of strings (null when the field isn't an array). */
        private static List<String> strings(JsonObject msg, String key) {
            if (!msg.has(key) || !msg.get(key).isJsonArray()) {
                return null;
            }
            List<String> l = new ArrayList<>();
            for (com.google.gson.JsonElement e : msg.getAsJsonArray(key)) {
                if (e != null && e.isJsonPrimitive()) {
                    l.add(e.getAsString());
                }
            }
            return l;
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
            o.add("deck", DeckLibrary.details(id, d, DeckLibrary.isMine(id) ? "custom" : "precon"));
            conn.send(o);
        }

        /** Creates or updates one of my decks from decklist text. "id" (optional) is the deck being edited;
         *  "kind" (optional, "commander" or "constructed") and "format" say what a new deck is. */
        private void saveDeck(JsonObject msg) {
            String oldId = str(msg, "id");
            boolean replacing = DeckLibrary.isMine(oldId);
            String kind = replacing ? DeckLibrary.kindOf(oldId)
                    : DeckLibrary.CONSTRUCTED.equals(str(msg, "kind")) ? DeckLibrary.CONSTRUCTED : DeckLibrary.COMMANDER;
            String oldName = replacing ? DeckLibrary.nameOf(oldId) : null;
            DeckLibrary.ParseResult r = DeckLibrary.parse(str(msg, "name"), str(msg, "text"), kind);
            if (r.deck == null) {
                deckError(r.error, r.warnings);
                return;
            }
            String name = DeckLibrary.freeName(r.deck.getName(), oldName, kind);
            Deck d = new Deck(r.deck, name);
            if (DeckLibrary.CONSTRUCTED.equals(kind)) {
                Deck old = replacing ? DeckLibrary.find(oldId) : null;
                String format = str(msg, "format");
                DeckLibrary.setFormat(d, format != null ? format : old != null ? DeckLibrary.formatOf(old, kind) : null);
            }
            if (oldName != null && !oldName.equals(name)) {
                DeckLibrary.deleteById(oldId);
            }
            DeckLibrary.save(d, kind);
            sendSaved(DeckLibrary.prefix(kind) + name, d, r.warnings);
        }

        private void cloneDeck(JsonObject msg) {
            String id = str(msg, "id");
            Deck src = DeckLibrary.find(id);
            if (src == null) {
                deckError("Deck not found: " + id, null);
                return;
            }
            String kind = DeckLibrary.kindOf(id);
            String wanted = str(msg, "name");
            String name = DeckLibrary.freeName(wanted != null ? wanted : src.getName() + " (copy)", null, kind);
            Deck d = new Deck(src, name);
            DeckLibrary.save(d, kind);
            sendSaved(DeckLibrary.prefix(kind) + name, d, List.of());
        }

        /**
         * Debug "Reset account" (Settings): deletes all of the player's own decks so the account starts again
         * like a new one. The client wipes its own profile (coins, packs, collection, wildcards, ranks...).
         */
        private void resetAccount() {
            editor = null;
            editorSession = null;
            int n = DeckLibrary.deleteAllMine();
            LimitedEvents.dropAll();
            log("Account reset: deleted " + n + " of the player's decks.");
            JsonObject o = Messages.of("account_reset");
            o.addProperty("decksDeleted", n);
            conn.send(o);
            listDecks();
        }

        private void deleteDeck(JsonObject msg) {
            String id = str(msg, "id");
            if (!DeckLibrary.isMine(id)) {
                deckError("Only your own decks can be deleted.", null);
                return;
            }
            DeckLibrary.deleteById(id);
            JsonObject o = Messages.of("deck_deleted");
            o.addProperty("id", id);
            conn.send(o);
            listDecks();
        }

        // ------------------------------------------------------------ deck editor

        /** Searches the card collection. With a deck open in the editor, each card says how many copies
         *  the deck holds and whether it fits; "legalOnly" (the default) leaves out cards that don't. */
        private void cardSearch(JsonObject msg) {
            CardCatalog.Query q = CardCatalog.Query.from(msg);
            final DeckEditor ed = editor;
            if (ed != null) {
                q.commanderTest = it -> ed.canCommand(it.rules);
                if (CardCatalog.bool(msg, "legalOnly", true)) {
                    q.deckFilter = ed.legalFilter();
                }
                if (PlayerCollection.active() && !CardCatalog.bool(msg, "unowned", false)) {
                    // the editor offers only cards the player has earned
                    java.util.function.Predicate<CardCatalog.Item> own = it -> PlayerCollection.owns(it.card);
                    q.deckFilter = q.deckFilter == null ? own : q.deckFilter.and(own);
                }
            }
            List<CardCatalog.Item> found = CardCatalog.search(q);
            int offset = Math.max(0, CardCatalog.integer(msg, "offset", 0));
            int limit = Math.max(1, Math.min(200, CardCatalog.integer(msg, "limit", 18)));
            if (offset >= found.size()) {
                offset = found.isEmpty() ? 0 : ((found.size() - 1) / limit) * limit; // past the end: the last page
            }
            JsonArray cards = new JsonArray();
            for (int i = offset; i < Math.min(found.size(), offset + limit); i++) {
                forge.item.PaperCard pc = PlayerCollection.shown(found.get(i).card); // in the printing the player owns
                JsonObject c = CardCatalog.json(pc);
                if (ed != null) {
                    ed.annotate(c, pc);
                }
                cards.add(c);
            }
            JsonObject o = Messages.of("cards");
            if (msg.has("tag")) {
                o.add("tag", msg.get("tag"));
            }
            o.addProperty("total", found.size());
            o.addProperty("offset", offset);
            o.addProperty("limit", limit);
            o.add("cards", cards);
            conn.send(o);
        }

        private void cardPrintings(JsonObject msg) {
            String name = str(msg, "name");
            JsonObject o = Messages.of("printings");
            o.addProperty("name", name);
            o.add("printings", CardCatalog.printings(name));
            conn.send(o);
        }

        /** Every card in the collection as [name, set, picture path], for "Download all card pictures". */
        private void cardPictures() {
            JsonObject o = Messages.of("card_pictures");
            o.add("cards", CardCatalog.pictures());
            conn.send(o);
        }

        /** The sets packs can be opened from, newest first ("limit", default 24). Answers "pack_sets". */
        private void packSets(JsonObject msg) {
            JsonObject o = Messages.of("pack_sets");
            int limit = msg.has("limit") ? msg.get("limit").getAsInt() : 24;
            o.add("sets", CardCatalog.packSets(Math.max(1, Math.min(200, limit))));
            conn.send(o);
        }

        /** Opens one pack of "set" ("tag" is echoed; "kind": "collector" for a Collector Booster of a set that has
         *  one). Answers "pack" with eight cards, rarest first. */
        private void openPack(JsonObject msg) {
            String set = str(msg, "set");
            if (set != null && set.isBlank()) {
                // a pack for "the newest set" (given before the client knew the set list): the newest one
                JsonArray newest = CardCatalog.packSets(1);
                set = newest.size() > 0 ? newest.get(0).getAsJsonObject().get("code").getAsString() : null;
            }
            boolean collector = "collector".equals(str(msg, "kind"));
            JsonArray cards = set == null ? null : collector ? CardCatalog.openCollectorPack(set) : CardCatalog.openPack(set);
            JsonObject o = Messages.of("pack");
            o.addProperty("set", set);
            if (msg.has("tag")) o.add("tag", msg.get("tag"));
            o.add("cards", cards == null ? new JsonArray() : cards);
            if (collector) o.addProperty("kind", "collector");
            if (cards == null) o.addProperty("error", collector ? "No Collector Boosters for set " + set : "No packs for set " + set);
            conn.send(o);
        }

        /** How many different cards of each rarity a set has ("set"). Answers "set_info". */
        private void setInfo(JsonObject msg) {
            JsonObject info = CardCatalog.setInfo(str(msg, "set"));
            JsonObject o = Messages.of("set_info");
            o.addProperty("set", str(msg, "set"));
            if (info != null) o.add("info", info);
            conn.send(o);
        }

        private void cardSets() {
            JsonObject o = Messages.of("sets");
            o.add("sets", CardCatalog.sets());
            conn.send(o);
        }

        /** Opens a deck in the editor: "id" for a saved deck (a ready-made deck opens as your own copy),
         *  otherwise a new deck of "kind" ("commander" or "constructed"), "format" and "name"; "text"
         *  (optional) fills it from a pasted list. */
        private void editorOpen(JsonObject msg) {
            String id = str(msg, "id");
            DeckEditor ed;
            if (id != null) {
                ed = DeckEditor.open(id);
                if (ed == null) {
                    deckError("Deck not found: " + id, null);
                    return;
                }
            } else {
                ed = DeckEditor.create(str(msg, "kind"), str(msg, "format"), str(msg, "name"));
            }
            List<String> warnings = List.of();
            String text = str(msg, "text");
            if (text != null && !text.isBlank()) {
                warnings = ed.importText(text);
            }
            editor = ed;
            editorSession = msg.get("session");
            sendEditor(warnings);
        }

        private void sendEditor(List<String> warnings) {
            sendEditor(warnings, null);
        }

        /** The editor's state. extra (optional) adds to it, for example the answer to one edit. */
        private void sendEditor(List<String> warnings, JsonObject extra) {
            JsonObject o = editor.state();
            if (warnings != null && !warnings.isEmpty()) {
                JsonArray w = new JsonArray();
                warnings.forEach(w::add);
                o.add("warnings", w);
            }
            if (editorSession != null) {
                o.add("session", editorSession);
            }
            if (extra != null) {
                extra.entrySet().forEach(e -> o.add(e.getKey(), e.getValue()));
            }
            conn.send(o);
        }

        private void editorOp(JsonObject msg) {
            if (editor == null) {
                conn.send(Messages.error("No deck is open in the editor"));
                return;
            }
            String op = CardCatalog.str(msg, "op", "");
            String card = str(msg, "card"), set = str(msg, "set");
            String section = CardCatalog.str(msg, "section", DeckEditor.MAIN);
            int count = CardCatalog.integer(msg, "count", 1);
            List<String> warnings = null;
            // the client numbers its edits ("opId"): the answer says which edit it is for and whether it took
            // effect, so the client plays its response once, for an edit that was made, and never for a
            // refusal or for the same answer seen twice
            JsonElement opId = msg.get("opId");
            int before = editor.revision();
            switch (op) {
                case "add" -> editor.add(card, set, section, Math.max(1, count));
                case "remove" -> editor.remove(card, set, section, count);
                case "set" -> editor.setCount(card, set, section, Math.max(0, count));
                case "move" -> editor.move(card, set, section, str(msg, "to"), count);
                case "commander" -> editor.setCommander(card, set);
                case "uncommander" -> editor.unsetCommander(card);
                case "rename" -> editor.rename(str(msg, "name"));
                case "format" -> editor.setFormat(str(msg, "format"));
                case "printing" -> editor.setPrinting(card, section, set, str(msg, "newSet"));
                case "clear" -> editor.clear(str(msg, "section"));
                case "import" -> warnings = editor.importText(str(msg, "text"));
                case "lands" -> editor.addBasicLands();
                case "undo" -> editor.undo();
                case "redo" -> editor.redo();
                default -> {
                    JsonObject err = Messages.error("Unknown editor op: " + op);
                    if (opId != null) {
                        err.add("opId", opId);
                    }
                    conn.send(err);
                    return;
                }
            }
            JsonObject answer = null;
            if (opId != null) {
                answer = new JsonObject();
                answer.add("opId", opId);
                answer.addProperty("op", op);
                answer.addProperty("accepted", editor.revision() != before);
            }
            sendEditor(warnings, answer);
        }

        /** Saves the deck in the editor ("as": under a new name, leaving the original untouched). */
        private void editorSave(JsonObject msg) {
            if (editor == null) {
                conn.send(Messages.error("No deck is open in the editor"));
                return;
            }
            String as = str(msg, "as");
            // the client numbers its saves, so it can tell which one an answer is for (Done closes the editor on
            // its own save's answer, not on an earlier "Save now" still on its way)
            JsonElement request = msg.get("request");
            String id;
            try {
                id = as != null ? editor.saveAs(as) : editor.save();
            } catch (RuntimeException ex) {
                // nothing was lost: the deck on disk, the editor's id and its draft are as they were
                ex.printStackTrace();
                JsonObject o = Messages.of("editor_save_failed");
                o.addProperty("message", "Couldn't save the deck. Your changes are still here; try again. (" + ex.getMessage() + ")");
                if (request != null) o.add("request", request);
                o.addProperty("revision", editor.revision());
                if (editorSession != null) o.add("session", editorSession);
                conn.send(o);
                return;
            }
            JsonObject o = editor.state();
            o.addProperty("saved", id);
            if (editor.renamedFrom != null) o.addProperty("renamedFrom", editor.renamedFrom);
            if (request != null) o.add("request", request);
            if (editorSession != null) o.add("session", editorSession);
            conn.send(o);
            listDecks();
        }

        private void editorText() {
            if (editor == null) {
                conn.send(Messages.error("No deck is open in the editor"));
                return;
            }
            JsonObject o = Messages.of("editor_text");
            o.addProperty("text", editor.text());
            conn.send(o);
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

        /** A deck for the AI in a 60-card game: a random two- or three-color deck Forge builds from the
         *  cards of your deck's format. */
        private Deck randomConstructed(Deck yours) {
            return randomConstructed(yours, null);
        }

        /** The same, in <code>forced</code> (a Play queue's format) when it is given. */
        private Deck randomConstructed(Deck yours, forge.game.GameFormat forced) {
            forge.game.GameFormat gf = forced != null ? forced
                    : yours == null ? null : DeckLibrary.gameFormat(DeckLibrary.formatOf(yours, DeckLibrary.CONSTRUCTED));
            Deck d = null;
            try {
                d = forge.deck.DeckgenUtil.getRandomColorDeck(gf == null ? null : gf.getFilterPrinted(), true);
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
            if (d == null || d.getMain().countAll() < 40) {
                try {
                    d = forge.deck.DeckgenUtil.getRandomColorDeck(true);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                }
            }
            return d != null ? d : yours;
        }

        /**
         * The AI's Commander deck: the one asked for (a deck id), else one that suits an AI of this skill level
         * (DeckPower.pick), different from the decks in <code>avoid</code> when it can be.
         */
        private Deck matchedCommander(String id, AiOpponent.Choice who, java.util.Set<String> avoid, Random rnd) {
            if (DeckLibrary.find(id) == null && who.hasOwnDeck()) {
                // a ranked bot: the deck of its own, the same each game
                try {
                    Deck own = DeckPower.pickFor(true, who.deckTier, who.seed, null, avoid);
                    if (own != null) {
                        return own;
                    }
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                }
            }
            return matchedCommander(id, who.level.level, avoid, rnd);
        }

        private Deck matchedCommander(String id, int level, java.util.Set<String> avoid, Random rnd) {
            Deck d = DeckLibrary.find(id);
            if (d != null) {
                return d;
            }
            try {
                d = DeckPower.pick(true, level, null, avoid, rnd);
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
            for (int tries = 0; d == null || (avoid.contains(d.getName()) && tries < 20); tries++) {
                d = pickDeck(null, rnd);
            }
            return d;
        }

        /**
         * The AI's 60-card deck when none is picked: one of Forge's quest opponent decks that suits an AI of this
         * skill level and is legal in your deck's format. When the format leaves none (Standard, say), Forge builds
         * a few decks in the format and the one whose power suits the level best is kept.
         */
        private Deck matchedConstructed(Deck yours, AiOpponent.Choice who, Random rnd) {
            return matchedConstructed(yours, who, rnd, null);
        }

        /** The same, legal in <code>forced</code> (a Play queue's format) when it is given. */
        private Deck matchedConstructed(Deck yours, AiOpponent.Choice who, Random rnd, forge.game.GameFormat forced) {
            if (who.hasOwnDeck()) {
                // a ranked bot: the deck of its own for your deck's format, the same each game
                try {
                    forge.game.GameFormat gf = forced != null ? forced
                            : yours == null ? null : DeckLibrary.gameFormat(DeckLibrary.formatOf(yours, DeckLibrary.CONSTRUCTED));
                    Deck own = DeckPower.pickFor(false, who.deckTier, who.seed, gf,
                            yours == null ? java.util.Set.of() : java.util.Set.of(yours.getName()));
                    if (own != null) {
                        return own;
                    }
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                }
                // no quest deck at all is legal in the format (Standard, say): Forge builds one, as for any AI
            }
            return matchedConstructed(yours, who.level.level, rnd, forced);
        }

        private Deck matchedConstructed(Deck yours, int level, Random rnd) {
            return matchedConstructed(yours, level, rnd, null);
        }

        private Deck matchedConstructed(Deck yours, int level, Random rnd, forge.game.GameFormat forced) {
            forge.game.GameFormat gf = forced != null ? forced
                    : yours == null ? null : DeckLibrary.gameFormat(DeckLibrary.formatOf(yours, DeckLibrary.CONSTRUCTED));
            Deck d = null;
            try {
                d = DeckPower.pick(false, level, gf, yours == null ? java.util.Set.of() : java.util.Set.of(yours.getName()), rnd);
                if (d == null) {
                    List<Deck> built = new ArrayList<>();
                    for (int i = 0; i < 4; i++) {
                        built.add(randomConstructed(yours, forced));
                    }
                    d = DeckPower.closest(built, level);
                }
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
            return d != null ? d : randomConstructed(yours, forced);
        }

        /** "Strong (tier 3, score 55)" for the log. */
        private static String deckPowerLine(Deck d) {
            DeckPower.Rating r = DeckPower.rate(d);
            return r == null ? "unrated" : DeckPower.tierName(r.tier) + " (tier " + r.tier + ", score " + Math.round(r.score) + ")";
        }

        /**
         * Why your deck can't start this game, or null when it can. No deck named (the test clients) still means a
         * random ready-made deck, but a deck that is named must exist, suit the game, and be made only of cards you
         * have earned: a deck deleted meanwhile or a stale id never quietly turns into somebody else's deck.
         */
        static String yourDeckProblem(String id, boolean commanderOnly) {
            if (id == null || id.isEmpty()) {
                return null;
            }
            Deck d = DeckLibrary.find(id);
            if (d == null) {
                return "Your deck couldn't be found. It may have been deleted. Pick another deck.";
            }
            if (commanderOnly && DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(id))) {
                return "Four-player Commander needs a Commander deck.";
            }
            if (DeckLibrary.isMine(id)) {
                int missing = PlayerCollection.missing(d);
                if (missing > 0) {
                    return "Your deck has " + missing + " card" + (missing == 1 ? "" : "s") + " you haven't earned yet.";
                }
            }
            return null;
        }

        /** Why your deck can't play in a Play queue's format ("Standard", ..., "Commander"), or null when it can. */
        static String playFormatProblem(String id, String format) {
            if (format == null) {
                return null;
            }
            boolean commander = PlayFormats.COMMANDER.equals(format);
            if (!commander && !PlayFormats.CONSTRUCTED.contains(format)) {
                return format + " Play isn't a queue this engine knows.";
            }
            if (!commander && PlayFormats.of(format) == null) {
                return format + " Play isn't available: the engine has no " + format + " format.";
            }
            Deck d = id == null ? null : DeckLibrary.find(id);
            if (d == null) {
                return format + " Play needs a deck of your own.";
            }
            boolean sixty = DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(id));
            if (commander == sixty) {
                return format + " Play needs " + (commander ? "a Commander deck." : "a 60-card deck.");
            }
            String p = PlayFormats.problem(d, format);
            return p == null ? null : "Your deck isn't legal in " + format + ": " + p;
        }

        private void startGame(JsonObject msg) {
            boolean multiplayer = msg.has("opponents") && msg.get("opponents").isJsonArray() && msg.getAsJsonArray("opponents").size() >= 2;
            String problem = yourDeckProblem(str(msg, "deck"), multiplayer);
            if (problem != null) {
                log("Not starting: " + problem);
                conn.send(Messages.error(problem));
                return;
            }
            if (multiplayer) {
                startMultiplayer(msg);
                return;
            }
            if (str(msg, "limited") != null) {
                startLimited(msg);
                return;
            }
            // a Play queue (Standard Play, Commander Play...): your deck must follow the format's rules
            final String playFormat = str(msg, "format");
            String formatProblem = playFormatProblem(str(msg, "deck"), playFormat);
            if (formatProblem != null) {
                log("Not starting: " + formatProblem);
                conn.send(Messages.error(formatProblem));
                return;
            }
            final forge.game.GameFormat forced = PlayFormats.of(playFormat);
            endGame();
            Random rnd = new Random();
            String yourDeckName = msg.has("deck") && !msg.get("deck").isJsonNull() ? msg.get("deck").getAsString() : null;
            String aiDeckName = msg.has("opponentDeck") && !msg.get("opponentDeck").isJsonNull() ? msg.get("opponentDeck").getAsString() : null;
            // A 60-card deck plays a 60-card game (20 life, no commander); anything else is Commander.
            boolean constructed = DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(yourDeckName)) && DeckLibrary.find(yourDeckName) != null;
            final GameType gameType = constructed ? GameType.Constructed : GameType.Commander;
            // The AI opponent as set up in the menu: its name, portrait, skill level and style (see AiSkill).
            AiOpponent.Choice opp = AiOpponent.Choice.from(msg.has("opponent") && msg.get("opponent").isJsonObject()
                    ? msg.getAsJsonObject("opponent") : null);
            Deck yours, theirs;
            RegisteredPlayer human, ai;
            if (constructed) {
                yours = DeckLibrary.find(yourDeckName);
                Deck picked = DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(aiDeckName)) ? DeckLibrary.find(aiDeckName) : null;
                if (picked != null && playFormat != null && PlayFormats.problem(picked, playFormat) != null) {
                    log("The AI's picked deck " + picked.getName() + " isn't legal in " + playFormat + ": matching one instead");
                    picked = null;
                }
                // no deck picked for the AI: one that suits its skill (see DeckPower), in the queue's format if any
                theirs = picked != null ? picked : matchedConstructed(yours, opp, rnd, forced);
                human = new RegisteredPlayer(yours);
                ai = new RegisteredPlayer(theirs);
            } else {
                yours = pickDeck(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(yourDeckName)) ? null : yourDeckName, rnd);
                theirs = matchedCommander(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(aiDeckName)) ? null : aiDeckName,
                        opp, java.util.Set.of(yours.getName()), rnd);
                human = RegisteredPlayer.forCommander(yours);
                ai = RegisteredPlayer.forCommander(theirs);
            }
            human.setPlayer(GamePlayerUtil.getGuiPlayer());
            LobbyPlayer aiPlayer = opp.player(opp.name, theirs);
            ai.setPlayer(aiPlayer);

            gui = new BridgeGuiGame(conn);
            match = GuiBase.getInterface().hostMatch();
            log("Starting " + gameType + ": " + yours.getName() + " (you) vs " + theirs.getName() + " (" + opp.name
                    + ", " + opp.summary() + ", deck " + deckPowerLine(theirs) + ")");
            JsonObject starting = Messages.of("game_starting");
            starting.addProperty("yourDeck", yours.getName());
            starting.addProperty("opponentDeck", theirs.getName());
            starting.addProperty("gameType", gameType.toString());
            if (playFormat != null) {
                starting.addProperty("format", playFormat);
            }
            starting.addProperty("opponentName", opp.name);
            opp.describe(starting, "opponent", theirs);
            starting.addProperty("opponentAvatar", opp.avatar);
            // every card (name + printing) in both decks, so the client can fetch their art before play
            starting.add("yourCards", cardList(yours));
            starting.add("opponentCards", cardList(theirs));
            conn.send(starting);
            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            final RegisteredPlayer h = human;
            final List<RegisteredPlayer> players = List.of(human, ai);
            Thread t = new Thread(() -> {
                try {
                    // The variant must be listed as "applied" too: Forge only runs the Commander-specific rules
                    // (a commander that died or was exiled may go to the command zone, and others) when it is.
                    m.startMatch(gameType, gameType == GameType.Commander ? java.util.EnumSet.of(GameType.Commander) : null, players, h, g);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
        }

        /**
         * A game of a limited event (Quick Draft, Sealed, Cube Draft): "limited" is the run's id. You play the deck
         * you built from your pool against the next of the event's seven AI players, with the AI's skill and style
         * from "opponent" as in any duel. 20 life, 40-card decks.
         */
        private void startLimited(JsonObject msg) {
            LimitedEvents.Run run = LimitedEvents.load(str(msg, "limited"));
            String problem = run == null ? "That event couldn't be found." : LimitedEvents.deckProblem(run);
            if (problem != null) {
                log("Not starting: " + problem);
                conn.send(Messages.error(problem));
                return;
            }
            endGame();
            int index = LimitedEvents.opponentIndex(run, run.wins + run.losses);
            Deck yours = LimitedEvents.yourDeck(run);
            Deck theirs = LimitedEvents.aiDeck(run, index);
            AiOpponent.Choice opp = AiOpponent.Choice.from(msg.has("opponent") && msg.get("opponent").isJsonObject()
                    ? msg.getAsJsonObject("opponent") : null);
            String name = run.aiNames.get(index);
            RegisteredPlayer human = new RegisteredPlayer(yours);
            RegisteredPlayer ai = new RegisteredPlayer(theirs);
            human.setPlayer(GamePlayerUtil.getGuiPlayer());
            ai.setPlayer(opp.player(name, theirs));
            gui = new BridgeGuiGame(conn);
            match = GuiBase.getInterface().hostMatch();
            log("Starting " + run.name + " game " + (run.wins + run.losses + 1) + ": you vs " + name + " (" + opp.summary() + ")");
            JsonObject starting = Messages.of("game_starting");
            starting.addProperty("yourDeck", yours.getName());
            starting.addProperty("opponentDeck", theirs.getName());
            starting.addProperty("gameType", GameType.Constructed.toString());
            starting.addProperty("opponentName", name);
            opp.describe(starting, "opponent", theirs);
            starting.addProperty("opponentAvatar", opp.avatar);
            starting.addProperty("limited", run.id);
            starting.addProperty("limitedGame", run.wins + run.losses);
            starting.add("yourCards", cardList(yours));
            starting.add("opponentCards", cardList(theirs));
            conn.send(starting);
            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            final List<RegisteredPlayer> players = List.of(human, ai);
            Thread t = new Thread(() -> {
                try {
                    m.startMatch(GameType.Constructed, null, players, human, g);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
        }

        /**
         * Commander free-for-all: you and two or three Forge AIs ("opponents": [{ deck, name, profile, avatar }],
         * in seating order: the first sits on your left, then across, then on your right). 40 life, 21 combat
         * damage from one commander knocks a player out, and turns go round the table in seating order.
         * Forge runs all of it; when you are knocked out before the end, the game ends for you there (see
         * BridgeGuiGame's elimination check) and the rest is called off when you leave the table.
         */
        private void startMultiplayer(JsonObject msg) {
            endGame();
            Random rnd = new Random();
            String yourDeckName = str(msg, "deck");
            Deck yours = pickDeck(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(yourDeckName)) ? null : yourDeckName, rnd);
            RegisteredPlayer human = RegisteredPlayer.forCommander(yours);
            human.setPlayer(GamePlayerUtil.getGuiPlayer());

            JsonArray wanted = msg.getAsJsonArray("opponents");
            int count = Math.min(3, wanted.size());
            List<RegisteredPlayer> players = new ArrayList<>();
            players.add(human);
            JsonArray opponents = new JsonArray();
            JsonArray allCards = new JsonArray();
            java.util.Set<String> names = new java.util.HashSet<>();
            names.add(GamePlayerUtil.getGuiPlayer().getName().toLowerCase());
            java.util.Set<String> decksUsed = new java.util.HashSet<>();
            decksUsed.add(yours.getName());
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < count; i++) {
                JsonObject want = wanted.get(i).isJsonObject() ? wanted.get(i).getAsJsonObject() : new JsonObject();
                String deckId = str(want, "deck");
                AiOpponent.Choice c = AiOpponent.Choice.from(want);
                // each seat left open gets a deck that suits its AI's skill, a different one from every other deck at the table
                Deck d = matchedCommander(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckId)) ? null : deckId,
                        c, decksUsed, rnd);
                decksUsed.add(d.getName());
                // Forge tells the players apart by name
                String name = c.name;
                for (int k = 2; names.contains(name.toLowerCase()); k++) {
                    name = c.name + " " + k;
                }
                names.add(name.toLowerCase());
                RegisteredPlayer ai = RegisteredPlayer.forCommander(d);
                ai.setPlayer(c.player(name, d));
                players.add(ai);

                JsonObject o = new JsonObject();
                o.addProperty("name", name);
                o.addProperty("profile", c.profile);
                o.addProperty("skill", c.level.id);
                o.addProperty("skillLabel", c.level.label);
                o.addProperty("style", c.style);
                DeckPower.Rating dr = DeckPower.rate(d);
                if (dr != null) {
                    o.addProperty("deckTier", dr.tier);
                    o.addProperty("deckTierName", DeckPower.tierName(dr.tier));
                }
                o.addProperty("avatar", c.avatar);
                o.addProperty("deck", d.getName());
                JsonArray cards = cardList(d);
                o.add("cards", cards);
                cards.forEach(allCards::add);
                opponents.add(o);
                line.append(i == 0 ? "" : ", ").append(d.getName()).append(" (").append(name).append(", ").append(c.summary()).append(", deck ").append(deckPowerLine(d)).append(")");
            }

            gui = new BridgeGuiGame(conn);
            match = GuiBase.getInterface().hostMatch();
            log("Starting Commander free-for-all: " + yours.getName() + " (you) vs " + line);
            JsonObject first = opponents.get(0).getAsJsonObject();
            JsonObject starting = Messages.of("game_starting");
            starting.addProperty("players", players.size());
            starting.addProperty("yourDeck", yours.getName());
            starting.addProperty("gameType", GameType.Commander.toString());
            // the first opponent also in the one-on-one fields, for clients that only know those
            starting.addProperty("opponentDeck", first.get("deck").getAsString());
            starting.addProperty("opponentName", first.get("name").getAsString());
            starting.addProperty("opponentProfile", first.get("profile").getAsString());
            starting.addProperty("opponentSkill", first.get("skill").getAsString());
            starting.addProperty("opponentSkillLabel", first.get("skillLabel").getAsString());
            starting.addProperty("opponentAvatar", first.get("avatar").getAsInt());
            starting.add("opponents", opponents);
            starting.add("yourCards", cardList(yours));
            starting.add("opponentCards", allCards);
            conn.send(starting);

            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            final RegisteredPlayer h = human;
            final forge.game.GameRules rules = HostedMatch.getDefaultRules(GameType.Commander);
            rules.setGamesPerMatch(1);
            Thread t = new Thread(() -> {
                try {
                    m.startMatch(rules, java.util.EnumSet.of(GameType.Commander), players, h, g);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
        }

        /**
         * AI vs AI: two Forge AIs play each other and the client watches. "kind" is "commander" or
         * "constructed"; "deck" (seat 1, drawn at the bottom) and "opponentDeck" (seat 2) are deck ids, or null
         * for a random one; "player" and "opponent" are { name, profile, avatar } as in start_game; "speed" is
         * 1, 2 or 4 (0 starts paused). Every game is written to a log (see WatchLog).
         */
        private void watchGame(JsonObject msg) {
            endGame();
            Random rnd = new Random();
            String deckA = str(msg, "deck"), deckB = str(msg, "opponentDeck");
            boolean constructed = DeckLibrary.CONSTRUCTED.equals(str(msg, "kind"))
                    || (str(msg, "kind") == null && DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckA)));
            final GameType gameType = constructed ? GameType.Constructed : GameType.Commander;
            Deck a, b;
            RegisteredPlayer seatA, seatB;
            AiOpponent.Choice ca = AiOpponent.Choice.from(msg.has("player") && msg.get("player").isJsonObject()
                    ? msg.getAsJsonObject("player") : null);
            AiOpponent.Choice cb = AiOpponent.Choice.from(msg.has("opponent") && msg.get("opponent").isJsonObject()
                    ? msg.getAsJsonObject("opponent") : null);
            // a seat with no deck picked gets one that suits its AI's skill (see DeckPower)
            if (constructed) {
                Deck pickedA = DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckA)) ? DeckLibrary.find(deckA) : null;
                Deck pickedB = DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckB)) ? DeckLibrary.find(deckB) : null;
                a = pickedA != null ? pickedA : matchedConstructed(pickedB, ca.level.level, rnd);
                b = pickedB != null ? pickedB : matchedConstructed(a, cb.level.level, rnd);
                seatA = new RegisteredPlayer(a);
                seatB = new RegisteredPlayer(b);
            } else {
                a = matchedCommander(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckA)) ? null : deckA, ca.level.level, java.util.Set.of(), rnd);
                b = matchedCommander(DeckLibrary.CONSTRUCTED.equals(DeckLibrary.kindOf(deckB)) ? null : deckB, cb.level.level, java.util.Set.of(a.getName()), rnd);
                seatA = RegisteredPlayer.forCommander(a);
                seatB = RegisteredPlayer.forCommander(b);
            }
            String nameA = ca.name, nameB = cb.name;
            if (nameA.equalsIgnoreCase(nameB)) {
                // Forge tells the players apart by name: two AIs called the same would muddle who won
                nameA = nameA + " 1";
                nameB = nameB + " 2";
            }
            seatA.setPlayer(ca.player(nameA, a));
            seatB.setPlayer(cb.player(nameB, b));

            int speed = msg.has("speed") && !msg.get("speed").isJsonNull() ? msg.get("speed").getAsInt() : 1;
            WatchLog watchLog = new WatchLog(constructed ? "60-card duel" : "Commander duel", List.of(
                    new WatchLog.Seat(nameA, ca.profile, a.getName()), new WatchLog.Seat(nameB, cb.profile, b.getName())));
            gui = new BridgeGuiGame(conn, new WatchPacer(speed), watchLog);
            match = GuiBase.getInterface().hostMatch();
            log("Watching " + gameType + ": " + a.getName() + " (" + nameA + ", " + ca.summary() + ", deck " + deckPowerLine(a)
                    + ") vs " + b.getName() + " (" + nameB + ", " + cb.summary() + ", deck " + deckPowerLine(b) + ")");
            JsonObject starting = Messages.of("game_starting");
            starting.addProperty("watching", true);
            starting.addProperty("yourDeck", a.getName());
            starting.addProperty("opponentDeck", b.getName());
            starting.addProperty("gameType", gameType.toString());
            starting.addProperty("playerName", nameA);
            ca.describe(starting, "player", a);
            starting.addProperty("playerAvatar", ca.avatar);
            starting.addProperty("opponentName", nameB);
            cb.describe(starting, "opponent", b);
            starting.addProperty("opponentAvatar", cb.avatar);
            starting.add("yourCards", cardList(a));
            starting.add("opponentCards", cardList(b));
            conn.send(starting);

            final BridgeGuiGame g = gui;
            final HostedMatch m = match;
            final List<RegisteredPlayer> players = List.of(seatA, seatB);
            final forge.game.GameRules rules = HostedMatch.getDefaultRules(gameType);
            rules.setGamesPerMatch(1); // one game, then the client shows the result
            Thread t = new Thread(() -> {
                try {
                    // With no human at the table Forge asks the GUI platform for a window to show the game in.
                    PlanesGuiBase.spectatorGui = g;
                    m.startMatch(rules, gameType == GameType.Commander ? java.util.EnumSet.of(GameType.Commander) : null,
                            players, (java.util.Map<RegisteredPlayer, forge.gui.interfaces.IGuiGame>) null, null);
                    speedUpForgePlayback(m);
                } catch (RuntimeException ex) {
                    ex.printStackTrace();
                    conn.send(Messages.error("Could not start the game: " + ex));
                } finally {
                    PlanesGuiBase.spectatorGui = null;
                }
            }, "planes-match-start");
            t.setDaemon(true);
            t.start();
        }

        /**
         * Forge adds its own short pauses when nobody plays (for its desktop window). The WatchPacer sets the pace
         * here, so Forge's are cut to a tenth; otherwise 4x could not be much faster than 1x.
         */
        private static void speedUpForgePlayback(HostedMatch m) {
            for (int i = 0; i < 40; i++) {
                try {
                    java.lang.reflect.Field f = HostedMatch.class.getDeclaredField("playbackControl");
                    f.setAccessible(true);
                    Object pc = f.get(m);
                    if (pc instanceof forge.gui.control.FControlGamePlayback playback) {
                        playback.setSpeed(forge.gui.control.PlaybackSpeed.FAST);
                        return;
                    }
                    Thread.sleep(25); // made on the game thread as the game starts
                } catch (ReflectiveOperationException | RuntimeException ex) {
                    log("Could not speed up Forge's own playback pauses: " + ex);
                    return;
                } catch (InterruptedException ex) {
                    Thread.currentThread().interrupt();
                    return;
                }
            }
        }

        private JsonArray cardList(Deck d) {
            JsonArray a = new JsonArray();
            java.util.Set<String> seen = new java.util.HashSet<>();
            List<forge.item.PaperCard> cards = new ArrayList<>(DeckLibrary.commanders(d));
            for (java.util.Map.Entry<forge.item.PaperCard, Integer> e : d.getMain()) {
                cards.add(e.getKey());
            }
            for (forge.item.PaperCard c : cards) {
                if (!seen.add(c.getName() + "|" + c.getEdition() + "#" + c.getCollectorNumber())) {
                    continue; // each version once: a deck's two Plains arts are two pictures
                }
                JsonObject o = new JsonObject();
                o.addProperty("name", c.getName());
                o.addProperty("set", c.getEdition());
                CardCatalog.addPrinting(o, c);
                a.add(o);
            }
            return a;
        }

        private void endGame() {
            if (gui != null && gui.isWatching()) {
                // AI vs AI: nobody can concede, so the game is called a draw where it stands
                BridgeGuiGame g = gui;
                forge.game.Game game = match != null ? match.getGame() : null;
                boolean running = game != null && !game.isGameOver();
                if (running) {
                    g.writeStoppedLog();
                }
                g.onDisconnect();
                if (running) {
                    try {
                        game.setGameOver(forge.game.GameEndReason.Draw);
                    } catch (RuntimeException ignored) {
                    }
                }
                gui = null;
                match = null;
                return;
            }
            if (gui != null) {
                IGameController ctl = gui.getGameController();
                gui.onDisconnect();
                forge.game.Game game = match != null ? match.getGame() : null;
                if (game != null && !game.isGameOver() && ctl != null) {
                    try {
                        ctl.concede();
                    } catch (RuntimeException ignored) {
                    }
                }
                // more than two at the table: the AIs would play on without you, so the game is called off
                if (game != null && game.getRegisteredPlayers().size() > 2 && !game.isGameOver()) {
                    try {
                        game.setGameOver(forge.game.GameEndReason.Draw);
                    } catch (RuntimeException ignored) {
                    }
                }
            }
            gui = null;
            match = null;
        }
    }
}
