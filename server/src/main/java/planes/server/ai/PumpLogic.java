package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCombat;
import forge.ai.ability.PumpAi;
import forge.game.ability.AbilityUtils;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.combat.Combat;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostPart;
import forge.game.cost.CostPayLife;
import forge.game.cost.CostSacrifice;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * A pump that costs a land, a card, life or the creature itself (Akki Avalanchers, Narcissism, Pyric Salamander,
 * Wicked Reward). Forge's pump logic paid that for a few points of damage into an empty board. Such a pump is now
 * used only when it changes something: the last points of damage that win the game, or a fight it turns (the creature
 * survives, or kills the creature it fights). A pump that costs only mana stays with Forge's logic, and so do the cards
 * Forge never flagged (a sacrifice outlet it uses on a creature about to die keeps that play).
 */
public class PumpLogic extends PumpAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** Set while Forge's own logic decides, so that it weighs the costs its own way. */
    private static final ThreadLocal<Boolean> FORGE = new ThreadLocal<>();

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        final AiAbilityDecision breakthrough = BreakthroughLogic.decide(ai, sa);
        if (breakthrough != null) {
            return breakthrough;
        }
        if (!handles(sa)) {
            return super.canPlay(ai, sa);
        }
        FORGE.set(Boolean.TRUE);
        AiAbilityDecision forge;
        try {
            forge = super.canPlay(ai, sa);
        } finally {
            FORGE.remove();
        }
        if (forge.willingToPlay()) {
            final Card c = sa.usesTargeting() ? sa.getTargets().getFirstTargetedCard() : sa.getHostCard();
            if (c != null && worth(ai, sa, c)) {
                return forge;
            }
        }
        sa.resetTargets();
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        for (Card c : candidates(ai, sa)) {
            if (lethal(ai, sa, c)) {
                if (sa.usesTargeting()) {
                    sa.getTargets().add(c);
                }
                if (DEBUG) {
                    System.out.println("[pump] " + sa.getHostCard() + " gives " + c + " the last damage");
                }
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
        }
        return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (handles(sa) && FORGE.get() == null) {
            return true; // canPlay checked that the pump wins something
        }
        return super.willPayCosts(payer, sa, cost, source);
    }

    /** A pump that adds power or toughness to the bot's own creature, paid with more than mana. */
    static boolean handles(final SpellAbility sa) {
        if (sa.getHostCard() == null || !FreedCards.forgeFlagged(sa.getHostCard())) {
            return false;
        }
        if (sa.hasParam("IsCurse") || sa.hasParam("AILogic") || !sa.hasParam("NumAtt") && !sa.hasParam("NumDef")) {
            return false;
        }
        if (amount(sa, "NumAtt") < 0 || amount(sa, "NumDef") < 0 || amount(sa, "NumAtt") + amount(sa, "NumDef") <= 0) {
            return false;
        }
        if (sa.usesTargeting() && (sa.getTargetRestrictions().getMaxTargets(sa.getHostCard(), sa) != 1
                || sa.getTargetRestrictions().canTgtPlayer())) {
            return false;
        }
        if (!sa.usesTargeting() && sa.hasParam("Defined") && !"Self".equals(sa.getParam("Defined"))) {
            return false;
        }
        if (sa.hasParam("AtEOT")) {
            return true;
        }
        final Cost cost = sa.getPayCosts();
        if (cost == null) {
            return false;
        }
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice || part instanceof CostDiscard || part instanceof CostPayLife) {
                return true;
            }
        }
        return false;
    }

    private static int amount(final SpellAbility sa, final String param) {
        if (!sa.hasParam(param)) {
            return 0;
        }
        try {
            return AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParam(param).replace("+", ""), sa);
        } catch (RuntimeException ex) {
            return 0;
        }
    }

    private static List<Card> candidates(final Player ai, final SpellAbility sa) {
        final List<Card> out = new ArrayList<>();
        if (!sa.usesTargeting()) {
            out.add(sa.getHostCard());
            return out;
        }
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            if (c.isCreature() && sa.canTarget(c)) {
                out.add(c);
            }
        }
        return out;
    }

    /** The pump on this creature wins the game now or turns its fight. */
    static boolean worth(final Player ai, final SpellAbility sa, final Card c) {
        if (lethal(ai, sa, c)) {
            return true;
        }
        if (sa.hasParam("AtEOT") || !c.getController().equals(ai)) {
            return false; // it loses the creature anyway, or it pumps the opponent's
        }
        final Combat combat = ai.getGame().getCombat();
        if (combat == null || !ai.getGame().getPhaseHandler().is(PhaseType.COMBAT_DECLARE_BLOCKERS)) {
            return false;
        }
        final int att = amount(sa, "NumAtt");
        final int def = amount(sa, "NumDef");
        final List<Card> foes;
        int taken;
        if (combat.isAttacking(c)) {
            foes = combat.getBlockers(c);
            taken = foes.isEmpty() ? 0 : ComputerUtilCombat.totalDamageOfBlockers(c, foes);
        } else if (combat.isBlocking(c)) {
            foes = combat.getAttackersBlockedBy(c);
            taken = 0;
            for (Card a : foes) {
                taken += ComputerUtilCombat.predictDamageTo(c, a.getNetCombatDamage(), a, true);
            }
        } else {
            return false;
        }
        if (foes.isEmpty()) {
            return false;
        }
        final int toughness = c.getNetToughness() - c.getDamage();
        final boolean survives = taken < toughness;
        final boolean survivesPumped = taken < toughness + def;
        boolean kills = false;
        boolean killsPumped = false;
        if (foes.size() == 1) {
            final Card foe = foes.get(0);
            final int need = ComputerUtilCombat.getEnoughDamageToKill(foe, c.getNetCombatDamage() + att, c, true);
            kills = c.getNetCombatDamage() >= need;
            killsPumped = c.getNetCombatDamage() + att >= need;
        }
        return !survives && survivesPumped || !kills && killsPumped && survivesPumped;
    }

    /** The pumped creature is unblocked and its extra power is the last damage the defending player can take. */
    static boolean lethal(final Player ai, final SpellAbility sa, final Card c) {
        final Combat combat = ai.getGame().getCombat();
        if (combat == null || !ai.getGame().getPhaseHandler().is(PhaseType.COMBAT_DECLARE_BLOCKERS)
                || !combat.isAttacking(c) || !combat.isUnblocked(c) || !c.getController().equals(ai)) {
            return false;
        }
        final Player opp = combat.getDefenderPlayerByAttacker(c);
        if (opp == null || !opp.canLoseLife() || opp.cantLoseForZeroOrLessLife() || opp.cantLose()) {
            return false;
        }
        int total = 0;
        final CardCollection attackers = combat.getAttackersOf(opp);
        for (Card a : attackers) {
            if (combat.isUnblocked(a)) {
                total += ComputerUtilCombat.damageIfUnblocked(a, opp, combat, true);
            }
        }
        final int att = amount(sa, "NumAtt");
        final int pumped = total - ComputerUtilCombat.damageIfUnblocked(c, opp, combat, true)
                + ComputerUtilCombat.predictDamageTo(opp, c.getNetCombatDamage() + att, c, true);
        return total < opp.getLife() && pumped >= opp.getLife();
    }
}
