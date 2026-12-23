package planes.server.ai;

import java.util.ArrayList;
import java.util.Collection;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.WeakHashMap;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ability.ChooseTypeAi;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollectionView;
import forge.game.cost.Cost;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTap;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * "Choose a creature type" or "choose a card type" cards, where the type decides what the rest does: counts of the
 * bot's own permanents of it (Roar of the Crowd, Pack's Disdain, Coordinated Barrage, Pact of the Serpent), creatures
 * of it pumped or shrunk (Tribal Unity, Defensive Maneuvers, Outbreak) or untapped (Riptide Chronologist), cards of it
 * found in a library (Winding Way, Vigean Intuition, Riptide Shapeshifter) or in the opponent's hand (Blood Oath,
 * Fertile Imagination, Tsabo's Decree), creatures of it taken (Peer Pressure). Forge needed a logic named in each
 * card and had none for these. Here the bot picks the type that does the most, sets it on the card while Forge's own
 * logic for the rest decides whether and how to play it (aiming the damage, sizing X), and names it at resolution.
 */
public class TypeLogic extends ChooseTypeAi {

    enum Kind { COUNT_MINE, PUMP_MINE, SHRINK_ALL, UNTAP_MINE, DIG_MINE, OPP_HAND, OPP_ALL, PEER, NONE }

    record Choice(String type, double score) { }

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");
    private static final List<String> CARD_TYPES = List.of("Artifact", "Creature", "Enchantment", "Instant", "Land",
            "Planeswalker", "Sorcery");

    private static final Map<SpellAbility, String> CHOSEN = new WeakHashMap<>();

