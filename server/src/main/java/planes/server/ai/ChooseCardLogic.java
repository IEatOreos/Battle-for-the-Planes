package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.ability.ChooseCardAi;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/** Forge's ChooseCardAi, plus Goblin War Cry and Eunuchs' Intrigues ({@link BreakthroughLogic}). */
public class ChooseCardLogic extends ChooseCardAi {

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        // before the AILogic check: Forge's BestBlocker logic only answers which card to choose
        final AiAbilityDecision d = BreakthroughLogic.decide(ai, sa);
        if (d != null && (sa.getRestrictions() == null || sa.getRestrictions().canPlay(sa.getHostCard(), sa))) {
            return d;
        }
        return super.canPlay(ai, sa);
    }
}
