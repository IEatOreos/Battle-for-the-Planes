package planes.server.ai;

import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.WeakHashMap;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilMana;
import forge.ai.ability.ChooseColorAi;
import forge.card.MagicColor;
import forge.game.GameEntity;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.cost.Cost;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.SpellAbilityStackInstance;
import forge.game.zone.ZoneType;

/**
 * "Choose a color" cards whose color decides what they do: protection from it (Brave the Elements, Akroma's Blessing,
 * Reverent Mantra), preventing its damage (Prismatic Strands, Avacyn), damage to or destruction of each permanent of
 * it (Sudden Demise, Root Greevil), damage counted by it (Searing Rays). Forge cast them at any moment and chose the
 * color by a fixed rule (the opponent's deck, the attackers). Here the bot plays them when the color it would choose
 * changes something, and chooses that color: the one of the spell about to kill its creature, of the damage about to
 * hit it, of the opponent's creatures or enchantments the card would wipe out.
 */
public class ColorLogic extends ChooseColorAi {

    enum Kind { PROTECT, PREVENT, DAMAGE_ALL, DAMAGE_EACH, DESTROY_ALL, NONE }

    record Plan(Kind kind, SpellAbility part) { }

    record Choice(String color, int value, int x, GameEntity victim) { }

    private static final int THRESHOLD = 100;
    private static final int LIFE_POINT = 30;
    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** The color picked when the bot decided to play the card, for the choice made as it resolves. */
    private static final Map<SpellAbility, String> CHOSEN = new WeakHashMap<>();

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final Plan plan = plan(sa);
        if (plan.kind() == Kind.NONE) {
            return super.checkApiLogic(ai, sa);
        }
        final Choice best = best(ai, sa, plan, -1);
        if (DEBUG) {
            System.out.println("[color] " + sa.getHostCard() + " " + plan.kind() + " -> " + best);
        }
        if (best == null || best.value() < threshold(ai, sa, plan)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        if (plan.kind() == Kind.DAMAGE_ALL && best.x() >= 0 && "Count$xPaid".equals(sa.getSVar("X"))) {
            sa.setXManaCostPaid(best.x());
        }
        if (plan.part().usesTargeting()) {
            plan.part().resetTargets();
            if (best.victim() == null || !plan.part().canTarget(best.victim())) {
                return new AiAbilityDecision(0, AiPlayDecision.TargetingFailed);
            }
            plan.part().getTargets().add(best.victim());
        }
        synchronized (CHOSEN) {
            CHOSEN.put(sa, best.color());
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    public AiAbilityDecision chkDrawbackWithSubs(final Player ai, final AbilitySub sub) {
        SpellAbility root = sub;
        while (root.getParent() != null) {
            root = root.getParent();
        }
        if (root.getApi() == ApiType.ChooseColor && plan(root).kind() != Kind.NONE) {
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        return super.chkDrawbackWithSubs(ai, sub);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (cost == null || plan(sa).kind() == Kind.NONE) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        for (CostPart part : cost.getCostParts()) {
            if (part instanceof CostPartMana || part instanceof CostTap) {
                continue;
            }
            if (part instanceof CostSacrifice sac && sac.payCostFromSource()) {
                continue; // the threshold already asked for more than the card is worth (Root Greevil)
            }
            return super.willPayCosts(payer, sa, cost, source);
        }
        return true;
    }

    /** The color of most of what the player has in play, by worth; null if it has nothing of a single color. */
    private static String own(final Player p) {
        final Map<String, Integer> worth = new HashMap<>();
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            if (c.getColor().isMonoColor()) {
                worth.merge(MagicColor.toLongString(c.getColor().getColor()), Choices.worth(c), Integer::sum);
            }
        }
        return worth.entrySet().stream().max(Map.Entry.comparingByValue()).map(Map.Entry::getKey).orElse(null);
    }

    /** The color to choose as the card resolves, or null to leave it to Forge. */
    static String chooseColor(final Player ai, final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.ChooseColor) {
            return null;
        }
        if (sa.getActivatingPlayer() != null && sa.getActivatingPlayer() != ai
                && "MostProminentComputerControls".equals(sa.getParam("AILogic"))) {
            return own(ai); // Forge looks at what the caster has (Selective Obliteration)
        }
        final Plan plan = plan(sa);
        if (plan.kind() == Kind.NONE) {
            return null;
        }
        int x = -1;
        if (plan.kind() == Kind.DAMAGE_ALL && "Count$xPaid".equals(sa.getSVar("X"))) {
            x = sa.getXManaCostPaid() == null ? 0 : sa.getXManaCostPaid();
        }
        final Choice now = best(ai, sa, plan, x);
        if (now != null && now.value() > 0) {
            return now.color();
        }
        synchronized (CHOSEN) {
            return CHOSEN.get(sa);
        }
    }

    static Plan plan(final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.ChooseColor) {
            return new Plan(Kind.NONE, null);
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            final ApiType api = s.getApi();
            if (api == ApiType.ProtectionAll && "ChosenColor".equals(s.getParam("Gains"))) {
                return new Plan(Kind.PROTECT, s);
            }
            if (api == ApiType.Effect && s.hasParam("ReplacementEffects")) {
                for (String r : s.getParam("ReplacementEffects").split(",")) {
                    final String text = s.getSVar(r.trim());
                    if (text.contains("Prevent$ True") && text.contains("ValidSource$ Card.ChosenColor")) {
                        return new Plan(Kind.PREVENT, s);
                    }
                }
            }
            if (api == ApiType.DamageAll && s.getParamOrDefault("ValidCards", "").contains("ChosenColor")
                    && !s.hasParam("ValidPlayers")) {
                return new Plan(Kind.DAMAGE_ALL, s);
            }
            if (api == ApiType.DestroyAll && s.getParamOrDefault("ValidCards", "").contains("ChosenColor")) {
                return new Plan(Kind.DESTROY_ALL, s);
            }
            if (api == ApiType.RepeatEach && "Player".equals(s.getParam("RepeatPlayers"))) {
                final SpellAbility each = s.getAdditionalAbility("RepeatSubAbility");
                if (each != null && each.getApi() == ApiType.DealDamage && "X".equals(each.getParam("NumDmg"))
                        && each.getSVar("X").contains("ChosenColor") && each.getSVar("X").startsWith("Count$Valid Creature.RememberedPlayerCtrl")) {
                    return new Plan(Kind.DAMAGE_EACH, each);
                }
            }
        }
        return new Plan(Kind.NONE, null);
    }

