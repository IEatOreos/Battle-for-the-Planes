package planes.server.ai;

import java.util.ArrayList;
import java.util.Collection;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.WeakHashMap;
import java.util.function.Supplier;

import forge.ai.ComputerUtilCard;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * The questions a "careful" card asks its player as it is paid for and resolves (which type, which number, which cards,
 * yes or no), and the answers. Forge's AI has a fixed or random answer for many of them: Void named 99, Convincing
 * Mirage always Island, Ransack put all five cards on the bottom. In a copy played out by {@link LongLook} the questions
 * are written down with the other answers they allow, and the copy is played again with each; the answers that did best
 * are the plan the real game then follows. A question goes by the card, its kind and how often the card asked it before.
 */
final class Choices {

    /** One question asked in a copy: the answer it got, and the ones it could have got. */
    record Question(String key, String given, List<String> options, int turn) { }

    /** For each game: what each player (by id) records or has planned. Two bots in one game have a plan each. */
    private static final Map<Game, Map<Integer, Choices>> OF = Collections.synchronizedMap(new WeakHashMap<>());

    private static Choices of(final Player p) {
        final Map<Integer, Choices> all = OF.get(p.getGame());
        return all == null ? null : all.get(p.getId());
    }

    private static Choices put(final Player p, final Choices c) {
        return OF.computeIfAbsent(p.getGame(), g -> new java.util.concurrent.ConcurrentHashMap<>()).put(p.getId(), c);
    }

    private static void remove(final Player p) {
        final Map<Integer, Choices> all = OF.get(p.getGame());
        if (all != null) {
            all.remove(p.getId());
        }
    }

    /** At most this many answers are offered per question. */
    private static final int OPTIONS = 14;

    private final int player;
    private final int turn;
    /** The card whose play is being weighed; its questions count whatever list it is on. */
    private final int focus;
    private final boolean recording;
    final Map<String, String> answers;
    final List<Question> asked = new ArrayList<>();
    /** Where else the questions are written down, or null. */
    List<Question> sink;
    private final Map<String, Integer> seen = new HashMap<>();
    /** How the next questions are answered unless the answers say otherwise ({@link LongLook.Use}): their number counts from here. */
    private Map<String, String> hints = Map.of();
    private final Map<String, Integer> hinted = new HashMap<>();
    /** The abilities whose last pick from a zone was "none". */
    private final Map<String, Integer> ended = new HashMap<>();
    /** Whether the play itself has been made: what comes after it the same turn is asked too ({@link FollowUp}). */
    private boolean made;
    /** What the play was aimed at, by id. */
    private Set<Integer> aimed = Set.of();

    /** Whether the attack in the plan was weighed against others, and is not just what Forge's logic did in the copy. */
    private boolean fought;

    static boolean fought(final Player p) {
        final Choices c = of(p);
        return after(p) && c.fought && !disturbed(p);
    }

    /** The plan this one took the place of the same turn. */
    private Choices before;
    /** Whether a card was played for this plan; else it is only what a permanent will be answered this turn. */
    private boolean play;
    /** How many spells the opponents had cast this turn when the plan was made. */
    private int casts;

    private Choices(final Player p, final int focus, final Map<String, String> answers, final boolean recording) {
        this.player = p.getId();
        this.turn = p.getGame().getPhaseHandler().getTurn();
        this.focus = focus;
        this.answers = answers;
        this.recording = recording;
    }

    /** Writes down the questions of this copy, answered as given where there is an answer. */
    static Choices record(final Player me, final int focus, final Map<String, String> answers) {
        final Choices c = new Choices(me, focus, answers, true);
        put(me, c);
        return c;
    }

    /** What the bot has decided to answer for the rest of this turn of the real game. */
    static void plan(final Player ai, final int focus, final SpellAbility sa, final Map<String, String> answers, final boolean fought) {
        if (answers == null) {
            remove(ai);
        } else {
            final Choices c = new Choices(ai, focus, answers, false);
            c.made(sa);
            c.play = sa != null;
            c.casts = casts(ai);
            c.fought = fought;
            final Choices was = put(ai, c);
            c.before = was != null && was.made && !was.recording && was.turn == c.turn ? was : null;
        }
    }

    private static int casts(final Player ai) {
        int n = 0;
        for (Player p : ai.getOpponents()) {
            n += p.getSpellsCastThisTurn();
        }
        return n;
    }

    /**
     * Whether an opponent has cast a spell since the plan was made: it may have countered the play, or killed an attacker.
     * The attack in the plan counts for nothing then.
     */
    static boolean disturbed(final Player p) {
        final Choices c = of(p);
        return c != null && !c.recording && casts(p) > c.casts;
    }

