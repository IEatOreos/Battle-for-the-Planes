package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.card.ColorSet;
import forge.card.MagicColor;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardLists;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * What a player answers to a careful card of an opponent's: the answer that is best for that player. Forge named the color
 * that suits the caster (Selective Obliteration), stopped flipping one flip before the win (Game of Chaos), and put all it
 * has into one pile (Whims of the Fates), and the bot counted on it. {@link Ransom} has the copies ask here too.
 */
final class Foe {

    private Foe() {
    }

    /** Whether the spell asks the other player something that is answered here. */
    static boolean asked(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.MultiplePiles || s.getApi() == ApiType.Repeat && s.hasParam("RepeatOptionalDecider")
                    || s.getAdditionalAbility("RepeatSubAbility") != null && spares(s.getAdditionalAbility("RepeatSubAbility"))) {
                return true;
            }
        }
        return false;
    }

    /** Whether the color each player names is the one that spares what is theirs. */
    static boolean spares(final SpellAbility sa) {
        return sa.getApi() == ApiType.ChooseColor && sa.getHostCard().getOracleText().contains("the color its controller chose");
    }

    /** The color of the most that this player would lose otherwise, or null if it has nothing of one color. */
    static ColorSet spared(final Player p) {
        ColorSet best = null;
        int most = 0;
        for (final byte color : MagicColor.WUBRG) {
            int sum = 0;
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                sum += c.getColor().getColor() == color ? Choices.worth(c) : 0;
            }
            if (sum > most) {
                most = sum;
                best = ColorSet.fromMask(color);
            }
        }
        return best;
    }

    /**
     * One of the piles a player divides its permanents into when chance takes one of them: each holds as good a share of
     * everything as the others. {@code pool} is what is left for this pile and the ones after it.
     */
    static CardCollectionView pile(final Player p, final SpellAbility sa, final CardCollectionView pool) {
        final int piles = AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParam("Piles"), sa);
        final List<Card> all = new ArrayList<>();
        CardLists.getValidCards(p.getCardsIn(ZoneType.Battlefield), sa.getParamOrDefault("ValidCards", "Card"),
                sa.getActivatingPlayer(), sa.getHostCard(), sa).forEach(all::add);
        all.sort((a, b) -> a.isLand() != b.isLand() ? a.isLand() ? 1 : -1 : a.isTapped() != b.isTapped() ? a.isTapped() ? 1 : -1
                : Integer.compare(Choices.worth(b), Choices.worth(a)));
        final List<CardCollection> out = new ArrayList<>();
        for (int i = 0; i < piles; i++) {
            out.add(new CardCollection());
        }
        for (int i = 0; i < all.size(); i++) {
            // the best, the next, the third; and back again
            final int k = i % (2 * piles);
            out.get(k < piles ? k : 2 * piles - 1 - k).add(all.get(i));
        }
        for (CardCollection pile : out) {
            if (!pile.isEmpty() && pool.containsAll(pile)) {
                return pile;
            }
        }
        return new CardCollection();
    }

    /** Whether the player flips once more for twice as much (Game of Chaos): if that wins it more games than to stop here. */
    static boolean flipsAgain(final Player p, final SpellAbility sa) {
        final Player other = p.getWeakestOpponent();
        return other != null && goesOn(p.getLife(), other.getLife(),
                Math.max(1, AbilityUtils.calculateAmount(sa.getHostCard(), "NumLife", sa)), lead(p) - lead(other), 6);
    }

    private static boolean goesOn(final int mine, final int theirs, final int stake, final int lead, final int depth) {
        return flip(mine, theirs, stake, lead, depth) > chance(mine, theirs, lead) + 0.02;
    }

    /** How likely it wins if the coin is flipped now, whoever wins the flip deciding about the next one. */
    private static double flip(final int mine, final int theirs, final int stake, final int lead, final int depth) {
        final double win = theirs <= stake ? 1 : depth > 0 && goesOn(mine + stake, theirs - stake, stake * 2, lead, depth - 1)
                ? flip(mine + stake, theirs - stake, stake * 2, lead, depth - 1) : chance(mine + stake, theirs - stake, lead);
        final double lose = mine <= stake ? 0 : 1 - (depth > 0 && goesOn(theirs + stake, mine - stake, stake * 2, -lead, depth - 1)
                ? flip(theirs + stake, mine - stake, stake * 2, -lead, depth - 1) : chance(theirs + stake, mine - stake, -lead));
        return (win + lose) / 2;
    }

    /** A guess at who wins from here: life, and what is on the table. */
    private static double chance(final int mine, final int theirs, final int lead) {
        return 1 / (1 + Math.exp(-(mine - theirs + 3.0 * lead) / 12));
    }

    /** What the player's creatures can deal in a turn. */
    private static int lead(final Player p) {
        return p.getCreaturesInPlay().stream().mapToInt(c -> Math.max(0, c.getNetCombatDamage())).sum();
    }
}
