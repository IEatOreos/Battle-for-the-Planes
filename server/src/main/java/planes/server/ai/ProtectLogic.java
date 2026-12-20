package planes.server.ai;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.WeakHashMap;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ability.ProtectAi;
import forge.card.MagicColor;
import forge.game.ability.AbilityUtils;
import forge.game.ability.effects.ProtectEffect;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.cost.CostUntap;
import forge.game.phase.PhaseHandler;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * "Gains protection from a color" for one creature: the color chosen earlier (Floating Shield), the color of your
 * choice (Bathe in Light, Resilient Wanderer, Cartel Aristocrat, Jeweled Spirit, Pale Wayfarer, Wishmonger), or a set
 * color (Hell-Bent Raider, Eight-and-a-Half-Tails). Forge's protection logic didn't read the color chosen earlier,
 * chose the color by a general rule and refused the sacrifice and discard costs. Here, when an opponent's spell or
 * attacker is about to kill one of the bot's creatures, the bot protects it from that source's color (or from
 * artifacts), and pays a cost only when the creature is worth more. Other protection abilities are Forge's as before.
 */
public class ProtectLogic extends ProtectAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    record Plan(Card victim, String gain, int worth) { }

    /** The protection picked when the bot decided to use the ability, for the choice made as it resolves. */
    private static final Map<SpellAbility, String> CHOSEN = new WeakHashMap<>();

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        if (!handles(sa)) {
            return super.checkApiLogic(ai, sa);
        }
        final Plan plan = plan(ai, sa);
        final int needed = needed(ai, sa, plan);
        if (DEBUG) {
            System.out.println("[protect] " + sa.getHostCard() + " -> " + plan + " needs " + needed);
        }
        if (plan == null || plan.worth() <= needed) {
            return super.checkApiLogic(ai, sa); // nothing to save: Forge's logic, as before
        }
        if (sa.usesTargeting()) {
            sa.resetTargets();
            sa.getTargets().add(plan.victim());
        }
        synchronized (CHOSEN) {
            CHOSEN.put(sa, plan.gain());
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        if (!handles(sa)) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        final AiAbilityDecision d = checkApiLogic(ai, sa);
        if (d.willingToPlay() || !mandatory) {
            return d;
        }
        return super.doTriggerNoCost(ai, sa, true);
    }

    @Override
    protected boolean checkPhaseRestrictions(final Player ai, final SpellAbility sa, final PhaseHandler ph) {
        return handles(sa) && worthIt(ai, sa) || super.checkPhaseRestrictions(ai, sa, ph);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (handles(sa) && cost != null && worthIt(payer, sa)) {
            return true;
        }
        return super.willPayCosts(payer, sa, cost, source);
    }

    /** The protection to choose as the ability resolves, or null to leave it to Forge. */
    static String chooseProtection(final Player ai, final SpellAbility sa, final List<String> choices) {
        if (sa == null || !handles(sa)) {
            return null;
        }
        final Plan now = plan(ai, sa);
        String gain = now != null ? now.gain() : null;
        if (gain == null) {
            synchronized (CHOSEN) {
                gain = CHOSEN.get(sa);
            }
        }
        return gain != null && choices.contains(gain) ? gain : null;
    }

    static boolean handles(final SpellAbility sa) {
        if (!sa.hasParam("Gains") || sa.hasParam("Radiance") && !sa.usesTargeting()) {
            return false;
        }
        if (!sa.usesTargeting() && !"Self".equals(sa.getParamOrDefault("Defined", "Self"))) {
            return false;
        }
        for (String g : gains(sa)) {
            if (!MagicColor.Constant.ONLY_COLORS.contains(g) && !"Artifact".equals(g)) {
                return false;
            }
        }
        return true;
    }

    /** What the ability can give: the color chosen earlier, the choices, or the set colors. */
    private static List<String> gains(final SpellAbility sa) {
        if ("ChosenColor".equals(sa.getParam("Gains"))) {
            final String c = sa.getHostCard().getChosenColor();
            return c == null || c.isEmpty() ? List.of("none") : List.of(c.toLowerCase());
        }
        final List<String> out = new ArrayList<>();
        for (String g : ProtectEffect.getProtectionList(sa)) {
            out.add(MagicColor.Constant.ONLY_COLORS.contains(g.toLowerCase()) ? g.toLowerCase() : g);
        }
        return out;
    }

    private static boolean matches(final Card source, final String gain) {
        if (source == null) {
            return false;
        }
        if ("Artifact".equals(gain)) {
            return source.isArtifact();
        }
        return source.getColor().hasAnyColor(MagicColor.fromName(gain));
    }

    /** The creature most worth saving and the protection that saves it. */
    static Plan plan(final Player ai, final SpellAbility sa) {
        final List<String> gains = gains(sa);
        final Card host = sa.getHostCard();
        final boolean sacSelf = sacrificesSelf(sa.getPayCosts());
        final Map<Card, Map<String, Integer>> saved = new HashMap<>();
        for (ChooseSourceLogic.Threat t : ChooseSourceLogic.threats(ai)) {
            if (t.victim() instanceof Card c) {
                for (String g : gains) {
                    if (matches(t.source(), g)) {
                        saved.computeIfAbsent(c, k -> new HashMap<>()).merge(g, t.worth(), Math::max);
                    }
                }
            }
        }
        for (Map.Entry<Card, Card> e : ColorLogic.removal(ai).entrySet()) {
            for (String g : gains) {
                if (matches(e.getValue(), g)) {
                    saved.computeIfAbsent(e.getKey(), k -> new HashMap<>()).merge(g, ColorLogic.worth(e.getKey()), Math::max);
                }
            }
        }
        final List<Card> allowed = new ArrayList<>();
        if (sa.usesTargeting()) {
            for (Card c : saved.keySet()) {
                if (sa.canTarget(c)) {
                    allowed.add(c);
                }
            }
        } else {
            allowed.addAll(AbilityUtils.getDefinedCards(host, sa.getParamOrDefault("Defined", "Self"), sa));
        }
        Plan best = null;
        for (Card c : allowed) {
            if (sacSelf && c == host || !saved.containsKey(c)) {
                continue;
            }
            for (Map.Entry<String, Integer> e : saved.get(c).entrySet()) {
                if (best == null || e.getValue() > best.worth()) {
                    best = new Plan(c, e.getKey(), e.getValue());
                }
            }
        }
        return best;
    }

    private static boolean worthIt(final Player ai, final SpellAbility sa) {
        final Plan p = plan(ai, sa);
        return p != null && p.worth() > needed(ai, sa, p);
    }

    /** What the save must be worth for the cost; MAX_VALUE: a cost the bot won't pay. */
    private static int needed(final Player ai, final SpellAbility sa, final Plan plan) {
        int needed = 60;
        final Cost cost = sa.getPayCosts();
        if (cost == null) {
            return needed;
        }
        final Card host = sa.getHostCard();
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostPartMana || part instanceof CostTap || part instanceof CostUntap) {
                continue;
            }
            if (part instanceof CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    needed = Math.max(needed, RegenLogic.worth(host));
                    continue;
                }
                final int n = sac.getAbilityAmount(sa);
                final CardCollection chosen = ComputerUtil.chooseSacrificeType(ai, sac.getType(), sa, null, false, n, null);
                if (chosen == null || chosen.size() < n) {
                    return Integer.MAX_VALUE;
                }
                int lost = 0;
                final int lands = ai.getLandsInPlay().size();
                for (Card c : chosen) {
                    if (plan != null && c == plan.victim()) {
                        return Integer.MAX_VALUE;
                    }
                    lost += c.isLand() && lands >= 5 ? 50 : RegenLogic.worth(c);
                }
                if (chosen.anyMatch(Card::isLand) && ai.getLandsInPlay().size() - n < 3) {
                    return Integer.MAX_VALUE; // Jeweled Spirit: not while short of mana
                }
                needed = Math.max(needed, lost);
                continue;
            }
            if (part instanceof CostDiscard) {
                if (ai.getCardsIn(ZoneType.Hand).isEmpty()) {
                    return Integer.MAX_VALUE;
                }
                needed = Math.max(needed, ChooseSourceLogic.WORTH_A_CARD);
                continue;
            }
            return Integer.MAX_VALUE;
        }
        return needed;
    }

    private static boolean sacrificesSelf(final Cost cost) {
        if (cost == null) {
            return false;
        }
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostSacrifice sac && sac.payCostFromSource()) {
                return true;
            }
        }
        return false;
    }
}