    /** The plan for the rest of this turn, or null. */
    static Choices standing(final Player p) {
        return after(p) ? of(p) : null;
    }

    /** The attack an earlier plan of this turn asks for goes on in the one that took its place, if that says nothing about it. */
    static void keepAttack(final Player p, final Choices was) {
        final Choices now = standing(p);
        if (was == null || was == now || now != null && now.answers.keySet().stream().anyMatch(k -> k.contains("|attack|"))) {
            return;
        }
        if (now == null) {
            put(p, was); // the later look had nothing to ask: the plan stands
            return;
        }
        final Map<String, String> all = new HashMap<>(now.answers);
        was.answers.forEach((k, a) -> {
            if (k.contains("|attack|")) {
                all.put(now.focus + k.substring(k.indexOf('|')), a);
            }
        });
        if (all.size() == now.answers.size()) {
            return;
        }
        final Choices c = new Choices(p, now.focus, all, false);
        c.made = true;
        c.fought = was.fought;
        c.casts = was.casts;
        c.aimed = was.aimed;
        c.before = now.before; // the plan of the card played, which knows what that was about
        put(p, c);
    }

    /** The play this was planned for is not made after all: what was planned before it goes on. */
    static void drop(final Player ai) {
        final Choices c = of(ai);
        if (c == null || c.before == null) {
            remove(ai);
        } else {
            put(ai, c.before);
        }
    }

    /** What the bot has decided to answer this card's questions this turn. */
    static Map<String, String> planned(final Player ai, final int focus) {
        final Choices c = of(ai);
        return c == null || c.recording || c.focus != focus || c.turn != ai.getGame().getPhaseHandler().getTurn() ? Map.of() : c.answers;
    }

    /** Whether the plan has something left to pay for in this phase: the next spell, or an ability to use. */
    static boolean pending(final Player p) {
        final Choices c = of(p);
        if (!after(p)) {
            return false;
        }
        final Card of = focus(p);
        final boolean there = of != null && of.isInPlay() && of.getController() == p; // else it is gone, and its ability too
        for (Map.Entry<String, String> e : c.answers.entrySet()) {
            final String key = e.getKey();
            final int n = key.lastIndexOf('|');
            if ((key.contains("|next " + p.getGame().getPhaseHandler().getPhase() + "|") || there && key.contains("|use|"))
                    && !"any".equals(e.getValue()) && !"none".equals(e.getValue())
                    && c.seen.getOrDefault(key.substring(0, n), 0) <= Integer.parseInt(key.substring(n + 1))) {
                return true;
            }
        }
        return false;
    }

    /** The play has been made, in this copy or in the real game. */
    void made(final SpellAbility sa) {
        made = true;
        aimed = new java.util.HashSet<>();
        for (SpellAbility s : Aim.parts(sa)) {
            for (forge.game.GameObject o : s.getTargets()) {
                if (o instanceof Card c) {
                    aimed.add(c.getId());
                }
            }
        }
    }

    /** Whether the player has made its play and is still in the same turn. */
    static boolean after(final Player p) {
        final Choices c = of(p);
        return c != null && c.made && c.player == p.getId() && c.turn == p.getGame().getPhaseHandler().getTurn();
    }

    static boolean recording(final Player p) {
        final Choices c = of(p);
        return c != null && c.recording;
    }

    /** The card whose play is weighed or planned, wherever it is now. */
    static Card focus(final Player p) {
        final Choices c = of(p);
        return c == null ? null : p.getGame().findById(c.focus);
    }

    /** Whether the play was aimed at this card, or is attached to it, or it is the card played. */
    static boolean touched(final Player p, final Card t) {
        // (or an earlier one this turn)
        for (Choices c = of(p); c != null; c = c.before) {
            if (!c.play && !c.recording) {
                continue;
            }
            for (Card a : t.getAttachedCards()) {
                if (a.getId() == c.focus) {
                    return true;
                }
            }
            if (c.aimed.contains(t.getId()) || t.getId() == c.focus) {
                return true;
            }
        }
        return false;
    }

    /** The same, or an instant without a target was played: it may be about any creature. */
    static boolean concerns(final Player p, final Card t) {
        for (Choices c = of(p); c != null; c = c.before) {
            final Card played = c.play && c.aimed.isEmpty() ? p.getGame().findById(c.focus) : null;
            if (played != null && !played.isInPlay()) {
                return true;
            }
        }
        return touched(p, t);
    }

