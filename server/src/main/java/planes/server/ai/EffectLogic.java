package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ability.EffectAi;
import forge.game.ability.ApiType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * Forge's EffectAi, plus the targeted shield that follows a "source of your choice" (Healing Grace's "prevent the next
 * 3 damage to any target", Harm's Way's "redirect it to any target"). EffectAi has no logic for a targeted effect
 * after another one, so it refused the whole card; {@link ChooseSourceLogic} aims that shield, and this accepts it.
 */
public class EffectLogic extends EffectAi {

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final AiAbilityDecision d = BreakthroughLogic.decide(ai, sa);
        return d != null ? d : super.checkApiLogic(ai, sa);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        if (sa.usesTargeting() && afterSourceChoice(sa)) {
            if (sa.isTargetNumberValid() && !sa.getTargets().isEmpty()) {
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
            final ChooseSourceLogic.Threat t = ChooseSourceLogic.bestThreat(ai, sa.getRootAbility());
            if (t != null && ChooseSourceLogic.aimShield(ai, sa.getRootAbility(), t) && sa.isTargetNumberValid()) {
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
        }
        return super.chkDrawback(ai, sa);
    }

    private static boolean afterSourceChoice(final SpellAbility sa) {
        for (SpellAbility s = sa.getRootAbility(); s != null && s != sa; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.ChooseSource) {
                return true;
            }
        }
        return false;
    }
}
