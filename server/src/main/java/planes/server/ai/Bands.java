package planes.server.ai;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;

import forge.ai.ComputerUtilCard;
import forge.game.card.Card;
import forge.game.combat.AttackingBand;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.player.Player;

/**
 * Blocks with a creature that has banding (Cooperation): its controller deals out the attacker's damage, all of it to one
 * blocker, so two of them kill a Juggernaut for the price of the smaller. Forge's AI deals the damage out like that, but
 * never blocks with several creatures because of it.
 */
final class Bands {

    private Bands() {
    }

    /** Adds idle creatures to the blocks where that kills the attacker and costs less than it is worth. */
    static void block(final Player p, final Combat combat) {
        final List<Card> idle = new ArrayList<>();
        boolean any = false;
        for (Card c : p.getCreaturesInPlay()) {
            if (!c.isTapped() && !combat.isAttacking(c)) {
                any |= c.hasKeyword(Keyword.BANDING);
                if (!combat.isBlocking(c)) {
                    idle.add(c);
                }
            }
        }
        if (!any || idle.isEmpty()) {
            return;
        }
        final List<Card> attackers = new ArrayList<>();
        combat.getAttackers().forEach(attackers::add);
        attackers.sort(Comparator.comparingInt(Bands::value).reversed());
        for (Card a : attackers) {
            final AttackingBand band = combat.getBandOfAttacker(a);
            if (band != null && band.getAttackers().size() > 1 || a.hasKeyword(Keyword.INDESTRUCTIBLE)) {
                continue;
            }
            final List<Card> on = new ArrayList<>();
            combat.getBlockers(a).forEach(on::add);
            if (on.size() == 1 && kills(on, a) && !dies(on.get(0), a)) {
                continue;
            }
            final List<Card> more = group(a, on, idle, combat);
            for (Card c : more) {
                combat.addBlocker(a, c);
                idle.remove(c);
            }
        }
    }

    /** The idle creatures to add to these blockers, or none: the fewest that kill the attacker, one with banding among them. */
    private static List<Card> group(final Card a, final List<Card> on, final List<Card> idle, final Combat combat) {
        final List<Card> able = new ArrayList<>();
        for (Card c : idle) {
            if (CombatUtil.canBlock(a, c, combat)) {
                able.add(c);
            }
        }
        able.sort(Comparator.comparingInt(Bands::value));
        final List<Card> more = new ArrayList<>();
        final List<Card> all = new ArrayList<>(on);
        if (on.stream().noneMatch(c -> c.hasKeyword(Keyword.BANDING))) {
            final Card bands = able.stream().filter(c -> c.hasKeyword(Keyword.BANDING)).findFirst().orElse(null);
            if (bands == null) {
                return List.of();
            }
            more.add(bands);
            all.add(bands);
        }
        // the cheapest takes the damage, unless one of them can take it and live
        for (int i = 0; i < 2; i++) {
            final boolean cheap = i == 1;
            final List<Card> with = new ArrayList<>(more);
            final List<Card> now = new ArrayList<>(all);
            if (cheap && !able.isEmpty() && !now.contains(able.get(0))) {
                with.add(able.get(0));
                now.add(able.get(0));
            }
            final List<Card> strong = new ArrayList<>(able);
            strong.sort(Comparator.comparingInt((Card c) -> c.getNetCombatDamage()).reversed());
            for (Card c : strong) {
                if (!kills(now, a) && !now.contains(c)) {
                    with.add(c);
                    now.add(c);
                }
            }
            if (!kills(now, a) || now.size() < 2) {
                continue;
            }
            final boolean free = now.stream().anyMatch(c -> !dies(c, a));
            final int price = free ? 0 : value(tank(now));
            if (free || cheap && price < value(a) || !cheap && able.stream().allMatch(c -> now.contains(c)) && price < value(a)) {
                return with;
            }
        }
        return List.of();
    }

    /** Forge finds a tapped attacker that doesn't untap by itself (Galvanic Juggernaut) worth next to nothing. */
    private static int value(final Card c) {
        return Math.max(ComputerUtilCard.evaluateCreature(c), 80 + 15 * c.getNetPower() + 10 * c.getNetToughness());
    }

    private static Card tank(final List<Card> blockers) {
        return blockers.stream().min(Comparator.comparingInt(Bands::value)).orElseThrow();
    }

    /** Whether these blockers kill the attacker, even if it strikes the one that takes its damage first. */
    private static boolean kills(final List<Card> blockers, final Card a) {
        final boolean first = a.hasKeyword(Keyword.FIRST_STRIKE) || a.hasKeyword(Keyword.DOUBLE_STRIKE);
        final Card tank = tank(blockers);
        int sum = 0;
        for (Card c : blockers) {
            if (first && c == tank && dies(c, a) && !c.hasKeyword(Keyword.FIRST_STRIKE) && !c.hasKeyword(Keyword.DOUBLE_STRIKE)
                    || !a.canBeDestroyed()) {
                continue;
            }
            sum += forge.ai.ComputerUtilCombat.predictDamageTo(a, c.getNetCombatDamage(), c, true)
                    * (c.hasKeyword(Keyword.DEATHTOUCH) && c.getNetCombatDamage() > 0 ? 100 : 1);
        }
        return sum >= a.getLethalDamage();
    }

    private static boolean dies(final Card c, final Card a) {
        return forge.ai.ComputerUtilCombat.getEnoughDamageToKill(c, a.getNetCombatDamage(), a, true) <= a.getNetCombatDamage();
    }
}
