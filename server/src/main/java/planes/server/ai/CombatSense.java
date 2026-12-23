package planes.server.ai;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import forge.ai.ComputerUtilCombat;
import forge.game.GameEntity;
import forge.game.card.Card;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.player.Player;

/**
 * The two combat decisions that end games ({@link PlaySense#SURE_KILL} and {@link PlaySense#LAST_STAND}): attack with
 * enough when no block can stop it, and block enough when the blocks Forge chose mean death. Everything else about
 * combat stays Forge's choice.
 */
final class CombatSense {
    private CombatSense() { }

    /** Adds attackers to a declared attack until it kills a player whatever they block with. True if it changed anything. */
    static boolean sureKill(final Player me, final Combat combat) {
        for (Player opp : me.getOpponents()) {
            if (!opp.isInGame() || !opp.canLoseLife() || opp.cantLoseForZeroOrLessLife()) {
                continue;
            }
            final List<Card> sent = new ArrayList<>();
            final Map<Card, GameEntity> before = new HashMap<>();
            for (Card c : combat.getAttackers()) {
                before.put(c, combat.getDefenderByAttacker(c));
                if (combat.getDefenderByAttacker(c) == opp) {
                    sent.add(c);
                }
            }
            final int life = opp.getLife();
            if (CombatMath.sureDamage(sent, opp) >= life) {
                return false;
            }
            final List<Card> more = new ArrayList<>();
            for (Card c : me.getCreaturesInPlay()) {
                if (!sent.contains(c) && !c.isTapped() && CombatUtil.canAttack(c, opp)
                        && CombatUtil.getAttackCost(me.getGame(), c, opp) == null) {
                    more.add(c);
                }
            }
            final List<Card> all = new ArrayList<>(sent);
            all.addAll(more);
            if (more.isEmpty() || CombatMath.sureDamage(all, opp) < life) {
                continue;
            }
            for (Card c : more) {
                combat.removeFromCombat(c); // it was attacking a planeswalker or another player
                combat.addAttacker(c, opp);
            }
            if (CombatUtil.validateAttackers(combat)) {
                return true;
            }
            combat.clearAttackers();
            before.forEach((c, where) -> combat.addAttacker(c, where));
        }
        return false;
    }

    /** Blocks that keep the player alive, if the declared ones don't and such blocks exist. True if it changed anything. */
    static boolean lastStand(final Player me, final Combat combat) {
        final List<Card> attackers = new ArrayList<>(combat.getAttackersOf(me));
        if (attackers.isEmpty() || !me.canLoseLife() || me.cantLoseForZeroOrLessLife()) {
            return false;
        }
        final int left = ComputerUtilCombat.lifeThatWouldRemain(me, combat);
        if (left >= 1) {
            return false;
        }
        final List<Card[]> before = new ArrayList<>();
        final List<Card> mine = new ArrayList<>();
        for (Card b : combat.getAllBlockers()) {
            if (b.getController() == me) {
                mine.add(b);
                for (Card a : combat.getAttackersBlockedBy(b)) {
                    before.add(new Card[] {a, b});
                }
            }
        }
        mine.forEach(combat::undoBlockingAssignment);
        final List<Card> able = new ArrayList<>();
        for (Card c : me.getCreaturesInPlay()) {
            if (!c.isTapped() && CombatUtil.canBlock(c, combat)) {
                able.add(c);
            }
        }
        CombatMath.bestBlocks(attackers, able, me).forEach((blocker, attacker) -> {
            if (CombatUtil.canBlock(attacker, blocker, combat)) {
                combat.addBlocker(attacker, blocker);
            }
        });
        // creatures the plan has no use for go back to the block they had
        for (Card[] pair : before) {
            if (!combat.isBlocking(pair[1]) && CombatUtil.canBlock(pair[0], pair[1], combat)) {
                combat.addBlocker(pair[0], pair[1]);
            }
        }
        if (ComputerUtilCombat.lifeThatWouldRemain(me, combat) >= 1 && CombatUtil.validateBlocks(combat, me) == null) {
            return true;
        }
        for (Card b : able) {
            combat.undoBlockingAssignment(b);
        }
        for (Card[] pair : before) {
            combat.addBlocker(pair[0], pair[1]);
        }
        return false;
    }
}
