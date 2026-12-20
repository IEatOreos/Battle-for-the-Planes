package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ability.TapOrUntapAi;
import forge.game.Game;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardLists;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.cost.Cost;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Bot logic for "you may tap or untap target permanent" (Twiddle, Puppeteer, Fatestitcher, Trickster Mage...).
 *
 * Forge's version only ever taps the opponent's most valuable permanent, at any time, so it wastes the card
 * (tapping a creature in its own second main phase, which untaps a moment later) and never untaps its own. The
 * effect is worth something only at a few moments, and this picks one of them:
 *
 *   1. Its own turn, before blockers: tap the opponent's creature that would stop an attack (it would block and
 *      kill an attacker, or survive the block), so the attack gets through.
 *   2. The opponent's turn, before attackers: tap the opponent's best creature that could attack, when it is a
 *      real threat (a reusable ability, like Puppeteer's, uses it on any attacker).
 *   3. After its own attack: untap one of its own attackers to have a blocker, when the opponent threatens it.
 *   4. A tap or untap that draws a card (Twitch, Jolt): at the end of the opponent's turn with the mana unused,
 *      as a cantrip.
 *
 * At resolution Forge already taps a permanent of the opponent and untaps one of ours (PlayerControllerAi), which
 * is what each of these wants.
 */
public class TapOrUntapLogic extends TapOrUntapAi {

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        if (!sa.usesTargeting()) {
            return super.checkApiLogic(ai, sa); // Sword of the Paruns: a defined creature, Forge's logic is fine
        }
        sa.resetTargets();
        if (!pickTargets(ai, sa, false)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        if (!sa.usesTargeting()) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        sa.resetTargets();
        if (pickTargets(ai, sa, true)) {
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        if (mandatory) {
            return super.doTriggerNoCost(ai, sa, true);
        }
        return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        if (!sa.usesTargeting()) {
            return super.chkDrawback(ai, sa);
        }
        // the second target of Hidden Strings / Toils of Night and Day: the best other one, or a harmless one
        sa.resetTargets();
        if (pickTargets(ai, sa, true) || harmlessTarget(ai, sa)) {
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
    }

    /**
     * A discard or a sacrifice is what Trickster Mage, Mind Over Matter or Teardrop Kami cost. Forge only pays it with
     * a card it wants to throw away; here it is also paid when the tap saves the bot's life or wins the game.
     */
    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (super.willPayCosts(payer, sa, cost, source)) {
            return true;
        }
        return critical(payer, sa) && forge.ai.ComputerUtilCost.checkLifeCost(payer, cost, source, 4, sa);
    }

    /** Whether tapping now decides the game: an attack that would kill the bot, or our attack that would win. */
    static boolean critical(final Player ai, final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        final PhaseType phase = ph.getPhase();
        if (phase == null) {
            return false;
        }
        if (ph.getPlayerTurn().isOpponentOf(ai) && phase.isBefore(PhaseType.COMBAT_DECLARE_ATTACKERS)) {
            int total = 0;
            for (Card c : ph.getPlayerTurn().getCreaturesInPlay()) {
                if (c.isUntapped() && !c.hasKeyword(Keyword.DEFENDER) && CombatUtil.canAttack(c, ai)) {
                    total += Math.max(0, c.getNetCombatDamage());
                }
            }
            return total >= ai.getLife() && !threateningAttackers(ai, sa, new ArrayList<>(), true).isEmpty();
        }
        if (ph.isPlayerTurn(ai) && phase.isBefore(PhaseType.COMBAT_DECLARE_BLOCKERS) && !phase.isBefore(PhaseType.MAIN1)) {
            int power = 0;
            for (Card a : ourAttackers(ai, sa)) {
                power += a.getNetCombatDamage();
            }
            for (Player opp : ai.getOpponents()) {
                if (power >= opp.getLife() && !deterringBlockers(ai, sa, new ArrayList<>()).isEmpty()) {
                    return true;
                }
            }
        }
        return false;
    }

    /**
     * Chooses the targets for the moment it is now; false when this is not a good moment. A trigger or a second
     * target (anyTime) also takes the targets of moments a cast would wait for.
     */
    boolean pickTargets(final Player ai, final SpellAbility sa, final boolean anyTime) {
        final Game game = ai.getGame();
        final PhaseHandler ph = game.getPhaseHandler();
        final PhaseType phase = ph.getPhase();
        final boolean reusable = isReusable(sa);
        final List<Card> taken = alreadyTargeted(sa);

        // 1. our turn, before blockers are declared: tap what would block
        if (ph.isPlayerTurn(ai) && phase != null && phase.isBefore(PhaseType.COMBAT_DECLARE_BLOCKERS)
                && !phase.isBefore(PhaseType.MAIN1)) {
            final List<Card> blockers = deterringBlockers(ai, sa, taken);
            if (!blockers.isEmpty()) {
                // before the attack is declared, so the attack logic sees the blocker tapped and attacks
                return addBest(sa, blockers);
            }
        }

        // 2. the opponent's turn, before attackers: tap their attacker
        if (ph.getPlayerTurn().isOpponentOf(ai) && phase != null && phase.isBefore(PhaseType.COMBAT_DECLARE_ATTACKERS)) {
            final List<Card> attackers = threateningAttackers(ai, sa, taken, reusable || anyTime);
            if (!attackers.isEmpty()) {
                return addBest(sa, attackers);
            }
        }

        // 3. after our attack: untap one of our attackers so it can block
        if (ph.isPlayerTurn(ai) && phase != null && (phase == PhaseType.COMBAT_END || phase == PhaseType.MAIN2
                || phase == PhaseType.END_OF_TURN) && (!usesTapCost(sa) || anyTime)) {
            final List<Card> blockers = ownBlockersToUntap(ai, sa, taken, reusable || anyTime);
            if (!blockers.isEmpty()) {
                return addBest(sa, blockers);
            }
        }

        // 4. a cantrip at the end of the opponent's turn
        if (drawsACard(sa) && ph.is(PhaseType.END_OF_TURN) && ph.getPlayerTurn().isOpponentOf(ai)) {
            return harmlessTarget(ai, sa);
        }
        return false;
    }

    /** An ability of a permanent that can be used again next turn: no sacrifice, discard or other one-off cost. */
    static boolean isReusable(final SpellAbility sa) {
        if (sa.isSpell() || sa.isTrigger() || !sa.isActivatedAbility()) {
            return false;
        }
        final Cost cost = sa.getPayCosts();
        return cost == null || cost.isReusuableResource();
    }

    static boolean usesTapCost(final SpellAbility sa) {
        return sa.getPayCosts() != null && sa.getPayCosts().hasTapCost();
    }

    private static boolean drawsACard(final SpellAbility sa) {
        for (SpellAbility sub = sa.getRootAbility(); sub != null; sub = sub.getSubAbility()) {
            if (sub.getApi() == forge.game.ability.ApiType.Draw) {
                return true;
            }
            if (sub.getApi() == forge.game.ability.ApiType.DelayedTrigger && sub.getAdditionalAbility("Execute") != null
                    && sub.getAdditionalAbility("Execute").getApi() == forge.game.ability.ApiType.Draw) {
                return true;
            }
        }
        return false;
    }

    /** The cards that the parent ability (or an earlier target of this one) already chose. */
    private static List<Card> alreadyTargeted(final SpellAbility sa) {
        final List<Card> taken = new ArrayList<>();
        for (SpellAbility s = sa.getRootAbility(); s != null && s != sa; s = s.getSubAbility()) {
            if (s.getTargets() != null) {
                taken.addAll(s.getTargets().getTargetCards());
            }
        }
        return taken;
    }

    private static boolean addBest(final SpellAbility sa, final List<Card> choices) {
        final List<Card> left = new ArrayList<>(choices);
        while (sa.canAddMoreTarget() && !left.isEmpty()) {
            final Card best = left.stream().allMatch(Card::isCreature)
                    ? ComputerUtilCard.getBestCreatureAI(left) : ComputerUtilCard.getMostExpensivePermanentAI(left);
            if (best == null) {
                break;
            }
            left.remove(best);
            if (sa.canTarget(best)) {
                sa.getTargets().add(best);
            }
        }
        return sa.isTargetNumberValid() && !sa.getTargets().isEmpty();
    }

    private static CardCollection targetable(final SpellAbility sa, final Iterable<Card> cards, final List<Card> taken) {
        final CardCollection list = CardLists.getTargetableCards(new CardCollection(cards), sa);
        list.removeAll(taken);
        return list;
    }

    /** Our creatures that can attack the opponent this turn, the source left out when using it taps it. */
    private static List<Card> ourAttackers(final Player ai, final SpellAbility sa) {
        final Game game = ai.getGame();
        final Combat combat = game.getCombat();
        if (combat != null && game.getPhaseHandler().getPhase() == PhaseType.COMBAT_DECLARE_ATTACKERS) {
            return new ArrayList<>(combat.getAttackers());
        }
        final List<Card> attackers = new ArrayList<>();
        for (Card c : ai.getCreaturesInPlay()) {
            if (c.getNetCombatDamage() <= 0 || (c == sa.getHostCard() && usesTapCost(sa))) {
                continue;
            }
            for (Player opp : ai.getOpponents()) {
                if (CombatUtil.canAttack(c, opp)) {
                    attackers.add(c);
                    break;
                }
            }
        }
        return attackers;
    }

    /** The opponent's untapped creatures that would stop one of our attacks: they kill the attacker or survive it. */
    private static List<Card> deterringBlockers(final Player ai, final SpellAbility sa, final List<Card> taken) {
        final List<Card> attackers = ourAttackers(ai, sa);
        final List<Card> result = new ArrayList<>();
        if (attackers.isEmpty()) {
            return result;
        }
        // with an attack that is lethal unblocked, every blocker stops it (a chump block saves them)
        int power = 0;
        for (Card a : attackers) {
            power += a.getNetCombatDamage();
        }
        int lowestLife = Integer.MAX_VALUE;
        for (Player opp : ai.getOpponents()) {
            lowestLife = Math.min(lowestLife, opp.getLife());
        }
        final boolean lethal = power >= lowestLife;
        for (Card b : targetable(sa, ai.getOpponents().getCreaturesInPlay(), taken)) {
            if (b.isTapped() || !CombatUtil.canBlock(b)) {
                continue;
            }
            for (Card a : attackers) {
                if (CombatUtil.canBlock(a, b) && (lethal
                        || ComputerUtilCombat.canDestroyAttacker(ai, a, b, null, false)
                            || !ComputerUtilCombat.canDestroyBlocker(ai, b, a, null, false))) {
                    result.add(b);
                    break;
                }
            }
        }
        return result;
    }

    /**
     * The opponent's untapped creatures that can attack us this turn. A one-shot card is kept for a real threat: a
     * big attacker (power 3 or more), or attackers together hitting for at least a third of our life.
     */
    private static List<Card> threateningAttackers(final Player ai, final SpellAbility sa, final List<Card> taken,
                                                   final boolean cheap) {
        final Player active = ai.getGame().getPhaseHandler().getPlayerTurn();
        final List<Card> able = new ArrayList<>();
        int total = 0;
        for (Card c : active.getCreaturesInPlay()) {
            if (c.isUntapped() && c.getNetCombatDamage() > 0 && !c.hasKeyword(Keyword.DEFENDER)
                    && CombatUtil.canAttack(c, ai)) {
                able.add(c);
                total += c.getNetCombatDamage();
            }
        }
        final List<Card> result = new ArrayList<>();
        final boolean danger = total * 3 >= ai.getLife() || total >= ai.getLife();
        for (Card c : targetable(sa, able, taken)) {
            if (cheap || danger || c.getNetCombatDamage() >= 3) {
                result.add(c);
            }
        }
        return result;
    }

    /** Our tapped creatures that could block next turn, when the opponent has creatures to attack with. */
    private static List<Card> ownBlockersToUntap(final Player ai, final SpellAbility sa, final List<Card> taken,
                                                 final boolean cheap) {
        final List<Card> result = new ArrayList<>();
        int threat = 0;
        for (Player opp : ai.getOpponents()) {
            for (Card c : opp.getCreaturesInPlay()) {
                if (!c.hasKeyword(Keyword.DEFENDER) && c.getNetCombatDamage() > 0) {
                    threat += c.getNetCombatDamage();
                }
            }
        }
        if (threat == 0 || (!cheap && threat * 2 < ai.getLife())) {
            return result;
        }
        for (Card c : targetable(sa, ai.getCreaturesInPlay(), taken)) {
            if (c.isTapped() && c != sa.getHostCard() && CombatUtil.canBlock(c, true)) {
                result.add(c);
            }
        }
        return result;
    }

    /** A target where the effect does no harm: one of our tapped permanents (untapped), else an opponent's. */
    private static boolean harmlessTarget(final Player ai, final SpellAbility sa) {
        final List<Card> taken = alreadyTargeted(sa);
        final CardCollection ours = CardLists.filter(targetable(sa, ai.getCardsIn(ZoneType.Battlefield), taken), Card::isTapped);
        ours.remove(sa.getHostCard());
        if (!ours.isEmpty()) {
            return addBest(sa, ours);
        }
        final CardCollection theirs = targetable(sa, ai.getOpponents().getCardsIn(ZoneType.Battlefield), taken);
        return !theirs.isEmpty() && addBest(sa, theirs);
    }
}
