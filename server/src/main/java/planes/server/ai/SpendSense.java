package planes.server.ai;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

import forge.ai.AiController;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilMana;
import forge.ai.simulation.ComboAssembly;
import forge.ai.simulation.ComboGuard;
import forge.ai.simulation.ComboPlan;
import forge.ai.simulation.LoopRunner;
import forge.game.GameActionUtil;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.TargetRestrictions;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/** A permanent to cast with mana that would go unused (see {@link PlaySense#SPEND_MANA}). */
final class SpendSense {
    private SpendSense() { }

    static SpellAbility choose(final Player me, final AiController ai) {
        final List<Card> cards = new ArrayList<>(me.getCardsIn(ZoneType.Hand));
        for (Card c : me.getCardsIn(ZoneType.Command)) {
            if (c.isCommander()) {
                cards.add(c);
            }
        }
        final int held = cheapestInstant(me);
        final int mana = ComputerUtilMana.getAvailableManaEstimate(me);
        SpellAbility best = null;
        int bestCost = -1;
        for (Card c : cards) {
            if (c.isLand() || !c.isPermanent() || c.isInstant() || c.hasKeyword(Keyword.FLASH)) {
                continue;
            }
            for (SpellAbility sa : withAdditionalCosts(c, me)) {
                if (c.getCMC() <= bestCost || sa.getPayCosts().getTotalMana().countX() > 0) {
                    continue;
                }
                sa.setActivatingPlayer(me);
                final boolean removal = sa.getApi() == ApiType.Attach && "Curse".equals(c.getSVar("AttachAILogic"));
                if (!removal && held > 0 && price(sa, c, me) + held > mana) {
                    continue;
                }
                if (!ComputerUtilMana.canPayManaCost(sa, me, 0, false) || keptBack(sa, me, ai) || !LoopGuard.approved(sa, me, ai)
                        || sa.usesTargeting() && !sa.isTargetNumberValid()
                        || ComboGuard.problem(me, sa, null, ai.deckPlan(me).combos) != null) { // Forge's veto on wasteful plays
                    continue;
                }
                best = sa;
                bestCost = c.getCMC();
            }
        }
        return best;
    }

