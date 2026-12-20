package planes.server.ai;

import java.util.List;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ability.ControlExchangeAi;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.cost.Cost;
import forge.game.cost.CostSacrifice;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Bot logic for "exchange control of two permanents" (ApiType ExchangeControl): Role Reversal, Shifting Loyalties,
 * Legerdemain, Political Trickery, Avarice Totem, Djinn of Infinite Deceits, Vedalken Plotter, Spawnbroker...
 *
 * Forge's logic only handled the plainest form (one target, the other fixed), compared everything as if it were a
 * creature, and never used the cards that name the bot's own permanent in a separate "choose target" step first. This
 * finds the best trade, its permanent for the opponent's, among every pair the card allows (shared type, lower mana
 * value or power...), and makes it when it gains enough: a card spent on it must win clearly, a free trigger only
 * needs to come out ahead.
 */
public class ExchangeLogic extends ControlExchangeAi {

    /** A trade: what the bot gives, what it gets, and what it gains by it. */
    record Swap(Card mine, Card theirs, int gain) { }

    /** A card spent on a trade must win about this much (a 2/2 for a 4/4). */
    static final int WORTH_A_CARD = 100;
    /** A free trigger only has to come out ahead. */
    static final int WORTH_A_TRIGGER = 40;

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        if (sa instanceof AbilitySub || !ownForm(sa)) {
            return super.checkApiLogic(ai, sa);
        }
        if (!goodTiming(ai, sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.AnotherTime);
        }
        return plan(ai, sa, sa, threshold(sa, false), false);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        final boolean realSub = sa instanceof AbilitySub sub && sub.getParent() != null;
        if (realSub || !ownForm(sa)) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        return plan(ai, sa, sa, WORTH_A_TRIGGER, mandatory);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        if ("ParentTarget".equals(sa.getParam("Defined")) && sa instanceof AbilitySub sub
                && sub.getParent() != null && sub.getParent().getApi() == ApiType.TargetOnly) {
            // the "choose target ... you control" step before this one (TargetOnlyLogic) planned both targets
            if (sa.usesTargeting() && sa.isTargetNumberValid() && !sa.getTargets().isEmpty()) {
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
            return plan(ai, sub.getParent(), sa, Integer.MIN_VALUE, true);
        }
        return super.chkDrawback(ai, sa);
    }

    /** Forms this logic handles: two targets on one ability, or this card and one target. */
    static boolean ownForm(final SpellAbility sa) {
        if (!sa.usesTargeting()) {
            return false;
        }
        if (sa.getMinTargets() >= 2) {
            return true;
        }
        return "Self".equals(sa.getParam("Defined"));
    }

    /** A spell or a paid ability must gain a card's worth; Avarice Totem can be bought back, so it must gain more. */
    static int threshold(final SpellAbility sa, final boolean trigger) {
        if (trigger) {
            return WORTH_A_TRIGGER;
        }
        if ("Self".equals(sa.getParam("Defined")) && !sa.isTrigger()) {
            return WORTH_A_CARD * 3 / 2;
        }
        if (sa.getPayCosts() != null && sa.getPayCosts().hasSpecificCostType(CostSacrifice.class)) {
            return WORTH_A_CARD * 3 / 2; // Gauntlets of Chaos goes as well
        }
        return WORTH_A_CARD;
    }

    /**
     * Sorceries are left to Forge's main-phase timing. Instants and abilities wait for the opponent's end step: the
     * creature taken is then ready to attack on the bot's turn, and the opponent has the least time to answer.
     */
    static boolean goodTiming(final Player ai, final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        final Card host = sa.getHostCard();
        if (sa.isSpell() && !host.isInstant() && !sa.withFlash(host, ai)) {
            return true;
        }
        if (sa.getRestrictions() != null && sa.getRestrictions().isSorcerySpeed()) {
            return true;
        }
        return ph.is(PhaseType.END_OF_TURN) && ph.isPlayerNextTurn(ai);
    }

