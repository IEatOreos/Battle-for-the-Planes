package planes.server.ai;

import java.util.Locale;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilMana;
import forge.ai.ability.ControlGainAi;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CounterEnumType;
import forge.game.cost.Cost;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostRemoveCounter;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * "Gain control of target creature with mana value X" and the like (Entrancing Melody, Dominate, Simic Manipulator),
 * and steals with a sacrifice (Ritual of the Machine) or a condition on the target (Welcome to the Fold). Forge looked
 * for targets before X was chosen, so with X still 0 only a 0-cost creature qualified, and it refused the sacrifice.
 * Here the bot picks the best permanent it can pay X for, sets X to just that, and gives up a creature only for one
 * worth more. Instants wait for the opponent's end step, so the stolen creature can attack next turn.
 */
public class StealLogic extends ControlGainAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    record Steal(Card target, int x, int value) { }

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        if (!handles(sa)) {
            return super.canPlay(ai, sa);
        }
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        final forge.game.phase.PhaseHandler ph = ai.getGame().getPhaseHandler();
        final boolean ownMain = ph.isPlayerTurn(ai) && ph.getPhase().isMain() && ai.getGame().getStack().isEmpty();
        if (!ExchangeLogic.goodTiming(ai, sa) && !(sa.isActivatedAbility() && ownMain)) {
            return new AiAbilityDecision(0, AiPlayDecision.AnotherTime);
        }
        final Steal best = best(ai, sa);
        final int given = given(ai, sa, best);
        if (DEBUG) {
            System.out.println("[steal] " + sa.getHostCard() + " -> " + best + " gives up " + given);
        }
        if (best == null || given == Integer.MAX_VALUE || best.value() <= given + 40) {
            sa.resetTargets();
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        if (best.x() >= 0) {
            sa.setXManaCostPaid(best.x());
        }
        sa.resetTargets();
        sa.getTargets().add(best.target());
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (handles(sa)) {
            return true; // canPlay weighed the cost against the steal
        }
        return super.willPayCosts(payer, sa, cost, source);
    }

    static boolean handles(final SpellAbility sa) {
        if (!sa.usesTargeting() || sa.hasParam("Defined") || sa.hasParam("AllValid") || sa.hasParam("NewController")
                || sa.hasParam("UnlessCost") || sa.getTargetRestrictions().canTgtPlayer()) {
            return false;
        }
        return xKind(sa) != null || sacrificesOther(sa.getPayCosts()) || sa.hasParam("ConditionCheckSVar");
    }

    /** What X limits: "cmcEQX", "cmcLEX", "powerLEX", or null when X plays no part. */
    private static String xKind(final SpellAbility sa) {
        final String valid = sa.getParamOrDefault("ValidTgts", "");
        if (!"Count$xPaid".equals(sa.getSVar("X"))) {
            return null;
        }
        for (String k : new String[] { "cmcEQX", "cmcLEX", "powerLEX" }) {
            if (valid.contains(k)) {
                return k;
            }
        }
        return null;
    }

    private static int maxX(final Player ai, final SpellAbility sa) {
        int max = ComputerUtilMana.determineLeftoverMana(sa, ai, false);
        final Cost cost = sa.getPayCosts();
        if (cost != null) {
            for (CostPart part : cost.getCostParts()) {
                if (part instanceof CostRemoveCounter rc && "X".equals(rc.getAmount())) {
                    max = Math.min(max, sa.getHostCard().getCounters(CounterEnumType.P1P1)); // Simic Manipulator
                }
            }
        }
        return max;
    }

    static Steal best(final Player ai, final SpellAbility sa) {
        final String kind = xKind(sa);
        final int maxX = kind == null ? -1 : maxX(ai, sa);
        final boolean min1 = sa.getPayCosts() != null && sa.getPayCosts().toString().contains("X") && sa.getPayCosts().getCostMana() != null
                && sa.getPayCosts().getCostMana().getXMin() > 0;
        final Integer oldX = sa.getXManaCostPaid();
        Steal best = null;
        try {
            for (Player opp : ai.getOpponents()) {
                for (Card c : opp.getCardsIn(ZoneType.Battlefield)) {
                    if (!c.canBeControlledBy(ai) || ComputerUtilCard.isCardRemAIDeck(c) || c.hasSVar("EndOfTurnLeavePlay")) {
                        continue;
                    }
                    int x = -1;
                    if (kind != null) {
                        x = kind.startsWith("power") ? Math.max(0, c.getNetPower()) : c.getCMC();
                        if (min1) {
                            x = Math.max(1, x);
                        }
                        if (x > maxX) {
                            continue;
                        }
                        sa.setXManaCostPaid(x);
                    }
                    if (!sa.canTarget(c) || !conditionHolds(sa, c)) {
                        continue;
                    }
                    final int v = ExchangeLogic.value(c);
                    if (best == null || v > best.value() || v == best.value() && x < best.x()) {
                        best = new Steal(c, x, v);
                    }
                }
            }
        } finally {
            sa.setXManaCostPaid(oldX);
        }
        return best;
    }

    /** "If its toughness is 2 or less" (Welcome to the Fold) and the like: checked against this target. */
    private static boolean conditionHolds(final SpellAbility sa, final Card c) {
        if (!sa.hasParam("ConditionCheckSVar")) {
            return true;
        }
        sa.resetTargets();
        sa.getTargets().add(c);
        try {
            return sa.metConditions();
        } catch (RuntimeException ex) {
            return false;
        } finally {
            sa.resetTargets();
        }
    }

    /** What the cost gives up beyond mana, in the same units as the steal; MAX_VALUE: a cost the bot won't pay. */
    private static int given(final Player ai, final SpellAbility sa, final Steal steal) {
        final Cost cost = sa.getPayCosts();
        if (cost == null) {
            return 0;
        }
        int given = 0;
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostPartMana || part instanceof CostTap) {
                continue;
            }
            if (part instanceof CostSacrifice sac && !sac.payCostFromSource()) {
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(ai, sac.getType(), sa, null, false, 1, null);
                if (chosen == null || chosen.isEmpty()) {
                    return Integer.MAX_VALUE;
                }
                for (Card c : chosen) {
                    given += ExchangeLogic.value(c);
                }
                continue;
            }
            if (part instanceof CostRemoveCounter) {
                given += steal == null ? 0 : 30 * Math.max(0, steal.x()); // each +1/+1 counter Simic Manipulator loses
                continue;
            }
            return Integer.MAX_VALUE;
        }
        return given;
    }

    private static boolean sacrificesOther(final Cost cost) {
        if (cost == null) {
            return false;
        }
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice sac && !sac.payCostFromSource()
                    && sac.getType().toLowerCase(Locale.ROOT).contains("creature")) {
                return true;
            }
        }
        return false;
    }
}