    /** A question about the turn after the play, not asked by the card itself. Null in the real game if nothing is planned. */
    static String askFocus(final Player p, final String kind, final String given, final Supplier<List<String>> options) {
        final Choices c = of(p);
        if (c == null || !after(p)) {
            return null;
        }
        final String base = c.focus + "|" + kind;
        final String key = base + "|" + (c.seen.merge(base, 1, Integer::sum) - 1);
        final String a = c.answers.get(key);
        if (c.recording) {
            final Set<String> all = new LinkedHashSet<>(options.get());
            all.remove(given);
            c.asked.add(new Question(key, a == null ? given : a, new ArrayList<>(all), p.getGame().getPhaseHandler().getTurn()));
        } else if (a == null) {
            return null;
        }
        return a == null ? given : a;
    }

    /** The same for something decided once for the whole turn, however often it comes up. */
    static String askTurn(final Player p, final String kind, final String given, final String other) {
        final Choices c = of(p);
        if (c == null || !after(p)) {
            return given;
        }
        final String key = c.focus + "|" + kind;
        final String a = c.answers.getOrDefault(key, given);
        if (c.recording && c.asked.stream().noneMatch(q -> q.key.equals(key))) {
            c.asked.add(new Question(key, a, List.of(a.equals(given) ? other : given), p.getGame().getPhaseHandler().getTurn()));
        }
        return a;
    }

    static void forget(final Game g) {
        OF.remove(g);
    }

    private static Card host(final SpellAbility sa) {
        final Card c = sa == null ? null : sa.getHostCard();
        return c != null && c.isImmutable() && c.getEffectSource() != null ? c.getEffectSource() : c;
    }

    /** Whether questions of this ability are looked at for this player now. */
    static boolean on(final Player p, final SpellAbility sa) {
        final Choices c = of(p);
        final Card h = host(sa);
        return c != null && c.player == p.getId() && h != null && (h.getId() == c.focus || FreedCards.careful(h));
    }

    /**
     * The answer to a question: the planned one, or the one given.
     *
     * @param counted false for a question asked again with the same meaning (what to sacrifice for a cost, also asked to
     *                see whether it can be paid)
     */
    static String ask(final Player p, final String kind, final SpellAbility sa, final String forge,
                      final boolean counted, final Supplier<List<String>> options) {
        final Choices c = of(p);
        if (c == null || !on(p, sa)) {
            return forge;
        }
        String given = forge;
        if (!c.hints.isEmpty()) {
            final String asks = host(sa).getId() + "|" + kind;
            given = c.hints.getOrDefault(counted ? asks + "|" + (c.hinted.merge(asks, 1, Integer::sum) - 1) : asks, forge);
        }
        if (!c.recording && c.turn != p.getGame().getPhaseHandler().getTurn()) {
            remove(p);
            return given;
        }
        final String base = host(sa).getId() + "|" + kind;
        if (c.ended.getOrDefault(base, 0) == System.identityHashCode(sa)) {
            given = "none"; // enough of them: Forge asks for each of "any number" anew (Sink into Takenuma)
        }
        final String key = counted ? base + "|" + (c.seen.merge(base, 1, Integer::sum) - 1) : base;
        final String a = c.answers.get(key);
        if (c.recording && (counted || c.asked.stream().noneMatch(q -> q.key.equals(key)))) {
            final Set<String> all = new LinkedHashSet<>(options.get());
            all.add(given);
            all.remove(a == null ? given : a);
            final List<String> list = new ArrayList<>(all);
            c.asked.add(new Question(key, a == null ? given : a, list.size() > OPTIONS ? list.subList(0, OPTIONS) : list,
                    p.getGame().getPhaseHandler().getTurn()));
            if (c.sink != null) {
                c.sink.add(c.asked.get(c.asked.size() - 1));
            }
        }
        if (kind.equals("zone") && "none".equals(a == null ? given : a)) {
            c.ended.put(base, System.identityHashCode(sa));
        }
        return a == null ? given : a;
    }

    /** In a copy: what to answer to what comes next, found by trying an ability in a copy of that copy. */
    static void hint(final Player p, final Map<String, String> hints) {
        final Choices c = of(p);
        if (c != null) {
            c.hints = hints;
            c.hinted.clear();
        }
    }

    static boolean yes(final Player p, final String kind, final SpellAbility sa, final boolean given) {
        return "yes".equals(ask(p, kind, sa, given ? "yes" : "no", true, () -> List.of("yes", "no")));
    }

