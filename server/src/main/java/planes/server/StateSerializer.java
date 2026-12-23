package planes.server;

import com.google.common.collect.Multiset;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;
import forge.card.mana.ManaAtom;
import forge.game.GameEntityView;
import forge.game.GameView;
import forge.game.card.CardView;
import forge.game.card.CardView.CardStateView;
import forge.game.card.CounterType;
import forge.game.combat.CombatView;
import forge.game.player.PlayerView;
import forge.game.spellability.SpellAbilityView;
import forge.game.spellability.StackItemView;
import forge.game.zone.ZoneType;
import forge.gamemodes.match.Selection;
import forge.trackable.TrackableObject;

import java.lang.reflect.RecordComponent;
import java.util.Collection;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.function.Predicate;

/**
 * Turns Forge's view objects (GameView, PlayerView, CardView...) into JSON for the client.
 * Hidden information (the AI's hand, libraries, face-down cards) is never sent: those cards
 * only carry their id and "hidden": true.
 */
final class StateSerializer {
    /** Every card id the client has been told about, so incoming ids can be turned back into views. */
    final Map<Integer, CardView> knownCards = new ConcurrentHashMap<>();
    final Map<Integer, PlayerView> knownPlayers = new ConcurrentHashMap<>();
    final Map<Integer, StackItemView> knownStackItems = new ConcurrentHashMap<>();

    private final Predicate<CardView> mayView;
    /** The player the client plays as (set with each state), who may peek at their own face-down cards. */
    private volatile PlayerView viewer;
    /**
     * Printed (base) power and toughness of the creatures on the battlefield by card id, refreshed with each
     * state, so the client can show a boosted number in blue and a lowered one in red. Empty when unknown.
     */
    volatile Map<Integer, int[]> baseStats = Map.of();

    StateSerializer(Predicate<CardView> mayView) {
        this.mayView = mayView;
    }

    private static final ZoneType[] VISIBLE_ZONES = {
            ZoneType.Battlefield, ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Command
    };

    JsonObject game(GameView gv, PlayerView me, Selection sel) {
        JsonObject g = new JsonObject();
        g.addProperty("turn", gv.getTurn());
        g.addProperty("phase", gv.getPhase() == null ? null : gv.getPhase().name());
        g.addProperty("activePlayerId", gv.getPlayerTurn() == null ? null : gv.getPlayerTurn().getId());
        g.addProperty("gameType", gv.getGameType() == null ? null : gv.getGameType().name());
        g.addProperty("mulligan", gv.isMulligan());
        g.addProperty("gameOver", gv.isGameOver());
        g.addProperty("youId", me == null ? null : me.getId());
        viewer = me;

        JsonArray players = new JsonArray();
        Iterable<PlayerView> seated = seated(gv);
        for (PlayerView p : seated) {
            JsonObject po = player(p, me, sel);
            po.add("commanderDamage", commanderDamage(p, seated));
            players.add(po);
        }
        g.add("players", players);

        JsonArray stack = new JsonArray();
        if (gv.getStack() != null) {
            for (StackItemView si : gv.getStack()) {
                stack.add(stackItem(si, sel));
            }
        }
        g.add("stack", stack);
        g.add("combat", combat(gv.getCombat()));
        return g;
    }

