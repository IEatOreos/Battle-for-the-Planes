package planes.server.ai;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

import forge.ai.ComputerUtilCombat;
import forge.game.card.Card;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.player.Player;

/** Damage sums for a whole attack, with the best blocks the defender has. */
public final class CombatMath {
    private CombatMath() { }

    /** The damage an attack with these creatures does to the player whatever they block with (tricks aside). */
    public static int sureDamage(final List<Card> attackers, final Player defender) {
        final List<Card> blockers = new ArrayList<>();
        for (Card c : defender.getCreaturesInPlay()) {
            if (!c.isTapped() && CombatUtil.canBlock(c)) {
                blockers.add(c);
            }
        }
        return leastDamage(attackers, blockers, defender);
    }

    /**
     * The least damage the defender can take from these attackers with these blockers: the most damage is stopped by a
     * matching that takes the hardest hitters first. A creature that can block several is counted that many times. The
     * extra blocker that menace asks for is not counted, so the sum is never too high for the attacker.
     */
    public static int leastDamage(final List<Card> attackers, final List<Card> blockers, final Player defender) {
        final List<Card> order = new ArrayList<>(attackers);
        final int[] hit = new int[order.size()];
        for (Card a : attackers) {
            order.set(attackers.indexOf(a), a);
        }
        order.sort((x, y) -> stopped(y, defender) - stopped(x, defender));
        final List<Card> slots = new ArrayList<>();
        for (Card b : blockers) {
            for (int i = 0; i <= Math.min(5, Math.max(0, b.canBlockAdditional())); i++) {
                slots.add(b);
            }
        }
        int total = 0;
        for (int i = 0; i < order.size(); i++) {
            hit[i] = damage(order.get(i), defender);
            total += hit[i];
        }
        final int[] usedBy = new int[slots.size()];
        Arrays.fill(usedBy, -1);
        for (int i = 0; i < order.size(); i++) {
            if (stopped(order.get(i), defender) > 0 && place(i, order, slots, usedBy, new boolean[slots.size()])) {
                total -= stopped(order.get(i), defender);
            }
        }
        // what tramples over: each blocker soaks up its toughness
        for (int s = 0; s < slots.size(); s++) {
            if (usedBy[s] >= 0 && order.get(usedBy[s]).hasKeyword(Keyword.TRAMPLE)) {
                total += Math.max(0, damage(order.get(usedBy[s]), defender) - toughestOf(slots));
            }
        }
        return total;
    }

    private static int toughestOf(final List<Card> blockers) {
        int soak = 0;
        for (Card b : blockers) {
            soak += Math.max(0, b.getNetToughness());
        }
        return soak; // they may all gang up on the trampler
    }

    private static int damage(final Card attacker, final Player defender) {
        return ComputerUtilCombat.damageIfUnblocked(attacker, defender, null, false);
    }

    private static int stopped(final Card attacker, final Player defender) {
        return damage(attacker, defender);
    }

    private static boolean place(final int attacker, final List<Card> order, final List<Card> slots, final int[] usedBy, final boolean[] seen) {
        for (int s = 0; s < slots.size(); s++) {
            if (seen[s] || !CombatUtil.canBlock(order.get(attacker), slots.get(s))) {
                continue;
            }
            seen[s] = true;
            if (usedBy[s] < 0 || place(usedBy[s], order, slots, usedBy, seen)) {
                usedBy[s] = attacker;
                return true;
            }
        }
        return false;
    }
}
