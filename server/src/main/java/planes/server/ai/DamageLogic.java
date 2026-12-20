package planes.server.ai;

import java.util.Collections;
import java.util.Map;
import java.util.WeakHashMap;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilMana;
import forge.ai.ability.DamageDealAi;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.cost.Cost;
import forge.game.cost.CostPart;
import forge.game.cost.CostSacrifice;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * Damage that finishes the opponent. Forge's damage logic refuses most sacrifice costs and never counts the damage
 * "equal to the sacrificed creature's power" (Bloodshot Cyclops, Airdrop Condor, Final Strike) or an artifact's mana
 * value (Bosh, Iron Golem) before paying, so it passed up a win it held. When one target and the damage the bot can
 * deal now is lethal to an opponent, it now aims at that opponent and pays whatever the cost is: winning is worth it.
 * Everything else stays with Forge's logic.
 */
public class DamageLogic extends DamageDealAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** Abilities aimed at a win right now, so their costs are paid. */
    private static final Map<SpellAbility, Boolean> LETHAL = Collections.synchronizedMap(new WeakHashMap<>());

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        LETHAL.remove(sa);
        final Player opp = lethalTarget(ai, sa);
        if (opp == null) {
            return super.canPlay(ai, sa);
        }
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        sa.resetTargets();
        sa.getTargets().add(opp);
        LETHAL.put(sa, Boolean.TRUE);
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        return LETHAL.containsKey(sa) || super.willPayCosts(payer, sa, cost, source);
    }

    @Override
    public AiAbilityDecision chkDrawbackWithSubs(final Player ai, final forge.game.spellability.AbilitySub ab) {
        // "and 3 damage to itself" (Psionic Entity) doesn't matter once the game is won
        final AiAbilityDecision forge = super.chkDrawbackWithSubs(ai, ab);
        final SpellAbility root = ab.getRootAbility();
        if (forge.willingToPlay() || root == null || !LETHAL.containsKey(root)) {
            return forge;
        }
        for (SpellAbility sub = ab; sub != null; sub = sub.getSubAbility()) {
            if (sub.usesTargeting()) {
                return forge; // a target Forge's logic has to choose
            }
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    /** An opponent this ability can finish now (and X set to do it), or null. */
    static Player lethalTarget(final Player ai, final SpellAbility sa) {
        if (!sa.usesTargeting() || !sa.getTargetRestrictions().canTgtPlayer() || sa.isDividedAsYouChoose()
                || sa.hasParam("TargetsAtRandom") || sa.hasParam("DamageSource") || sa.hasParam("ConditionDefined")
                || sa.hasParam("ConditionCheckSVar") || sa.hasParam("UnlessCost")
                || sa.hasParam("TargetMin") && !"1".equals(sa.getParam("TargetMin"))) {
            return null;
        }
        final Card source = sa.getHostCard();
        final String num = sa.getParamOrDefault("NumDmg", "0");
        final String svar = num.matches("\\d+") ? "" : sa.getSVar(num);
        int dmg;
        Integer x = null;
        if (num.matches("\\d+")) {
            dmg = Integer.parseInt(num);
        } else if ("Count$xPaid".equals(svar)) {
            x = ComputerUtilMana.determineLeftoverMana(sa, ai, false);
            dmg = x;
        } else if (svar.startsWith("Sacrificed$CardPower") || svar.startsWith("Sacrificed$CardManaCost")) {
            final Card sac = predictedSacrifice(ai, sa);
            if (sac == null) {
                return null;
            }
            dmg = svar.contains("Power") ? sac.getNetPower() : sac.getCMC();
            final int slash = svar.indexOf('/');
            if (slash > 0) {
                dmg = forge.game.ability.AbilityUtils.doXMath(dmg, svar.substring(slash + 1), sa.getHostCard(), sa); // HalfDown...
            }
        } else {
            return null;
        }
        if (DEBUG) {
            System.out.println("[damage] " + source + " can deal " + dmg);
        }
        if (dmg <= 0) {
            return null;
        }
        for (Player opp : ai.getOpponents()) {
            if (!sa.canTarget(opp) || !opp.canLoseLife() || opp.cantLoseForZeroOrLessLife() || opp.cantLose()) {
                continue;
            }
            if (ComputerUtilCombat.predictDamageTo(opp, dmg, source, false) >= opp.getLife()) {
                if (x != null) {
                    // the least X that still finishes them
                    int need = x;
                    while (need > 1 && ComputerUtilCombat.predictDamageTo(opp, need - 1, source, false) >= opp.getLife()) {
                        need--;
                    }
                    sa.setXManaCostPaid(need);
                }
                if (DEBUG) {
                    System.out.println("[damage] " + source + " finishes " + opp + " with " + dmg);
                }
                return opp;
            }
        }
        return null;
    }

    /** The card the bot will give up for the cost, as it pays it. */
    private static Card predictedSacrifice(final Player ai, final SpellAbility sa) {
        final Cost cost = sa.getPayCosts();
        if (cost == null) {
            return null;
        }
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    return sa.getHostCard();
                }
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(ai, sac.getType(), sa, null, false, 1, null);
                return chosen == null || chosen.size() != 1 ? null : chosen.getFirst();
            }
        }
        return null;
    }
}
