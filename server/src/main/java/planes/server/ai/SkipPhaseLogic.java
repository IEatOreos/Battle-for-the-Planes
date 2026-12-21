package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ability.SkipPhaseAi;
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * "Target player skips all combat phases of their next turn" (False Peace, Empty City Ruse): only when the opponent's
 * creatures could hit hard next turn. Forge's logic cast it at the first chance, against an empty board. Only for cards
 * Forge flagged; other skipped phases are Forge's to decide.
 */
public class SkipPhaseLogic extends SkipPhaseAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        final Card host = sa.getHostCard();
        if (host != null && FreedCards.forgeFlagged(host) && "BeginCombat".equals(sa.getParam("Phase"))) {
            final AiAbilityDecision d = super.canPlay(ai, sa);
            if (!d.willingToPlay()) {
                return d;
            }
            for (Object t : sa.getTargets()) {
                if (!(t instanceof Player) || !((Player) t).isOpponentOf(ai)) {
                    return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
                }
                final int hit = threat((Player) t);
                if (DEBUG) {
                    System.out.println("[skip] " + host + ": the opponent could attack for " + hit);
                }
                if (hit < ai.getLife() && hit < THREAT) {
                    return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
                }
            }
            return d;
        }
        return super.canPlay(ai, sa);
    }

    /** Worth a card to stop: a lethal attack, or at least this much damage. */
    private static final int THREAT = 6;

    /** What the opponent's creatures could attack for next turn. */
    private static int threat(final Player opp) {
        int sum = 0;
        for (Card c : opp.getCreaturesInPlay()) {
            if (!c.hasKeyword(Keyword.DEFENDER)) {
                sum += Math.max(0, c.getNetCombatDamage());
            }
        }
        return sum;
    }
}
