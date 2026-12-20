package planes.server.ai;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCost;
import forge.ai.ComputerUtilMana;
import forge.ai.ability.DamagePreventAi;
import forge.game.GameEntity;
import forge.game.ability.AbilityUtils;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostExile;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostPayLife;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Bot logic for "prevent the next N damage that would be dealt to ..." (ApiType PreventDamage): Barrenton Medic,
 * Martyrs' Tomb, Remedy, Panacea, Goblin Legionnaire, Caregiver, Samite Censer-Bearer, Festival of the Guildpact...
 *
 * Forge's logic shielded whatever was threatened without looking at how much it prevents (a 1-point shield against a
 * Lightning Bolt on a 2/2 changes nothing), never split a divided shield, never sized X, and refused the sacrifice,
 * life and discard costs most of these cards have. This adds up the damage about to hit each of the bot's creatures
 * and the bot itself ({@link ChooseSourceLogic#threats}), works out how much must be prevented to save each one, and
 * uses the card where it saves the most: a creature that would die, the game, or failing that life points (only a
 * free reusable ability is used for those). A cheap ability with no tap cost may be used again for the next point.
 */
public class PreventLogic extends DamagePreventAi {

    /** Damage coming at one of the bot's things: how much, how much must be stopped to save it, and its worth. */
    record Need(GameEntity victim, int incoming, int need, int worth, boolean lethal) { }

    /** What a use of the card does: the worth it saves, the points each victim gets, and X if it is paid. */
    record Plan(int value, Map<GameEntity, Integer> amounts, int x) { }

    static final int LIFE_POINT = 30;

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        if (!handles(sa)) {
            return super.checkApiLogic(ai, sa);
        }
        final Plan p = plan(ai, sa);
        if (ChooseSourceLogic.DEBUG) {
            System.err.println("[PreventLogic] " + sa.getHostCard() + " plan=" + p + " needs=" + needs(ai));
        }
        if (p == null || p.value() < threshold(ai, sa, p)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        apply(sa, p);
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        if (!handles(sa)) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        final Plan p = plan(ai, sa);
        if (p != null && p.value() > 0) {
            apply(sa, p);
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        return super.doTriggerNoCost(ai, sa, mandatory);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        if (!handles(sa)) {
            return super.chkDrawback(ai, sa);
        }
        final Plan p = plan(ai, sa);
        if (p != null && p.value() > 0) {
            apply(sa, p);
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    /**
     * The shapes this logic reads: a target (or several, divided), the bot itself, the card itself, or each creature
     * the bot controls. A shield for everyone (Kitsune Palliator) stays with Forge.
     */
    static boolean handles(final SpellAbility sa) {
        if (sa.getHostCard() != null && sa.getHostCard().hasKeyword(forge.game.keyword.Keyword.KICKER)) {
            return false; // Pollen Remedy: the kicked and unkicked spell share their targets; Forge's logic copes
        }
        if (sa.usesTargeting()) {
            return true;
        }
        final String d = sa.getParamOrDefault("Defined", "");
        return "You".equals(d) || "Self".equals(d) || d.contains("YouCtrl") && !d.contains("Player");
    }

    // ------------------------------------------------------------------------------------------------ the damage

    /** Each of the bot's things that damage is about to hit, with what saving it takes. */
    static List<Need> needs(final Player ai) {
        final Map<GameEntity, Integer> incoming = new LinkedHashMap<>();
        for (ChooseSourceLogic.Threat t : ChooseSourceLogic.threats(ai)) {
            incoming.merge(t.victim(), t.damage(), Integer::sum);
        }
        final List<Need> out = new ArrayList<>();
        for (Map.Entry<GameEntity, Integer> e : incoming.entrySet()) {
            final GameEntity v = e.getKey();
            final int d = e.getValue() - v.getPreventNextDamageTotalShields();
            if (d <= 0) {
                continue;
            }
            if (v instanceof Player p) {
                final boolean lethal = d >= p.getLife();
                out.add(new Need(v, d, lethal ? d - p.getLife() + 1 : d, lethal ? ChooseSourceLogic.LETHAL : d * LIFE_POINT, lethal));
            } else if (v instanceof Card c && c.isCreature()) {
                final int left = c.getNetToughness() - c.getDamage();
                if (d >= left && !c.hasKeyword(forge.game.keyword.Keyword.INDESTRUCTIBLE)) {
                    out.add(new Need(v, d, d - left + 1, ComputerUtilCard.evaluateCreature(c), false));
                }
            }
        }
        return out;
    }

    /** What preventing {@code amount} of the damage to this victim is worth. */
    static int worth(final Need n, final int amount) {
        if (amount >= n.need()) {
            return n.worth();
        }
        if (n.victim() instanceof Player) {
            return Math.min(amount, n.incoming()) * LIFE_POINT; // fewer life points lost, at least
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------------ the plan

    static Plan plan(final Player ai, final SpellAbility sa) {
        final List<Need> needs = needs(ai);
        if (needs.isEmpty()) {
            return null;
        }
        final Card host = sa.getHostCard();
        final boolean xCost = sa.getPayCosts() != null && sa.getPayCosts().getCostMana() != null
                && sa.getPayCosts().getCostMana().getAmountOfX() > 0;
        final int maxX = xCost ? ComputerUtilCost.setMaxXValue(sa, ai, false) : 0;
        int amount;
        if (xCost) {
            amount = maxX;
        } else {
            try {
                amount = AbilityUtils.calculateAmount(host, sa.getParamOrDefault("Amount", "1"), sa);
            } catch (RuntimeException ex) {
                return null;
            }
        }
        if (amount <= 0) {
            return null;
        }
        final int repeats = repeats(ai, sa);
        final String defined = sa.getParamOrDefault("Defined", "");

        if (!sa.usesTargeting()) {
            if ("You".equals(defined) || "Self".equals(defined)) {
                final GameEntity me = "You".equals(defined) ? ai : host;
                for (Need n : needs) {
                    if (n.victim() == me) {
                        final int a = repeated(n, amount, repeats);
                        return new Plan(worth(n, a), Map.of(me, amount), xCost ? Math.min(maxX, n.need()) : 0);
                    }
                }
                return null;
            }
            // each creature the bot controls (Samite Censer-Bearer)
            int value = 0;
            for (Need n : needs) {
                if (n.victim() instanceof Card) {
                    value += worth(n, amount);
                }
            }
            return new Plan(value, Map.of(), 0);
        }

        final List<Need> targetable = new ArrayList<>();
        for (Need n : needs) {
            if (canTarget(ai, sa, n.victim())) {
                targetable.add(n);
            }
        }
        if (targetable.isEmpty()) {
            return null;
        }
        if (sa.isDividedAsYouChoose() && sa.getMaxTargets() > 1) {
            // the creatures and the game first, cheapest to save first, then whatever is left to the bot's life
            targetable.sort(Comparator.comparingDouble((Need n) -> -(double) n.worth() / Math.max(1, n.need())));
            final Map<GameEntity, Integer> amounts = new LinkedHashMap<>();
            int left = amount;
            int value = 0;
            for (Need n : targetable) {
                if (left <= 0 || amounts.size() >= sa.getMaxTargets()) {
                    break;
                }
                final int give = n.victim() instanceof Player ? Math.min(left, n.incoming()) : n.need();
                if (give > left && !(n.victim() instanceof Player)) {
                    continue; // can't save it with what is left
                }
                amounts.put(n.victim(), give);
                value += worth(n, give);
                left -= give;
            }
            if (amounts.isEmpty()) {
                return null;
            }
            if (left > 0) {
                final GameEntity first = amounts.keySet().iterator().next();
                amounts.merge(first, left, Integer::sum); // every point has to go somewhere
            }
            return new Plan(value, amounts, 0);
        }
        Need best = null;
        int bestValue = 0;
        for (Need n : targetable) {
            final int v = worth(n, repeated(n, amount, repeats));
            if (v > bestValue) {
                best = n;
                bestValue = v;
            }
        }
        if (best == null) {
            return null;
        }
        final int x = xCost ? Math.min(maxX, best.need()) : 0;
        return new Plan(bestValue, Map.of(best.victim(), xCost ? x : amount), x);
    }

    /** An ability without a tap cost can be used again for the next point: what one use is worth then. */
    private static int repeated(final Need n, final int amount, final int repeats) {
        return amount * repeats >= n.need() ? Math.max(amount, n.need()) : amount;
    }

    /** How many times in a row the bot could use it (life and mana allowing); 1 for a tap ability or a spell. */
    static int repeats(final Player ai, final SpellAbility sa) {
        final Cost cost = sa.getPayCosts();
        if (sa.isSpell() || cost == null || cost.hasTapCost() || sa.isTrigger()) {
            return 1;
        }
        int n = 10;
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice) {
                return 1;
            }
            if (part instanceof CostPartMana m) {
                final int cmc = Math.max(1, m.getMana().getCMC());
                n = Math.min(n, ComputerUtilMana.getAvailableManaEstimate(ai, false) / cmc);
            } else if (part instanceof CostPayLife life) {
                try {
                    final int per = Math.max(1, AbilityUtils.calculateAmount(sa.getHostCard(), life.getAmount(), sa));
                    n = Math.min(n, Math.max(0, ai.getLife() - 4) / per);
                } catch (RuntimeException ex) {
                    return 1;
                }
            }
        }
        return Math.max(1, n);
    }

    private static boolean canTarget(final Player ai, final SpellAbility sa, final GameEntity v) {
        if (sa.getActivatingPlayer() == null) {
            sa.setActivatingPlayer(ai);
        }
        try {
            return sa.canTarget(v);
        } catch (RuntimeException ex) {
            return false;
        }
    }

    static void apply(final SpellAbility sa, final Plan p) {
        if (p.x() > 0) {
            sa.setXManaCostPaid(p.x());
        }
        if (!sa.usesTargeting()) {
            return;
        }
        sa.resetTargets();
        for (Map.Entry<GameEntity, Integer> e : p.amounts().entrySet()) {
            sa.getTargets().add(e.getKey());
            if (sa.isDividedAsYouChoose()) {
                sa.addDividedAllocation(e.getKey(), e.getValue());
            }
        }
    }

    /**
     * A free reusable ability (tap, mana, a little life) is worth using for any damage it stops. A card, or an ability
     * that costs a card (sacrifice, discard), must save a creature or the game, or at least six life.
     */
    static int threshold(final Player ai, final SpellAbility sa, final Plan p) {
        final Cost cost = sa.getPayCosts();
        if (!sa.isSpell() && cost != null && !cost.hasSpecificCostType(CostSacrifice.class)
                && !cost.hasSpecificCostType(CostDiscard.class)) {
            return 1;
        }
        return Math.min(ChooseSourceLogic.WORTH_A_CARD, 6 * LIFE_POINT);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (!handles(sa) || cost == null) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        final Plan p = plan(payer, sa);
        if (p == null) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        final boolean savesGame = p.value() >= ChooseSourceLogic.LETHAL;
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostTap || part instanceof CostPartMana) {
                continue;
            }
            if (part instanceof CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    if (p.value() <= ownWorth(source)) {
                        return false; // Goblin Legionnaire is worth more than what it would save
                    }
                    continue;
                }
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(payer, sac.getType(), sa, null, false, 1, null);
                if (chosen == null || chosen.isEmpty()) {
                    return false;
                }
                for (Card c : chosen) {
                    if (p.amounts().containsKey(c) || !savesGame && ownWorth(c) >= p.value()) {
                        return false; // never the creature it protects; a land only for the game or a big save
                    }
                    if (c.isLand() && !savesGame && (p.value() < 2 * ChooseSourceLogic.WORTH_A_CARD
                            || payer.getLandsInPlay().size() < 5)) {
                        return false;
                    }
                }
                continue;
            }
            if (part instanceof CostPayLife) {
                if (!ComputerUtilCost.checkLifeCost(payer, cost, source, savesGame ? 1 : 5, sa)) {
                    return false;
                }
                continue;
            }
            if (part instanceof CostDiscard) {
                if (p.value() < ChooseSourceLogic.WORTH_A_CARD || payer.getCardsIn(ZoneType.Hand).isEmpty()) {
                    return false;
                }
                continue;
            }
            if (part instanceof CostExile) {
                if (payer.getCardsIn(ZoneType.Library).size() < 10 && !savesGame) {
                    return false; // Thought Lash eats the library
                }
                continue;
            }
            return super.willPayCosts(payer, sa, cost, source);
        }
        return true;
    }

    private static int ownWorth(final Card c) {
        if (c.isCreature()) {
            return ComputerUtilCard.evaluateCreature(c);
        }
        if (c.isLand()) {
            return 100;
        }
        return 60 + 30 * c.getCMC();
    }
}