    JsonObject player(PlayerView p, PlayerView me, Selection sel) {
        knownPlayers.put(p.getId(), p);
        JsonObject o = new JsonObject();
        o.addProperty("id", p.getId());
        o.addProperty("name", p.getName());
        o.addProperty("isYou", me != null && p.getId() == me.getId());
        o.addProperty("isAI", p.isAI());
        o.addProperty("life", p.getLife());
        o.addProperty("hasPriority", p.getHasPriority());
        o.addProperty("hasLost", p.getHasLost());
        o.addProperty("landsPlayedThisTurn", p.getNumLandThisTurn());
        o.addProperty("selectable", sel != null && sel.targets().contains(p));
        o.addProperty("chosen", sel != null && sel.chosen().contains(p));

        JsonObject counts = new JsonObject();
        counts.addProperty("library", p.getZoneSize(ZoneType.Library));
        counts.addProperty("hand", p.getZoneSize(ZoneType.Hand));
        counts.addProperty("graveyard", p.getZoneSize(ZoneType.Graveyard));
        counts.addProperty("exile", p.getZoneSize(ZoneType.Exile));
        o.add("zoneSizes", counts);

        JsonObject mana = new JsonObject();
        String[] names = {"W", "U", "B", "R", "G", "C"};
        for (int i = 0; i < ManaAtom.MANATYPES.length; i++) {
            mana.addProperty(names[i], p.getMana(ManaAtom.MANATYPES[i]));
        }
        o.add("manaPool", mana);

        JsonObject counters = counters(p.getCounters());
        o.add("counters", counters);

        JsonArray commanders = new JsonArray();
        if (p.getCommanders() != null) {
            for (CardView c : p.getCommanders()) {
                commanders.add(c.getId());
            }
        }
        o.add("commanderIds", commanders);

        JsonObject zones = new JsonObject();
        for (ZoneType z : VISIBLE_ZONES) {
            JsonArray arr = new JsonArray();
            Iterable<CardView> cards = p.getCards(z);
            if (cards != null) {
                for (CardView c : cards) {
                    arr.add(card(c, sel));
                }
            }
            zones.add(z.name(), arr);
        }
        o.add("zones", zones);
        return o;
    }

    /**
     * Everyone who sat down at the table, in seating order (turns go round in this order), including players
     * already out of the game ("hasLost"): Forge's own list drops them, but the table keeps their seats.
     */
    static Iterable<PlayerView> seated(GameView gv) {
        forge.game.Game game = gv.getGame();
        if (game == null) {
            return gv.getPlayers();
        }
        java.util.List<PlayerView> list = new java.util.ArrayList<>();
        for (forge.game.player.Player p : game.getRegisteredPlayers()) {
            list.add(PlayerView.get(p));
        }
        return list;
    }

    /**
     * Combat damage this player has taken from each commander (Commander: 21 from one commander and they lose),
     * as [{ commanderId, name, fromPlayerId, amount }], only for commanders that have dealt some.
     */
    private static JsonArray commanderDamage(PlayerView p, Iterable<PlayerView> everyone) {
        JsonArray arr = new JsonArray();
        for (PlayerView from : everyone) {
            if (from.getCommanders() == null) {
                continue;
            }
            for (CardView c : from.getCommanders()) {
                int amount = p.getCommanderDamage(c);
                if (amount <= 0) {
                    continue;
                }
                JsonObject o = new JsonObject();
                o.addProperty("commanderId", c.getId());
                o.addProperty("name", c.getCurrentState() == null ? "" : c.getCurrentState().getName());
                o.addProperty("fromPlayerId", from.getId());
                o.addProperty("amount", amount);
                arr.add(o);
            }
        }
        return arr;
    }

