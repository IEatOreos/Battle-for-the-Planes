package planes.server.ai;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ability.ChangeZoneAi;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.combat.Combat;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostPayLife;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Moving one card with a cost Forge won't pay: "sacrifice this: exile target attacking creature" (Lieutenant Kirtar),
 * "sacrifice this: return target creature to its owner's hand" (Neurok Replica), "discard a card: ..." (Waterfront
 * Bouncer), "discard a creature card: return target creature card from your graveyard to your hand" (Tortured
 * Existence). Forge's zone-change logic refuses any sacrifice or discard here. The bot now weighs the card it moves
 * (an opponent's permanent it removes or bounces, or its own card it gets back) against what the cost gives up, and
 * pays only for a clear gain. Everything else stays with Forge's logic.
 */
public class ZoneLogic extends ChangeZoneAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    record Move(Card target, int value) { }

    /** Set while Forge's own logic decides, so that it weighs the costs its own way. */
    private static final ThreadLocal<Boolean> FORGE = new ThreadLocal<>();

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        if (!handles(sa)) {
            try {
                return super.canPlay(ai, sa);
            } catch (NullPointerException ex) {
                // a hidden move with no card type to look for (Fossil Find's card at random): Forge's logic can't read
                // it, so it declines, and the simulation may still cast it
                return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
            }
        }
        // what Forge's own logic would do comes first (it pays a cost it likes, such as a 0/1 to sacrifice)
        FORGE.set(Boolean.TRUE);
        try {
            final AiAbilityDecision forge = super.canPlay(ai, sa);
            if (forge.willingToPlay()) {
                return forge;
            }
        } finally {
            FORGE.remove();
        }
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        final Move best = best(ai, sa);
        final int given = given(ai, sa, best);
        if (DEBUG) {
            System.out.println("[zone] " + sa.getHostCard() + " -> " + best + " gives up " + given);
        }
        if (best == null || given == Integer.MAX_VALUE || best.value() <= given + 40) {
            sa.resetTargets();
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        sa.resetTargets();
        sa.getTargets().add(best.target());
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (handles(sa) && FORGE.get() == null) {
            return true; // canPlay weighed the cost against the move
        }
        return super.willPayCosts(payer, sa, cost, source);
    }

    /** One target, moved from the battlefield (not to it) or from its owner's graveyard, with a sacrifice, discard or life cost. */
    static boolean handles(final SpellAbility sa) {
        if (!sa.usesTargeting() || sa.isHidden() || sa.hasParam("Defined") || sa.hasParam("ThisDefinedAndTgts")
                || sa.hasParam("UnlessCost") || sa.hasParam("AILogic") || sa.getTargetRestrictions().canTgtPlayer()
                || sa.getTargetRestrictions().getMaxTargets(sa.getHostCard(), sa) != 1 || !costlyParts(sa.getPayCosts())) {
            return false;
        }
        final String origin = sa.getParamOrDefault("Origin", "");
        final String dest = sa.getParamOrDefault("Destination", "");
        final String valid = sa.getParamOrDefault("ValidTgts", "");
        final boolean removal = "Battlefield".equals(origin) && !valid.contains("YouCtrl") && !valid.contains("YouOwn")
                && (dest.equals("Exile") || dest.equals("Hand") || dest.equals("Library") || dest.equals("Graveyard"));
        final boolean recursion = "Graveyard".equals(origin) && (dest.equals("Hand") || dest.equals("Battlefield"))
                && !valid.contains("OppOwn") && !valid.contains("OppCtrl");
        if (!removal && !recursion) {
            return false;
        }
        for (AbilitySub sub = sa.getSubAbility(); sub != null; sub = sub.getSubAbility()) {
            if (sub.getApi() != ApiType.Scry && sub.getApi() != ApiType.Draw) {
                return false; // a sub that gives something back (a blink, a token for the opponent) needs its own logic
            }
        }
        return true;
    }

    private static boolean costlyParts(final Cost cost) {
        if (cost == null || cost.hasXInAnyCostPart()) {
            return false;
        }
        boolean costly = false;
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice || part instanceof CostDiscard || part instanceof CostPayLife) {
                costly = true;
            } else if (!(part instanceof CostPartMana) && !(part instanceof CostTap)) {
                return false;
            }
        }
        return costly;
    }

    static Move best(final Player ai, final SpellAbility sa) {
        final String origin = sa.getParam("Origin");
        final String dest = sa.getParam("Destination");
        Move best = null;
        if ("Graveyard".equals(origin)) {
            if (!recursionTiming(ai, sa)) {
                return null;
            }
            for (Card c : ai.getCardsIn(ZoneType.Graveyard)) {
                if (!sa.canTarget(c) || ComputerUtilCard.isCardRemAIDeck(c)) {
                    continue;
                }
                int v = ExchangeLogic.value(c);
                if (dest.equals("Hand")) {
                    v = v * 4 / 5;
                }
                if (best == null || v > best.value()) {
                    best = new Move(c, v);
                }
            }
            return best;
        }
        final Combat combat = ai.getGame().getCombat();
        for (Player opp : ai.getOpponents()) {
            for (Card c : opp.getCardsIn(ZoneType.Battlefield)) {
                if (!sa.canTarget(c)) {
                    continue;
                }
                final boolean attacking = combat != null && combat.isAttacking(c);
                if (!removalTiming(ai, sa, attacking)) {
                    continue;
                }
                int v = ExchangeLogic.value(c);
                if (dest.equals("Hand") && !c.isToken()) {
                    v = v / 2; // a tempo play: they cast it again
                } else if (dest.equals("Library") && !"-1".equals(sa.getParam("LibraryPosition")) && !c.isToken()) {
                    v = v * 2 / 3; // back on top: they draw it again
                }
                if (attacking) {
                    v += 40; // it also stops the attack
                }
                if (best == null || v > best.value()) {
                    best = new Move(c, v);
                }
            }
        }
        return best;
    }

    /** Removal at instant speed waits for an attack or the opponent's end step; at sorcery speed, the bot's main phase. */
    private static boolean removalTiming(final Player ai, final SpellAbility sa, final boolean attacking) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        if (attacking) {
            return true;
        }
        if (ExchangeLogic.goodTiming(ai, sa)) {
            return true;
        }
        // an exile or destroy-like move is fine before the bot attacks
        return !"Hand".equals(sa.getParam("Destination")) && ph.isPlayerTurn(ai) && ph.is(PhaseType.MAIN1)
                && ai.getGame().getStack().isEmpty();
    }

    private static boolean recursionTiming(final Player ai, final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        if (ExchangeLogic.goodTiming(ai, sa)) {
            return true;
        }
        return ph.isPlayerTurn(ai) && ph.getPhase().isMain() && ai.getGame().getStack().isEmpty();
    }

    /** What the cost gives up beyond mana, in the same units; MAX_VALUE: a cost the bot won't pay. */
    private static int given(final Player ai, final SpellAbility sa, final Move move) {
        final Cost cost = sa.getPayCosts();
        final Card source = sa.getHostCard();
        int given = 0;
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostPartMana || part instanceof CostTap) {
                continue;
            }
            if (part instanceof CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    given += ExchangeLogic.value(source);
                    continue;
                }
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(ai, sac.getType(), sa, null, false, 1, null);
                if (chosen == null || chosen.isEmpty()) {
                    return Integer.MAX_VALUE;
                }
                for (Card c : chosen) {
                    if (move != null && c == move.target()) {
                        return Integer.MAX_VALUE;
                    }
                    given += ExchangeLogic.value(c);
                }
                continue;
            }
            if (part instanceof CostDiscard discard) {
                final CardCollection hand = new CardCollection(ai.getCardsIn(ZoneType.Hand));
                hand.remove(source);
                if (move != null) {
                    hand.remove(move.target());
                }
                final int n = discard.getAbilityAmount(sa);
                final String type = "Random".equals(discard.getType()) ? "Card" : discard.getType();
                if (type.equals("Hand") || type.contains("LastDrawn") || type.contains("CARDNAME")) {
                    return Integer.MAX_VALUE;
                }
                final CardCollection fit = forge.game.card.CardLists.getValidCards(hand, type.split(";"), ai, source, sa);
                if (fit.size() < n) {
                    return Integer.MAX_VALUE;
                }
                final boolean spareLand = ai.getLandsInPlay().size() >= 3 && fit.anyMatch(Card::isLand);
                given += n * (spareLand ? 50 : ChooseSourceLogic.WORTH_A_CARD);
                continue;
            }
            if (part instanceof CostPayLife life) {
                final int n = life.getAbilityAmount(sa);
                if (ai.getLife() - n < 5) {
                    return Integer.MAX_VALUE;
                }
                given += 8 * n;
                continue;
            }
            return Integer.MAX_VALUE;
        }
        return given;
    }
}
