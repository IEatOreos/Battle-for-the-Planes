package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ability.TargetOnlyAi;
import forge.game.card.Card;
import forge.game.cost.Cost;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;

/**
 * Forge's TargetOnlyAi ("choose target ...", then a sub ability acts on it), plus the exchanges written that way:
 * "exchange control of target land you control and target land an opponent controls" (Political Trickery, Vedalken
 * Plotter, Legerdemain, Shrewd Negotiation, Puca's Mischief, Spawnbroker, Daring Thief, Gauntlets of Chaos). Both
 * targets are chosen together by {@link ExchangeLogic}; everything else stays with Forge.
 */
public class TargetOnlyLogic extends TargetOnlyAi {

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final AbilitySub exchange = ExchangeLogic.exchangeAfter(sa);
        if (exchange == null) {
            return super.checkApiLogic(ai, sa);
        }
        if (!ExchangeLogic.goodTiming(ai, sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.AnotherTime);
        }
        return ExchangeLogic.plan(ai, sa, exchange, ExchangeLogic.threshold(sa, false), false);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        final AbilitySub exchange = ExchangeLogic.exchangeAfter(sa);
        if (ChooseSourceLogic.DEBUG) {
            System.err.println("[TargetOnlyLogic] trigger " + sa.getHostCard() + " exchange=" + (exchange != null) + " mandatory=" + mandatory);
        }
        if (exchange == null) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        return ExchangeLogic.plan(ai, sa, exchange, ExchangeLogic.WORTH_A_TRIGGER, mandatory);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        final AbilitySub exchange = ExchangeLogic.exchangeAfter(sa);
        if (exchange == null) {
            return super.chkDrawback(ai, sa);
        }
        return ExchangeLogic.plan(ai, sa, exchange, Integer.MIN_VALUE, true);
    }

    /** After the exchange, the card's own follow-up (Gauntlets of Chaos destroying the Auras on them) goes with it. */
    @Override
    public AiAbilityDecision chkDrawbackWithSubs(final Player ai, final AbilitySub ab) {
        if (ab.getApi() == forge.game.ability.ApiType.ExchangeControl && ab.getParent() != null
                && ExchangeLogic.exchangeAfter(ab.getParent()) == ab) {
            return forge.ai.SpellApiToAi.Converter.get(ab).chkDrawback(ai, ab);
        }
        return super.chkDrawbackWithSubs(ai, ab);
    }

    @Override
    protected boolean checkPhaseRestrictions(final Player ai, final SpellAbility sa, final forge.game.phase.PhaseHandler ph) {
        return ExchangeLogic.exchangeAfter(sa) != null || super.checkPhaseRestrictions(ai, sa, ph);
    }

    /** Gauntlets of Chaos sacrifices itself: the trade's threshold already counts that. */
    @Override
    protected boolean willPayCosts(final Player ai, final SpellAbility sa, final Cost cost, final Card source) {
        if (ExchangeLogic.exchangeAfter(sa) != null && ExchangeLogic.paysSelfSacrifice(cost, source)) {
            return true;
        }
        return super.willPayCosts(ai, sa, cost, source);
    }
}
