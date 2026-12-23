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

    private static final Map<Game, Choices> OF = Collections.synchronizedMap(new WeakHashMap<>());

    /** At most this many answers are offered per question. */
    private static final int OPTIONS = 14;

    private final int player;
    private final int turn;
    /** The card whose play is being weighed; its questions count whatever list it is on. */
    private final int focus;
    private final boolean recording;
    final Map<String, String> answers;
    final List<Question> asked = new ArrayList<>();
    private final Map<String, Integer> seen = new HashMap<>();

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
        OF.put(me.getGame(), c);
        return c;
    }

    /** What the bot has decided to answer for the rest of this turn of the real game. */
    static void plan(final Player ai, final int focus, final Map<String, String> answers) {
        if (answers == null || answers.isEmpty()) {
            OF.remove(ai.getGame());
        } else {
            OF.put(ai.getGame(), new Choices(ai, focus, answers, false));
        }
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
        final Choices c = OF.get(p.getGame());
        final Card h = host(sa);
        return c != null && c.player == p.getId() && h != null && (h.getId() == c.focus || FreedCards.careful(h));
    }

    /**
     * The answer to a question: the planned one, or the one given.
     *
     * @param counted false for a question asked again with the same meaning (what to sacrifice for a cost, also asked to
     *                see whether it can be paid)
     */
    static String ask(final Player p, final String kind, final SpellAbility sa, final String given,
                      final boolean counted, final Supplier<List<String>> options) {
        final Choices c = OF.get(p.getGame());
        if (c == null || !on(p, sa)) {
            return given;
        }
        if (!c.recording && c.turn != p.getGame().getPhaseHandler().getTurn()) {
            OF.remove(p.getGame());
            return given;
        }
        final String base = host(sa).getId() + "|" + kind;
        final String key = counted ? base + "|" + (c.seen.merge(base, 1, Integer::sum) - 1) : base;
        final String a = c.answers.get(key);
        if (c.recording && (counted || c.asked.stream().noneMatch(q -> q.key.equals(key)))) {
            final Set<String> all = new LinkedHashSet<>(options.get());
            all.remove(given);
            final List<String> list = new ArrayList<>(all);
            c.asked.add(new Question(key, a == null ? given : a, list.size() > OPTIONS ? list.subList(0, OPTIONS) : list,
                    p.getGame().getPhaseHandler().getTurn()));
        }
        return a == null ? given : a;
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
            return ComputerUtilCard.isUselessCreature(c.getController(), c) ? v / 4 : v;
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
        if (!lands.isEmpty() && !spells.isEmpty()) {
            for (List<Card> side : List.of(lands, spells)) {
                if (side.size() >= min) {
                    out.add(code(side.subList(0, Math.min(most, side.size()))));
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

    /** The cards of a coded group among these, or null when one is missing or the number is wrong. */
    static CardCollection cards(final CardCollectionView from, final String code, final int min, final int max) {
        final CardCollection out = new CardCollection();
        if (!"none".equals(code)) {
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