    private static int threshold(final Player ai, final SpellAbility sa, final Plan plan) {
        int t = THRESHOLD;
        if (sa.getPayCosts() != null) {
            for (CostPart part : sa.getPayCosts().getCostParts()) {
                if (part instanceof CostSacrifice sac && sac.payCostFromSource()) {
                    t += RegenLogic.worth(sa.getHostCard());
                }
            }
        }
        return t;
    }

    /** The best color and what it is worth. x: the X already paid, or -1 to pick it. */
    static Choice best(final Player ai, final SpellAbility sa, final Plan plan, final int x) {
        Choice best = null;
        for (String color : MagicColor.Constant.ONLY_COLORS) {
            final Choice c = switch (plan.kind()) {
                case PROTECT -> protect(ai, plan.part(), color);
                case PREVENT -> prevent(ai, plan.part(), color);
                case DAMAGE_ALL -> damageAll(ai, sa, plan.part(), color, x);
                case DAMAGE_EACH -> damageEach(ai, color);
                case DESTROY_ALL -> destroyAll(ai, plan.part(), color);
                default -> null;
            };
            if (c != null && (best == null || c.value() > best.value())) {
                best = c;
            }
        }
        return best;
    }

    private static boolean ofColor(final Card source, final String color) {
        return source != null && source.getColor().hasAnyColor(MagicColor.fromName(color));
    }

