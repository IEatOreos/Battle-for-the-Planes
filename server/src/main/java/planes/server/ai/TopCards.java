package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Random;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Spells that do nothing but look at the top of the bot's own library, and shuffle it or put it in another order (Visions,
 * Spy Network). In the look ahead's copies a library dealt anew is on average as good before as after, and which card comes
 * next in a copy is luck: what the look is worth is reckoned here instead, from what the bot knows, the cards still in its
 * library, by playing the next draws out on paper. Such a spell is for mana the bot has no other use for, and has no better
 * use to wait for. The same goes for one that replaces itself and takes the worst cards out of the library (Foresight).
 */
final class TopCards {

    /** The draws that count. */
    private static final int TURNS = 5;
    private static final int SAMPLES = 80;
    /** What a point of mana in play for a turn is worth on the look ahead's scale. */
    private static final int POINTS = 4;
    /** With fewer cards than this in its library the bot gives none of them away. */
    private static final int ENOUGH = 12;

    private TopCards() {
    }

    private static SpellAbility part(final SpellAbility sa, final ApiType api) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == api) {
                return s;
            }
        }
        return null;
    }

    /** Whether the spell does nothing else. */
    static boolean looks(final SpellAbility sa) {
        if (sa == null || !sa.isSpell() || sa.getHostCard().isPermanent()) {
            return false;
        }
        if (thins(sa)) {
            return true;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() != ApiType.PeekAndReveal && s.getApi() != ApiType.LookAt && s.getApi() != ApiType.TargetOnly
                    && s.getApi() != ApiType.RearrangeTopOfLibrary && !(s.getApi() == ApiType.Shuffle && s.hasParam("Optional"))) {
                return false;
            }
        }
        return part(sa, ApiType.RearrangeTopOfLibrary) != null || part(sa, ApiType.Shuffle) != null;
    }

    /** Exiles cards of the bot's own library and draws one the turn after. */
    private static boolean thins(final SpellAbility sa) {
        final SpellAbility draw = sa.getSubAbility();
        return sa.getApi() == ApiType.ChangeZone && !sa.usesTargeting() && sa.hasParam("Mandatory") && "Library".equals(sa.getParam("Origin"))
                && "Exile".equals(sa.getParam("Destination")) && "Card".equals(sa.getParam("ChangeType"))
                && draw != null && draw.getSubAbility() == null && draw.getApi() == ApiType.DelayedTrigger
                && sa.getHostCard().getSVar(draw.getParamOrDefault("Execute", "")).startsWith("DB$ Draw | Defined$ You");
    }

    /** What a cantrip that takes the n cards of least use out of the library is worth. */
    private static int thinned(final SpellAbility sa, final Player ai) {
        final int n = number(sa, "ChangeNum");
        final List<Card> library = new ArrayList<>();
        ai.getCardsIn(ZoneType.Library).forEach(library::add);
        if (library.size() - n < ENOUGH) {
            return -1;
        }
        library.sort((a, b) -> Integer.compare(LongLook.use(a, ai), LongLook.use(b, ai)));
        final Hand hand = new Hand(ai);
        final List<Integer> all = costs(ai);
        final List<Integer> left = new ArrayList<>(library.subList(n, library.size()).stream().map(TopCards::cost).toList());
        final Random r = new Random(ai.getGame().getPhaseHandler().getTurn());
        double sum = 0;
        for (int i = 0; i < SAMPLES * 2; i++) {
            Collections.shuffle(all, r);
            Collections.shuffle(left, r);
            sum += hand.with(left.get(left.size() - 1)).play(left) - hand.play(all);
        }
        return (int) Math.round(sum / (SAMPLES * 2) * POINTS);
    }

    /** What the look is worth now, on average over the orders the library may be in; negative if it isn't the moment. */
    static int gain(final SpellAbility sa, final Player ai) {
        if (thins(sa)) {
            return busy(sa, ai) ? -1 : thinned(sa, ai);
        }
        final SpellAbility order = part(sa, ApiType.RearrangeTopOfLibrary);
        if (order == null && !sa.getTargets().contains(ai) || busy(sa, ai)) {
            return -1;
        }
        final int seen = number(order == null ? part(sa, ApiType.PeekAndReveal) : order, order == null ? "PeekAmount" : "NumCards");
        final Hand hand = new Hand(ai);
        final List<Integer> all = costs(ai);
        final Random r = new Random(ai.getGame().getPhaseHandler().getTurn());
        final double[] as = new double[SAMPLES];
        double usual = 0;
        double best = 0;
        for (int i = 0; i < SAMPLES; i++) {
            Collections.shuffle(all, r);
            as[i] = hand.play(all);
            usual += as[i] / SAMPLES;
            if (order != null) {
                final List<Integer> next = new ArrayList<>(all.subList(0, Math.min(TURNS + 1, all.size())));
                best += best(hand, next, Math.min(seen, next.size()), 0) / SAMPLES;
            }
        }
        if (order == null) {
            for (double a : as) {
                best += Math.max(a, usual) / SAMPLES;
            }
        }
        return (int) Math.round((best - usual) * POINTS);
    }

    /** Whether the mana is wanted for another card in hand this turn. */
    private static boolean busy(final SpellAbility sa, final Player ai) {
        int mana = 0;
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            mana += !c.isTapped() && !c.getManaAbilities().isEmpty() ? 1 : 0;
        }
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            mana += c.isLand() && ai.getLandsPlayedThisTurn() == 0 && ai.getGame().getPhaseHandler().isPlayerTurn(ai) ? 1 : 0;
            if (mana > 0 && c.isLand()) {
                break;
            }
        }
        final int cost = sa.getHostCard().getCMC();
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (c != sa.getHostCard() && !c.isLand() && c.getCMC() <= mana && c.getCMC() + cost > mana) {
                return true;
            }
        }
        return false;
    }

    private static int number(final SpellAbility sa, final String what) {
        return sa == null ? 0 : forge.game.ability.AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParamOrDefault(what, "1"), sa);
    }

    /** The bot has looked at the top cards of its library: whether a shuffled one is better than drawing these. */
    static boolean shuffle(final SpellAbility sa, final Player ai) {
        final int seen = number(part(sa.getRootAbility(), ApiType.PeekAndReveal), "PeekAmount");
        final Hand hand = new Hand(ai);
        final List<Integer> top = new ArrayList<>();
        for (Card c : ai.getTopXCardsFromLibrary(seen)) {
            top.add(cost(c));
        }
        final double here = hand.play(top);
        final List<Integer> all = costs(ai);
        final Random r = new Random(ai.getGame().getPhaseHandler().getTurn());
        double usual = 0;
        for (int i = 0; i < SAMPLES; i++) {
            Collections.shuffle(all, r);
            usual += hand.play(all.subList(0, Math.min(seen, all.size()))) / SAMPLES;
        }
        return here < usual;
    }

    /** These cards from the top of the bot's library in the order it draws them best, the first to draw at the front. */
    static CardCollection order(final Iterable<Card> cards, final Player ai) {
        final List<Card> all = new ArrayList<>();
        cards.forEach(all::add);
        // of two that cost the same the better one first
        all.sort((a, b) -> Integer.compare(Choices.worth(b), Choices.worth(a)));
        final Hand hand = new Hand(ai);
        final List<Integer> costs = new ArrayList<>(all.stream().map(TopCards::cost).toList());
        best(hand, costs, Math.min(5, costs.size()), 0);
        final CardCollection out = new CardCollection();
        for (int c : costs) {
            for (Card k : all) {
                if (cost(k) == c && !out.contains(k)) {
                    out.add(k);
                    break;
                }
            }
        }
        return out;
    }

    private static final int LAND = -1;

    private static int cost(final Card c) {
        return c.isLand() ? LAND : c.getCMC();
    }

    private static List<Integer> costs(final Player p) {
        final List<Integer> out = new ArrayList<>();
        p.getCardsIn(ZoneType.Library).forEach(c -> out.add(cost(c)));
        // what the bot knows is which cards, not their order
        Collections.sort(out);
        return out;
    }

    /** The best order of the first n of these draws from the one at {@code from} on; leaves them in it. */
    private static double best(final Hand hand, final List<Integer> next, final int n, final int from) {
        if (from >= n - 1) {
            return hand.play(next);
        }
        double best = -1;
        List<Integer> as = null;
        final List<Integer> tried = new ArrayList<>();
        for (int i = from; i < n; i++) {
            if (tried.contains(next.get(i))) {
                continue;
            }
            tried.add(next.get(i));
            final List<Integer> with = new ArrayList<>(next);
            with.add(from, with.remove(i));
            final double v = best(hand, with, n, from + 1);
            if (v > best) {
                best = v;
                as = with;
            }
        }
        for (int i = 0; i < next.size(); i++) {
            next.set(i, as.get(i));
        }
        return best;
    }

    /** The bot's lands and hand as the next turns begin. */
    private static final class Hand {
        private final int lands;
        private final List<Integer> cards = new ArrayList<>();
        private int spare;

        Hand(final Player p) {
            int n = 0;
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                n += c.isLand() ? 1 : 0;
            }
            lands = n;
            for (Card c : p.getCardsIn(ZoneType.Hand)) {
                if (c.isLand()) {
                    spare++;
                } else if (!FreedCards.careful(c)) {
                    cards.add(c.getCMC());
                }
            }
        }

        /** The same hand with one card more. */
        Hand with(final int cost) {
            return new Hand(this, cost);
        }

        private Hand(final Hand h, final int cost) {
            lands = h.lands;
            spare = h.spare + (cost == LAND ? 1 : 0);
            cards.addAll(h.cards);
            if (cost != LAND) {
                cards.add(cost);
            }
        }

        /** The mana that comes into play over the next turns with these draws, each point counted for every turn it is there. */
        double play(final List<Integer> draws) {
            final List<Integer> held = new ArrayList<>(cards);
            int drops = spare;
            int land = lands;
            double sum = 0;
            for (int turn = 0; turn < TURNS; turn++) {
                if (turn < draws.size()) {
                    if (draws.get(turn) == LAND) {
                        drops++;
                    } else {
                        held.add(draws.get(turn));
                    }
                }
                if (drops > 0) {
                    drops--;
                    land++;
                }
                int mana = land;
                while (true) {
                    int most = -1;
                    for (int c : held) {
                        most = c <= mana ? Math.max(most, c) : most;
                    }
                    if (most < 0) {
                        break;
                    }
                    held.remove(Integer.valueOf(most));
                    mana -= most;
                    sum += (most + 0.5) * (TURNS - turn);
                }
            }
            return sum;
        }
    }
}