    JsonObject card(CardView c, Selection sel) {
        knownCards.put(c.getId(), c);
        JsonObject o = new JsonObject();
        o.addProperty("id", c.getId());
        o.addProperty("zone", c.getZone() == null ? null : c.getZone().name());
        o.addProperty("ownerId", c.getOwner() == null ? null : c.getOwner().getId());
        o.addProperty("controllerId", c.getController() == null ? null : c.getController().getId());
        o.addProperty("selectable", sel != null && sel.cards().contains(c));
        o.addProperty("chosen", sel != null && sel.chosen().contains(c));
        o.addProperty("actionable", sel != null && sel.actionable().contains(c));

        if (c.isFaceDown() && c.getZone() == ZoneType.Battlefield && mayView.test(c)) {
            return faceDown(o, c);
        }
        boolean visible = mayView.test(c) && !(c.isFaceDown() && !c.canFaceDownBeShownTo(null));
        if (!visible) {
            o.addProperty("hidden", true);
            o.addProperty("tapped", c.isTapped());
            return o;
        }
        o.addProperty("hidden", false);
        CardStateView s = c.getCurrentState();
        o.addProperty("name", s.getName());
        o.addProperty("manaCost", s.getManaCost() == null ? "" : s.getManaCost().getSimpleString());
        o.addProperty("typeLine", s.getType() == null ? "" : s.getType().toString());
        o.addProperty("oracleText", s.getOracleText());
        o.addProperty("isCreature", s.isCreature());
        o.addProperty("isLand", s.isLand());
        if (s.isCreature()) {
            o.addProperty("power", s.getPower());
            o.addProperty("toughness", s.getToughness());
            int[] base = baseStats.get(c.getId());
            if (base != null) {
                o.addProperty("basePower", base[0]);
                o.addProperty("baseToughness", base[1]);
            }
        }
        if (s.isPlaneswalker()) {
            o.addProperty("loyalty", s.getLoyalty());
        }
        o.addProperty("setCode", s.getSetCode());
        printing(o, s);
        o.addProperty("colors", s.getColors() == null ? "" : s.getColors().toString());
        o.addProperty("tapped", c.isTapped());
        o.addProperty("summoningSick", c.isSick());
        o.addProperty("token", c.isToken());
        o.addProperty("commander", c.isCommander());
        o.addProperty("faceDown", c.isFaceDown());
        o.addProperty("attacking", c.isAttacking());
        o.addProperty("blocking", c.isBlocking());
        o.addProperty("flying", flies(c, s));
        o.addProperty("damage", c.getDamage());
        o.add("counters", counters(c.getCounters()));
        CardView attachedTo = c.getAttachedTo();
        o.addProperty("attachedToId", attachedTo == null ? null : attachedTo.getId());
        return o;
    }

    /**
     * Whether a creature on the battlefield has flying right now, as the rules see it: Forge's current keywords of
     * the state everyone sees (continuous effects included: a spell that grants flying, an effect that takes all
     * abilities away). Never read from a card's name or printed text. Off the battlefield, or not a creature: false.
     */
    private static boolean flies(CardView c, CardStateView s) {
        try {
            return s != null && c.getZone() == ZoneType.Battlefield && s.isCreature()
                    && s.hasKeyword(forge.game.keyword.Keyword.FLYING);
        } catch (RuntimeException e) {
            return false;   // the view changed while it was read: the next state tells
        }
    }

    /**
     * A face-down permanent (a manifest, a morph...): everyone sees what the rules say it is, a 2/2 creature
     * with no name, text or cost (or whatever it has become), with its state on the table, so it can attack,
     * block and be targeted like any creature. Only a player allowed to look at it (its controller) also
     * gets the real card, under "real".
     */
    private JsonObject faceDown(JsonObject o, CardView c) {
        CardStateView s = c.getCurrentState();
        boolean creature = s == null || s.isCreature();
        o.addProperty("hidden", false);
        o.addProperty("faceDown", true);
        o.addProperty("name", "Face-down creature");
        o.addProperty("manaCost", "");
        o.addProperty("typeLine", creature ? "Creature" : "");
        o.addProperty("oracleText", "A face-down card: a 2/2 creature with no name, text, mana cost or color.");
        o.addProperty("isCreature", creature);
        o.addProperty("isLand", false);
        if (creature) {
            o.addProperty("power", s == null ? 2 : s.getPower());
            o.addProperty("toughness", s == null ? 2 : s.getToughness());
        }
        o.addProperty("setCode", "");
        o.addProperty("colors", "");
        o.addProperty("tapped", c.isTapped());
        o.addProperty("summoningSick", c.isSick());
        o.addProperty("token", c.isToken());
        o.addProperty("commander", false);
        o.addProperty("attacking", c.isAttacking());
        o.addProperty("blocking", c.isBlocking());
        o.addProperty("flying", flies(c, s));
        o.addProperty("damage", c.getDamage());
        o.add("counters", counters(c.getCounters()));
        CardView attachedTo = c.getAttachedTo();
        o.addProperty("attachedToId", attachedTo == null ? null : attachedTo.getId());
        PlayerView me = viewer;
        CardStateView real = c.getAlternateState();
        if (me != null && real != null && c.canFaceDownBeShownTo(me)) {
            JsonObject r = new JsonObject();
            r.addProperty("name", real.getName());
            r.addProperty("manaCost", real.getManaCost() == null ? "" : real.getManaCost().getSimpleString());
            r.addProperty("typeLine", real.getType() == null ? "" : real.getType().toString());
            r.addProperty("oracleText", real.getOracleText());
            r.addProperty("setCode", real.getSetCode());
            r.addProperty("isCreature", real.isCreature());
            if (real.isCreature()) {
                r.addProperty("power", real.getPower());
                r.addProperty("toughness", real.getToughness());
            }
            o.add("real", r);
        }
        return o;
    }