    /** Protection for the bot's permanents that ValidCards covers: the damage and the removal aimed at them. */
    private static Choice protect(final Player ai, final SpellAbility part, final String color) {
        final String valid = part.getParamOrDefault("ValidCards", "Creature");
        final Map<Card, Integer> saved = new HashMap<>();
        for (ChooseSourceLogic.Threat t : ChooseSourceLogic.threats(ai)) {
            if (t.victim() instanceof Card c && ofColor(t.source(), color) && c.isValid(valid, ai, part.getHostCard(), part)) {
                saved.merge(c, t.worth(), Math::max);
            }
        }
        for (Map.Entry<Card, Card> e : removal(ai).entrySet()) {
            final Card victim = e.getKey();
            if (ofColor(e.getValue(), color) && victim.isValid(valid, ai, part.getHostCard(), part)) {
                saved.merge(victim, worth(victim), Math::max);
            }
        }
        int value = 0;
        for (int v : saved.values()) {
            value += v;
        }
        return new Choice(color, value, -1, null);
    }

    /** "Prevent all damage sources of the chosen color would deal" to everything, or to the one target. */
    private static Choice prevent(final Player ai, final SpellAbility part, final String color) {
        final List<ChooseSourceLogic.Threat> threats = ChooseSourceLogic.threats(ai);
        final Map<GameEntity, Integer> perVictim = new HashMap<>();
        int toPlayer = 0;
        int toPlayerOfColor = 0;
        for (ChooseSourceLogic.Threat t : threats) {
            if (t.victim() == ai) {
                toPlayer += t.damage();
                if (ofColor(t.source(), color)) {
                    toPlayerOfColor += t.damage();
                }
            } else if (ofColor(t.source(), color)) {
                perVictim.merge(t.victim(), t.worth(), Math::max);
            }
        }
        if (toPlayerOfColor > 0) {
            final boolean savesGame = toPlayer >= ai.getLife() && toPlayer - toPlayerOfColor < ai.getLife();
            perVictim.put(ai, savesGame ? ChooseSourceLogic.LETHAL : toPlayerOfColor * LIFE_POINT);
        }
        if (!part.usesTargeting()) {
            int value = 0;
            for (int v : perVictim.values()) {
                value += v;
            }
            return new Choice(color, value, -1, null);
        }
        GameEntity victim = null;
        int value = 0;
        for (Map.Entry<GameEntity, Integer> e : perVictim.entrySet()) {
            if (e.getValue() > value && part.canTarget(e.getKey())) {
                victim = e.getKey();
                value = e.getValue();
            }
        }
        return new Choice(color, value, -1, victim);
    }

    /** "X damage to each creature of the chosen color": the opponents' creatures it kills less the bot's. */
    private static Choice damageAll(final Player ai, final SpellAbility root, final SpellAbility part, final String color, final int paidX) {
        final String valid = colored(part.getParam("ValidCards"), color);
        final boolean xPaid = "Count$xPaid".equals(root.getSVar("X")) && "X".equals(part.getParam("NumDmg"));
        final List<Integer> amounts = new java.util.ArrayList<>();
        if (!xPaid) {
            amounts.add(AbilityUtils.calculateAmount(part.getHostCard(), part.getParamOrDefault("NumDmg", "0"), part));
        } else if (paidX >= 0) {
            amounts.add(paidX);
        } else {
            final int max = ComputerUtilMana.determineLeftoverMana(root, ai, false);
            for (int i = 1; i <= max; i++) {
                amounts.add(i);
            }
        }
        Choice best = null;
        final Card host = part.getHostCard();
        final List<Card> hit = CardLists.getValidCards(ai.getGame().getCardsIn(ZoneType.Battlefield), valid, ai, host, part);
        for (int dmg : amounts) {
            int value = 0;
            boolean killsTheirs = false;
            for (Card c : hit) {
                if (ComputerUtilCombat.predictDamageTo(c, dmg, host, false) >= c.getNetToughness() - c.getDamage() && !c.hasKeyword("Indestructible")) {
                    if (c.getController().isOpponentOf(ai)) {
                        value += worth(c);
                        killsTheirs = true;
                    } else {
                        value -= worth(c);
                    }
                }
            }
            if (killsTheirs && (best == null || value > best.value())) {
                best = new Choice(color, value, xPaid ? dmg : -1, null);
            }
        }
        return best;
    }