    static int number(final Player p, final String kind, final SpellAbility sa, final int given, final Collection<Integer> options) {
        final String a = ask(p, kind, sa, Integer.toString(given), true, () -> options.stream().map(String::valueOf).toList());
        try {
            final int n = Integer.parseInt(a);
            return options.contains(n) ? n : given;
        } catch (NumberFormatException ex) {
            return given;
        }
    }

    /** The numbers from min to max worth trying: all of a few, the low ones of many. */
    static List<Integer> range(final int min, final int max) {
        final List<Integer> out = new ArrayList<>();
        for (int n = min; n <= max && out.size() < 13; n++) {
            out.add(n);
        }
        if (max < 1000 && !out.contains(max)) {
            out.add(max);
        }
        return out;
    }

    // cards ---------------------------------------------------------------------------------------------------------

    /** What a card is worth to whoever has it on the battlefield, roughly. */
    static int worth(final Card c) {
        if (c.isCreature()) {
            final int v = ComputerUtilCard.evaluateCreature(c);
            return c.isInPlay() && LongLook.stuck(c) ? v / 10 : ComputerUtilCard.isUselessCreature(c.getController(), c) ? v / 4 : v;
        }
        return c.isLand() ? c.isTapped() ? 58 : 60 : 80 + 30 * c.getCMC();
    }

    /** What the cards coded so far are worth, by name. */
    private static final Map<String, Integer> WORTH = Collections.synchronizedMap(new HashMap<>());

    static String code(final GameEntity e) {
        if (e instanceof Card c) {
            WORTH.put(c.getName(), worth(c));
        }
        return e == null ? "none" : e instanceof Card c ? "c" + c.getId() + ":" + c.getName() : "p" + e.getId();
    }

    /** The entity with this code: the same one, or for a card one of the same name. */
    static <T extends GameEntity> T find(final Iterable<T> list, final String code) {
        for (T e : list) {
            if (code(e).equals(code)) {
                return e;
            }
        }
        final int at = code.indexOf(':');
        if (code.startsWith("c") && at > 0) {
            for (T e : list) {
                if (e instanceof Card c && c.getName().equals(code.substring(at + 1))) {
                    return e;
                }
            }
            // a plan made on cards the bot couldn't see (the top of a library): the card most like the one it had in mind
            final Integer worth = WORTH.get(code.substring(at + 1));
            T near = null;
            for (T e : list) {
                if (worth != null && e instanceof Card c && (near == null
                        || Math.abs(worth(c) - worth) < Math.abs(worth((Card) near) - worth))) {
                    near = e;
                }
            }
            return near;
        }
        return null;
    }

    /** Each of a few entities, one per name and controller, the ones worth most and least first. */
    static <T extends GameEntity> List<String> each(final Iterable<T> list, final boolean none) {
        final List<T> all = new ArrayList<>();
        final Set<String> names = new LinkedHashSet<>();
        for (T e : list) {
            final String n = e instanceof Card c ? c.getName() + "/" + (c.getController() == null ? "" : c.getController().getId())
                    + "/" + c.isTapped() + "/" + c.getNetPower() + "/" + c.getNetToughness() + "/" + c.getAttachedCards().size() : code(e);
            if (names.add(n)) {
                all.add(e);
            }
        }
        all.sort((a, b) -> Integer.compare(b instanceof Card c ? worth(c) : 10_000, a instanceof Card c ? worth(c) : 10_000));
        final List<String> out = new ArrayList<>();
        if (none) {
            out.add("none");
        }
        // from both ends, so that a long list keeps its best and its worst
        for (int i = 0, j = all.size() - 1; i <= j; i++, j--) {
            out.add(code(all.get(i)));
            if (i != j) {
                out.add(code(all.get(j)));
            }
        }
        return out;
    }

    static String code(final Iterable<Card> cards) {
        final List<String> ids = new ArrayList<>();
        for (Card c : cards) {
            ids.add(code(c));
        }
        Collections.sort(ids);
        return ids.isEmpty() ? "none" : String.join(";", ids);
    }

    /** A creature that can neither fight nor do anything else (under a Pacifism, an Ornithopter): a card is worth more. */
    private static boolean useless(final Card c) {
        return c.isCreature() && (LongLook.stuck(c) || LongLook.idle(c));
    }

