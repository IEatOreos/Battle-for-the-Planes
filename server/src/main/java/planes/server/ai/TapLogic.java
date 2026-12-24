package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCombat;
import forge.ai.ability.TapAi;
import forge.game.card.Card;
import forge.game.combat.CombatUtil;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * "Tap target creature" before the bot attacks: when the opponent's only creature that could block is what stands
 * between the bot's attack and a win, tap it (Amber Prison, Holy Justiciar, Ring of Gix, Sand Squid). Forge's tap logic
 * waited for other reasons and let the lethal attack go. Only for cards Forge flagged; otherwise Forge decides.
 */
public class TapLogic extends TapAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final Card host = sa.getHostCard();
        if (host != null && FreedCards.forgeFlagged(host) && sa.usesTargeting()
                && sa.getTargetRestrictions().getMaxTargets(host, sa) == 1) {
            final Card blocker = lastBlocker(ai, sa);
            if (blocker != null) {
                sa.resetTargets();
                sa.getTargets().add(blocker);
                if (DEBUG) {
                    System.out.println("[tap] " + host + " taps " + blocker + " for a lethal attack");
                }
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
        }
        return super.checkApiLogic(ai, sa);
    }

    /** The opponent's one untapped creature that could block, when with it tapped the bot's attackers are lethal. */
    static Card lastBlocker(final Player ai, final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        if (!ph.isPlayerTurn(ai) || ph.getPhase().isAfter(PhaseType.COMBAT_BEGIN) || !ai.getGame().getStack().isEmpty()) {
            return null;
        }
        for (Player opp : ai.getOpponents()) {
            if (!opp.canLoseLife() || opp.cantLoseForZeroOrLessLife() || opp.cantLose()) {
                continue;
            }
            Card only = null;
            int blockers = 0;
            for (Card c : opp.getCreaturesInPlay()) {
                if (CombatUtil.canBlock(c, true) && !c.isTapped()) {
                    blockers++;
                    only = c;
                }
            }
            if (blockers != 1 || !sa.canTarget(only)) {
                continue;
            }
            int damage = 0;
            for (Card a : ai.getCreaturesInPlay()) {
                if (a != sa.getHostCard() || sa.getPayCosts() == null || !sa.getPayCosts().hasTapCost()) {
                    if (CombatUtil.canAttack(a, opp) && !a.isSick()) {
                        damage += ComputerUtilCombat.damageIfUnblocked(a, opp, null, true);
                    }
                }
            }
            if (damage >= opp.getLife()) {
                return only;
            }
        }
        return null;
    }
}
