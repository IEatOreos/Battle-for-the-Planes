package planes.server.ai;

import java.util.List;

import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCost;
import forge.ai.ability.RegenerateAi;
import forge.game.ability.AbilityUtils;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostPayLife;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Forge's RegenerateAi, which already finds the creature about to die, with the costs these cards carry: sacrifice
 * another creature (Vampire Warlord, Fanatical Devotion, Dark Privilege), sacrifice itself (Vigilant Martyr, Pteron
 * Ghost), a land (Fortitude, Horror of Horrors), a discard (Medicine Bag, Viashino Skeleton, Rushwood Herbalist), or
 * life (Soul Channeling). Forge's cost check refused all of them, so the cards were never used. Each is paid when the
 * creature saved is worth more than what is given up, and never with the creature being saved.
 */
public class RegenLogic extends RegenerateAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    @Override
    protected forge.ai.AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final forge.ai.AiAbilityDecision d = aimAtThreatened(ai, sa) ? new forge.ai.AiAbilityDecision(100, forge.ai.AiPlayDecision.WillPlay)
                : super.checkApiLogic(ai, sa);
        if (DEBUG) {
            System.out.println("[regen] " + sa + " activator=" + sa.getActivatingPlayer() + " stack=" + ai.getGame().getStack().size()
                    + " -> " + d.decision() + " targets=" + sa.getTargets());
        }
        return d;
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (cost == null) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        final Card saved = saved(sa);
        if (saved == null) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        final int worth = worth(saved);
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostTap || part instanceof CostPartMana) {
                continue;
            }
            if (part instanceof CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    if (source == saved || worth <= worth(source)) {
                        return false;
                    }
                    continue;
                }
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(payer, sac.getType(), sa, null, false, 1, null);
                if (chosen == null || chosen.isEmpty()) {
                    return false;
                }
                for (Card c : chosen) {
                    if (c == saved || worth <= worth(c)) {
                        return false;
                    }
                    if (c.isLand() && payer.getLandsInPlay().size() < 4) {
                        return false; // Fortitude: not while the bot is still short of mana
                    }
                }
                continue;
            }
            if (part instanceof CostDiscard) {
                // a creature worth a card, or a spare land for a smaller one (Viashino Skeleton)
                final boolean spareLand = payer.getLandsInPlay().size() >= 3
                        && payer.getCardsIn(ZoneType.Hand).anyMatch(Card::isLand);
                if (payer.getCardsIn(ZoneType.Hand).isEmpty() || worth < ChooseSourceLogic.WORTH_A_CARD && !spareLand) {
                    return false;
                }
                continue;
            }
            if (part instanceof CostPayLife) {
                if (!ComputerUtilCost.checkLifeCost(payer, cost, source, 5, sa)) {
                    return false;
                }
                continue;
            }
            return super.willPayCosts(payer, sa, cost, source);
        }
        return true;
    }

    /**
     * Forge skips a threatened creature when some regeneration ability could save it, and that includes the very
     * ability being considered, so a targeted ability on the battlefield (Medicine Bag, Ragnar) never aimed at the
     * creature a spell on the stack was about to kill. Aim it here at the most valuable such creature without a shield.
     */
    private static boolean aimAtThreatened(final Player ai, final SpellAbility sa) {
        if (!sa.usesTargeting() || ai.getGame().getStack().isEmpty()) {
            return false;
        }
        sa.resetTargets();
        final List<Card> targetables = forge.game.card.CardLists.getTargetableCards(ai.getCardsIn(ZoneType.Battlefield), sa);
        final List<forge.game.GameObject> objects = ComputerUtil.predictThreatenedObjects(ai, sa, true);
        Card best = null;
        for (Card c : targetables) {
            if (objects.contains(c) && c.getShieldCount() == 0 && c.canBeShielded()
                    && (best == null || worth(c) > worth(best))) {
                best = c;
            }
        }
        if (best == null) {
            return false;
        }
        sa.getTargets().add(best);
        return true;
    }

    /** The creature this use would save: its target, or the card it names (itself, the enchanted creature). */
    static Card saved(final SpellAbility sa) {
        if (sa.usesTargeting()) {
            return sa.getTargets() == null ? null : sa.getTargets().getFirstTargetedCard();
        }
        try {
            final List<Card> list = AbilityUtils.getDefinedCards(sa.getHostCard(), sa.getParamOrDefault("Defined", "Self"), sa);
            return list.isEmpty() ? null : list.get(0);
        } catch (RuntimeException ex) {
            return null;
        }
    }

    static int worth(final Card c) {
        if (c.isCreature()) {
            return ComputerUtilCard.evaluateCreature(c);
        }
        if (c.isLand()) {
            return 100;
        }
        return 60 + 30 * c.getCMC();
    }
}
