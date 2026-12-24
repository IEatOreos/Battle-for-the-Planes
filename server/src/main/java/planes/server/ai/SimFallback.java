package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.WeakHashMap;

import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilMana;
import forge.ai.PlayerControllerAi;
import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.ai.simulation.MultiTargetSelector;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * The simulation fallback for one-off spells Forge has no logic for (fogs, "prevent all combat damage that creature
 * would deal", shields, odd removal, creatures with an odd text...). When the bot's own logic passes, once blockers
 * are declared or in answer to an opponent's spell (instants), or in its own main phases (sorceries and permanents),
 * each such spell in its hand is tried in a copy of the game:
 * cast and resolved, the rest of the combat played out, and scored with Forge's board evaluation. The bot casts the one, with
 * the target, that leaves it clearly better off than not casting anything. Only cards Forge flagged as unplayable for
 * the AI are tried.
 */
public final class SimFallback {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** How much better off (Forge's evaluation points) the bot must be: more than a card in hand, with a margin. */
    static final int MARGIN = 40;

    /**
     * Whether the bot can pay for it; false when Forge can't work its cost out (an X counted at cast time, as Spoils of
     * War's, throws before the card is cast), so one odd card doesn't stop the bot's turn.
     */
    static boolean payable(final SpellAbility sa, final Player ai) {
        try {
            return ComputerUtilMana.canPayManaCost(sa, ai, 0, false);
        } catch (RuntimeException ex) {
            return false;
        }
    }
    /** How much worse off a usable-only card may leave the bot (a card in hand is worth 5). */
    static final int USABLE_SLACK = Integer.getInteger("planes.ai.usableslack", 5);

    /** Each card is tried once per combat step: game -> "turn/phase" -> tried card ids. */
    /** Tried marks for a permanent's activated abilities: below the ids of the other battlefield tries. */
    private static final int ABILITY = -2_000_000;

    /**
     * Abilities the bot's own logic already judges, with its timing: pumps, damage prevention, regeneration and
     * protection. The copy would use them early (Putrid Leech paid life for a pump that won nothing, Righteous Aura
     * shielded too soon). And coin flips, which the copy's own random numbers would decide (Goblin Archaeologist),
     * and lands turned into creatures, which look good in a copy whose combat never comes (Ignition Team).
     */
    private static final java.util.Set<ApiType> OWN_LOGIC = java.util.EnumSet.of(ApiType.Pump, ApiType.PumpAll,
            ApiType.FlipCoin, ApiType.Animate, ApiType.AnimateAll,
            ApiType.ChooseSource, ApiType.PreventDamage, ApiType.Regenerate,
            ApiType.Regeneration, ApiType.Protection, ApiType.ProtectionAll);

    private static final java.util.Set<ApiType> PUMPS = java.util.EnumSet.of(ApiType.Pump, ApiType.PumpAll);
    private static final boolean PUMPS_ON = !Boolean.getBoolean("planes.ai.nopumps");

    private static final boolean STACK_COPY = !Boolean.getBoolean("planes.ai.nostackcopy");

    static final boolean ABILITIES = !Boolean.getBoolean("planes.ai.noabilities");

    private static final Map<Game, Map<String, List<Integer>>> TRIED = Collections.synchronizedMap(new WeakHashMap<>());

    private SimFallback() {
    }

    /** The instant to cast now, its targets set, or null. */
    static SpellAbility choose(final Player ai) {
        final Game game = ai.getGame();
        if (game.isGameOver()) {
            return null;
        }
        // an opponent's spell on top of the stack: instants that answer it (counters, redirects, a save). Not an
        // ability: Hunter's Ambush was cast in answer to an Icy Manipulator for nothing
        final boolean respond = !game.getStack().isEmpty() && game.getStack().peekAbility() != null
                && game.getStack().peekAbility().isSpell() && game.getStack().peekAbility().getActivatingPlayer() != null
                && game.getStack().peekAbility().getActivatingPlayer().isOpponentOf(ai);
        if (!game.getStack().isEmpty() && !respond) {
            return null;
        }
        final PhaseType phase = game.getPhaseHandler().getPhase();
        // after blocks, any turn, or in answer to a spell: instants; in the bot's own main phases: sorceries and
        // permanents. Not instants in the main phase or at the end step: the copy plays out a combat the bot would
        // never fight (Hunter's Ambush looked like it saved the bot's attackers) or stops before a drawback comes
        // (Rally the Ancestors' creatures are exiled at the next upkeep)
        // (and on the opponent's turn once attackers are declared, for the spells that must come then: Harsh Justice)
        final boolean combat = game.getCombat() != null && (phase == PhaseType.COMBAT_DECLARE_BLOCKERS
                || phase == PhaseType.COMBAT_DECLARE_ATTACKERS && !game.getPhaseHandler().isPlayerTurn(ai));
        final boolean main = (phase == PhaseType.MAIN1 || phase == PhaseType.MAIN2) && game.getPhaseHandler().isPlayerTurn(ai);
        // the opponent's end step, with all the bot's mana untapped: a looter's or a drawing permanent's turn
        final boolean theirEnd = phase == PhaseType.END_OF_TURN && !game.getPhaseHandler().isPlayerTurn(ai) && !respond;
        // the opponent's turn before attackers, for the usable-only instants cast only then (Festival, Siren's Call)
        final boolean theirEarly = USABLE_EARLY && !game.getPhaseHandler().isPlayerTurn(ai) && !respond
                && (phase == PhaseType.UPKEEP || phase == PhaseType.MAIN1 || phase == PhaseType.COMBAT_BEGIN);
        if (!combat && !main && !respond && !theirEnd && !theirEarly) {
            return null;
        }
        final String step = game.getPhaseHandler().getTurn() + "/" + game.getPhaseHandler().getPhase()
                + (respond ? "/" + game.getStack().peekAbility().getId() : "");
        final List<Integer> tried = TRIED.computeIfAbsent(game, g -> new java.util.HashMap<>())
                .computeIfAbsent(step, s -> new ArrayList<>());
        if (theirEnd && !END_INSTANTS) {
            return atTheirEnd(ai, tried);
        }
        final List<SpellAbility> candidates = new ArrayList<>();
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            // and in the main phase, instants that make mana (a ritual: Sacrifice, Culling the Weak, Manamorphose), for
            // what the mana casts
            // and at the opponent's end step, instants whose worth lasts: tokens, cards, removal (Masterful
            // Replication), not a pump or anything that comes back later
            // (and creatures with flash, in the same windows: Dawnfluke's prevention as the Shock comes)
            // (and a usable-only instant at their end step whatever it does, when the copy finds it worth it)
            final boolean fitsWindow = theirEarly ? c.isInstant() && FreedCards.careful(c) && opponentTurnOnly(c)
                    : combat || respond ? c.isInstant() || c.isPermanent() && !c.isLand()
                    && c.hasKeyword(forge.game.keyword.Keyword.FLASH)
                    : theirEnd ? c.isInstant() && (lasting(c) || FreedCards.careful(c))
                    : c.isSorcery() || c.isPermanent() && !c.isLand() || c.isInstant() && hasRitual(c);
            if (!fitsWindow || leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(c.getId())) {
                continue;
            }
            tried.add(c.getId());
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (sa.isSpell() && !sa.isCastFaceDown() && fits(sa) && !pact(sa) && (combat || respond || theirEnd || theirEarly || !c.isInstant() || ritual(sa) || boost(sa))) {
                    sa.setActivatingPlayer(ai);
                    // an X left over from Forge's own try (Abandon Hope kept X=2 after a land was played, and its
                    // discard of X cards could no longer be paid): the simulation picks X itself
                    if (manaX(sa)) {
                        sa.setXManaCostPaid(null);
                    }
                    if (sa.canPlay() && payable(sa, ai) && !UpkeepGate.blocks(sa)) {
                        candidates.add(sa);
                    }
                }
            }
        }
        // the activated abilities of the bot's flagged permanents (a pinger, a looter): the same windows as instants,
        // and the bot's main phases
        // and pumps once the bot's blockers are known on its own turn, when the copy's combat is the real one: the
        // last points of damage (Lithatog, Chronatog), which Forge's logic won't pay an odd cost for
        final boolean afterBlocks = PUMPS_ON && phase == PhaseType.COMBAT_DECLARE_BLOCKERS && game.getCombat() != null
                && game.getPhaseHandler().isPlayerTurn(ai);
        if (ABILITIES && !theirEnd && !theirEarly) {
            for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
                if (c.isLand() || leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(ABILITY - c.getId())) {
                    continue;
                }
                tried.add(ABILITY - c.getId());
                for (SpellAbility sa : withFaceUp(c)) {
                    // and a flagged morph turned face up, for what its trigger does then (Willbender, Voidmage Apprentice)
                    final boolean faceUp = MORPHS && c.isFaceDown() && sa.isTurnFaceUp();
                    if (faceUp || sa.isActivatedAbility() && !sa.isManaAbility() && fits(sa) && (!OWN_LOGIC.contains(sa.getApi()) || afterBlocks && PUMPS.contains(sa.getApi()))) {
                        sa.setActivatingPlayer(ai);
                        if (sa.canPlay() && payable(sa, ai)) {
                            candidates.add(sa);
                        }
                    }
                }
            }
        }
        if (candidates.isEmpty()) {
            return theirEnd ? atTheirEnd(ai, tried) : phase == PhaseType.MAIN2 && main && !respond ? crackForCard(ai, tried)
                    : phase == PhaseType.MAIN1 && main && !respond ? drawWith(ai, tried, true) : null;
        }
        final int base = playOut(game, ai, null);
        if (base == Integer.MIN_VALUE) {
            return null;
        }
        SpellAbility best = null;
        int bestIndex = -1;
        Integer bestX = null;
        GameEntity bestSingle = null;
        SpellAbility bestStack = null;
        // a card the bots may use but that was not checked to be a good play: worth casting unless it leaves the bot
        // worse off by more than the card itself
        int bestScore = Integer.MIN_VALUE;
        final int bar = base + MARGIN;
        int budget = BUDGET;
        for (SpellAbility sa : candidates) {
            for (Integer x : xValues(sa, ai)) {
                // an X that is not mana is left as Forge's own logic set it
                if (x != null) {
                    sa.setXManaCostPaid(x);
                    if (!payable(sa, ai)) {
                        continue;
                    }
                }
                // a counterspell (Reject Imperfection, Wizard Replica): the spell it answers is its one target, in a
                // copy that holds that spell too
                if (respond && stackOnly(sa)) {
                    final SpellAbility top = game.getStack().peekAbility();
                    sa.resetTargets();
                    if (STACK_COPY && budget > 0 && top != null && sa.canTargetSpellAbility(top)) {
                        sa.getTargets().add(top);
                        budget--;
                        final int score = playOut(game, ai, sa);
                        if (DEBUG) {
                            System.out.println("[sim] " + sa.getHostCard() + " -> " + top + ": " + score + " vs " + base);
                        }
                        if (score != Integer.MIN_VALUE && score - MARGIN > Math.max(bestScore, bar)) {
                            bestScore = score - MARGIN;
                            best = sa;
                            bestStack = top;
                            bestIndex = -1;
                            bestSingle = null;
                            bestX = x;
                        }
                    }
                    continue;
                }
                // one target: every permanent, player or card it may target; several, or targets in later parts:
                // Forge's selector, a few groups of them
                final List<GameEntity> singles = single(sa) ? singleTargets(game, sa) : null;
                final MultiTargetSelector selector = singles == null && targeting(sa) ? new MultiTargetSelector(sa, null) : null;
                if (selector != null && (!selector.hasPossibleTargets() || divided(sa))) {
                    break;
                }
                for (int i = 0; budget > 0; i++) {
                    if (singles != null) {
                        if (i >= singles.size()) {
                            break;
                        }
                        sa.resetTargets();
                        sa.getTargets().add(singles.get(i));
                        if (!sa.isTargetNumberValid()) {
                            continue;
                        }
                    } else if (selector != null && !selector.selectNextTargets()) {
                        break;
                    }
                    if (selector != null && !targetsValid(sa)) {
                        continue;
                    }
                    budget--;
                    final int score = playOut(game, ai, sa);
                    if (score == Integer.MIN_VALUE) {
                        // the copy couldn't play it: no score, and none to take the margin from (it overflowed into
                        // the best score of all, and the bot played what the copy had failed at)
                        if (selector == null && singles == null) {
                            break;
                        }
                        continue;
                    }
                    if (DEBUG) {
                        System.out.println("[sim] " + sa.getHostCard() + (x != null ? " X=" + x : "")
                                + (singles != null ? " -> " + singles.get(i) : selector != null ? " -> " + selector.getLastSelectedTargets() : "")
                                + ": " + score + " vs " + base);
                    }
                    // every point of X is mana spent: it has to buy something (Blazing Shoal pumped for +2 when +0 did)
                    // an answer to a spell must be worth it by far: the copy resolves everything on the stack and
                    // plays the combat out, a lot to rest a guess on
                    // a pump only to win the game: anything less, Forge's logic times better (Putrid Leech)
                    if (sa.isActivatedAbility() && PUMPS.contains(sa.getApi()) && !(forge.ai.simulation.GameStateEvaluator.isWinning(score)
                            && !forge.ai.simulation.GameStateEvaluator.isWinning(base))) {
                        if (selector == null && singles == null) {
                            break;
                        }
                        continue;
                    }
                    // (not for a usable-only card, which only has to leave the bot no worse off: Abandon Hope's X
                    // is cards from both hands, Restless Dreams' a land for a creature the playout can't value)
                    final int worth = score - (x != null && !FreedCards.careful(sa.getHostCard()) ? 10 * x : 0) - (respond ? MARGIN : 0);
                    if (worth > bestScore && (worth > bar || FreedCards.careful(sa.getHostCard()) && worth >= base - USABLE_SLACK)) {
                        bestScore = worth;
                        best = sa;
                        bestIndex = selector != null ? i : -1;
                        bestSingle = singles != null ? singles.get(i) : null;
                        bestX = x;
                    }
                    if (selector == null && singles == null) {
                        break;
                    }
                }
            }
            if (manaX(sa)) {
                sa.setXManaCostPaid(null);
            }
            resetAllTargets(sa);
        }
        if (best != null) {
            if (bestX != null) {
                best.setXManaCostPaid(bestX);
            }
            if (bestSingle != null) {
                best.resetTargets();
                best.getTargets().add(bestSingle);
            }
            if (bestStack != null) {
                best.resetTargets();
                best.getTargets().add(bestStack);
            }
            if (bestIndex >= 0 && !new MultiTargetSelector(best, null).selectTargetsByIndex(bestIndex)) {
                resetAllTargets(best);
                return null;
            }
        }
        if (DEBUG && best != null) {
            System.out.println("[sim] casts " + best.getHostCard() + (bestX != null ? " X=" + bestX : "") + " " + best.getTargets());
        }
        if (best == null && theirEnd) {
            return atTheirEnd(ai, tried);
        }
        if (best == null && phase == PhaseType.MAIN1 && main && !respond) {
            return drawWith(ai, tried, true);
        }
        return best != null || phase != PhaseType.MAIN2 || !main || respond ? best : crackForCard(ai, tried);
    }

    /** A card that takes a look ahead of its own is left to {@link CarefulPlay}, and alone in a copy played out for another. */
    private static boolean leave(final Card c) {
        return (CarefulPlay.ON || LongLook.ON && c.getGame().isSimulationCopy()) && FreedCards.careful(c);
    }

    /**
     * An egg or a sphere (Darkwater Egg, Chromatic Sphere): a mana ability that also draws a card, which Forge's logic only
     * uses to pay for something. With nothing left to cast in its second main phase, the bot cracks it for the card.
     */
    private static SpellAbility crackForCard(final Player ai, final List<Integer> tried) {
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            if (leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(-c.getId())) {
                continue;
            }
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (sa.getApi() != forge.game.ability.ApiType.Mana || !sa.isActivatedAbility()) {
                    continue;
                }
                boolean draws = false;
                for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
                    draws |= s.getApi() == forge.game.ability.ApiType.Draw;
                }
                if (!draws || sa.getPayCosts() == null || !sa.getPayCosts().hasSpecificCostType(forge.game.cost.CostSacrifice.class)) {
                    continue;
                }
                sa.setActivatingPlayer(ai);
                if (sa.canPlay() && payable(sa, ai)) {
                    tried.add(-c.getId());
                    if (DEBUG) {
                        System.out.println("[sim] cracks " + c + " for a card");
                    }
                    return sa;
                }
            }
        }
        final SpellAbility draw = drawWith(ai, tried, false);
        if (draw != null) {
            return draw;
        }
        // a tutor or card selection the evaluation can't see the worth of: with nothing else to cast in the second main
        // phase and nothing in hand to cast next turn, it is the best use of the mana
        if (!hasNextPlay(ai)) {
            for (Card c : ai.getCardsIn(ZoneType.Hand)) {
                if (leave(c) || !FreedCards.forgeFlagged(c) || !(c.isSorcery() || c.isInstant()) || tried.contains(-c.getId())) {
                    continue;
                }
                for (SpellAbility sa : c.getSpellAbilities()) {
                    if (!sa.isSpell() || !(tutor(sa) || drawSpell(sa, ai))) {
                        continue;
                    }
                    sa.setActivatingPlayer(ai);
                    if (sa.canPlay() && payable(sa, ai)) {
                        tried.add(-c.getId());
                        if (DEBUG) {
                            System.out.println("[sim] tutors with " + c);
                        }
                        return sa;
                    }
                }
            }
            // a card with nothing to target now and a cycling cost (Rapid Decay on empty graveyards, Backslide with no
            // morph around): its cycling is all it can give
            if (CYCLE_DEAD) {
                for (Card c : ai.getCardsIn(ZoneType.Hand)) {
                    if (leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(CYCLE - c.getId()) || !deadNow(c, ai)) {
                        continue;
                    }
                    for (SpellAbility sa : c.getSpellAbilities()) {
                        if (!sa.isCycling()) {
                            continue;
                        }
                        sa.setActivatingPlayer(ai);
                        if (sa.canPlay() && payable(sa, ai)) {
                            tried.add(CYCLE - c.getId());
                            if (DEBUG) {
                                System.out.println("[sim] cycles " + c);
                            }
                            return sa;
                        }
                    }
                }
            }
        }
        return null;
    }

    private static final boolean CYCLE_DEAD = !Boolean.getBoolean("planes.ai.nocycledead");
    private static final int CYCLE = -6_000_000;

    /** Every spell of the card targets, and nothing can be targeted now. */
    private static boolean deadNow(final Card c, final Player ai) {
        boolean any = false;
        for (SpellAbility sa : c.getSpellAbilities()) {
            if (!sa.isSpell()) {
                continue;
            }
            any = true;
            sa.setActivatingPlayer(ai);
            if (!sa.usesTargeting() || sa.getTargetRestrictions().hasCandidates(sa)) {
                return false;
            }
        }
        return any;
    }

    /**
     * Draws the caster cards and gives none back but one shuffled away or a little life (See Beyond, Sanguimancy): with
     * nothing else to cast, cards are worth the mana.
     */
    /** Its abilities, and if it is a face-down morph, turning it face up (kept on its face-up side). */
    private static List<SpellAbility> withFaceUp(final Card c) {
        final List<SpellAbility> out = new ArrayList<>(c.getSpellAbilities());
        if (MORPHS && c.isFaceDown()) {
            for (SpellAbility sa : c.getState(forge.card.CardStateName.Original).getNonManaAbilities()) {
                if (sa.isTurnFaceUp()) {
                    out.add(sa);
                }
            }
        }
        return out;
    }

    private static final boolean TRACE = Boolean.getBoolean("planes.ai.simtrace");
    private static final boolean MORPHS = !Boolean.getBoolean("planes.ai.nomorphs");
    private static final boolean END_INSTANTS = !Boolean.getBoolean("planes.ai.noendinstants");
    private static final boolean USABLE_EARLY = !Boolean.getBoolean("planes.ai.nousableearly");

    /** An instant cast only on an opponent's turn (Festival, Reset, Siren's Call). */
    private static boolean opponentTurnOnly(final Card c) {
        for (SpellAbility sa : c.getSpells()) {
            if (sa.getRestrictions() != null && sa.getRestrictions().getOpponentTurn()) {
                return true;
            }
        }
        return false;
    }
    private static final java.util.Set<ApiType> LASTING = java.util.EnumSet.of(ApiType.Token, ApiType.Draw, ApiType.ChangeZone,
            ApiType.Destroy, ApiType.DealDamage, ApiType.PutCounter, ApiType.GainLife, ApiType.LoseLife, ApiType.Mill,
            ApiType.Discard, ApiType.Sacrifice, ApiType.CopyPermanent, ApiType.DestroyAll, ApiType.DamageAll,
            ApiType.ChangeZoneAll, ApiType.PutCounterAll);

    /** An instant whose every part lasts past the turn: nothing until end of turn, nothing that comes back later. */
    private static boolean lasting(final Card c) {
        for (SpellAbility sa : c.getSpells()) {
            final List<SpellAbility> parts = new ArrayList<>();
            if (sa.getApi() == ApiType.Charm) {
                sa.setActivatingPlayer(c.getController()); // counts the targets of each mode, and a card just drawn has nobody yet
                parts.addAll(forge.game.ability.effects.CharmEffect.makePossibleOptions(sa));
            } else {
                parts.add(sa);
            }
            boolean any = false;
            for (SpellAbility part : parts) {
                boolean ok = true;
                for (SpellAbility s = part; s != null; s = s.getSubAbility()) {
                    if (!LASTING.contains(s.getApi()) || s.hasParam("Duration") || s.hasParam("AtEOT")) {
                        ok = false;
                        break;
                    }
                }
                any |= ok;
                if (!ok && sa.getApi() != ApiType.Charm) {
                    return false;
                }
            }
            if (!any) {
                return false;
            }
        }
        return !c.getSpells().isEmpty();
    }

    private static boolean drawSpell(final SpellAbility sa, final Player ai) {
        // an opponent named only so its sub draws by their hand (Recurring Insight)
        final SpellAbility draw = sa.getSubAbility();
        if (sa.getApi() == ApiType.TargetOnly && !sa.costHasManaX() && draw != null && draw.getApi() == ApiType.Draw
                && "You".equals(draw.getParam("Defined")) && draw.getSubAbility() == null && !draw.usesTargeting()
                && sa.usesTargeting() && sa.getTargetRestrictions().getMaxTargets(sa.getHostCard(), sa) == 1) {
            Player most = null;
            int mostCards = 0;
            for (Player o : ai.getOpponents()) {
                sa.resetTargets();
                if (!sa.canTarget(o)) {
                    continue;
                }
                sa.getTargets().add(o);
                final int n = forge.game.ability.AbilityUtils.calculateAmount(sa.getHostCard(), draw.getParamOrDefault("NumCards", "1"), draw);
                if (n > mostCards) {
                    most = o;
                    mostCards = n;
                }
            }
            sa.resetTargets();
            if (most == null || mostCards < 2) {
                return false;
            }
            sa.getTargets().add(most);
            return true;
        }
        if (sa.costHasManaX() || sa.getApi() != ApiType.Draw || !"You".equals(sa.getParamOrDefault("Defined", "You"))) {
            return false;
        }
        // an opponent named only to count something of theirs (Balance of Power: their hand; Dream Salvage: their
        // discards): the one that gives the most cards
        if (sa.usesTargeting()) {
            if (!"You".equals(sa.getParam("Defined")) || sa.getTargetRestrictions().getMaxTargets(sa.getHostCard(), sa) != 1) {
                return false;
            }
            Player most = null;
            int mostCards = 0;
            for (Player o : ai.getOpponents()) {
                sa.resetTargets();
                if (!sa.canTarget(o)) {
                    continue;
                }
                sa.getTargets().add(o);
                final int n = forge.game.ability.AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParamOrDefault("NumCards", "1"), sa);
                if (n > mostCards) {
                    most = o;
                    mostCards = n;
                }
            }
            sa.resetTargets();
            if (most == null || sa.getSubAbility() != null) {
                return false;
            }
            sa.getTargets().add(most);
            return true;
        }
        if (sa.getPayCosts() != null && !sa.getPayCosts().getCostParts().stream()
                .allMatch(part -> part instanceof forge.game.cost.CostPartMana)) {
            return false;
        }
        final int n = forge.game.ability.AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParamOrDefault("NumCards", "1"), sa);
        if (n < 1) {
            return false;
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            final boolean putBack = s.getApi() == ApiType.ChangeZone && "Hand".equals(s.getParam("Origin"))
                    && "Library".equals(s.getParam("Destination")) && n >= 2;
            final boolean life = s.getApi() == ApiType.LoseLife && ai.getLife() - n > 8;
            if (s.usesTargeting() || !(putBack || life)) {
                return false;
            }
        }
        return true;
    }

    /** Searches its owner's library for a card to hand or to the top, with no "pay later or lose" (Summoner's Pact). */
    private static boolean tutor(final SpellAbility sa) {
        if (sa.usesTargeting() || sa.costHasManaX()) {
            return false;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == forge.game.ability.ApiType.DelayedTrigger || s.getApi() == forge.game.ability.ApiType.LosesGame) {
                return false;
            }
        }
        // mana back and a card (Manamorphose): free to cast once nothing else needs the mana
        if (sa.getApi() == ApiType.Mana && sa.getSubAbility() != null && sa.getSubAbility().getApi() == ApiType.Draw
                && sa.getSubAbility().getSubAbility() == null) {
            return true;
        }
        // surveil with nothing else (Contingency Plan): the lands it bins bring the next good draw closer
        if (sa.getApi() == ApiType.Surveil && sa.getSubAbility() == null) {
            return true;
        }
        final String origin = sa.getParamOrDefault("Origin", "");
        final String dest = sa.getParamOrDefault("Destination", "");
        return sa.getApi() == forge.game.ability.ApiType.ChangeZone && origin.equals("Library")
                && (dest.equals("Hand") || dest.equals("Library") || dest.equals("Exile"));
    }

    /** The opponent's end step: a looter or a drawing permanent, else a cantrip cast for its card. */
    private static SpellAbility atTheirEnd(final Player ai, final List<Integer> tried) {
        final SpellAbility d = drawWith(ai, tried, false);
        return d != null ? d : endCantrip(ai, tried);
    }

    private static final boolean CANTRIPS = !Boolean.getBoolean("planes.ai.nocantrips");
    private static final int CANTRIP = -5_000_000;
    private static final java.util.Set<ApiType> HARMLESS = java.util.EnumSet.of(ApiType.Animate, ApiType.AnimateAll,
            ApiType.Pump, ApiType.PumpAll, ApiType.Untap, ApiType.Tap, ApiType.Effect, ApiType.Protection,
            ApiType.ProtectionAll, ApiType.Debuff, ApiType.Regenerate, ApiType.PreventDamage, ApiType.ChooseColor,
            ApiType.ChooseType);

    /**
     * An instant that draws a card, its other parts over by the next turn (Cerulean Wisps, Provoke, Quickchange): at
     * the opponent's end step, with nothing better to do, cast for the card, aimed where the copy shows no harm.
     */
    private static SpellAbility endCantrip(final Player ai, final List<Integer> tried) {
        if (!CANTRIPS) {
            return null;
        }
        final Game game = ai.getGame();
        int base = Integer.MIN_VALUE;
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (!c.isInstant() || leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(CANTRIP - c.getId())) {
                continue;
            }
            tried.add(CANTRIP - c.getId());
            for (SpellAbility sa : c.getSpells()) {
                if (sa.isCastFaceDown() || sa.costHasManaX() || !cantrip(sa)) {
                    continue;
                }
                sa.setActivatingPlayer(ai);
                if (!sa.canPlay() || !payable(sa, ai)) {
                    continue;
                }
                if (base == Integer.MIN_VALUE) {
                    base = playOut(game, ai, null);
                    if (base == Integer.MIN_VALUE) {
                        return null;
                    }
                }
                if (!sa.usesTargeting()) {
                    if (playOut(game, ai, sa) >= base) {
                        return sa;
                    }
                    continue;
                }
                if (!single(sa)) {
                    continue;
                }
                GameEntity bestTarget = null;
                int bestScore = base - 1;
                for (GameEntity t : singleTargets(game, sa)) {
                    sa.resetTargets();
                    sa.getTargets().add(t);
                    if (!sa.isTargetNumberValid()) {
                        continue;
                    }
                    final int score = playOut(game, ai, sa);
                    if (DEBUG) {
                        System.out.println("[cantrip] " + c + " -> " + t + ": " + score + " vs " + base);
                    }
                    if (score > bestScore) {
                        bestScore = score;
                        bestTarget = t;
                    }
                }
                sa.resetTargets();
                if (bestTarget != null) {
                    sa.getTargets().add(bestTarget);
                    return sa;
                }
            }
        }
        return null;
    }

    /** Draws the bot a card now, every other part harmless and over by the next turn. */
    private static boolean cantrip(final SpellAbility sa) {
        boolean draws = false;
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Draw) {
                if (s.usesTargeting() || !"You".equals(s.getParamOrDefault("Defined", "You"))
                        || forge.game.ability.AbilityUtils.calculateAmount(s.getHostCard(), s.getParamOrDefault("NumCards", "1"), s) < 1) {
                    return false;
                }
                draws = true;
            } else if (!HARMLESS.contains(s.getApi())) {
                return false;
            }
        }
        return draws;
    }

    private static SpellAbility drawWith(final Player ai, final List<Integer> tried, final boolean beforeCombat) {
        if (!DRAWERS) {
            return null;
        }
        // before combat, only a small creature that taps to draw (Inspired Sprite): its card is worth more than the
        // point or two it would deal, and once it attacks it stays tapped through the opponent's turn
        // a permanent that draws (a looter, Jandor's Ring, Heart Warden): a card is worth more than unspent mana, but a
        // card drawn is worth less to the evaluation than the margin. A tap ability draws every turn; a permanent that
        // sacrifices itself goes only once the hand holds no spell and nothing waits to be cast
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            if (c.isLand() || leave(c) || !FreedCards.forgeFlagged(c) || tried.contains(DRAWER - c.getId())) {
                continue;
            }
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (!sa.isActivatedAbility() || sa.isManaAbility() || !drawsOnly(sa) || !cheapCost(sa, ai)) {
                    continue;
                }
                // a card for each counter, with none yet (Culling Dais): nothing to draw
                if (forge.game.ability.AbilityUtils.calculateAmount(c, sa.getParamOrDefault("NumCards", "1"), sa) < 1) {
                    continue;
                }
                final boolean sacrifices = sa.getPayCosts().hasSpecificCostType(forge.game.cost.CostSacrifice.class);
                if (beforeCombat && (sacrifices || !c.isCreature() || c.getNetPower() > 2 || c.isSick()
                        || !sa.getPayCosts().hasTapCost())) {
                    continue;
                }
                if (sacrifices && (ai.getCardsIn(ZoneType.Hand).stream().anyMatch(h -> !h.isLand()) || hasNextPlay(ai))) {
                    continue;
                }
                sa.setActivatingPlayer(ai);
                if (sa.canPlay() && payable(sa, ai)) {
                    tried.add(DRAWER - c.getId());
                    if (DEBUG) {
                        System.out.println("[sim] draws with " + c);
                    }
                    return sa;
                }
            }
        }
        return null;
    }

    private static final int DRAWER = -3_000_000;
    private static final boolean DRAWERS = !Boolean.getBoolean("planes.ai.nodrawers");

    /** Draws its controller cards, perhaps with a discard after, and nothing else: no target, no harm. */
    private static boolean drawsOnly(final SpellAbility sa) {
        if (sa.usesTargeting() || sa.getApi() != ApiType.Draw || sa.costHasManaX()
                || !"You".equals(sa.getParamOrDefault("Defined", "You"))) {
            return false;
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            final boolean putBack = s.getApi() == ApiType.ChangeZone && "Hand".equals(s.getParam("Origin"))
                    && "Library".equals(s.getParam("Destination"));
            if (s.usesTargeting() || (s.getApi() != ApiType.Discard && s.getApi() != ApiType.Draw
                    && s.getApi() != ApiType.LoseLife && s.getApi() != ApiType.Token && !putBack)) {
                return false;
            }
        }
        return true;
    }

    /** Mana, a tap, a discard, a little life, or the permanent itself; never another permanent. */
    private static boolean cheapCost(final SpellAbility sa, final Player ai) {
        if (sa.getPayCosts() == null) {
            return false;
        }
        for (forge.game.cost.CostPart part : sa.getPayCosts().getCostParts()) {
            if (part instanceof forge.game.cost.CostPartMana || part instanceof forge.game.cost.CostTap
                    || part instanceof forge.game.cost.CostUntap || part instanceof forge.game.cost.CostDiscard) {
                continue;
            }
            if (part instanceof forge.game.cost.CostSacrifice && part.payCostFromSource()) {
                continue;
            }
            if (part instanceof forge.game.cost.CostPayLife && ai.getLife() > 8) {
                continue;
            }
            return false;
        }
        return ai.getLife() > 8 || !hasSub(sa, ApiType.LoseLife);
    }

    private static boolean hasSub(final SpellAbility sa, final ApiType api) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == api) {
                return true;
            }
        }
        return false;
    }

    /** Something in hand the bot could cast next turn, with one more land. */
    private static boolean hasNextPlay(final Player ai) {
        final int mana = ai.getCardsIn(ZoneType.Battlefield).stream().filter(Card::isLand).mapToInt(c -> 1).sum() + 1;
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (!c.isLand() && c.getCMC() <= mana && !FreedCards.forgeFlagged(c)) {
                return true;
            }
        }
        return false;
    }

    /** At most this many copies of the game are played out per decision: a real game must not wait on the bot. */
    private static final int BUDGET = 48;

    /** Only the spell itself targets, one thing. */
    private static boolean single(final SpellAbility sa) {
        if (!sa.usesTargeting() || sa.getTargetRestrictions().getMaxTargets(sa.getHostCard(), sa) != 1) {
            return false;
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.usesTargeting()) {
                return false;
            }
        }
        return true;
    }

    /**
     * What the spell may target, asked of each card and player: Forge's own candidate list is drawn up with X still 0,
     * and leaves out every creature a "power X or less" (Exert Influence) could take.
     */
    private static List<GameEntity> singleTargets(final Game game, final SpellAbility sa) {
        final List<GameEntity> out = new ArrayList<>();
        final List<ZoneType> zones = sa.getTargetRestrictions().getZone();
        for (ZoneType z : zones == null || zones.isEmpty() ? List.of(ZoneType.Battlefield) : zones) {
            if (z == ZoneType.Stack) {
                continue;
            }
            for (Card t : game.getCardsIn(z)) {
                if (sa.canTarget(t)) {
                    out.add(t);
                }
            }
        }
        for (Player p : game.getPlayers()) {
            if (sa.canTarget(p)) {
                out.add(p);
            }
        }
        return out;
    }

    /**
     * "Pay at your next upkeep or lose the game" (Intervention Pact): left to the logic that checks the bot can pay.
     * The copy, which ends before that upkeep, would cast it even when it can't (a loss later scores above a loss now).
     */
    private static boolean pact(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.DelayedTrigger) {
                final SpellAbility exec = s.getAdditionalAbility("Execute");
                if (exec != null && exec.getApi() == ApiType.LosesGame) {
                    return true;
                }
            }
        }
        return false;
    }

    /** Targets one spell or ability on the stack, and nothing else. */
    private static boolean stackOnly(final SpellAbility sa) {
        if (!single(sa)) {
            return false;
        }
        final List<ZoneType> zones = sa.getTargetRestrictions().getZone();
        return zones != null && zones.size() == 1 && zones.get(0) == ZoneType.Stack;
    }

    /** Damage or counters divided as the bot chooses: Forge's selector splits them evenly, rarely the right play. */
    private static boolean divided(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.isDividedAsYouChoose()) {
                return true;
            }
        }
        return false;
    }

    private static boolean targeting(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting()) {
                return true;
            }
        }
        return false;
    }

    private static boolean targetsValid(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting() && !s.isTargetNumberValid()) {
                return false;
            }
        }
        return true;
    }

    private static void resetAllTargets(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting()) {
                s.resetTargets();
            }
        }
    }

    private static boolean manaX(final SpellAbility sa) {
        return sa.getPayCosts() != null && (sa.getPayCosts().getTotalMana().countX() > 0 || otherX(sa) != null);
    }

    private static final boolean OTHER_X = !Boolean.getBoolean("planes.ai.nootherx");

    /** An X paid in life or in cards from the hand, not mana (Toxic Deluge, Hatred, Sickening Dreams). */
    private static forge.game.cost.CostPart otherX(final SpellAbility sa) {
        if (!OTHER_X || sa.getPayCosts() == null || sa.getPayCosts().getTotalMana().countX() > 0
                || !"Count$xPaid".equals(sa.getHostCard().getSVar("X"))) {
            return null;
        }
        for (forge.game.cost.CostPart part : sa.getPayCosts().getCostParts()) {
            if ("X".equals(part.getAmount()) && (part instanceof forge.game.cost.CostPayLife
                    || part instanceof forge.game.cost.CostDiscard)) {
                return part;
            }
        }
        return null;
    }

    /** No X: just the spell. With X: the most the bot can pay, and a smaller X or two (burn beyond lethal is waste). */
    private static List<Integer> xValues(final SpellAbility sa, final Player ai) {
        final List<Integer> out = new ArrayList<>();
        if (!manaX(sa)) {
            // an X that is not mana (Burn at the Stake taps X creatures) is the bot's to choose as it pays
            out.add(null);
            return out;
        }
        final forge.game.cost.CostPart other = otherX(sa);
        if (other != null) {
            // life: up to all but the last few points; cards: up to every other card in the hand
            final int max = other instanceof forge.game.cost.CostPayLife ? Math.min(ai.getLife() - 3, 10)
                    : ai.getCardsIn(ZoneType.Hand).size() - 1;
            for (int x = max; x >= 1; x--) {
                out.add(x);
            }
            return out;
        }
        final int count = sa.getPayCosts().getTotalMana().countX();
        sa.setXManaCostPaid(null);
        final int max = ComputerUtilMana.determineLeftoverMana(sa, ai, false) / count;
        if (mentions(sa, "cmcEQX") || mentions(sa, "cmcLEX")) {
            // X picks what the spell hits (Postmortem Lunge returns a creature of mana value X, Forced March destroys
            // those of X or less): every X, from the most
            for (int x = Math.min(max, 8); x >= (mentions(sa, "cmcLEX") ? 0 : 1); x--) {
                out.add(x);
            }
            return out;
        }
        for (int x : new int[] {max, (max + 1) / 2, 1}) {
            if (x >= 1 && !out.contains(x)) {
                out.add(x);
            }
        }
        return out;
    }

    /** Some part of the spell has this in a parameter. */
    private static boolean mentions(final SpellAbility sa, final String what) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            for (String v : s.getMapParams().values()) {
                if (v.contains(what)) {
                    return true;
                }
            }
        }
        return false;
    }

    /**
     * The bot's evaluation once the combat is over, in a copy of the game, after casting the spell (or nothing). The
     * combat is played out in that same copy: Forge's evaluation would copy it again, and lose what the spell's
     * effect does there (Forfend's "prevent all damage to creatures" did nothing in the second copy).
     */
    static int playOut(final Game game, final Player ai, final SpellAbility sa) {
        return playOut(game, ai, sa, null, false);
    }

    /** The same, with the bot's position valued as the look ahead does ({@link LongLook#score}): a card in hand is a card. */
    static int playOut(final Game game, final Player ai, final SpellAbility sa, final Card focus, final boolean careful) {
        return playOut(game, ai, sa, focus, careful, null, null, 1, List.of());
    }

    /** A copy brings players who have left the game back to life: they leave it too. */
    static void leave(final Game game, final Game copy) {
        if (game.getRegisteredPlayers().size() == game.getPlayers().size()) {
            return;
        }
        for (Player p : game.getRegisteredPlayers()) {
            final Player there = game.getPlayers().contains(p) ? null : byId(copy, p);
            if (there != null && copy.getPlayers().contains(there)) {
                there.concede();
                copy.onPlayerLost(there);
            }
        }
    }

    /** The careful bot's score with this turn played on through its end step, nothing more cast. */
    static int playToEnd(final Game game, final Player ai) {
        return playToEnd(game, ai, null);
    }

    /** The same after using this ability: what the end step does to a card left untapped (Voodoo Doll) counts. */
    static int playToEnd(final Game game, final Player ai, final SpellAbility sa) {
        final java.util.Random real = forge.util.MyRandom.getRandom();
        forge.util.MyRandom.setRandom(new java.util.Random(game.getPhaseHandler().getTurn() * 31L + game.getId()));
        try {
            final GameSimulator sim = new GameSimulator(game, ai);
            leave(game, sim.getSimulatedGameState());
            if (sa != null && !sim.applySpellAbility(sa)) {
                return Integer.MIN_VALUE;
            }
            final Game g = sim.getSimulatedGameState();
            final Player me = sim.getSimulatedAiPlayer();
            final Player opp = me.getWeakestOpponent();
            if (opp == null || g.isGameOver()) {
                return finish(g, me, null, true); // that use has won (or lost) it: Voodoo Doll's last two points
            }
            g.getPhaseHandler().devAdvanceToPhase(PhaseType.END_OF_TURN, () -> GameSimulator.resolveStack(g, opp));
            GameSimulator.resolveStack(g, opp);
            return finish(g, me, null, true);
        } finally {
            forge.util.MyRandom.setRandom(real);
        }
    }

    /** The same, using an ability up to {@code times} times in a row, as often as the bot can pay for it. */
    static int playOut(final Game game, final Player ai, final SpellAbility sa, final Card focus, final boolean careful, final int times) {
        return playOut(game, ai, sa, focus, careful, null, null, times, List.of());
    }

    /** The same, with other abilities used right after it (Brawl: two Giants shoot the one Elemental). */
    static int playOut(final Game game, final Player ai, final SpellAbility sa, final Card focus, final boolean careful, final List<SpellAbility> mates) {
        return playOut(game, ai, sa, focus, careful, null, null, 1, mates);
    }

    /** The same, with these answers to what the careful card asks as it resolves; what it asked is added to the list. */
    static int playOut(final Game game, final Player ai, final SpellAbility sa, final Card focus, final boolean careful,
                       final Map<String, String> with, final List<Choices.Question> questions) {
        return playOut(game, ai, sa, focus, careful, with, questions, 1, List.of());
    }

    private static int playOut(final Game game, final Player ai, final SpellAbility sa, final Card focus, final boolean careful,
                               final Map<String, String> with, final List<Choices.Question> questions, final int times,
                               final List<SpellAbility> mates) {
        Game asking = null;
        // the copy draws on its own random numbers, so that trying a spell never changes what happens in the real game
        final java.util.Random real = forge.util.MyRandom.getRandom();
        forge.util.MyRandom.setRandom(new java.util.Random(game.getPhaseHandler().getTurn() * 31L + game.getId()));
        try {
            // with the spell being answered in the copy too: without it, a counterspell saved nothing (the Murder was
            // never there) and an answer looked worse than doing nothing
            final GameSimulator sim = new GameSimulator(game, ai, STACK_COPY && !game.getStack().isEmpty());
            leave(game, sim.getSimulatedGameState());
            carryAttacked(game, sim.getSimulatedGameState());
            if (careful) {
                if (!game.isSimulationCopy()) {
                    // the bot doesn't know the opponent's hand, nor what is on top of any library
                    forge.ai.simulation.HiddenInfoShuffler.shuffle(sim.getSimulatedGameState(), sim.getGameCopier(), ai,
                            new java.util.Random(game.getPhaseHandler().getTurn() * 31L + 17));
                }
                carryCasts(game, sim.getSimulatedGameState());
                Kept.carry(game, sim.getGameCopier());
                Outside.carry(game, sim.getGameCopier());
                FollowUp.carryGrants(game, sim.getGameCopier());
                carryDamage(game, sim.getGameCopier());
                carryBlocks(game, sim.getSimulatedGameState());
                carryAbility(game, sim.getGameCopier(), ai);
            }
            if (with != null && sa != null) {
                asking = sim.getSimulatedGameState();
                final Choices c = Choices.record(sim.getSimulatedAiPlayer(), sa.getHostCard().getId(), with);
                c.sink = questions;
            }
            if (sa != null && CarefulPlay.floats(sa)) {
                CarefulPlay.tapLands(sim.getSimulatedAiPlayer());
            }
            if (sa != null && !(careful ? Repeats.apply(sim, sa) : sim.applySpellAbility(sa))) {
                return Integer.MIN_VALUE;
            }
            for (int n = 1; n < times && sim.applySpellAbility(sa); n++) {
                continue;
            }
            for (SpellAbility mate : mates) {
                sim.applySpellAbility(mate);
            }
            final Game g = sim.getSimulatedGameState();
            final Player me = sim.getSimulatedAiPlayer();
            final Player opp = me.getWeakestOpponent();
            if (!g.getStack().isEmpty() && opp != null) {
                // what the opponent put on the stack resolves too, answered or not
                GameSimulator.resolveStack(g, opp);
            }
            if (opp == null || g.isGameOver()) {
                // won or lost with something still on the stack (Throes of Chaos: the Bolt it cascades into)
                return finish(g, me, focus, careful);
            }
            if (careful && sa != null && (atEndStep(sa) || effectAtEndStep(sa)) && !g.isGameOver()
                    && g.getPhaseHandler().getPhase().isBefore(PhaseType.END_OF_TURN)) {
                // what is gone until the end step (Flickerform's creature) misses the combat, and is back after it
                g.getPhaseHandler().devAdvanceToPhase(PhaseType.END_OF_TURN, () -> GameSimulator.resolveStack(g, opp));
                GameSimulator.resolveStack(g, opp);
            } else if (sa != null && atEndStep(sa) && (!g.getPhaseHandler().isPlayerTurn(me)
                    || g.getPhaseHandler().getPhase().isAfter(PhaseType.COMBAT_END))
                    && g.getPhaseHandler().getPhase().isBefore(PhaseType.END_OF_TURN)) {
                // what comes back (or goes) at the end step: the copy plays on to it (Ghostway's creatures return)
                g.getPhaseHandler().devAdvanceToPhase(PhaseType.END_OF_TURN, () -> GameSimulator.resolveStack(g, opp));
                GameSimulator.resolveStack(g, opp);
            }
            if (sa != null && boost(sa)) {
                // the extra mana comes only as the lands are tapped, which the estimate of what the bot can pay
                // doesn't see: the copy taps them all, and the pool shows what they make
                for (Card land : new ArrayList<>(me.getCardsIn(ZoneType.Battlefield))) {
                    if (land.isLand() && !land.isTapped() && !land.getManaAbilities().isEmpty()) {
                        final SpellAbility ma = land.getManaAbilities().get(0);
                        ma.setActivatingPlayer(me);
                        if (ma.canPlay()) {
                            forge.ai.ComputerUtil.playNoStack(me, ma, g, true);
                        }
                    }
                }
            }
            if (sa != null && (ritual(sa) && !me.getManaPool().isEmpty() || boost(sa))) {
                // mana in the pool, in a copy that has not moved on yet: scored by the best play it pays for (each
                // in a copy of its own), or by none
                final int next = followUp(g, me, focus, careful);
                if (boost(sa)) {
                    // more mana from the lands is worth something only if it casts more than the lands cast anyway
                    final GameSimulator plain = new GameSimulator(game, ai);
                    leave(game, plain.getSimulatedGameState());
                    if (next <= followUp(plain.getSimulatedGameState(), plain.getSimulatedAiPlayer(), focus, careful)) {
                        return finish(g, me, focus, careful);
                    }
                }
                return Math.max(next, finish(g, me, focus, careful));
            }
            if (careful && sa != null) {
                // cards it may now play from elsewhere (Grinning Totem): worth what playing them does
                for (Card c : playable(g, me, game)) {
                    playNow(g, me, opp, c);
                }
            }
            if (TRACE) {
                final int score = finish(g, me, focus, careful);
                System.out.println("[trace] " + sa + " -> " + score);
                final List<forge.game.GameLogEntry> log = new ArrayList<>(g.getGameLog().getLogEntries(null));
                Collections.reverse(log);
                for (forge.game.GameLogEntry e : log) {
                    System.out.println("[trace]   " + e.message());
                }
                return score;
            }
            return finish(g, me, focus, careful);
        } catch (RuntimeException | StackOverflowError ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return Integer.MIN_VALUE;
        } finally {
            if (asking != null) {
                Choices.forget(asking);
            }
            forge.util.MyRandom.setRandom(real);
        }
    }

    /**
     * Who attacked whom this combat, which the copy leaves out: spells cast "only if you've been attacked this step"
     * (Warrior's Stand, Defiant Stand) could not be cast in it.
     */
    static void carryAttacked(final Game game, final Game copy) {
        for (Player p : game.getRegisteredPlayers()) {
            final Player cp = byId(copy, p);
            if (cp == null) {
                continue;
            }
            for (Player q : p.getAttackedPlayersMyCombat()) {
                final Player cq = byId(copy, q);
                if (cq != null && !cp.getAttackedPlayersMyCombat().contains(cq)) {
                    cp.getAttackedPlayersMyCombat().add(cq);
                }
            }
            // and which creatures attacked last turn (Halls of Mist keeps those at home)
            for (Card c : p.getCreaturesInPlay()) {
                final Card there = c.getDamageHistory().getCreatureAttackedLastTurnOf(p) ? inCopy(copy, c) : null;
                if (there != null) {
                    there.getDamageHistory().setCreatureAttackedLastTurnOf(cp, true);
                }
            }
        }
    }

    /** Which creatures blocked which this turn, which the copy leaves out too: Sorrow's Path found no attackers to swap for. */
    static void carryBlocks(final Game game, final Game copy) {
        if (game.getCombat() == null) {
            return;
        }
        for (Card c : game.getCardsIn(ZoneType.Battlefield)) {
            final Card there = c.getBlockedThisTurn().isEmpty() && c.getBlockedByThisTurn().isEmpty() ? null : inCopy(copy, c);
            if (there != null && there.getBlockedThisTurn().isEmpty() && there.getBlockedByThisTurn().isEmpty()) {
                c.getBlockedThisTurn().forEach(there::addBlockedThisTurn);
                c.getBlockedByThisTurn().forEach(there::addBlockedByThisTurn);
            }
        }
    }

    /** The damage dealt this turn, which the copy leaves out too: half of it is what a Backdraft deals. */
    static void carryDamage(final Game game, final forge.ai.simulation.GameCopier copier) {
        final Game copy = copier.getCopiedGame();
        final List<Card> sources = new ArrayList<>();
        for (Card c : game.getCardsInGame()) {
            sources.add(c);
            for (Object o : c.getRemembered()) {
                // a spell as it was when it dealt its damage: the card in the graveyard has forgotten it
                if (o instanceof Card r) {
                    sources.add(r);
                    // and the copy has forgotten the spell where the card remembers it as it was
                    final Card there = FreedCards.careful(c) ? inCopy(copy, c) : null;
                    final Card spell = there == null ? null : inCopy(copy, r);
                    if (spell != null && !there.isRemembered(spell)) {
                        there.addRemembered(spell);
                    }
                }
            }
        }
        final java.util.Set<Object> done = Collections.newSetFromMap(new java.util.IdentityHashMap<>());
        for (Card c : sources) {
            final Card there = c.getDamageHistory().getAllDmgInstances().isEmpty() ? null : inCopy(copy, c);
            if (there == null) {
                continue;
            }
            for (org.apache.commons.lang3.tuple.Pair<Integer, Boolean> hit : c.getDamageHistory().getAllDmgInstances()) {
                final org.apache.commons.lang3.tuple.Pair<Card, GameEntity> who = game.getDamageLKI(hit);
                if (who == null || !done.add(hit)) {
                    continue;
                }
                final GameEntity target = who.getRight() instanceof Player p ? byId(copy, p)
                        : who.getRight() instanceof Card t ? inCopy(copy, t) : null;
                if (target != null) {
                    there.getDamageHistory().getAllDmgInstances().add(hit);
                    copy.addGlobalDamageHistory(there.getDamageHistory(), hit, there, target);
                }
            }
        }
    }

    private static Card inCopy(final Game copy, final Card c) {
        for (Card there : copy.getCardsInGame()) {
            if (there.getId() == c.getId()) {
                return there;
            }
        }
        return null;
    }

    /**
     * The spells cast this turn, which the copy leaves out too: Seedtime saw no blue spell, storm counted none. Cards and
     * players go by their ids, so the copy can read the real game's list.
     */
    static void carryCasts(final Game game, final Game copy) {
        final List<SpellAbility> there = copy.getStack().getSpellsCastThisTurn();
        there.clear();
        there.addAll(game.getStack().getSpellsCastThisTurn());
    }

    /**
     * The opponent's ability on top of the stack, which the copy leaves out (it takes spells along alone): the Prodigal
     * Sorcerer's shot that is about to kill the bot's Nim Replica.
     */
    static void carryAbility(final Game game, final forge.ai.simulation.GameCopier copier, final Player ai) {
        final SpellAbility was = game.getStack().isEmpty() ? null : game.getStack().peekAbility();
        final SpellAbility top = was instanceof forge.game.trigger.WrappedAbility w ? w.getWrappedAbility() : was;
        if (top == null || top.isSpell() || !top.isActivatedAbility() || top.getActivatingPlayer() == null || !top.getActivatingPlayer().isOpponentOf(ai)) {
            return;
        }
        final Card host = copier.find(top.getHostCard());
        if (host == null) {
            return;
        }
        for (SpellAbility sa : host.getNonManaAbilities()) {
            if (!sa.getDescription().equals(top.getDescription())) {
                continue;
            }
            sa.setActivatingPlayer((Player) copier.find(top.getActivatingPlayer()));
            sa.setXManaCostPaid(top.getXManaCostPaid());
            final List<SpellAbility> from = Aim.parts(top);
            final List<SpellAbility> to = Aim.parts(sa);
            for (int i = 0; i < from.size() && i < to.size(); i++) {
                to.get(i).resetTargets();
                for (forge.game.GameObject o : from.get(i).getTargets()) {
                    final forge.game.GameObject there = copier.find(o);
                    if (there == null) {
                        return;
                    }
                    to.get(i).getTargets().add(there);
                }
            }
            host.getGame().getStack().add(sa);
            return;
        }
    }

    private static Player byId(final Game copy, final Player p) {
        for (Player cp : copy.getRegisteredPlayers()) {
            if (cp.getId() == p.getId()) {
                return cp;
            }
        }
        return null;
    }

    /** The rest of this turn's combat played out in the copy, and the bot's score in it. */
    private static int finish(final Game g, final Player me, final Card focus, final boolean careful) {
        final Player opp = me.getWeakestOpponent();
        final PhaseType now = g.getPhaseHandler().getPhase();
        if (now != null && !now.isAfter(PhaseType.COMBAT_DAMAGE) && !g.isGameOver()) {
            // a combat still to come this turn is played out here, for the same reason
            g.getPhaseHandler().devAdvanceToPhase(PhaseType.COMBAT_END, () -> GameSimulator.resolveStack(g, opp));
        }
        if (careful && g.isGameOver() && me.hasWon()) {
            // of two ways to win, the one that costs the bot no life (Kaboom! at the opponent alone)
            return new GameStateEvaluator().getScoreForGameState(g, me).value + Math.max(0, Math.min(100, me.getLife()));
        }
        return careful && !g.isGameOver() && me.isInGame() ? LongLook.score(g, me, focus)
                : new GameStateEvaluator().getScoreForGameState(g, me).value;
    }

    /** A part of the spell that happens at this turn's end step. */
    static boolean atEndStep(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.DelayedTrigger && "Phase".equals(s.getParam("Mode"))
                    && "End of Turn".equals(s.getParam("Phase"))) {
                return true;
            }
        }
        return false;
    }

    /** The same, by an effect that waits for the end step. */
    static boolean effectAtEndStep(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Effect && s.hasParam("Triggers")) {
                for (String t : s.getParam("Triggers").split(",")) {
                    final String text = s.getSVar(t.trim());
                    if (text.contains("Mode$ Phase") && text.contains("Phase$ End of Turn")) {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /** A spell that makes mana or untaps lands: its worth is what the mana casts. */
    private static boolean ritual(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Mana || s.getApi() == ApiType.UntapAll) {
                return true;
            }
        }
        return false;
    }

    /**
     * More mana from the lands for the rest of the turn (High Tide, Bubbling Muck): nothing in the pool yet, its worth
     * is what the lands then cast.
     */
    private static boolean boost(final SpellAbility sa) {
        if (sa.getApi() != ApiType.Effect || !sa.hasParam("Triggers")) {
            return false;
        }
        for (String t : sa.getParam("Triggers").split(",")) {
            final String trig = sa.getHostCard().getSVar(t.trim());
            if (trig != null && trig.contains("Mode$ TapsForMana")) {
                return true;
            }
        }
        return false;
    }

    private static boolean hasRitual(final Card c) {
        for (SpellAbility sa : c.getSpells()) {
            if (ritual(sa) || boost(sa)) {
                return true;
            }
        }
        return false;
    }

    /** Cards outside the player's hand that it may play in the copy but not in the game it was made of. */
    private static List<Card> playable(final Game g, final Player me, final Game before) {
        final List<Card> out = new ArrayList<>();
        for (ZoneType z : List.of(ZoneType.Exile, ZoneType.Graveyard)) {
            for (Card c : g.getCardsIn(z)) {
                if (!c.isLand() && !c.mayPlay(me).isEmpty()) {
                    final Card was = before.findById(c.getId());
                    final Player owner = byId(before, me);
                    if (was == null || owner == null || was.mayPlay(owner).isEmpty()) {
                        out.add(c);
                    }
                }
            }
        }
        return out;
    }

    /** Plays the card in this copy if it can be paid for now, its targets as the bot's logic picks them. */
    private static void playNow(final Game g, final Player me, final Player opp, final Card c) {
        for (SpellAbility s : c.getAllPossibleAbilities(me, true)) {
            s.setActivatingPlayer(me);
            if (g.isGameOver() || !s.isSpell() || s.isCastFaceDown() || !s.canPlay() || !payable(s, me) || s.usesTargeting()
                    && me.getController() instanceof PlayerControllerAi pc && pc.getAi().canPlaySa(s) != AiPlayDecision.WillPlay) {
                continue;
            }
            if (forge.ai.ComputerUtil.handlePlayingSpellAbility(me, s, null)) {
                GameSimulator.resolveStack(g, opp);
                return;
            }
        }
    }

    /**
     * The best score of the plays the mana in the pool pays for: each card in hand the bot can cast now, cast in a copy
     * of its own (targets as the bot's logic picks them), resolved and the combat played out.
     */
    private static int followUp(final Game g, final Player me, final Card focus, final boolean careful) {
        int best = Integer.MIN_VALUE;
        int budget = 8;
        for (Card c : new ArrayList<>(me.getCardsIn(ZoneType.Hand))) {
            if (c.isLand()) {
                continue;
            }
            for (SpellAbility s2 : c.getSpells()) {
                s2.setActivatingPlayer(me);
                if (s2.isCastFaceDown() || !s2.canPlay() || !payable(s2, me)) {
                    continue;
                }
                if (s2.usesTargeting() && me.getController() instanceof PlayerControllerAi
                        && ((PlayerControllerAi) me.getController()).getAi().canPlaySa(s2) != AiPlayDecision.WillPlay) {
                    continue;
                }
                try {
                    final GameSimulator sim = new GameSimulator(g, me);
                    leave(g, sim.getSimulatedGameState());
                    if (sim.applySpellAbility(s2)) {
                        final int score = finish(sim.getSimulatedGameState(), sim.getSimulatedAiPlayer(), focus, careful);
                        if (DEBUG) {
                            System.out.println("[sim]   then " + s2.getHostCard() + ": " + score);
                        }
                        best = Math.max(best, score);
                    }
                } finally {
                    s2.resetTargets();
                }
                if (--budget == 0) {
                    return best;
                }
            }
        }
        return best;
    }

    /**
     * Any spell one simulation can judge. Other costs (a sacrifice, a discard, life) are paid in the copy as the bot
     * would pay them, so the score counts them; X is tried at a few values and targets in a few groups.
     */
    private static boolean fits(final SpellAbility sa) {
        return sa.getApi() != null;
    }
}
