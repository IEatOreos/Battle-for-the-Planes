package planes.server;

import com.google.common.eventbus.Subscribe;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.LobbyPlayer;
import forge.deck.CardPool;
import forge.game.GameEntityView;
import forge.game.GameView;
import forge.card.MagicColor;
import forge.game.card.CardFaceView;
import forge.game.card.CardView;
import forge.game.event.GameEvent;
import forge.game.event.GameEventGameFinished;
import forge.game.phase.PhaseType;
import forge.game.player.DelayedReveal;
import forge.game.player.IHasIcon;
import forge.game.player.PlayerView;
import forge.game.spellability.SpellAbilityView;
import forge.game.zone.ZoneType;
import forge.gamemodes.match.AbstractGuiGame;
import forge.gamemodes.match.Selection;
import forge.gui.interfaces.IGuiGame;
import forge.interfaces.IGameController;
import forge.item.PaperCard;
import forge.localinstance.skin.FSkinProp;
import forge.trackable.TrackableCollection;
import forge.util.FSerializableFunction;
import forge.util.ITriggerEvent;

import java.util.ArrayList;
import java.util.Collections;
import java.util.EnumSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicLong;

/**
 * The heart of the bridge. Forge talks to a "GUI" through IGuiGame; this implementation has no
 * window at all. Instead it:
 *  - sends a JSON "state" snapshot to the client whenever the game changes (debounced),
 *  - forwards every game event as an "event" message (for animations),
 *  - turns every question Forge asks the player (choose a card, order triggers, yes/no...)
 *    into a "request" message and blocks the game thread until the client sends an "answer".
 *
 * Simple clicks (play a card, pass priority, pick a target on the battlefield) don't go through
 * requests: Forge shows a prompt with OK/Cancel buttons and marks selectable objects, and the
 * client answers with "action" messages, which are passed to Forge's own IGameController.
 */
public final class BridgeGuiGame extends AbstractGuiGame {
    private final Connection conn;
    private final StateSerializer serializer = new StateSerializer(this::mayView);
    private final ScheduledExecutorService scheduler = Executors.newSingleThreadScheduledExecutor(r -> {
        Thread t = new Thread(r, "planes-state-pusher");
        t.setDaemon(true);
        return t;
    });
    private final AtomicBoolean pushScheduled = new AtomicBoolean(false);
    private final AtomicLong stateSeq = new AtomicLong();
    private final AtomicInteger requestIds = new AtomicInteger();
    private final Map<Integer, CompletableFuture<JsonObject>> pending = new ConcurrentHashMap<>();

    private volatile PlayerView me;
    private volatile String promptMessage = "";
    private volatile Integer promptCardId = null;
    private volatile String okLabel = "OK";
    private volatile String cancelLabel = "Cancel";
    private volatile boolean okEnabled = false;
    private volatile boolean cancelEnabled = false;
    private volatile boolean okFocused = true;
    private volatile boolean subscribed = false;
    /** The card Forge last pointed at (setCard / setPanelSelection): shown beside the next question. */
    private volatile CardView focusCard = null;

    /** Steps where the human gets a chance to act. Everything else is passed automatically. */
    private final Set<PhaseType> myTurnStops = EnumSet.of(PhaseType.MAIN1, PhaseType.MAIN2);
    private final Set<PhaseType> theirTurnStops = EnumSet.of(PhaseType.COMBAT_DECLARE_BLOCKERS, PhaseType.END_OF_TURN);

    /** AI vs AI: both seats are Forge AIs and the client only watches. Null in a normal game. */
    private final WatchPacer pacer;
    private final WatchLog watchLog;
    /** This game was thrown away (a new one started, or the client left): it must not talk to the client any more. */
    private volatile boolean closed = false;

    public BridgeGuiGame(Connection conn) {
        this(conn, null, null);
    }

    /** A game the client watches: two AIs play, "pacer" sets the pace and "watchLog" records it. */
    public BridgeGuiGame(Connection conn, WatchPacer pacer, WatchLog watchLog) {
        this.conn = conn;
        this.pacer = pacer;
        this.watchLog = watchLog;
    }

    boolean isWatching() {
        return pacer != null;
    }

    /** AI vs AI: 0 pauses, 1, 2 or 4 sets the speed. */
    void setWatchSpeed(int speed) {
        if (pacer != null) {
            pacer.setSpeed(speed);
            JsonObject o = Messages.of("watch_speed");
            o.addProperty("speed", pacer.speed());
            send(o);
        }
    }

    /** Sends to the client unless this game was thrown away. */
    private void send(JsonObject o) {
        if (!closed) {
            conn.send(o);
        }
    }

    // ------------------------------------------------------------------ incoming from the client