    /** The types worth trying: all of a few, else those of the cards the player can see and the ones their text names. */
    static List<String> some(final Player ai, final Collection<String> valid) {
        if (valid.size() <= 12) {
            return new ArrayList<>(valid);
        }
        if (valid.contains("Creature") && valid.contains("Land")) {
            return java.util.stream.Stream.of("Creature", "Land", "Artifact", "Enchantment", "Instant", "Sorcery", "Planeswalker")
                    .filter(valid::contains).toList();
        }
        final Map<String, Integer> count = new java.util.HashMap<>();
        for (Player p : ai.getGame().getPlayers()) {
            for (ZoneType z : p == ai ? List.of(ZoneType.Battlefield, ZoneType.Hand, ZoneType.Graveyard) : List.of(ZoneType.Battlefield)) {
                for (Card c : p.getCardsIn(z)) {
                    for (String t : c.getType().getSubtypes()) {
                        if (valid.contains(t)) {
                            count.merge(t, z == ZoneType.Battlefield ? 3 : 1, Integer::sum);
                        }
                    }
                    if (z == ZoneType.Battlefield) {
                        for (String word : c.getOracleText().split("[^A-Za-z]+")) {
                            final String t = word.endsWith("s") && !valid.contains(word) ? word.substring(0, word.length() - 1) : word;
                            if (valid.contains(t)) {
                                count.merge(t, 5, Integer::sum);
                            }
                        }
                    }
                }
            }
        }
        final List<String> out = new ArrayList<>(count.keySet());
        out.sort((a, b) -> Integer.compare(count.get(b), count.get(a)));
        return out;
    }

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        final Kind kind = kind(sa);
        if (kind == Kind.NONE) {
            return super.canPlay(ai, sa);
        }
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        final Choice best = best(ai, sa, kind);
        if (DEBUG) {
            System.out.println("[type] " + sa.getHostCard() + " " + kind + " -> " + best);
        }
        if (best == null || best.score() < minimum(kind)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        // the rest of the card reads the chosen type while Forge's logic for it decides (the damage of Roar of the Crowd)
        sa.getHostCard().setChosenType(best.type());
        synchronized (CHOSEN) {
            CHOSEN.put(sa, best.type());
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    /**
     * Forge's logic for the rest of the card refused some of these (the -X/-X of Pack's Disdain, Tsabo's Decree's
     * discard aimed at a player): aim it here, at the opponent's creature the count kills or at the opponent.
     */
    @Override
    public AiAbilityDecision chkDrawbackWithSubs(final Player ai, final forge.game.spellability.AbilitySub sub) {
        final AiAbilityDecision d = super.chkDrawbackWithSubs(ai, sub);
        SpellAbility root = sub;
        while (root.getParent() != null) {
            root = root.getParent();
        }
        if (d.willingToPlay() || kind(root) == Kind.NONE || !sub.usesTargeting()) {
            return d;
        }
        sub.resetTargets();
        if (sub.getTargetRestrictions().canTgtPlayer()) {
            for (Player opp : ai.getOpponents()) {
                if (sub.canTarget(opp)) {
                    sub.getTargets().add(opp);
                    return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
                }
            }
            return d;
        }
        final boolean shrink = sub.getApi() == ApiType.Pump && sub.getParamOrDefault("NumDef", "").startsWith("-")
                || sub.getApi() == ApiType.DealDamage;
        if (!shrink) {
            return d;
        }
        final String amount = sub.getApi() == ApiType.Pump ? sub.getParam("NumDef").substring(1) : sub.getParamOrDefault("NumDmg", "0");
        final int n = forge.game.ability.AbilityUtils.calculateAmount(sub.getHostCard(), amount, sub);
        Card best = null;
        for (Card c : ai.getOpponents().getCreaturesInPlay()) {
            if (sub.canTarget(c) && c.getNetToughness() - (sub.getApi() == ApiType.DealDamage ? c.getDamage() : 0) <= n
                    && (best == null || ComputerUtilCard.evaluateCreature(c) > ComputerUtilCard.evaluateCreature(best))) {
                best = c;
            }
        }
        if (best == null) {
            return d;
        }
        sub.getTargets().add(best);
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        if (cost != null && kind(sa) != Kind.NONE) {
            for (CostPart part : cost.getCostParts()) {
                if (part instanceof CostPartMana || part instanceof CostTap) {
                    continue;
                }
                if (part instanceof CostSacrifice sac && sac.payCostFromSource()) {
                    continue; // minimum() asked more of a self-sacrificing ability (Riptide Chronologist, Shapeshifter)
                }
                return super.willPayCosts(payer, sa, cost, source);
            }
            return true;
        }
        return super.willPayCosts(payer, sa, cost, source);
    }

    /** The type to name as the card resolves, or null to leave it to Forge. */
    static String chooseType(final Player ai, final SpellAbility sa, final Collection<String> valid) {
        if (sa == null || sa.getApi() != ApiType.ChooseType || kind(sa) == Kind.NONE) {
            return null;
        }
        String t;
        synchronized (CHOSEN) {
            t = CHOSEN.get(sa);
        }
        if (t == null) {
            final Choice now = best(ai, sa, kind(sa));
            t = now == null ? null : now.type();
        }
        return t != null && (valid == null || valid.isEmpty() || valid.contains(t)) ? t : null;
    }

    static Kind kind(final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.ChooseType || sa.getSubAbility() == null) {
            return Kind.NONE;
        }
        final String type = sa.getParamOrDefault("Type", "");
        if (!type.equals("Creature") && !type.equals("Card")) {
            return Kind.NONE;
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            final ApiType api = s.getApi();
            final String x = s.getSVar("X") + " " + s.getSVar("Y") + " " + s.getSVar("YourPeerGroup");
            if (api == ApiType.GainControl && s.getParamOrDefault("AllValid", "").contains("ChosenType")) {
                return Kind.PEER;
            }
            if (api == ApiType.Discard && s.getParamOrDefault("DiscardValid", "").contains("ChosenType")) {
                return Kind.OPP_HAND;
            }
            if (api == ApiType.RevealHand) {
                return Kind.OPP_HAND;
            }
            if (api == ApiType.PumpAll && s.getParamOrDefault("ValidCards", "").contains("ChosenType")) {
                return s.hasParam("IsCurse") || s.getParamOrDefault("NumDef", "").startsWith("-") ? Kind.SHRINK_ALL : Kind.PUMP_MINE;
            }
            if (api == ApiType.UntapAll && s.getParamOrDefault("ValidCards", "").contains("ChosenType")) {
                return Kind.UNTAP_MINE;
            }
            if (api == ApiType.Dig && s.getParamOrDefault("ChangeValid", "").contains("ChosenType")
                    || api == ApiType.DigUntil && s.getParamOrDefault("Valid", "").contains("ChosenType")) {
                return Kind.DIG_MINE;
            }
            if (x.contains("ChosenType+YouCtrl") || x.contains("YouCtrl+ChosenType")) {
                return Kind.COUNT_MINE;
            }
        }
        return Kind.NONE;
    }

    private static double minimum(final Kind kind) {
        return switch (kind) {
            case COUNT_MINE -> 2;
            case PUMP_MINE, UNTAP_MINE -> 2;
            case SHRINK_ALL, PEER, OPP_ALL -> 100;
            case DIG_MINE -> 0.25;
            case OPP_HAND -> 0.8;
            default -> Double.MAX_VALUE;
        };
    }

    private static List<String> candidates(final Player ai, final SpellAbility sa) {
        if ("Card".equals(sa.getParam("Type"))) {
            if (sa.hasParam("ValidTypes")) {
                return List.of(sa.getParam("ValidTypes").split(","));
            }
            return CARD_TYPES;
        }
        final Set<String> types = new LinkedHashSet<>();
        for (Player p : ai.getGame().getPlayers()) {
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                if (c.isCreature()) {
                    types.addAll(c.getType().getCreatureTypes());
                }
            }
        }
        for (Card c : ai.getCardsIn(ZoneType.Library)) {
            if (c.isCreature()) {
                types.addAll(c.getType().getCreatureTypes());
            }
        }
        for (Player opp : ai.getOpponents()) {
            for (Card c : opp.getCardsIn(ZoneType.Hand)) {
                if (c.isCreature()) {
                    types.addAll(c.getType().getCreatureTypes());
                }
            }
        }
        return new ArrayList<>(types);
    }