    /** "printing" answers per image key: the exact printing's "img", "num" and "style", or empty for none. */
    private static final Map<String, JsonObject> PRINTINGS = new ConcurrentHashMap<>();

    /**
     * Adds which exact printing a card in the game is (see CardCatalog.addPrinting), from Forge's image key
     * ("c:Name|SET|art index"), so a full-art Plains on the table shows the full-art picture and not the
     * set's regular one. Only for a card's front face as printed; tokens and other faces keep name and set.
     */
    private static void printing(JsonObject o, CardStateView s) {
        String key = s.getTrackableImageKey();
        if (key == null || !key.startsWith(forge.ImageKeys.CARD_PREFIX) || key.contains("$")) return;
        JsonObject p = PRINTINGS.computeIfAbsent(key, k -> {
            JsonObject r = new JsonObject();
            try {
                forge.item.PaperCard pc = forge.util.ImageUtil.getPaperCardFromImageKey(k);
                if (pc != null) {
                    r.addProperty("name", pc.getName());
                    CardCatalog.addPrinting(r, pc);
                }
            } catch (RuntimeException ignored) {
                // an unusual key: name and set will do
            }
            return r;
        });
        if (!p.has("num") || !p.get("name").getAsString().equals(s.getName())) return;
        o.add("img", p.get("img"));
        o.add("num", p.get("num"));
        if (p.has("style")) o.add("style", p.get("style"));
    }

    private static JsonObject counters(Multiset<CounterType> counters) {
        JsonObject o = new JsonObject();
        if (counters != null) {
            for (Multiset.Entry<CounterType> e : counters.entrySet()) {
                o.addProperty(e.getElement().toString(), e.getCount());
            }
        }
        return o;
    }

    JsonObject stackItem(StackItemView si, Selection sel) {
        knownStackItems.put(si.getId(), si);
        JsonObject o = new JsonObject();
        o.addProperty("id", si.getId());
        o.addProperty("text", si.getText());
        o.addProperty("sourceCardId", si.getSourceCard() == null ? null : si.getSourceCard().getId());
        if (si.getSourceCard() != null) {
            knownCards.put(si.getSourceCard().getId(), si.getSourceCard());
            o.add("sourceCard", card(si.getSourceCard(), sel));
        }
        o.addProperty("controllerId", si.getActivatingPlayer() == null ? null : si.getActivatingPlayer().getId());
        // what kind of item it is, as the engine knows it: a triggered ability, an activated one, or a spell
        o.addProperty("kind", si.isTrigger() ? "trigger" : si.isAbility() ? "ability" : "spell");
        o.addProperty("selectable", sel != null && sel.targets().contains(si));
        JsonArray targets = new JsonArray();
        if (si.getTargetCards() != null) {
            for (CardView c : si.getTargetCards()) {
                targets.add(ref(c));
            }
        }
        if (si.getTargetPlayers() != null) {
            for (PlayerView p : si.getTargetPlayers()) {
                targets.add(ref(p));
            }
        }
        o.add("targets", targets);
        return o;
    }