    /** "Damage to each player equal to the creatures of that color they control" (Searing Rays). */
    private static Choice damageEach(final Player ai, final String color) {
        final byte mask = MagicColor.fromName(color);
        int value = 0;
        for (Player p : ai.getGame().getPlayers()) {
            if (p.hasLost()) {
                continue;
            }
            final int n = CardLists.filter(p.getCreaturesInPlay(), c -> c.getColor().hasAnyColor(mask)).size();
            if (n == 0) {
                continue;
            }
            final boolean lethal = n >= p.getLife();
            if (p == ai) {
                value -= lethal ? ChooseSourceLogic.LETHAL : n * LIFE_POINT;
            } else if (p.isOpponentOf(ai)) {
                value += lethal ? ChooseSourceLogic.LETHAL : n * LIFE_POINT;
            }
        }
        return new Choice(color, value, -1, null);
    }

    /** "Destroy all enchantments of the chosen color": the opponents' it removes less the bot's own. */
    private static Choice destroyAll(final Player ai, final SpellAbility part, final String color) {
        final String valid = colored(part.getParam("ValidCards"), color);
        int value = 0;
        boolean hitsTheirs = false;
        for (Card c : CardLists.getValidCards(ai.getGame().getCardsIn(ZoneType.Battlefield), valid, ai, part.getHostCard(), part)) {
            if (c.hasKeyword("Indestructible")) {
                continue;
            }
            int w = worth(c);
            final Card attached = c.getAttachedTo();
            if (attached != null && attached.getController() == ai && c.getController().isOpponentOf(ai)) {
                w += worth(attached) / 2; // Pacifism on its creature: freeing it counts
            }
            if (c.getController().isOpponentOf(ai)) {
                value += w;
                hitsTheirs = true;
            } else {
                value -= w;
            }
        }
        return hitsTheirs ? new Choice(color, value, -1, null) : null;
    }

    /** "Enchantment.ChosenColor" as "Enchantment.Red", which Forge's validity check reads. */
    private static String colored(final String valid, final String color) {
        final String cap = Character.toUpperCase(color.charAt(0)) + color.substring(1);
        return valid.replace("ChosenColor", cap);
    }

    /** Removal from an opponent's spell or ability on the stack aimed at the bot's permanents: victim to source. */
    static Map<Card, Card> removal(final Player ai) {
        final Map<Card, Card> out = new HashMap<>();
        for (SpellAbilityStackInstance si : ai.getGame().getStack()) {
            final SpellAbility top = si.getSpellAbility();
            if (top == null || top.getActivatingPlayer() == null || !top.getActivatingPlayer().isOpponentOf(ai)) {
                continue;
            }
            for (SpellAbility s = top; s != null; s = s.getSubAbility()) {
                if (!harmful(s) || !s.usesTargeting() || s.getTargets() == null) {
                    continue;
                }
                for (Card c : s.getTargets().getTargetCards()) {
                    if (c.getController() == ai && c.isInZone(ZoneType.Battlefield)) {
                        out.put(c, top.getHostCard());
                    }
                }
            }
        }
        return out;
    }

    private static boolean harmful(final SpellAbility s) {
        final ApiType api = s.getApi();
        if (api == null) {
            return false;
        }
        return switch (api) {
            case Destroy, ChangeZone, GainControl, Sacrifice, Fight, Attach, Debuff, Tap, Animate -> true;
            case Pump -> s.getParamOrDefault("NumDef", "").startsWith("-");
            case PutCounter -> s.getParamOrDefault("CounterType", "").equals("M1M1");
            default -> false;
        };
    }

    static int worth(final Card c) {
        if (c.isCreature()) {
            return ComputerUtilCard.evaluateCreature(c);
        }
        return 60 + 30 * c.getCMC();
    }
}
