package planes.server.ai;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ability.ChooseSourceAi;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.combat.Combat;
import forge.game.cost.Cost;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.SpellAbilityStackInstance;
import forge.game.zone.ZoneType;

/**
 * Bot logic for "the next time a source of your choice would deal damage..., prevent it / redirect it" (Circles of
 * Protection's relatives: Righteous Aura, Healing Grace, Harm's Way, Martyr's Cause, Sanctum Guardian, General's
 * Regalia, Reflect Damage...).
 *
 * Forge's logic only looks at damage aimed at the bot itself, and never picks the target of the shield that comes
 * after the choice (the creature to protect, or where redirected damage goes), so most of these cards did nothing
 * or were never used. This finds the damage about to happen to the bot or one of its creatures (a spell or ability
 * on the stack, or an attacker once blocks are declared), uses the card when that damage matters (lethal, kills a
 * creature, or the card costs nothing but mana), points the shield at the right thing, and at resolution chooses that
 * damage's source.
 */
public class ChooseSourceLogic extends ChooseSourceAi {

    /** Below this a one-off card isn't worth spending (about a 2/2 creature, or four damage to the bot). */
    static final int WORTH_A_CARD = 120;
    static final int LETHAL = 100000;
    static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** Damage about to be dealt to the bot or one of its permanents. */
    record Threat(Card source, GameEntity victim, int damage, int worth) { }