    JsonElement combat(CombatView combat) {
        if (combat == null) {
            return JsonNull.INSTANCE;
        }
        JsonArray attackers = new JsonArray();
        for (CardView a : combat.getAttackers()) {
            JsonObject o = new JsonObject();
            o.addProperty("attackerId", a.getId());
            GameEntityView def = combat.getDefender(a);
            o.add("defender", def == null ? JsonNull.INSTANCE : ref(def));
            JsonArray blockers = new JsonArray();
            // declared blocks; while blockers are still being chosen Forge keeps them as planned blocks, which the
            // table needs too (the block's link, Cancel Blocks, a second attacker clicked)
            var declared = combat.getBlockers(a);
            var shown = declared != null && !declared.isEmpty() ? declared : combat.getPlannedBlockers(a);
            if (shown != null) {
                for (CardView b : shown) {
                    blockers.add(b.getId());
                }
            }
            o.add("blockerIds", blockers);
            attackers.add(o);
        }
        return attackers;
    }

    /** A short reference to a game object: {"kind":"card","id":12,"name":"..."}. */
    JsonObject ref(Object obj) {
        JsonObject o = new JsonObject();
        if (obj instanceof CardView c) {
            knownCards.put(c.getId(), c);
            o.addProperty("kind", "card");
            o.addProperty("id", c.getId());
            o.addProperty("name", mayView.test(c) ? c.getCurrentState().getName() : "Hidden card");
            PlayerView controller = c.getController();
            if (controller != null) {
                o.addProperty("controllerId", controller.getId());   // who dealt it (four-player ranked counts damage and knockouts)
            }
        } else if (obj instanceof PlayerView p) {
            knownPlayers.put(p.getId(), p);
            o.addProperty("kind", "player");
            o.addProperty("id", p.getId());
            o.addProperty("name", p.getName());
        } else if (obj instanceof StackItemView si) {
            knownStackItems.put(si.getId(), si);
            o.addProperty("kind", "stack");
            o.addProperty("id", si.getId());
            o.addProperty("name", si.getText());
        } else if (obj instanceof SpellAbilityView sa) {
            o.addProperty("kind", "ability");
            o.addProperty("id", sa.getId());
            o.addProperty("name", sa.toString());
        } else if (obj instanceof TrackableObject t) {
            o.addProperty("kind", "object");
            o.addProperty("id", t.getId());
            o.addProperty("name", t.toString());
        } else {
            o.addProperty("kind", "value");
            o.addProperty("name", String.valueOf(obj));
        }
        return o;
    }

    /**
     * Converts a Forge GameEvent (all of them are Java records) into a JSON object, field by field,
     * so that the client can animate it. Cards and players become references; anything else becomes text.
     */
    JsonObject event(Object event) {
        JsonObject o = Messages.of("event");
        o.addProperty("kind", event.getClass().getSimpleName().replaceFirst("^GameEvent", ""));
        JsonObject data = new JsonObject();
        if (event.getClass().isRecord()) {
            for (RecordComponent rc : event.getClass().getRecordComponents()) {
                try {
                    Object v = rc.getAccessor().invoke(event);
                    data.add(rc.getName(), value(v, 0));
                } catch (ReflectiveOperationException | RuntimeException ignored) {
                    // skip fields we cannot read
                }
            }
        }
        o.add("data", data);
        return o;
    }

    private JsonElement value(Object v, int depth) {
        if (v == null) {
            return JsonNull.INSTANCE;
        }
        if (v instanceof Number n) {
            return new JsonPrimitive(n);
        }
        if (v instanceof Boolean b) {
            return new JsonPrimitive(b);
        }
        if (v instanceof String || v instanceof Enum<?>) {
            return new JsonPrimitive(v.toString());
        }
        if (v instanceof TrackableObject) {
            return ref(v);
        }
        if (depth < 2 && v instanceof Collection<?> col) {
            JsonArray arr = new JsonArray();
            int n = 0;
            for (Object item : col) {
                if (n++ > 50) {
                    break;
                }
                arr.add(value(item, depth + 1));
            }
            return arr;
        }
        if (depth < 2 && v instanceof Map<?, ?> map) {
            JsonArray arr = new JsonArray();
            for (Map.Entry<?, ?> e : map.entrySet()) {
                JsonObject pair = new JsonObject();
                pair.add("key", value(e.getKey(), depth + 1));
                pair.add("value", value(e.getValue(), depth + 1));
                arr.add(pair);
            }
            return arr;
        }
        return new JsonPrimitive(v.toString());
    }
}