    static Choice best(final Player ai, final SpellAbility sa, final Kind kind) {
        Choice best = null;
        for (String t : candidates(ai, sa)) {
            final double s = score(ai, sa, kind, t);
            if (best == null || s > best.score()) {
                best = new Choice(t, s);
            }
        }
        return best;
    }

    private static boolean is(final Card c, final String type) {
        return c.getType().hasStringType(type) || c.getType().hasCreatureType(type);
    }

    private static double score(final Player ai, final SpellAbility sa, final Kind kind, final String t) {
        switch (kind) {
            case COUNT_MINE: {
                return ai.getCardsIn(ZoneType.Battlefield).stream().filter(c -> is(c, t)).count();
            }
            case PUMP_MINE: {
                long mine = ai.getCreaturesInPlay().stream().filter(c -> is(c, t)).count();
                long theirs = ai.getOpponents().getCreaturesInPlay().stream().filter(c -> is(c, t)).count();
                return mine - theirs;
            }
            case UNTAP_MINE: {
                return ai.getCreaturesInPlay().stream().filter(c -> is(c, t) && c.isTapped()).count();
            }
            case SHRINK_ALL: {
                int shrink = 1;
                for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
                    if (s.getApi() == ApiType.PumpAll) {
                        try {
                            shrink = Math.max(1, -Integer.parseInt(s.getParamOrDefault("NumDef", "-1")));
                        } catch (NumberFormatException ex) {
                            shrink = 1;
                        }
                    }
                }
                double v = 0;
                for (Player p : ai.getGame().getPlayers()) {
                    for (Card c : p.getCreaturesInPlay()) {
                        if (is(c, t) && c.getNetToughness() - c.getDamage() <= shrink && !c.hasKeyword("Indestructible")) {
                            v += (p == ai ? -1 : p.isOpponentOf(ai) ? 1 : 0) * ComputerUtilCard.evaluateCreature(c);
                        }
                    }
                }
                return v;
            }
            case DIG_MINE: {
                final CardCollectionView lib = ai.getCardsIn(ZoneType.Library);
                if (lib.isEmpty()) {
                    return 0;
                }
                final double share = (double) lib.stream().filter(c -> is(c, t)).count() / lib.size();
                return "Land".equals(t) ? share * 0.6 : share; // a creature card is worth more than a land
            }
            case OPP_HAND: {
                double v = 0;
                for (Player opp : ai.getOpponents()) {
                    final CardCollectionView hand = opp.getCardsIn(ZoneType.Hand);
                    final CardCollectionView lib = opp.getCardsIn(ZoneType.Library);
                    final double share = lib.isEmpty() ? 0 : (double) lib.stream().filter(c -> is(c, t)).count() / lib.size();
                    // what the bot has seen of the hand counts; the rest is guessed from the deck
                    final List<Card> known = NameCardLogic.knownInHand(ai, opp);
                    for (Card c : known) {
                        v += is(c, t) ? 1 : 0;
                    }
                    v += Math.max(0, hand.size() - known.size()) * share;
                    if ("Creature".equals(sa.getParam("Type"))) {
                        for (Card c : opp.getCreaturesInPlay()) {
                            if (is(c, t)) {
                                v += 1.5; // Tsabo's Decree destroys these as well
                            }
                        }
                    }
                }
                return v;
            }
            case PEER: {
                final long mine = ai.getCreaturesInPlay().stream().filter(c -> is(c, t)).count();
                double gain = 0;
                for (Player opp : ai.getOpponents()) {
                    final List<Card> theirs = opp.getCreaturesInPlay().stream().filter(c -> is(c, t)).toList();
                    if (theirs.size() >= mine) {
                        return 0;
                    }
                    for (Card c : theirs) {
                        gain += ComputerUtilCard.evaluateCreature(c);
                    }
                }
                return gain;
            }
            default:
                return 0;
        }
    }

    /** The type line and the rules text of what the ability targets, where a text-changing spell finds its words. */
    static String text(final SpellAbility sa) {
        final StringBuilder sb = new StringBuilder();
        for (forge.game.GameObject o : sa.getTargets()) {
            final Card c = o instanceof Card t ? t : o instanceof SpellAbility s ? s.getHostCard() : null;
            if (c != null) {
                sb.append(c.getType()).append(' ').append(c.getOracleText()).append(' ');
                // a word in a cost or a keyword's own name ("Forestwalk")
                c.getKeywords().forEach(k -> sb.append(k.getOriginal()).append(' '));
            }
        }
        return sb.toString();
    }
}