    /**
     * The ways to cast the card, each with the whole price: "as an additional cost, sacrifice a creature or pay {2}" is
     * not part of the spell itself, and one cast without it would come cheaper than the rules allow.
     */
    private static List<SpellAbility> withAdditionalCosts(final Card c, final Player me) {
        final List<SpellAbility> ways = new ArrayList<>();
        for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
            if (sa.isSpell()) {
                sa.setActivatingPlayer(me);
                ways.addAll(GameActionUtil.getAdditionalCostSpell(sa));
            }
        }
        return ways;
    }

    /** What the cast takes from the mana: the printed value or more, with the tax on a commander cast before. */
    private static int price(final SpellAbility sa, final Card c, final Player me) {
        return Math.max(c.getCMC(), ComputerUtilMana.calculateManaCost(sa.getPayCosts(), sa, me, true, 0, false).getConvertedManaCost());
    }

    /** The mana for the cheapest instant that is worth keeping mana for, 0 if there is none. */
    private static int cheapestInstant(final Player me) {
        int held = 0;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if ((c.isInstant() || c.hasKeyword(Keyword.FLASH)) && c.getCMC() > 0 && (held == 0 || c.getCMC() < held)) {
                held = c.getCMC();
            }
        }
        return held;
    }

    /** Cards Forge keeps out of its own choice before it even judges them: combo pieces, cascade, cards for the lookahead alone. */
    private static boolean keptBack(final SpellAbility sa, final Player me, final AiController ai) {
        final Card c = sa.getHostCard();
        final ComboPlan combos = ai.deckPlan(me).combos;
        return c.hasKeyword(Keyword.CASCADE) || FreedCards.forgeFlagged(c) || ai.isFlatMcOnlyPlay(sa) || combos.holdsForKill(sa)
                || combos.wastesFodder(sa) || ComboAssembly.deadOnArrival(me, sa) || LoopRunner.held(me, sa);
    }

    /** What a creature with a removal effect may wait for a target: until the player's next turn but one. */
    private static final int WAIT = 4;

    /**
     * A creature Forge holds because its enters effect has nothing to aim at (see {@link PlaySense#SPEND_BODY}). Only when
     * the effect simply does nothing then; one that would have to hit an own permanent keeps the card in hand.
     *
     * @param since by card id, the turn a card was first held for this reason
     */
    static SpellAbility body(final Player me, final AiController ai, final Map<Integer, Integer> since) {
        final int held = cheapestInstant(me);
        final int mana = ComputerUtilMana.getAvailableManaEstimate(me);
        final int turn = me.getGame().getPhaseHandler().getTurn();
        final boolean danger = ComputerUtil.aiLifeInDanger(me, true, 0);
        SpellAbility best = null;
        int bestCost = -1;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if (!c.isCreature() || c.hasKeyword(Keyword.FLASH) || c.getNetPower() < 2 || c.getNetToughness() < 1
                    || c.getType().isLegendary() && me.isCardInPlay(c.getName()) || c.hasStartOfKeyword("AlternateAdditionalCost")) {
                continue;
            }
            for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
                if (!sa.isSpell() || !sa.isBasicSpell() || c.getCMC() <= bestCost || sa.getPayCosts().getTotalMana().countX() > 0) {
                    continue;
                }
                sa.setActivatingPlayer(me);
                if (!ComputerUtilMana.canPayManaCost(sa, me, 0, false) || keptBack(sa, me, ai)
                        || ai.canPlaySa(sa) != AiPlayDecision.BadEtbEffects) {
                    continue;
                }
                final int first = since.merge(c.getId(), turn, Math::min);
                if (!danger && held > 0 && price(sa, c, me) + held > mana) {
                    continue;
                }
                if (ComputerUtil.getDamageForPlaying(me, sa) + ComputerUtil.getDamageFromETB(me, c) > 0) {
                    continue;
                }
                final Boolean removal = idleEffect(c, me);
                if (removal == null || removal && !danger && turn - first < WAIT && !handsEmpty(me)) {
                    continue;
                }
                best = sa;
                bestCost = c.getCMC();
            }
        }
        return best;
    }

    /** True or false if the creature's enters effects do nothing now (true: they are removal, worth a wait); null if one would act. */
    private static Boolean idleEffect(final Card c, final Player me) {
        boolean found = false, removal = false;
        for (Trigger t : c.getTriggers()) {
            if (t.getMode() != TriggerType.ChangesZone || !"Battlefield".equals(t.getParam("Destination"))
                    || !t.getParamOrDefault("ValidCard", "").contains("Self")) {
                continue;
            }
            final SpellAbility effect = t.ensureAbility() == null ? null : t.ensureAbility().copy(me);
            if (effect == null || !effect.usesTargeting()) {
                return null;
            }
            final TargetRestrictions aim = effect.getTargetRestrictions();
            final ApiType api = effect.getApi();
            if (aim.hasCandidates(effect) && aim.getMinTargets(c, effect) > 0 && !atOpponentOnly(aim, api)) {
                return null;
            }
            // once in play the creature may be the only target itself: Man-o'-War would go right back to hand
            if (aim.getMinTargets(c, effect) > 0 && c.isValid(aim.getValidTgts(), me, c, effect) && (api != ApiType.Pump || effect.isCurse())) {
                return null;
            }
            found = true;
            removal |= api == ApiType.Destroy || api == ApiType.DealDamage || api == ApiType.ChangeZone || api == ApiType.GainControl
                    || api == ApiType.Fight;
        }
        return found ? removal : null;
    }

    /** An effect Forge has no opinion on, but that can only be aimed at an opponent (Icebreaker Kraken). */
    private static boolean atOpponentOnly(final TargetRestrictions aim, final ApiType api) {
        for (String valid : aim.getValidTgts()) {
            if (!valid.equals("Opponent") && !valid.equals("Player.Opponent")) {
                return false;
            }
        }
        return api == ApiType.Effect || api == ApiType.Discard || api == ApiType.LoseLife || api == ApiType.Mill || api == ApiType.DealDamage;
    }

    private static boolean handsEmpty(final Player me) {
        for (Player opp : me.getOpponents()) {
            if (!opp.getCardsIn(ZoneType.Hand).isEmpty()) {
                return false;
            }
        }
        return true;
    }
}