    /** Groups of min to max of these cards: the worst few, the best few, one side's, and each single one if one is enough. */
    static List<String> groups(final CardCollectionView from, final int min, final int max, final Player p) {
        final List<Card> sorted = new ArrayList<>();
        from.forEach(sorted::add);
        sorted.sort((a, b) -> Integer.compare(worth(a), worth(b)));
        final int most = Math.min(max, sorted.size());
        final Set<String> out = new LinkedHashSet<>();
        if (min <= 0) {
            out.add("none");
        }
        if (most <= 1) {
            out.addAll(each(from, min <= 0));
            return new ArrayList<>(out);
        }
        final List<Card> own = sorted.stream().filter(c -> c.getController() == p).toList();
        final List<Card> theirs = sorted.stream().filter(c -> c.getController() != p).toList();
        if (!own.isEmpty() && !theirs.isEmpty()) {
            for (List<Card> side : List.of(theirs, own)) {
                if (side.size() >= min) {
                    out.add(code(side.subList(Math.max(0, side.size() - most), side.size())));
                    out.add(code(side.subList(0, Math.min(most, side.size()))));
                }
            }
        }
        // lands alone, spells alone: what a flooded hand, or one short of lands, would give up
        final List<Card> lands = sorted.stream().filter(Card::isLand).toList();
        final List<Card> spells = sorted.stream().filter(c -> !c.isLand()).toList();
        if (!lands.isEmpty() && !spells.isEmpty() && min <= 0 && max >= sorted.size()) {
            // as many as there are: said in words, for a library or a hand that holds other cards than this copy's
            out.add(ALL_LANDS);
            out.add(ALL_SPELLS);
        } else if (min <= 0 && max >= sorted.size() && sorted.stream().noneMatch(Card::isInPlay)) {
            out.add(lands.isEmpty() ? ALL_SPELLS : ALL_LANDS); // the same: the ten on top may be other ones
        } else if (!lands.isEmpty() && !spells.isEmpty()) {
            for (List<Card> side : List.of(lands, spells)) {
                if (side.size() >= min) {
                    out.add(code(side.subList(0, Math.min(most, side.size()))));
                }
            }
        }
        // of any number of its own permanents: those it has no use for, alone and with the lands beyond the sixth
        if (min <= 0 && own.size() > 1) {
            final List<Card> junk = new ArrayList<>(own.stream().filter(c -> c.isInPlay() && useless(c)).toList());
            if (!junk.isEmpty() && junk.size() <= most) {
                out.add(code(junk));
            }
            final List<Card> land = own.stream().filter(c -> c.isInPlay() && c.isLand()).toList();
            for (int i = 0; i < land.size() - 6 && junk.size() < most; i++) {
                junk.add(land.get(i));
                if (i == 1 || i == land.size() - 7) {
                    out.add(code(junk));
                }
            }
        }
        final List<Integer> counts = new ArrayList<>();
        for (int k = most; k >= Math.max(1, min); k--) {
            counts.add(k);
        }
        // every count of a few; of many, the ends and every other one between
        final int step = counts.size() > 8 ? 2 : 1;
        for (int i = 0; i < counts.size(); i += i == 0 ? 1 : step) {
            out.add(code(sorted.subList(0, counts.get(i))));
        }
        for (int i = 0; i < counts.size(); i += i == 0 ? 1 : step) {
            out.add(code(sorted.subList(sorted.size() - counts.get(i), sorted.size())));
        }
        return new ArrayList<>(out);
    }

    private static final String ALL_LANDS = "every land";
    private static final String ALL_SPELLS = "every spell";

    /** The cards of a coded group among these, or null when one is missing or the number is wrong. */
    static CardCollection cards(final CardCollectionView from, final String code, final int min, final int max) {
        final CardCollection out = new CardCollection();
        if (ALL_LANDS.equals(code) || ALL_SPELLS.equals(code)) {
            from.forEach(c -> {
                if (c.isLand() == ALL_LANDS.equals(code)) {
                    out.add(c);
                }
            });
        } else if (!"none".equals(code)) {
            final CardCollection left = new CardCollection(from);
            for (String one : code.split(";")) {
                final Card c = find(left, one);
                if (c == null) {
                    return null;
                }
                out.add(c);
                left.remove(c);
            }
        }
        return out.size() < Math.min(min, from.size()) || out.size() > max ? null : out;
    }

    /** The ways to order cards worth trying: the best first, the worst first, the lands first. */
    static final List<String> ORDERS = List.of("best", "worst", "lands");

    static CardCollection order(final CardCollectionView cards, final String how) {
        final List<Card> out = new ArrayList<>();
        cards.forEach(out::add);
        out.sort((a, b) -> switch (how) {
            case "worst" -> Integer.compare(worth(a), worth(b));
            case "lands" -> a.isLand() != b.isLand() ? a.isLand() ? -1 : 1 : Integer.compare(worth(b), worth(a));
            default -> Integer.compare(worth(b), worth(a));
        });
        return new CardCollection(out);
    }
}