    /** Who a card's shield can protect, read from its text. */
    enum Covers { YOU, YOU_AND_PERMANENTS, TARGET_CREATURE, ANY_TARGET, ENCHANTED, ANYTHING }

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final Threat t = bestThreat(ai, sa);
        if (DEBUG) {
            System.err.println("[ChooseSourceLogic] " + sa.getHostCard() + " covers=" + covers(sa) + " threats=" + threats(ai) + " best=" + t);
        }
        if (t == null) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        if (t.worth() < threshold(sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        if (losesGameUnlessPaid(sa) && !canPayPactNextTurn(ai)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        if (sa.getPayCosts() != null && sa.getPayCosts().getCostMana() != null
                && sa.getPayCosts().getCostMana().getAmountOfX() > 0) {
            // Shining Shoal: X is the damage to stop, as far as the mana goes
            final int max = forge.ai.ComputerUtilCost.setMaxXValue(sa, ai, false);
            if (max <= 0) {
                return new AiAbilityDecision(0, AiPlayDecision.CantAffordX);
            }
            sa.setXManaCostPaid(Math.min(max, t.damage()));
        }
        if (!aimShield(ai, sa, t)) {
            return new AiAbilityDecision(0, AiPlayDecision.TargetingFailed);
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        // a choice after another effect (Shieldmage Advocate): the choice is made as it resolves
        final Threat t = bestThreat(ai, sa);
        if (t != null) {
            aimShield(ai, sa, t);
        }
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final Cost cost, final Card source) {
        final Threat t = bestThreat(payer, sa);
        if (t == null) {
            return super.willPayCosts(payer, sa, cost, source);
        }
        // a creature sacrificed for the shield must not be the one it protects, and be worth less than what it saves
        for (forge.game.cost.CostPart part : cost.getCostParts()) {
            if (part instanceof forge.game.cost.CostSacrifice sac) {
                if (sac.payCostFromSource()) {
                    final int own = source.isCreature() ? ComputerUtilCard.evaluateCreature(source) : WORTH_A_CARD / 2;
                    if (t.worth() <= own) {
                        return false;
                    }
                    continue;
                }
                // what the payment will pick (it prefers a creature that is about to die anyway: the victim)
                final forge.game.card.CardCollection chosen = forge.ai.ComputerUtil.chooseSacrificeType(payer, sac.getType(), sa, null, false, 1, null);
                if (chosen == null || chosen.isEmpty()) {
                    return false;
                }
                for (Card c : chosen) {
                    if (c == t.victim() || (c.isCreature() ? ComputerUtilCard.evaluateCreature(c) : 0) >= t.worth()) {
                        return false;
                    }
                }
            }
        }
        if (super.willPayCosts(payer, sa, cost, source)) {
            return true;
        }
        // a discard (Charm Peddler) for a creature or the game; paying life to survive, if it leaves the bot alive
        return t.worth() >= WORTH_A_CARD
                && forge.ai.ComputerUtilCost.checkLifeCost(payer, cost, source, t.worth() >= LETHAL ? 1 : 4, sa);
    }

    @Override
    public Card chooseSingleCard(final Player chooser, final SpellAbility sa, final Iterable<Card> options, final boolean isOptional,
                                 final Player targetedPlayer, final Map<String, Object> params) {
        final Threat t = bestThreat(chooser, sa.getRootAbility());
        if (t != null) {
            for (Card c : options) {
                if (c == t.source() || c.equals(t.source())) {
                    shielded(chooser.getGame()).add(c.getId());
                    return c;
                }
            }
        }
        return super.chooseSingleCard(chooser, sa, options, isOptional, targetedPlayer, params);
    }

    /** What a one-off card needs to be worth using; a reusable ability needs only some damage to stop. */
    static int threshold(final SpellAbility sa) {
        final Cost cost = sa.getRootAbility().getPayCosts();
        if (!sa.isSpell() && sa.isActivatedAbility() && cost != null && cost.isReusuableResource()) {
            return 1;
        }
        return WORTH_A_CARD;
    }

    // ------------------------------------------------------------------------------------------------ the threat

    static Covers covers(final SpellAbility sa) {
        final String all = sa.getRootAbility().getParamOrDefault("SpellDescription", "").toLowerCase(Locale.ROOT);
        // the part that says whose damage is stopped: "...would deal damage to <this>" / "...dealt to <this> this turn"
        String d = all;
        final int dmg = all.indexOf("damage");
        final int to = dmg < 0 ? -1 : all.indexOf(" to ", dmg);
        if (to >= 0) {
            int end = all.length();
            for (String stop : new String[] { " this turn", ",", ".", " by " }) {
                final int i = all.indexOf(stop, to + 1);
                if (i >= 0 && i < end) {
                    end = i;
                }
            }
            d = all.substring(to, end);
        }
        if (d.contains("to target creature") || d.contains("from target creature")) {
            return Covers.TARGET_CREATURE;
        }
        if (d.contains("to any target")) {
            return Covers.ANY_TARGET;
        }
        if (d.contains("to enchanted creature")) {
            return Covers.ENCHANTED;
        }
        if (d.contains("to you and/or")) {
            return Covers.YOU_AND_PERMANENTS;
        }
        if (d.contains("to you")) {
            return Covers.YOU;
        }
        return Covers.ANYTHING;
    }

    private static boolean canCover(final Player ai, final SpellAbility sa, final Covers covers, final GameEntity victim) {
        switch (covers) {
            case YOU:
                return victim == ai;
            case YOU_AND_PERMANENTS:
            case ANYTHING:
                return victim == ai || victim instanceof Card c && c.getController() == ai;
            case ANY_TARGET:
            case TARGET_CREATURE: {
                if (covers == Covers.TARGET_CREATURE && !(victim instanceof Card)) {
                    return false;
                }
                final SpellAbility shield = shield(sa);
                if (shield != null && shield.getActivatingPlayer() == null) {
                    shield.setActivatingPlayer(ai);
                }
                return shield == null || shield.canTarget(victim);
            }
            case ENCHANTED:
                return victim instanceof Card c && sa.getHostCard().getEnchantingCard() == c;
            default:
                return false;
        }
    }

    /** The damage this card can stop that matters most, or null. */
    static Threat bestThreat(final Player ai, final SpellAbility sa) {
        final Covers covers = covers(sa);
        final Card host = sa.getHostCard();
        final String choices = sa.getParam("Choices");
        Threat best = null;
        for (Threat t : threats(ai)) {
            if (t.source() == null || t.source() == host || !canCover(ai, sa, covers, t.victim())
                    || shielded(ai.getGame()).contains(t.source().getId())) {
                continue;
            }
            if (choices != null) {
                try {
                    if (!t.source().isValid(choices.split(","), host.getController(), host, sa)) {
                        continue;
                    }
                } catch (RuntimeException ex) {
                    continue;
                }
            }
            if (best == null || t.worth() > best.worth()) {
                best = t;
            }
        }
        return best;
    }

    /** Damage about to be dealt to the bot or its creatures by an opponent's spell or ability, or by attackers. */
    static List<Threat> threats(final Player ai) {
        final List<Threat> list = new ArrayList<>();
        final Game game = ai.getGame();
        for (SpellAbilityStackInstance si : game.getStack()) {
            for (SpellAbility s = si.getSpellAbility(); s != null; s = s.getSubAbility()) {
                if (s.getApi() == ApiType.DamageAll && s.getActivatingPlayer() != null && s.getActivatingPlayer().isOpponentOf(ai)
                        && !s.hasParam("NoPrevention")) {
                    addDamageAll(list, ai, s); // Pyroclasm and the like
                    continue;
                }
                if (s.getApi() != ApiType.DealDamage || s.getActivatingPlayer() == null || !s.getActivatingPlayer().isOpponentOf(ai)
                        || s.hasParam("NoPrevention")) {
                    continue;
                }
                final Card source = s.hasParam("DamageSource")
                        ? AbilityUtils.getDefinedCards(s.getHostCard(), s.getParam("DamageSource"), s).stream().findFirst().orElse(s.getHostCard())
                        : s.getHostCard();
                int dmg;
                try {
                    dmg = AbilityUtils.calculateAmount(s.getHostCard(), s.getParamOrDefault("NumDmg", "0"), s);
                } catch (RuntimeException ex) {
                    continue;
                }
                final List<GameEntity> victims = new ArrayList<>();
                if (s.usesTargeting() && s.getTargets() != null) {
                    s.getTargets().getTargetPlayers().forEach(victims::add);
                    s.getTargets().getTargetCards().forEach(victims::add);
                } else if (s.hasParam("Defined")) {
                    victims.addAll(AbilityUtils.getDefinedEntities(s.getHostCard(), s.getParam("Defined"), s));
                }
                for (GameEntity v : victims) {
                    add(list, ai, source, v, ComputerUtilCombat.predictDamageTo(v, dmg, source, false), 0);
                }
            }
        }
        final Combat combat = game.getCombat();
        if (combat != null && game.getPhaseHandler().getPhase() != null
                && !game.getPhaseHandler().getPhase().isBefore(PhaseType.COMBAT_DECLARE_BLOCKERS)
                && game.getPhaseHandler().getPhase().isBefore(PhaseType.COMBAT_END)) {
            final List<Card> unblocked = new ArrayList<>();
            int total = 0;
            for (Card a : combat.getAttackersOf(ai)) {
                if (!combat.isBlocked(a)) {
                    unblocked.add(a);
                    total += ComputerUtilCombat.damageIfUnblocked(a, ai, combat, false);
                }
            }
            for (Card a : unblocked) {
                add(list, ai, a, ai, ComputerUtilCombat.damageIfUnblocked(a, ai, combat, false), total);
            }
            for (Card a : combat.getAttackers()) {
                if (!a.getController().isOpponentOf(ai) || !combat.isBlocked(a)) {
                    continue;
                }
                for (Card b : combat.getBlockers(a)) {
                    if (b.getController() == ai && ComputerUtilCombat.canDestroyBlocker(ai, b, a, combat, false)) {
                        add(list, ai, a, b, a.getNetCombatDamage(), 0);
                    }
                }
            }
        }
        return list;
    }

    /** "N damage to each creature (and each player)": every creature of the bot's it reaches, and the bot. */
    private static void addDamageAll(final List<Threat> list, final Player ai, final SpellAbility s) {
        final Card source = s.hasParam("DamageSource")
                ? AbilityUtils.getDefinedCards(s.getHostCard(), s.getParam("DamageSource"), s).stream().findFirst().orElse(s.getHostCard())
                : s.getHostCard();
        final int dmg;
        try {
            dmg = AbilityUtils.calculateAmount(s.getHostCard(), s.getParamOrDefault("NumDmg", "0"), s);
        } catch (RuntimeException ex) {
            return;
        }
        if (s.hasParam("ValidCards")) {
            for (Card c : CardLists.getValidCards(ai.getCardsIn(ZoneType.Battlefield), s.getParam("ValidCards"), s.getActivatingPlayer(), s.getHostCard(), s)) {
                add(list, ai, source, c, ComputerUtilCombat.predictDamageTo(c, dmg, source, false), 0);
            }
        }
        if (s.hasParam("ValidPlayers")) {
            try {
                if (ai.isValid(s.getParam("ValidPlayers"), s.getActivatingPlayer(), s.getHostCard(), s)) {
                    add(list, ai, source, ai, ComputerUtilCombat.predictDamageTo(ai, dmg, source, false), 0);
                }
            } catch (RuntimeException ex) {
                // not a player it can read
            }
        }
    }

    /** totalToPlayer: all the damage coming at the bot at once (combat), to tell which part is the lethal one. */
    private static void add(final List<Threat> list, final Player ai, final Card source, final GameEntity victim,
                            final int dmg, final int totalToPlayer) {
        if (dmg <= 0) {
            return;
        }
        if (victim instanceof Player p && p == ai) {
            final int total = Math.max(totalToPlayer, dmg);
            final boolean savesLife = total >= ai.getLife() && total - dmg < ai.getLife();
            list.add(new Threat(source, victim, dmg, savesLife ? LETHAL : dmg * 30));
        } else if (victim instanceof Card c && c.getController() == ai && c.isInZone(ZoneType.Battlefield)) {
            final boolean dies = c.isCreature() && dmg >= c.getNetToughness() - c.getDamage();
            final int value = c.isCreature() ? ComputerUtilCard.evaluateCreature(c) : 0;
            list.add(new Threat(source, victim, dmg, dies ? value : 0));
        }
    }

    /**
     * The sources the bot already chose a shield against this turn: a second shield against the same damage would
     * be wasted (Righteous Aura activated twice against one Lava Axe).
     */
    private static final Map<Game, Map.Entry<Integer, java.util.Set<Integer>>> SHIELDED = new java.util.WeakHashMap<>();

    static synchronized java.util.Set<Integer> shielded(final Game game) {
        final int turn = game.getPhaseHandler().getTurn();
        Map.Entry<Integer, java.util.Set<Integer>> e = SHIELDED.get(game);
        if (e == null || e.getKey() != turn) {
            e = Map.entry(turn, java.util.Collections.synchronizedSet(new java.util.HashSet<>()));
            SHIELDED.put(game, e);
        }
        return e.getValue();
    }

    // ------------------------------------------------------------------------------------------------ the shield

    /** The effect after the choice that has a target (the creature to protect, or where the damage goes), if any. */
    static SpellAbility shield(final SpellAbility sa) {
        for (SpellAbility s = sa.getRootAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Effect && s.usesTargeting()) {
                return s;
            }
        }
        return null;
    }

    /** Points the shield's target: the victim, or for redirected damage the opponent (or the bot's own creature). */
    static boolean aimShield(final Player ai, final SpellAbility sa, final Threat t) {
        final SpellAbility shield = shield(sa);
        if (shield == null) {
            return true;
        }
        if (shield.hasParam("TargetingPlayer")) {
            return true; // Nova Pentacle: the opponent picks it
        }
        if (shield.getActivatingPlayer() == null) {
            shield.setActivatingPlayer(ai);
        }
        final String prompt = shield.getParamOrDefault("TgtPrompt", "").toLowerCase(Locale.ROOT);
        shield.resetTargets();
        final boolean redirect = prompt.contains("redirect damage to") || prompt.contains("redirect the damage to")
                || prompt.contains("prevented damage to");
        if (!redirect) {
            if (!shield.canTarget(t.victim())) {
                return false;
            }
            shield.getTargets().add(t.victim());
            return true;
        }
        if (prompt.contains("you control")) {
            // General's Regalia: one of our creatures takes it, the one that survives it or matters least
            Card pick = null;
            for (Card c : CardLists.getTargetableCards(ai.getCreaturesInPlay(), shield)) {
                if (pick == null || survives(c, t.damage()) && !survives(pick, t.damage())
                        || survives(c, t.damage()) == survives(pick, t.damage())
                        && ComputerUtilCard.evaluateCreature(c) < ComputerUtilCard.evaluateCreature(pick)) {
                    pick = c;
                }
            }
            if (pick == null) {
                return false;
            }
            shield.getTargets().add(pick);
            return true;
        }
        // Harm's Way, Refraction Trap, Shining Shoal: an opponent's creature it kills, else the opponent
        Card kill = null;
        for (Player opp : ai.getOpponents()) {
            for (Card c : CardLists.getTargetableCards(opp.getCreaturesInPlay(), shield)) {
                if (!survives(c, t.damage()) && (kill == null || ComputerUtilCard.evaluateCreature(c) > ComputerUtilCard.evaluateCreature(kill))) {
                    kill = c;
                }
            }
        }
        if (kill != null) {
            shield.getTargets().add(kill);
            return true;
        }
        for (Player opp : ai.getOpponents()) {
            if (shield.canTarget(opp)) {
                shield.getTargets().add(opp);
                return true;
            }
        }
        return false;
    }

    private static boolean survives(final Card c, final int dmg) {
        return dmg < c.getNetToughness() - c.getDamage();
    }

    // ------------------------------------------------------------------------------------------------ pacts

    private static boolean losesGameUnlessPaid(final SpellAbility sa) {
        for (SpellAbility s = sa.getRootAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.DelayedTrigger) {
                final SpellAbility exec = s.getAdditionalAbility("Execute");
                if (exec != null && exec.getApi() == ApiType.LosesGame) {
                    return true;
                }
            }
        }
        return false;
    }

    /** Intervention Pact: {1}{W}{W} next upkeep from lands, or the bot loses the game. */
    private static boolean canPayPactNextTurn(final Player ai) {
        int lands = 0;
        int white = 0;
        for (Card c : ai.getLandsInPlay()) {
            lands++;
            if (c.getManaAbilities().stream().anyMatch(m -> m.canProduce("W"))) {
                white++;
            }
        }
        return lands >= 3 && white >= 2;
    }
}