    /**
     * Player clicks run on their own thread. A click can make Forge ask a question right away
     * (e.g. which color a dual land should make), and that question waits for an "answer" message:
     * the network thread must stay free to read it, or the game would wait forever.
     */
    private final java.util.concurrent.ExecutorService actionRunner = Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "planes-actions");
        t.setDaemon(true);
        return t;
    });

    /** Handles {"type":"action", ...}. Called on the network thread; the work happens on actionRunner. */
    void onAction(JsonObject msg) {
        actionRunner.execute(() -> {
            try {
                runAction(msg);
            } catch (RuntimeException ex) {
                ex.printStackTrace();
                conn.send(Messages.error("Action failed: " + ex));
            }
        });
    }

    private void runAction(JsonObject msg) {
        if (isWatching()) {
            return; // nobody plays in an AI vs AI game: both seats are the AI's
        }
        IGameController ctl = getGameController();
        if (ctl == null) {
            conn.send(Messages.error("No game in progress"));
            return;
        }
        String action = str(msg, "action");
        switch (action) {
            // a button the prompt has switched off does nothing, as in Forge's own screens: a quick second click that
            // arrives after the prompt changed (Keep, then the choice of cards for the bottom) can't answer the next one
            case "ok" -> { if (okEnabled) ctl.selectButtonOk(); }
            case "cancel" -> { if (cancelEnabled) ctl.selectButtonCancel(); }
            case "select_card" -> {
                CardView c = serializer.knownCards.get(num(msg, "cardId"));
                if (c == null) {
                    conn.send(Messages.error("Unknown cardId"));
                } else {
                    ctl.selectCard(c, null, null);
                }
            }
            case "select_player" -> {
                PlayerView p = serializer.knownPlayers.get(num(msg, "playerId"));
                if (p == null) {
                    conn.send(Messages.error("Unknown playerId"));
                } else {
                    ctl.selectPlayer(p, null);
                }
            }
            case "select_stack_item" -> {
                var si = serializer.knownStackItems.get(num(msg, "stackId"));
                if (si != null) {
                    ctl.selectStackItem(si);
                }
            }
            case "use_mana" -> ctl.useMana(manaByte(str(msg, "color")));
            case "pass_until_end_of_turn" -> {
                if (ctl instanceof forge.player.PlayerControllerHuman pch) {
                    pch.autoPassUntilEndOfTurn();
                    ctl.selectButtonOk();
                }
            }
            case "alpha_strike" -> ctl.alphaStrike();
            case "undo" -> ctl.undoLastAction();
            case "concede" -> ctl.concede();
            case "set_stops" -> setStops(msg);
            default -> conn.send(Messages.error("Unknown action: " + action));
        }
    }

    /** Handles {"type":"answer","requestId":n, ...}. */
    void onAnswer(JsonObject msg) {
        CompletableFuture<JsonObject> f = pending.remove(num(msg, "requestId"));
        if (f != null) {
            f.complete(msg);
        }
    }

    /** Called when the client goes away: unblock anything waiting on it with default answers. */
    void onDisconnect() {
        closed = true;
        if (pacer != null) {
            pacer.stop();
        }
        for (CompletableFuture<JsonObject> f : pending.values()) {
            f.complete(null);
        }
        pending.clear();
        scheduler.shutdownNow();
        actionRunner.shutdown();
    }

    private void setStops(JsonObject msg) {
        if (msg.has("myTurn")) {
            myTurnStops.clear();
            msg.getAsJsonArray("myTurn").forEach(e -> myTurnStops.add(PhaseType.valueOf(e.getAsString())));
        }
        if (msg.has("theirTurn")) {
            theirTurnStops.clear();
            msg.getAsJsonArray("theirTurn").forEach(e -> theirTurnStops.add(PhaseType.valueOf(e.getAsString())));
        }
    }

    // ------------------------------------------------------------------ outgoing state

    /** Something changed: send a fresh snapshot shortly (several changes in a row become one message). */
    private void markDirty() {
        if (pushScheduled.compareAndSet(false, true)) {
            try {
                scheduler.schedule(this::pushStateNow, 30, TimeUnit.MILLISECONDS);
            } catch (RuntimeException ignored) {
                pushScheduled.set(false);
            }
        }
    }

    /** Base power and toughness of every creature on the battlefield (see StateSerializer.baseStats). */
    private static Map<Integer, int[]> baseStats(GameView gv) {
        forge.game.Game game = gv.getGame();
        if (game == null) {
            return Map.of();
        }
        Map<Integer, int[]> out = new java.util.HashMap<>();
        for (forge.game.card.Card c : game.getCardsIn(ZoneType.Battlefield)) {
            // a power or toughness the card defines itself ("*", as on Tarmogoyf) has no number to compare with
            if (c.isCreature() && !c.isFaceDown() && !String.valueOf(c.getBasePowerString()).contains("*")
                    && !String.valueOf(c.getBaseToughnessString()).contains("*")) {
                out.put(c.getId(), new int[] { c.getBasePower(), c.getBaseToughness() });
            }
        }
        return out;
    }

    private synchronized void pushStateNow() {
        pushScheduled.set(false);
        GameView gv = getGameView();
        if (gv == null || !conn.isOpen() || closed) {
            return;
        }
        // The game thread keeps changing the views while we read them; on a clash just try again.
        for (int attempt = 0; attempt < 5; attempt++) {
            try {
                JsonObject state = Messages.of("state");
                state.addProperty("seq", stateSeq.incrementAndGet());
                Selection sel = getSelection();
                serializer.baseStats = baseStats(gv);
                JsonObject game = serializer.game(gv, me, sel);
                if (isWatching()) {
                    game.addProperty("watching", true);
                    game.addProperty("watchSpeed", pacer.speed());
                }
                state.add("game", game);
                JsonObject prompt = new JsonObject();
                prompt.addProperty("message", promptMessage);
                prompt.addProperty("cardId", promptCardId);
                JsonObject ok = new JsonObject();
                ok.addProperty("label", okLabel);
                boolean asDialog = yesNoDialogOpen();
                ok.addProperty("enabled", okEnabled && !asDialog && !isWatching());
                JsonObject cancel = new JsonObject();
                cancel.addProperty("label", cancelLabel);
                cancel.addProperty("enabled", cancelEnabled && !asDialog && !isWatching());
                prompt.add("ok", ok);
                prompt.add("cancel", cancel);
                // the opening hand: how many cards keeping it now sends to the bottom (London mulligan, see
                // forge.game.mulligan.LondonMulligan in this server)
                if (me != null && (gv.isMulligan() || gv.getPhase() == null)) {
                    prompt.addProperty("keepBottom", forge.game.mulligan.LondonMulligan.bottomIfKept(me.getId()));
                }
                prompt.addProperty("selectMin", sel.min());
                prompt.addProperty("selectMax", sel.max());
                prompt.add("pickable", pickableCards(sel));
                state.add("prompt", prompt);
                send(state);
                return;
            } catch (RuntimeException ex) {
                try {
                    Thread.sleep(10);
                } catch (InterruptedException ie) {
                    Thread.currentThread().interrupt();
                    return;
                }
            }
        }
    }

    /**
     * Cards the current prompt wants clicked that have no widget on the table: cards in a graveyard,
     * exile, a library or the opponent's hand (a reanimation target, a card to exile for an Escape cost...).
     * The client shows them in a tray so they can be clicked like any other card.
     */
    private JsonArray pickableCards(Selection sel) {
        JsonArray arr = new JsonArray();
        if (sel == null || sel.cards() == null) {
            return arr;
        }
        for (CardView c : sel.cards()) {
            ZoneType z = c.getZone();
            boolean onTable = z == ZoneType.Battlefield
                    || (z == ZoneType.Hand && me != null && c.getController() != null && c.getController().getId() == me.getId());
            if (!onTable) {
                arr.add(serializer.card(c, sel));
            }
        }
        return arr;
    }

    /** Forge's game events, subscribed directly on the game's event bus. */
    @Subscribe
    public void receiveGameEvent(final GameEvent ev) {
        if (closed) {
            return;
        }
        if (ev instanceof forge.game.event.GameEventCombatChanged || ev instanceof forge.game.event.GameEventCombatUpdate) {
            // a block made or taken back while blockers are being chosen: the table's combat view (who blocks whom)
            // follows at once, so the block's link, Cancel Blocks and a click on a second attacker see it (9.5)
            try {
                GameView gv = getGameView();
                if (gv != null && gv.getGame() != null) {
                    gv.getGame().updateCombatForView();
                }
            } catch (RuntimeException ignored) {
                // the next state carries it
            }
        }
        if (ev instanceof forge.game.event.GameEventAttackersDeclared || ev instanceof forge.game.event.GameEventBlockersDeclared) {
            // attackers or blocks just declared: the table hears of them now, before anything that follows. An AI's
            // blocks and the damage after them can come within a few milliseconds, inside one batched snapshot, and
            // the table would never see who blocked whom before the blows (9.11: Bears and Giant Spider)
            try {
                GameView gv = getGameView();
                if (gv != null && gv.getGame() != null) {
                    gv.getGame().updateCombatForView();
                }
                pushStateNow();
            } catch (RuntimeException ignored) {
                // the next batched state carries it
            }
        }
        try {
            JsonObject out = serializer.event(ev);
            if (ev instanceof forge.game.event.GameEventCardDamaged || ev instanceof forge.game.event.GameEventPlayerDamaged) {
                stepOf(out);
            }
            send(out);
        } catch (RuntimeException ignored) {
            // an event we could not describe is not worth stopping the game for
        }
        if (watchLog != null) {
            watchLog.onEvent(ev);
        }
        if (ev instanceof GameEventGameFinished) {
            sendGameOver();
        } else {
            checkKnockedOut();
        }
        markDirty();
        if (pacer != null) {
            pacer.after(ev); // AI vs AI: hold the game a moment so the client can show what happened
        }
    }

    /**
     * Tags a damage event with the turn and step it happened in ("data.step", e.g. "7:COMBAT_DAMAGE"), read on the
     * game thread as the damage is dealt. The client groups an attacker and its blocker hitting each other by it:
     * the same pair in the same combat damage step is one clash (first strike and regular damage stay apart).
     */
    private void stepOf(JsonObject event) {
        GameView gv = getGameView();
        forge.game.Game game = gv == null ? null : gv.getGame();
        if (game == null || !(event.get("data") instanceof JsonObject data)) {
            return;
        }
        var ph = game.getPhaseHandler();
        PhaseType phase = ph.getPhase();
        data.addProperty("step", ph.getTurn() + ":" + (phase == null ? "NONE" : phase.name()));
        data.addProperty("combatStep", phase == PhaseType.COMBAT_DAMAGE || phase == PhaseType.COMBAT_FIRST_STRIKE_DAMAGE);
    }

    /**
     * Review sandbox only (the engine runs with test hooks): lays out the game from Forge's game-state text, as
     * Forge's developer mode does with a saved state ("humanlife=29", "humanbattlefield=Serra Ascendant;Plains",
     * "aibattlefield=...", "activeplayer=human", "activephase=MAIN1"...). "human" is the player at this client,
     * "ai" the first opponent, whatever their seats. A fixture for recordings; never used in a real game.
     */
    void debugState(String text) {
        GameView gv = getGameView();
        forge.game.Game game = gv == null ? null : gv.getGame();
        if (game == null || text == null || me == null) {
            conn.send(Messages.error("No game for a fixture"));
            return;
        }
        // only while this client simply holds priority: a fixture laid out under another question (attackers being
        // chosen, a target) would leave that question asking about cards that are gone
        if (!(getGameController() instanceof forge.player.PlayerControllerHuman holder)
                || !(holder.getInputQueue().getInput() instanceof forge.gamemodes.match.input.InputPassPriority)) {
            conn.send(Messages.error("A fixture needs your priority with no other question open"));
            return;
        }
        // Forge's state text calls the first seat "human" and the second "ai": put this client's player first
        boolean meFirst = !game.getPlayers().isEmpty() && game.getPlayers().get(0).getId() == me.getId();
        String lines = meFirst ? text
                : text.replaceAll("(?m)^human", "\u0000").replaceAll("(?m)^ai", "human").replace("\u0000", "ai")
                      .replaceAll("(?m)^(activeplayer\\s*=\\s*)human", "$1\u0001").replaceAll("(?m)^(activeplayer\\s*=\\s*)ai", "$1human")
                      .replace("\u0001", "ai");
        // a planned AI attack (four players: whom each attacker goes at) is ours, not Forge's text (SandboxPlans)
        lines = SandboxPlans.take(lines, game);
        forge.game.GameState state = new forge.game.GameState();
        state.parse(java.util.Arrays.asList(lines.split("\\r?\\n")));
        game.getAction().invoke(() -> {
            state.applyToGame(game);         // on the game thread already: applied at once
            SandboxPlans.applyNames();       // review fixtures only: players renamed (two of one name)
            // the question waiting for this client was asked about the old table: ask it again, so what can be played,
            // attacked with or chosen now is worked out for the new cards
            if (getGameController() instanceof forge.player.PlayerControllerHuman pch) {
                // its list of playable cards was worked out for the old cards: drop it, so it is worked out again
                try {
                    java.lang.reflect.Field cached = forge.player.PlayerControllerHuman.class.getDeclaredField("cachedActionableCards");
                    cached.setAccessible(true);
                    cached.set(pch, null);
                } catch (ReflectiveOperationException | RuntimeException ignored) {
                    // an engine without that cache: nothing to drop
                }
                forge.gamemodes.match.input.Input waiting = pch.getInputQueue().getInput();
                if (waiting != null) {
                    waiting.showMessageInitial();
                }
            }
            markDirty();
        });
    }

    /** Review sandbox only: sends "debug_library" with the ids of this client's library, top first (see PlanesServer). */
    void debugLibrary() {
        GameView gv = getGameView();
        forge.game.Game game = gv == null ? null : gv.getGame();
        if (game == null || me == null) {
            conn.send(Messages.error("No game for a library check"));
            return;
        }
        JsonObject out = Messages.of("debug_library");
        JsonArray ids = new JsonArray();
        for (forge.game.player.Player p : game.getPlayers()) {
            if (p.getId() == me.getId()) {
                for (forge.game.card.Card c : p.getCardsIn(ZoneType.Library)) {
                    ids.add(c.getId());
                }
            }
        }
        out.add("ids", ids);
        send(out);
    }

    /** AI vs AI: the game is being stopped before its end; write what there is of its log. */
    void writeStoppedLog() {
        if (watchLog != null && getGameView() != null) {
            watchLog.write(getGameView().getGame(), true);
        }
    }

    /** Sent once: you were knocked out of a game of three or more while the others play on. */
    private volatile boolean knockedOutSent;

    /**
     * More than two at the table and you have lost while others still play: the game is over for you, so the
     * client hears it now ("game_over" with "eliminated", and "place": 4 for the first one out of four). The
     * rest of the game is called off when the client leaves the table (PlanesServer.endGame).
     */
    private void checkKnockedOut() {
        PlayerView you = me;
        GameView gv = getGameView();
        if (knockedOutSent || isWatching() || you == null || gv == null || gv.isGameOver()) {
            return;
        }
        int seats = 0, stillIn = 0;
        for (PlayerView p : StateSerializer.seated(gv)) {
            seats++;
            if (!p.getHasLost()) {
                stillIn++;
            }
        }
        // the last two: losing ends the game, and the usual game_over names the winner
        if (seats <= 2 || !you.getHasLost() || stillIn <= 1) {
            return;
        }
        knockedOutSent = true;
        JsonObject o = Messages.of("game_over");
        o.addProperty("youWon", false);
        o.addProperty("eliminated", true);
        o.addProperty("place", stillIn + 1);
        o.addProperty("players", seats);
        send(o);
        // the AIs would play on with nobody watching: the game is called off once the last blows have been shown
        final forge.game.Game game = gv.getGame();
        Thread stop = new Thread(() -> {
            try {
                Thread.sleep(2000);
                if (game != null && !game.isGameOver()) {
                    game.setGameOver(forge.game.GameEndReason.Draw);
                }
            } catch (InterruptedException ex) {
                Thread.currentThread().interrupt();
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
        }, "planes-knocked-out");
        stop.setDaemon(true);
        stop.start();
    }

    private void sendGameOver() {
        if (knockedOutSent) {
            return; // the game ended for you when you were knocked out; the rest was called off
        }
        GameView gv = getGameView();
        JsonObject o = Messages.of("game_over");
        if (gv != null) {
            o.addProperty("winner", gv.getWinningPlayerName());
            o.addProperty("youWon", me != null && me.getName().equals(gv.getWinningPlayerName()));
            int seats = 0;
            for (PlayerView p : StateSerializer.seated(gv)) {
                seats++;
            }
            o.addProperty("players", seats);
            if (isWatching()) {
                o.addProperty("watching", true);
                o.addProperty("turns", gv.getTurn());
                java.io.File file = watchLog == null ? null : watchLog.write(gv.getGame(), false);
                if (file != null) {
                    o.addProperty("log", file.getAbsolutePath());
                }
                o.addProperty("logFolder", WatchLog.folder().getAbsolutePath());
            }
        }
        send(o);
    }

    // ------------------------------------------------------------------ blocking requests

    /**
     * Sends a request and waits for the matching answer. Returns null if the client disconnected,
     * in which case callers fall back to a safe default.
     */
    private JsonObject ask(String kind, JsonObject body) {
        pushStateNow(); // make sure the client sees the latest board before deciding
        int id = requestIds.incrementAndGet();
        CompletableFuture<JsonObject> f = new CompletableFuture<>();
        pending.put(id, f);
        body.addProperty("type", "request");
        body.addProperty("requestId", id);
        body.addProperty("kind", kind);
        CardView focus = focusCard;
        if (!body.has("sourceCard") && focus != null) {
            try {
                body.add("sourceCard", serializer.card(focus, null));
            } catch (RuntimeException ignored) {
            }
        }
        conn.send(body);
        if (!conn.isOpen()) {
            pending.remove(id);
            return null;
        }
        JsonObject answer;
        try {
            answer = f.get();
        } catch (Exception ex) {
            return null;
        }
        // {"auto": true} = "let the game decide": every caller treats null as "use the safe default"
        if (answer != null && answer.has("auto") && answer.get("auto").getAsBoolean()) {
            return null;
        }
        return answer;
    }

    private <T> JsonArray describeOptions(List<T> items, FSerializableFunction<T, String> display) {
        JsonArray arr = new JsonArray();
        for (int i = 0; i < items.size(); i++) {
            T item = items.get(i);
            JsonObject o = serializer.ref(item);
            o.addProperty("index", i);
            if (display != null) {
                try {
                    o.addProperty("name", display.apply(item));
                } catch (RuntimeException ignored) {
                }
            }
            if (item instanceof CardView cv) {
                try {
                    o.add("card", serializer.card(cv, null));
                } catch (RuntimeException ignored) {
                }
            } else if (item instanceof CardFaceView face) {
                o.addProperty("cardName", face.name());
                o.addProperty("name", face.displayName() == null ? face.name() : face.displayName());
            } else if (item instanceof MagicColor.Color color) {
                o.addProperty("symbol", color.getShortName());
            } else if (item instanceof Integer n) {
                o.addProperty("number", n);
            }
            arr.add(o);
        }
        return arr;
    }

    /** A hint for the client about which screen fits these options best. */
    private static String styleOf(List<?> items) {
        boolean cards = true, players = true, colors = true, numbers = true, names = true;
        for (Object o : items) {
            cards &= o instanceof CardView;
            players &= o instanceof PlayerView;
            colors &= o instanceof MagicColor.Color;
            numbers &= o instanceof Integer;
            names &= o instanceof CardFaceView;
        }
        if (cards) return "cards";
        if (players) return "players";
        if (colors) return "colors";
        if (numbers) return "numbers";
        if (names) return "cardNames";
        return "list";
    }

    private static List<Integer> indices(JsonObject answer) {
        List<Integer> out = new ArrayList<>();
        if (answer != null && answer.has("choices") && answer.get("choices").isJsonArray()) {
            for (JsonElement e : answer.getAsJsonArray("choices")) {
                out.add(e.getAsInt());
            }
        }
        return out;
    }

    @Override
    public <T> List<T> getChoices(String message, int min, int max, List<T> choices, List<T> selected,
                                  FSerializableFunction<T, String> display) {
        if (choices == null || choices.isEmpty()) {
            return new ArrayList<>();
        }
        JsonObject body = new JsonObject();
        body.addProperty("title", message);
        body.addProperty("min", min);
        body.addProperty("max", max);
        body.addProperty("revealOnly", min < 0 && max < 0);
        body.addProperty("style", styleOf(choices));
        body.add("options", describeOptions(choices, display));
        JsonObject answer = ask("choose", body);
        if (min < 0 && max < 0) {
            return new ArrayList<>();
        }
        List<T> result = new ArrayList<>();
        for (int i : indices(answer)) {
            if (i >= 0 && i < choices.size() && !result.contains(choices.get(i))) {
                result.add(choices.get(i));
            }
        }
        int realMin = Math.max(0, min);
        // Forge expects at least `min` items; fill from the top if the client sent too few
        for (int i = 0; result.size() < realMin && i < choices.size(); i++) {
            if (!result.contains(choices.get(i))) {
                result.add(choices.get(i));
            }
        }
        if (max > 0 && result.size() > max) {
            result = new ArrayList<>(result.subList(0, max));
        }
        return result;
    }

    /**
     * Forge's "dual list": items start in sourceChoices (not picked) and destChoices (already picked, in
     * order); the result is the final picked list, in order. remainingObjectsMin/Max say how many items
     * may stay unpicked (-1 = no limit), so "order all of these" is (0, 0) and "choose up to 2 of 5 to put
     * on the bottom" is (3, 5).
     */
    @Override
    public <T> IGuiGame.OrderResult<T> order(String title, String top, int remainingObjectsMin, int remainingObjectsMax,
                                             List<T> sourceChoices, List<T> destChoices, CardView referenceCard,
                                             boolean sideboardingMode, boolean showRememberCheckbox) {
        List<T> all = new ArrayList<>();
        if (sourceChoices != null) all.addAll(sourceChoices);
        if (destChoices != null) for (T t : destChoices) if (!all.contains(t)) all.add(t);
        int n = all.size();
        int pickMin = remainingObjectsMax < 0 ? 0 : Math.max(0, n - remainingObjectsMax);
        int pickMax = remainingObjectsMin < 0 ? n : Math.max(0, n - remainingObjectsMin);
        pickMin = Math.min(pickMin, pickMax);
        List<T> preselected = new ArrayList<>(destChoices == null ? List.of() : destChoices);
        if (n == 0 || (n == 1 && pickMin == 1)) {
            return new IGuiGame.OrderResult<>(new ArrayList<>(all), false);
        }
        JsonObject body = new JsonObject();
        body.addProperty("title", title);
        body.addProperty("caption", top);
        body.addProperty("min", pickMin);
        body.addProperty("max", pickMax);
        body.addProperty("style", styleOf(all));
        body.add("options", describeOptions(all, null));
        JsonArray pre = new JsonArray();
        for (T t : preselected) pre.add(all.indexOf(t));
        body.add("preselected", pre);
        if (referenceCard != null) body.add("sourceCard", serializer.card(referenceCard, null));
        JsonObject answer = ask("order", body);
        List<T> result = new ArrayList<>();
        if (answer == null) {
            // let the game decide: keep what was already picked, then the rest in their original order
            result.addAll(preselected);
            for (T t : all) {
                if (result.size() >= Math.max(pickMin, preselected.size())) break;
                if (!result.contains(t)) result.add(t);
            }
            return new IGuiGame.OrderResult<>(result, false);
        }
        for (int i : indices(answer)) {
            if (i >= 0 && i < n && !result.contains(all.get(i))) result.add(all.get(i));
        }
        for (int i = 0; result.size() < pickMin && i < n; i++) {
            if (!result.contains(all.get(i))) result.add(all.get(i));
        }
        while (result.size() > pickMax) result.remove(result.size() - 1);
        return new IGuiGame.OrderResult<>(result, false);
    }

    /** "Choose a number": X values, "how many", life to pay... Replaces Forge's list of 100 numbers. */
    @Override
    public Integer getInteger(String message, int min, int max, boolean sortDesc) {
        return askNumber(message, min, max);
    }

    @Override
    public Integer getInteger(String message, int min, int max, int cutoff) {
        return askNumber(message, min, max);
    }

    private Integer askNumber(String message, int min, int max) {
        if (max <= min) {
            return min;
        }
        JsonObject body = new JsonObject();
        body.addProperty("title", message);
        body.addProperty("min", min);
        if (max != Integer.MAX_VALUE) body.addProperty("max", max);
        body.addProperty("initial", min);
        JsonObject answer = ask("number", body);
        if (answer == null) {
            return min;
        }
        if (!answer.has("value") || answer.get("value").isJsonNull()) {
            return null; // cancelled
        }
        try {
            int v = answer.get("value").getAsInt();
            return Math.max(min, Math.min(max, v));
        } catch (RuntimeException ex) {
            return min;
        }
    }

    @Override
    public boolean confirm(CardView c, String question, boolean defaultIsYes, List<String> options) {
        JsonObject body = new JsonObject();
        body.addProperty("title", question);
        body.add("card", c == null ? null : serializer.ref(c));
        JsonArray opts = new JsonArray();
        List<String> labels = options == null || options.size() < 2 ? List.of("Yes", "No") : options;
        labels.forEach(opts::add);
        body.add("labels", opts);
        body.addProperty("defaultYes", defaultIsYes);
        JsonObject answer = ask("confirm", body);
        if (answer == null || !answer.has("value")) {
            return defaultIsYes;
        }
        return answer.get("value").getAsBoolean();
    }

    @Override
    public boolean showConfirmDialog(String message, String title, String yesButtonText, String noButtonText, boolean defaultYes) {
        return confirm(null, title == null || title.isEmpty() ? message : title + ": " + message, defaultYes,
                List.of(yesButtonText, noButtonText));
    }

    @Override
    public int showOptionDialog(String message, String title, FSkinProp icon, List<String> options, int defaultOption) {
        if (options == null || options.isEmpty()) {
            return defaultOption;
        }
        List<String> picked = getChoices(title == null ? message : title + ": " + message, 1, 1, options, null, null);
        return picked.isEmpty() ? defaultOption : options.indexOf(picked.get(0));
    }

    @Override
    public String showInputDialog(String message, String title, FSkinProp icon, String initialInput,
                                  List<String> inputOptions, boolean isNumeric) {
        if (inputOptions != null && !inputOptions.isEmpty()) {
            List<String> picked = getChoices(message, 0, 1, inputOptions, null, null);
            return picked.isEmpty() ? null : picked.get(0);
        }
        JsonObject body = new JsonObject();
        body.addProperty("title", title);
        body.addProperty("message", message);
        body.addProperty("initial", initialInput);
        body.addProperty("numeric", isNumeric);
        JsonObject answer = ask("text", body);
        if (answer == null) {
            return initialInput;
        }
        return answer.has("value") && !answer.get("value").isJsonNull() ? answer.get("value").getAsString() : null;
    }

    @Override
    public SpellAbilityView getAbilityToPlay(CardView hostCard, List<SpellAbilityView> abilities, ITriggerEvent triggerEvent) {
        if (abilities == null || abilities.isEmpty()) {
            return null;
        }
        if (abilities.size() == 1) {
            return abilities.get(0);
        }
        List<SpellAbilityView> picked = getChoices("Choose what to do with " + hostCard.getCurrentState().getName(),
                0, 1, abilities, null, null);
        return picked.isEmpty() ? null : picked.get(0);
    }

    @Override
    public GameEntityView chooseSingleEntityForEffect(String title, List<? extends GameEntityView> optionList,
                                                      DelayedReveal delayedReveal, boolean isOptional) {
        if (optionList == null || optionList.isEmpty()) {
            return null;
        }
        List<GameEntityView> opts = new ArrayList<>(optionList);
        List<GameEntityView> picked = getChoices(title, isOptional ? 0 : 1, 1, opts, null, null);
        return picked.isEmpty() ? null : picked.get(0);
    }

    @Override
    public List<GameEntityView> chooseEntitiesForEffect(String title, List<? extends GameEntityView> optionList,
                                                        int min, int max, DelayedReveal delayedReveal) {
        if (optionList == null || optionList.isEmpty()) {
            return new ArrayList<>();
        }
        return getChoices(title, min, max, new ArrayList<GameEntityView>(optionList), null, null);
    }

    /**
     * Combat damage split between several blockers (and the defender, with trample). The player
     * divides it on the client; anything invalid falls back to the automatic split.
     */
    @Override
    public Map<CardView, Integer> assignCombatDamage(CardView attacker, List<CardView> blockers, int damage,
                                                     GameEntityView defender, boolean overrideOrder, boolean maySkip) {
        JsonObject body = new JsonObject();
        body.addProperty("title", "Assign " + damage + " combat damage from " + attacker.getCurrentState().getName());
        body.add("sourceCard", serializer.card(attacker, null));
        body.addProperty("amount", damage);
        body.addProperty("label", "damage");
        body.addProperty("combat", true);
        body.addProperty("atLeastOne", false);
        body.addProperty("maySkip", maySkip);
        body.addProperty("lethalFirst", !overrideOrder);
        JsonArray targets = new JsonArray();
        for (int i = 0; i < blockers.size(); i++) {
            CardView b = blockers.get(i);
            JsonObject t = serializer.ref(b);
            t.addProperty("index", i);
            t.add("card", serializer.card(b, null));
            t.addProperty("lethal", Math.max(0, b.getLethalDamage()));
            t.addProperty("max", damage);
            targets.add(t);
        }
        if (defender != null) {
            JsonObject t = serializer.ref(defender);
            t.addProperty("index", blockers.size());
            t.addProperty("defender", true);
            t.addProperty("max", damage);
            targets.add(t);
        }
        body.add("targets", targets);
        JsonObject answer = ask("assign", body);
        if (answer != null && maySkip && answer.has("skip") && answer.get("skip").getAsBoolean()) {
            return null;
        }
        List<Integer> amounts = amounts(answer, targets.size());
        if (amounts != null && amounts.stream().mapToInt(Integer::intValue).sum() == damage) {
            boolean lethalToAll = true;
            for (int i = 0; i < blockers.size(); i++) {
                lethalToAll &= amounts.get(i) >= Math.max(0, blockers.get(i).getLethalDamage());
            }
            boolean toDefender = defender != null && amounts.get(blockers.size()) > 0;
            if (!toDefender || lethalToAll || overrideOrder) {
                Map<CardView, Integer> result = new LinkedHashMap<>();
                for (int i = 0; i < blockers.size(); i++) result.put(blockers.get(i), amounts.get(i));
                if (defender != null && amounts.get(blockers.size()) > 0) result.put(null, amounts.get(blockers.size()));
                return result;
            }
        }
        return autoCombatDamage(blockers, damage, defender);
    }

    /** Lethal damage to each blocker in order, the rest to the last blocker or to the defender. */
    private static Map<CardView, Integer> autoCombatDamage(List<CardView> blockers, int damage, GameEntityView defender) {
        Map<CardView, Integer> result = new LinkedHashMap<>();
        int left = damage;
        for (int i = 0; i < blockers.size(); i++) {
            CardView b = blockers.get(i);
            int lethal = Math.max(0, b.getLethalDamage());
            boolean last = i == blockers.size() - 1;
            int give = (last && defender == null) ? left : Math.min(left, lethal);
            result.put(b, give);
            left -= give;
        }
        if (left > 0 && defender != null) {
            result.put(null, left); // Forge uses the null key for damage to the defender (player or planeswalker)
        }
        return result;
    }

    /** Reads {"amounts":[...]} with exactly n non-negative numbers, or null. */
    private static List<Integer> amounts(JsonObject answer, int n) {
        if (answer == null || !answer.has("amounts") || !answer.get("amounts").isJsonArray()) return null;
        List<Integer> out = new ArrayList<>();
        for (JsonElement e : answer.getAsJsonArray("amounts")) {
            int v = e.getAsInt();
            if (v < 0) return null;
            out.add(v);
        }
        return out.size() == n ? out : null;
    }

    /**
     * "Divide N among ...": damage or counters among targets, prevention shields, or mana among colors.
     * The map's values are the most each entry may get.
     */
    @Override
    public Map<Object, Integer> assignGenericAmount(CardView effectSource, Map<Object, Integer> target, int amount,
                                                    boolean atLeastOne, String amountLabel) {
        List<Object> keys = new ArrayList<>(target.keySet());
        if (keys.isEmpty()) {
            return new LinkedHashMap<>();
        }
        JsonObject body = new JsonObject();
        String label = amountLabel == null ? "" : amountLabel;
        String src = effectSource == null ? "" : " from " + effectSource.getCurrentState().getName();
        body.addProperty("title", "Divide " + amount + " " + label + src);
        if (effectSource != null) body.add("sourceCard", serializer.card(effectSource, null));
        body.addProperty("amount", amount);
        body.addProperty("label", label);
        body.addProperty("combat", false);
        body.addProperty("atLeastOne", atLeastOne);
        body.addProperty("maySkip", false);
        JsonArray targets = new JsonArray();
        for (int i = 0; i < keys.size(); i++) {
            Object k = keys.get(i);
            JsonObject t = serializer.ref(k);
            t.addProperty("index", i);
            if (k instanceof CardView cv) t.add("card", serializer.card(cv, null));
            if (k instanceof MagicColor.Color c) {
                t.addProperty("symbol", c.getShortName());
                t.addProperty("name", c.getTranslatedName());
            }
            Integer cap = target.get(k);
            t.addProperty("max", cap == null ? amount : Math.min(cap, amount));
            targets.add(t);
        }
        body.add("targets", targets);
        List<Integer> chosen = amounts(ask("assign", body), keys.size());
        if (chosen != null && chosen.stream().mapToInt(Integer::intValue).sum() == amount) {
            boolean ok = true;
            for (int i = 0; i < keys.size(); i++) {
                Integer cap = target.get(keys.get(i));
                ok &= (cap == null || chosen.get(i) <= cap) && (!atLeastOne || chosen.get(i) >= 1);
            }
            if (ok) {
                Map<Object, Integer> result = new LinkedHashMap<>();
                for (int i = 0; i < keys.size(); i++) result.put(keys.get(i), chosen.get(i));
                return result;
            }
        }
        return autoGenericAmount(keys, target, amount);
    }

    /** Spread as evenly as the caps allow. */
    private static Map<Object, Integer> autoGenericAmount(List<Object> keys, Map<Object, Integer> caps, int amount) {
        Map<Object, Integer> result = new LinkedHashMap<>();
        for (Object k : keys) result.put(k, 0);
        int left = amount;
        boolean progress = true;
        while (left > 0 && progress) {
            progress = false;
            for (Object k : keys) {
                if (left == 0) break;
                Integer cap = caps.get(k);
                if (cap == null || result.get(k) < cap) {
                    result.put(k, result.get(k) + 1);
                    left--;
                    progress = true;
                }
            }
        }
        return result;
    }

    @Override
    public List<CardView> manipulateCardList(String title, Iterable<CardView> cards, Iterable<CardView> manipulable,
                                             ZoneType secondPile) {
        List<CardView> all = new ArrayList<>();
        cards.forEach(all::add);
        List<CardView> ordered = order(title, "Top", 0, 0, all, null, null, false, false).ordered();
        return ordered.size() == all.size() ? ordered : all;
    }

    @Override
    public List<PaperCard> sideboard(CardPool sideboard, CardPool main, String message) {
        return Collections.emptyList();
    }

    // ------------------------------------------------------------------ prompt / buttons / selection

    @Override
    public void showPromptMessage(PlayerView playerView, String message, CardView card) {
        promptMessage = message == null ? "" : message;
        promptCardId = card == null ? null : card.getId();
        askYesNoAsDialog(promptMessage, card);
        markDirty();
    }

    /** The yes/no question currently shown as a dialog, so it is asked only once. */
    private volatile Object dialogInput = null;

    /** True while that question is still the one Forge is waiting on (then the prompt buttons are switched off). */
    private boolean yesNoDialogOpen() {
        Object asked = dialogInput;
        if (asked == null || !(getGameController() instanceof forge.player.PlayerControllerHuman pch)) {
            return false;
        }
        try {
            return pch.getInputQueue().getInput() == asked;
        } catch (RuntimeException ex) {
            return false;
        }
    }

    /**
     * Forge's desktop version asks many yes/no questions through the two prompt buttons, relabelled
     * "Yes" and "No": "put your commander into the command zone instead?", "you may ...", optional
     * costs. On our table those look just like the usual Next / Cancel buttons and are easy to miss
     * or to answer by accident. So whenever the active input is such a question, it is sent as a
     * "confirm" request (a real dialog showing the card) and the answer presses the matching button.
     */
    private void askYesNoAsDialog(String message, CardView card) {
        if (!(getGameController() instanceof forge.player.PlayerControllerHuman pch)) {
            return;
        }
        final Object input;
        try {
            input = pch.getInputQueue().getInput();
        } catch (RuntimeException ex) {
            return;
        }
        if (!(input instanceof forge.gamemodes.match.input.InputConfirm) || input == dialogInput) {
            return;
        }
        dialogInput = input;
        // The commander question is the one players meet most: word it plainly.
        final boolean commanderMove = message.contains("If a commander is in a graveyard or in exile")
                || message.contains("If a commander would be");
        final String title;
        if (commanderMove) {
            String where = message.contains("graveyard or in exile") ? "It was put into a graveyard or exile."
                    : "It is about to go to a hand, library, graveyard or exile.";
            title = "Put " + (card == null ? "your commander" : card.getCurrentState().getName())
                    + " into the command zone instead?\n" + where;
        } else {
            title = message;
        }
        final String yes = commanderMove ? "Command zone" : okLabel, no = commanderMove ? "Leave it there" : cancelLabel;
        final boolean defaultYes = okFocused;
        Thread t = new Thread(() -> {
            JsonObject body = new JsonObject();
            body.addProperty("title", title);
            body.addProperty("commanderMove", commanderMove);
            body.add("card", card == null ? null : serializer.ref(card));
            if (card != null) {
                try {
                    body.add("sourceCard", serializer.card(card, null));
                } catch (RuntimeException ignored) {
                }
            }
            JsonArray labels = new JsonArray();
            labels.add(yes == null || yes.isEmpty() ? "Yes" : yes);
            labels.add(no == null || no.isEmpty() ? "No" : no);
            body.add("labels", labels);
            body.addProperty("defaultYes", defaultYes);
            JsonObject answer = ask("confirm", body);
            boolean value = answer == null || !answer.has("value") ? defaultYes : answer.get("value").getAsBoolean();
            try {
                // only if that question is still the one being asked (it may have been answered or cancelled meanwhile)
                if (pch.getInputQueue().getInput() == input) {
                    if (value) {
                        pch.selectButtonOk();
                    } else {
                        pch.selectButtonCancel();
                    }
                }
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            } finally {
                if (dialogInput == input) {
                    dialogInput = null;
                }
                markDirty();
            }
        }, "planes-yes-no");
        t.setDaemon(true);
        t.start();
    }

    @Override
    public void updateButtons(PlayerView owner, String label1, String label2, boolean enable1, boolean enable2, boolean focus1) {
        okLabel = label1;
        cancelLabel = label2;
        okEnabled = enable1;
        cancelEnabled = enable2;
        okFocused = focus1;
        markDirty();
    }

    @Override
    public void setSelection(Selection next) {
        super.setSelection(next);
        markDirty();
    }

    // Forge calls these on almost every change; each one just schedules a snapshot.
    @Override public void updatePhase(boolean saveState) { markDirty(); }
    @Override public void updateTurn(PlayerView player) { markDirty(); }
    @Override public void updateStack() { markDirty(); }
    @Override public void updateZones(Iterable<forge.player.PlayerZoneUpdate> zonesToUpdate) { markDirty(); }
    @Override public void updateCards(Iterable<CardView> cards) { markDirty(); }
    @Override public void updateManaPool(Iterable<PlayerView> manaPoolUpdate) { markDirty(); }
    @Override public void updateLives(Iterable<PlayerView> livesUpdate) { markDirty(); }
    @Override public void showCombat() { markDirty(); }
    @Override public void refreshField() { markDirty(); }

    @Override
    public void setGameView(GameView gameView) {
        super.setGameView(gameView);
        if (gameView != null && !subscribed && gameView.getGame() != null) {
            gameView.getGame().subscribeToEvents(this);
            subscribed = true;
        }
        markDirty();
    }

    @Override
    public void openView(TrackableCollection<PlayerView> myPlayers) {
        if (myPlayers != null && !myPlayers.isEmpty()) {
            me = myPlayers.get(0);
        } else if (isWatching() && getGameView() != null && getGameView().getPlayers() != null) {
            // AI vs AI: the client draws the table from the first AI's seat (it sits at the bottom)
            for (PlayerView p : getGameView().getPlayers()) {
                me = p;
                break;
            }
        }
        JsonObject o = Messages.of("game_started");
        o.addProperty("youId", me == null ? null : me.getId());
        if (isWatching()) {
            o.addProperty("watching", true);
            o.addProperty("watchSpeed", pacer.speed());
        }
        send(o);
        markDirty();
    }

    @Override
    public boolean isUiSetToSkipPhase(PlayerView playerTurn, PhaseType phase) {
        boolean mine = me != null && playerTurn != null && playerTurn.getId() == me.getId();
        return !(mine ? myTurnStops : theirTurnStops).contains(phase);
    }

    @Override
    public void message(String message, String title) {
        send(Messages.notice(title, message, "info"));
    }

    @Override
    public void showErrorDialog(String message, String title) {
        send(Messages.notice(title, message, "error"));
    }

    @Override
    public void flashIncorrectAction() {
        send(Messages.notice("", "That isn't allowed right now.", "warning"));
    }

    @Override
    public void finishGame() {
        markDirty();
    }

    @Override protected void updateCurrentPlayer(PlayerView player) { }
    @Override public void alertUser() { }
    @Override public void setPanelSelection(CardView hostCard) { focusCard = hostCard; }
    @Override public void setCard(CardView card) { focusCard = card; }
    @Override public void setPlayerAvatar(LobbyPlayer player, IHasIcon ihi) { }

    // ------------------------------------------------------------------ helpers

    private static String str(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsString() : "";
    }

    private static int num(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsInt() : -1;
    }

    private static byte manaByte(String color) {
        return switch (color.toUpperCase()) {
            case "W" -> forge.card.mana.ManaAtom.WHITE;
            case "U" -> forge.card.mana.ManaAtom.BLUE;
            case "B" -> forge.card.mana.ManaAtom.BLACK;
            case "R" -> forge.card.mana.ManaAtom.RED;
            case "G" -> forge.card.mana.ManaAtom.GREEN;
            default -> forge.card.mana.ManaAtom.COLORLESS;
        };
    }
}