    /**
     * Finds the best trade and aims {@code first} (the bot's permanent, or both targets when it is the same ability)
     * and {@code second} (the opponent's) at it, when it gains at least {@code min} (any trade when mandatory).
     */
    static AiAbilityDecision plan(final Player ai, final SpellAbility first, final SpellAbility second, final int min,
            final boolean mandatory) {
        final Swap best = bestSwap(ai, first, second);
        if (ChooseSourceLogic.DEBUG) {
            System.err.println("[ExchangeLogic] " + first.getHostCard() + " best=" + best + " min=" + min + " mandatory=" + mandatory);
        }
        if (best == null) {
            return new AiAbilityDecision(0, AiPlayDecision.TargetingFailed);
        }
        if (best.gain() < min && !mandatory) {
            clear(first, second);
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        aim(first, second, best);
        return new AiAbilityDecision(best.gain() >= min ? 100 : 50,
                best.gain() >= min ? AiPlayDecision.WillPlay : AiPlayDecision.MandatoryPlay);
    }

    static Swap bestSwap(final Player ai, final SpellAbility first, final SpellAbility second) {
        first.setActivatingPlayer(ai);
        second.setActivatingPlayer(ai);
        final boolean fixedMine = first == second && "Self".equals(first.getParam("Defined"));
        final List<Card> mine = fixedMine
                ? List.of(first.getHostCard())
                // never the card itself: Puca's Mischief or Daring Thief would then work for the opponent
                : ai.getCardsIn(ZoneType.Battlefield).stream()
                        .filter(c -> c != first.getHostCard() && canTarget(first, c)).toList();
        Swap best = null;
        try {
            for (Card m : mine) {
                first.resetTargets();
                if (!fixedMine) {
                    first.getTargets().add(m);
                }
                if (second != first) {
                    second.resetTargets();
                }
                for (Player opp : ai.getOpponents()) {
                    for (Card t : opp.getCardsIn(ZoneType.Battlefield)) {
                        if (t == m || ComputerUtilCard.isCardRemAIDeck(t) || !canTarget(second, t)) {
                            continue;
                        }
                        final int gain = value(t) - value(m);
                        if (best == null || gain > best.gain()) {
                            best = new Swap(m, t, gain);
                        }
                    }
                }
            }
        } finally {
            clear(first, second);
        }
        return best;
    }

    private static boolean canTarget(final SpellAbility sa, final Card c) {
        try {
            return sa.canTarget(c);
        } catch (RuntimeException ex) {
            return false;
        }
    }

    private static void clear(final SpellAbility first, final SpellAbility second) {
        first.resetTargets();
        second.resetTargets();
    }

    private static void aim(final SpellAbility first, final SpellAbility second, final Swap s) {
        clear(first, second);
        if (!(first == second && "Self".equals(first.getParam("Defined")))) {
            first.getTargets().add(s.mine());
        }
        second.getTargets().add(s.theirs());
    }

    /**
     * What a permanent is worth to whoever controls it: a creature by Forge's creature rating, a land by what it does
     * beyond mana, anything else by its mana value.
     */
    static int value(final Card c) {
        if (c.isCreature()) {
            return ComputerUtilCard.evaluateCreature(c);
        }
        if (c.isLand()) {
            int v = c.isBasicLand() ? 50 : 70;
            for (SpellAbility a : c.getSpellAbilities()) {
                if (a.isActivatedAbility() && !a.isManaAbility()) {
                    v += 60; // Mishra's Factory, Kessig Wolf Run...
                }
            }
            return v;
        }
        if (c.isPlaneswalker()) {
            return 100 + 30 * c.getCMC() + 10 * c.getCurrentLoyalty();
        }
        return 60 + 30 * c.getCMC();
    }

    /**
     * Aims an exchange trigger before Forge checks that it can be aimed. Forge counts the candidates of each target
     * step on its own, and a step whose candidates depend on the target before it (Puca's Mischief's "with an equal
     * or lesser mana value", Spawnbroker's "with power less than or equal") then has none, so the trigger was dropped
     * without being considered. With the first target chosen, the count is right; the trigger's own logic decides.
     */
    static void preAim(final Player ai, final SpellAbility trigger) {
        SpellAbility sa = trigger instanceof forge.game.trigger.WrappedAbility w ? w.getWrappedAbility() : trigger;
        if (sa == null || sa.getApi() != ApiType.TargetOnly) {
            return;
        }
        final AbilitySub exchange = exchangeAfter(sa);
        if (exchange == null || !exchange.hasParam("TargetsWithRelatedProperty")) {
            return;
        }
        final Swap best = bestSwap(ai, sa, exchange);
        if (best != null) {
            aim(sa, exchange, best);
        }
    }

    /** Used by the "choose target" step before an exchange: whether that step belongs to an exchange we plan. */
    static AbilitySub exchangeAfter(final SpellAbility sa) {
        final AbilitySub sub = sa.getSubAbility();
        if (sub != null && sub.getApi() == ApiType.ExchangeControl && "ParentTarget".equals(sub.getParam("Defined"))
                && sub.usesTargeting()) {
            return sub;
        }
        return null;
    }

    /** Whether a sacrifice or other non-mana cost is one this logic accounts for (Gauntlets of Chaos sacrifices itself). */
    static boolean paysSelfSacrifice(final Cost cost, final Card host) {
        if (cost == null) {
            return false;
        }
        for (forge.game.cost.CostPart p : cost.getCostParts()) {
            if (p instanceof CostSacrifice cs && cs.payCostFromSource()) {
                return true;
            }
        }
        return false;
    }
}
