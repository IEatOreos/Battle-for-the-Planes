package planes.server.ai;

import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.WeakHashMap;
import java.util.function.Predicate;

import forge.ai.AiAbilityDecision;
import forge.ai.AiCardMemory;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilMana;
import forge.ai.ability.ChooseCardNameAi;
import forge.card.CardRules;
import forge.card.ICardFace;
import forge.game.GameEntity;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardLists;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Bot logic for "choose a card name" (ApiType NameCard): Memoricide and Brain Pry, Predict and Diviner's Lockbox,
 * Demonic Consultation and Spoils of the Vault, Runed Halo, Mindblaze...
 *
 * Forge's AI only casts these when the card script names a logic for it, and then names a card from a short list of
 * rules that fit few of them. This reads what the card does with the name (what {@link Plan} it follows), decides when
 * that is worth doing, aims it at the right player, and names the card that does the most.
 *
 * The bot knows what is in a library, as a player who knows the decklists does, but not the order of the cards, and of
 * an opponent's hand only what it has seen revealed: it guesses among the cards it hasn't seen.
 */
public class NameCardLogic extends ChooseCardNameAi {

    /** What a card does with the name. */
    enum Plan {
        /** Target player reveals (part of) their hand and discards the named card: Brain Pry, Nebuchadnezzar. */
        OPP_HAND,
        /** Exile every copy from a player's graveyard, hand and library: Memoricide, Slaughter Games, Thought Hemorrhage. */
        OPP_EXILE,
        /** Guess the top card of a library: Predict, Foreshadow, Lammastide Weave, Diviner's Lockbox. */
        TOP_GUESS,
        /** Exile the top six of your library, then dig for the named card: Demonic Consultation, Divining Witch. */
        CONSULT,
        /** Dig for it, losing 1 life per card passed: Spoils of the Vault. */
        SPOILS,
        /** Look at the top N of your library and take every copy: Desperate Research, Wood Sage, Tamiyo. */
        DIG,
        /** Mill a player until the named card turns up: Tunnel Vision. */
        TUNNEL,
        /** Name a card and how many a library holds: Mindblaze. */
        MINDBLAZE,
        /** Make a spell cheaper this turn: Cheering Fanatic. */
        COST_REDUCTION,
        /** Protection from the named card: Runed Halo. */
        PROTECTION,
        /** Something this logic doesn't know: Forge's own logic decides. */
        NONE
    }

    /** Mindblaze: the number to go with the name it chose, by the card that chose it. */
    private static final Map<Card, Integer> CHOSEN_COUNT = new WeakHashMap<>();

    static Plan plan(final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.NameCard) {
            return Plan.NONE;
        }
        if (sa.usesTargeting() || sa.hasParam("AtRandom") || sa.hasParam("ChooseFromList")
                || sa.hasParam("ChooseFromDefinedCards")) {
            return Plan.NONE; // another player names (Vexing Arcanix), or no real choice
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            final ApiType api = s.getApi();
            if (api == null) {
                continue;
            }
            switch (api) {
                case ChooseNumber:
                    return Plan.MINDBLAZE;
                case GenericChoice:
                case Play:
                    return Plan.NONE;
                case Effect:
                    if (s.hasParam("StaticAbilities") && s.getHostCard() != null) {
                        final String st = s.getHostCard().getSVar(s.getParam("StaticAbilities").split(",")[0]);
                        if (st.contains("ReduceCost")) {
                            return Plan.COST_REDUCTION;
                        }
                    }
                    return Plan.NONE;
                case DigUntil:
                    if (s.usesTargeting()) {
                        return Plan.TUNNEL;
                    }
                    return hasSub(s, ApiType.LoseLife) ? Plan.SPOILS : Plan.CONSULT;
                case Dig:
                    if ("Targeted".equals(s.getParam("Defined"))) {
                        return Plan.NONE;
                    }
                    if (s.hasParam("ChangeValid") && s.getParam("ChangeValid").contains("NamedCard")) {
                        return Plan.DIG;
                    }
                    break;
                case PeekAndReveal:
                    if (!s.usesTargeting()) {
                        return Plan.TOP_GUESS;
                    }
                    break;
                case Mill:
                    if (s.usesTargeting()) {
                        return Plan.TOP_GUESS;
                    }
                    break;
                case RevealHand:
                case Reveal:
                    if (s.usesTargeting()) {
                        return reachesLibrary(s) ? Plan.OPP_EXILE : Plan.OPP_HAND;
                    }
                    break;
                case ChangeZone:
                case ChangeZoneAll:
                    if (s.usesTargeting()) {
                        return Plan.OPP_EXILE;
                    }
                    break;
                default:
                    break;
            }
        }
        if (sa.getSubAbility() == null && sa.getHostCard() != null && sa.getHostCard().getStaticAbilities().stream()
                .anyMatch(st -> st.toString().contains("rotection") || st.getParamOrDefault("AddKeyword", "").contains("ChosenName"))) {
            return Plan.PROTECTION;
        }
        return Plan.NONE;
    }

    private static boolean hasSub(final SpellAbility from, final ApiType api) {
        for (SpellAbility s = from; s != null; s = s.getSubAbility()) {
            if (s.getApi() == api) {
                return true;
            }
        }
        return false;
    }

    private static boolean reachesLibrary(final SpellAbility from) {
        for (SpellAbility s = from; s != null; s = s.getSubAbility()) {
            if ((s.getApi() == ApiType.ChangeZone || s.getApi() == ApiType.ChangeZoneAll)
                    && s.getParamOrDefault("Origin", "").contains("Library")) {
                return true;
            }
        }
        return false;
    }

    /** The NameCard ability a sub ability belongs to, or null. */
    static SpellAbility nameAbility(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s instanceof AbilitySub sub ? sub.getParent() : null) {
            if (s.getApi() == ApiType.NameCard) {
                return s;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Deciding to cast

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        final Plan plan = plan(sa);
        if (plan == Plan.NONE || plan == Plan.COST_REDUCTION || plan == Plan.PROTECTION) {
            return super.canPlay(ai, sa);
        }
        if (sa.getRestrictions() != null && !sa.getRestrictions().canPlay(sa.getHostCard(), sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlaySa);
        }
        final boolean comboWin = plan == Plan.CONSULT
                && forge.ai.simulation.ConsultationWin.nameOutsideLibrary(ai, sa) != null;
        if (!comboWin && !goodTiming(ai, sa)) {
            return new AiAbilityDecision(0, AiPlayDecision.AnotherTime);
        }
        final AiAbilityDecision d = decide(ai, sa, plan);
        if (ChooseSourceLogic.DEBUG) {
            System.err.println("[NameCardLogic] " + sa.getHostCard() + " plan=" + plan + " decision=" + d.decision());
        }
        if (!d.willingToPlay()) {
            return d;
        }
        if (sa.getPayCosts() != null && !sa.isTrigger() && !willPayCosts(ai, sa, sa.getPayCosts(), sa.getHostCard())) {
            return new AiAbilityDecision(0, AiPlayDecision.CostNotAcceptable);
        }
        return d;
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        final Plan plan = plan(sa);
        if (plan == Plan.COST_REDUCTION || plan == Plan.PROTECTION) {
            // the name is chosen as it resolves; worth it whenever there is something to name (Runed Halo entering)
            return chooseName(ai, sa, null, valid(sa)) != null ? new AiAbilityDecision(100, AiPlayDecision.WillPlay)
                    : super.doTriggerNoCost(ai, sa, mandatory);
        }
        if (plan == Plan.NONE) {
            return super.doTriggerNoCost(ai, sa, mandatory);
        }
        final AiAbilityDecision d = decide(ai, sa, plan);
        if (d.willingToPlay() || !mandatory) {
            return d;
        }
        return new AiAbilityDecision(50, AiPlayDecision.MandatoryPlay);
    }

    /**
     * Divining Witch's "discard a card": a spare land (the bot has three in play already) is worth trading for the card
     * it digs up. Other costs are Forge's call.
     */
    @Override
    protected boolean willPayCosts(final Player ai, final SpellAbility sa, final forge.game.cost.Cost cost, final Card source) {
        if (cost != null && cost.hasSpecificCostType(forge.game.cost.CostDiscard.class) && plan(sa) != Plan.NONE) {
            final boolean spareLand = ai.getLandsInPlay().size() >= 3
                    && ai.getCardsIn(ZoneType.Hand).anyMatch(Card::isLand);
            if (!spareLand) {
                return false;
            }
            for (forge.game.cost.CostPart part : cost.getCostParts()) {
                if (!(part instanceof forge.game.cost.CostDiscard) && !(part instanceof forge.game.cost.CostPartMana)
                        && !(part instanceof forge.game.cost.CostTap)) {
                    return super.willPayCosts(ai, sa, cost, source);
                }
            }
            return true;
        }
        return super.willPayCosts(ai, sa, cost, source);
    }

    /** The effects after the naming (reveal, discard, mill, draw...) are what {@link #decide} judged and aimed. */
    @Override
    public AiAbilityDecision chkDrawbackWithSubs(final Player ai, final AbilitySub ab) {
        final SpellAbility name = nameAbility(ab);
        if (name != null && plan(name) != Plan.NONE) {
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        return super.chkDrawbackWithSubs(ai, ab);
    }

    /**
     * Instants and abilities wait for the opponent's end step (or for the bot's second main phase when they can only
     * be used on its own turn), so the mana isn't wanted for something else. Sorceries are left to Forge's timing.
     */
    private static boolean goodTiming(final Player ai, final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        final Card host = sa.getHostCard();
        if (sa.isSpell() && !host.isInstant() && !sa.withFlash(host, ai)) {
            return true;
        }
        if (sa.isPwAbility()) {
            return true;
        }
        final boolean ownTurnOnly = sa.getRestrictions() != null
                && (sa.getRestrictions().isSorcerySpeed() || sa.getRestrictions().isPlayerTurn());
        if (ownTurnOnly) {
            // a creature's tap ability goes before combat (it is worth more than the creature's attack); anything
            // else waits for the second main phase
            final boolean creatureTap = host.isCreature() && sa.getPayCosts() != null && sa.getPayCosts().hasTapCost();
            return ph.is(PhaseType.MAIN2, ai) || creatureTap && ph.is(PhaseType.MAIN1, ai);
        }
        return ph.is(PhaseType.END_OF_TURN) && ph.isPlayerNextTurn(ai);
    }

    private AiAbilityDecision decide(final Player ai, final SpellAbility sa, final Plan plan) {
        final AiAbilityDecision no = new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        final AiAbilityDecision yes = new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        final Card host = sa.getHostCard();
        switch (plan) {
            case OPP_HAND: {
                final Player opp = bestHandTarget(ai, sa);
                if (opp == null) {
                    return no;
                }
                if (sa.getPayCosts() != null && sa.getPayCosts().getCostMana() != null
                        && sa.getPayCosts().getCostMana().getAmountOfX() > 0) {
                    // Nebuchadnezzar: X cards revealed, at most the whole hand
                    final int max = forge.ai.ComputerUtilCost.setMaxXValue(sa, ai, false);
                    final int x = Math.min(max, opp.getCardsIn(ZoneType.Hand).size());
                    if (x < Math.min(2, opp.getCardsIn(ZoneType.Hand).size()) && knownInHand(ai, opp).isEmpty()) {
                        return no;
                    }
                    sa.setXManaCostPaid(x);
                }
                if (host.isCreature() && sa.getPayCosts() != null && sa.getPayCosts().hasTapCost() && neededToBlock(ai)) {
                    return no; // Dementia Sliver: it stays home to block
                }
                return aim(sa, opp) ? yes : no;
            }
            case OPP_EXILE: {
                Player best = null;
                int bestScore = 0;
                for (Player opp : ai.getOpponents()) {
                    if (!canAim(sa, opp)) {
                        continue;
                    }
                    final Scored s = bestOpponentName(ai, sa, opp, valid(sa), null, true);
                    if (s != null && s.score > bestScore) {
                        best = opp;
                        bestScore = s.score;
                    }
                }
                // worth a card when it takes out at least a three-drop, or a card seen in their hand
                return best != null && bestScore >= 150 && aim(sa, best) ? yes : no;
            }
            case TOP_GUESS: {
                // a cantrip either way: aim at the library with the best odds (an opponent's on a tie, unless the
                // spell would only feed the bot's own graveyard)
                Player best = null;
                double bestOdds = -1;
                for (Player p : ai.getGame().getPlayersInTurnOrder()) {
                    if (p.getCardsIn(ZoneType.Library).isEmpty() || !canAim(sa, p) && targetSub(sa) != null) {
                        continue;
                    }
                    final Scored s = topGuess(ai, sa, p);
                    if (s == null) {
                        continue;
                    }
                    final double odds = s.odds + (p.isOpponentOf(ai) ? 0.001 : 0);
                    if (odds > bestOdds) {
                        bestOdds = odds;
                        best = p;
                    }
                }
                if (best == null) {
                    return no;
                }
                if (targetSub(sa) == null) {
                    // Diviner's Lockbox: the bot's own library, and only worth the mana with a real chance
                    return bestOdds >= 0.1 ? yes : no;
                }
                return aim(sa, best) ? yes : no;
            }
            case CONSULT: {
                final int library = ai.getCardsIn(ZoneType.Library).size();
                if (forge.ai.simulation.ConsultationWin.nameOutsideLibrary(ai, sa) != null) {
                    return yes;
                }
                if (library < 20 || ai.getCardsIn(ZoneType.Hand).size() > 3) {
                    return no; // digging past a big chunk of a small library, or nothing to dig for
                }
                return ownBest(ai, sa, valid(sa)) != null ? yes : no;
            }
            case SPOILS: {
                final Scored s = spoilsName(ai, sa);
                return s != null && s.score > 0 ? yes : no;
            }
            case DIG: {
                final int library = ai.getCardsIn(ZoneType.Library).size();
                final int digNum = digNum(sa);
                final Scored s = mostCopies(ai.getCardsIn(ZoneType.Library), ai, sa, valid(sa));
                if (s == null || library < Math.max(10, digNum * 2)) {
                    return no;
                }
                final double expectedHits = digNum * s.copies / (double) library;
                if (exilesTheRest(sa)) {
                    return expectedHits >= 1.0 ? yes : no; // Desperate Research: the rest is gone for good
                }
                return yes; // Wood Sage, Tamiyo: the rest only goes to the graveyard
            }
            case TUNNEL: {
                Player best = null;
                for (Player opp : ai.getOpponents()) {
                    if (canAim(sa, opp) && opp.getCardsIn(ZoneType.Library).size() >= 10
                            && (best == null || opp.getCardsIn(ZoneType.Library).size() < best.getCardsIn(ZoneType.Library).size())) {
                        best = opp;
                    }
                }
                return best != null && aim(sa, best) ? yes : no;
            }
            case MINDBLAZE: {
                Player best = null;
                for (Player opp : ai.getOpponents()) {
                    if (canAim(sa, opp) && !opp.getCardsIn(ZoneType.Library).isEmpty()
                            && (best == null || opp.getLife() < best.getLife())) {
                        best = opp;
                    }
                }
                return best != null && aim(sa, best) ? yes : no;
            }
            default:
                return no;
        }
    }

    /** The opponent with cards in hand to aim a hand attack at: one with a card seen revealed first, then the most cards. */
    private static Player bestHandTarget(final Player ai, final SpellAbility sa) {
        Player best = null;
        int bestScore = 0;
        for (Player opp : ai.getOpponents()) {
            final int hand = opp.getCardsIn(ZoneType.Hand).size();
            if (hand == 0 || !canAim(sa, opp)) {
                continue;
            }
            final int score = hand + 10 * knownInHand(ai, opp).size();
            if (score > bestScore) {
                bestScore = score;
                best = opp;
            }
        }
        return best;
    }

    /** Whether the bot's creatures are needed at home: the opponents' creatures could hurt it badly. */
    private static boolean neededToBlock(final Player ai) {
        int power = 0;
        for (Player opp : ai.getOpponents()) {
            for (Card c : opp.getCreaturesInPlay()) {
                power += Math.max(0, c.getNetCombatDamage());
            }
        }
        return power * 2 >= ai.getLife();
    }

    private static int digNum(final SpellAbility sa) {
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Dig && s.hasParam("DigNum")) {
                try {
                    return Integer.parseInt(s.getParam("DigNum"));
                } catch (NumberFormatException ex) {
                    return 4;
                }
            }
        }
        return 4;
    }

    private static boolean exilesTheRest(final SpellAbility sa) {
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Dig) {
                return "Exile".equals(s.getParam("DestinationZone2"));
            }
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Aiming

    /** The sub ability that targets a player (the naming itself asks for no target). */
    static SpellAbility targetSub(final SpellAbility sa) {
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.usesTargeting() && s.getTargetRestrictions().canTgtPlayer()) {
                return s;
            }
        }
        return null;
    }

    private static boolean canAim(final SpellAbility sa, final Player p) {
        final SpellAbility t = targetSub(sa);
        if (t == null) {
            return true;
        }
        t.setActivatingPlayer(sa.getActivatingPlayer() != null ? sa.getActivatingPlayer() : sa.getHostCard().getController());
        return t.canTarget(p);
    }

    private static boolean aim(final SpellAbility sa, final Player p) {
        final SpellAbility t = targetSub(sa);
        if (t == null) {
            return true;
        }
        if (!canAim(sa, p)) {
            return false;
        }
        t.resetTargets();
        t.getTargets().add(p);
        return true;
    }

    /** The player the effect is aimed at, once aimed. */
    static Player aimedAt(final SpellAbility sa) {
        final SpellAbility t = targetSub(sa);
        if (t == null || t.getTargets() == null) {
            return null;
        }
        for (GameEntity e : t.getTargets().getTargetEntities()) {
            if (e instanceof Player p) {
                return p;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Naming

    /**
     * The name to choose as the effect resolves, or null to leave it to Forge. Called by {@link BotPlayers.Controller}.
     */
    public static String chooseName(final Player ai, final SpellAbility sa, final Predicate<ICardFace> cpp, final String valid) {
        final Plan plan = plan(sa);
        final Predicate<Card> ok = c -> nameable(c, cpp);
        Scored s = null;
        switch (plan) {
            case OPP_HAND:
            case OPP_EXILE: {
                Player opp = aimedAt(sa);
                if (opp == null || !opp.isOpponentOf(ai)) {
                    opp = bestHandTarget(ai, sa);
                }
                if (opp == null) {
                    opp = ai.getWeakestOpponent();
                }
                s = bestOpponentName(ai, sa, opp, valid, ok, plan == Plan.OPP_EXILE);
                break;
            }
            case TOP_GUESS: {
                Player p = aimedAt(sa);
                s = topGuess(ai, sa, p == null ? ai : p);
                break;
            }
            case CONSULT: {
                final String outside = forge.ai.simulation.ConsultationWin.nameOutsideLibrary(ai, sa);
                if (outside != null) {
                    return outside;
                }
                s = ownBest(ai, sa, valid);
                break;
            }
            case SPOILS:
                s = spoilsName(ai, sa);
                break;
            case DIG:
                s = mostCopies(filter(ai.getCardsIn(ZoneType.Library), ok), ai, sa, valid);
                break;
            case TUNNEL: {
                Player p = aimedAt(sa);
                s = fewestCopies(unseen(ai, p == null ? ai.getWeakestOpponent() : p), ai, sa, valid, ok);
                break;
            }
            case MINDBLAZE: {
                Player p = aimedAt(sa);
                s = fewestCopies(unseen(ai, p == null ? ai.getWeakestOpponent() : p), ai, sa, valid, ok);
                if (s != null) {
                    CHOSEN_COUNT.put(sa.getHostCard(), s.copies);
                }
                break;
            }
            case COST_REDUCTION:
                s = cheapenName(ai, sa, valid, ok);
                break;
            case PROTECTION:
                s = protectionName(ai, sa, valid, ok);
                break;
            default:
                return null;
        }
        return s == null ? null : s.name;
    }

    /** Mindblaze's number: how many of the named card the bot counted. Null when it isn't Mindblaze. */
    public static Integer chooseNumber(final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.ChooseNumber) {
            return null;
        }
        final SpellAbility name = nameAbility(sa);
        if (name == null || plan(name) != Plan.MINDBLAZE) {
            return null;
        }
        return CHOSEN_COUNT.get(sa.getHostCard());
    }

    record Scored(String name, int score, int copies, double odds) { }

    private static boolean nameable(final Card c, final Predicate<ICardFace> cpp) {
        if (c.isToken() || c.getName().isEmpty()) {
            return false;
        }
        final CardRules rules = c.getRules();
        if (rules == null) {
            return false;
        }
        return cpp == null || cpp.test(rules.getMainPart());
    }

    private static String valid(final SpellAbility sa) {
        return sa.getParamOrDefault("ValidCards", "");
    }

    private static CardCollectionView filter(final CardCollectionView cards, final Predicate<Card> ok) {
        return ok == null ? cards : CardLists.filter(cards, ok::test);
    }

    private static CardCollectionView valid(final CardCollectionView cards, final Player ai, final SpellAbility sa, final String valid) {
        CardCollectionView out = CardLists.filter(cards, c -> nameable(c, null));
        if (valid != null && !valid.isEmpty()) {
            out = CardLists.getValidCards(out, valid, ai, sa.getHostCard(), sa);
        }
        return out;
    }

    /** What a card is worth to its owner: a creature by Forge's creature rating, anything else by its mana value. */
    static int value(final Card c) {
        if (c.isCreature()) {
            return ComputerUtilCard.evaluateCreature(c);
        }
        if (c.isLand()) {
            return 40;
        }
        return 60 + 30 * c.getCMC();
    }

    /** The cards of the opponent the bot hasn't seen: hand and library (it doesn't know which is where). */
    static CardCollection unseen(final Player ai, final Player opp) {
        final CardCollection out = new CardCollection();
        out.addAll(opp.getCardsIn(ZoneType.Hand));
        out.addAll(opp.getCardsIn(ZoneType.Library));
        return out;
    }

    /** Cards of the owner's hand that the bot has seen revealed and that are still there. */
    static CardCollection knownInHand(final Player ai, final Player owner) {
        final CardCollection known = new CardCollection();
        final java.util.Set<Card> revealed = AiCardMemory.getMemorySet(ai, AiCardMemory.MemorySet.REVEALED_CARDS);
        if (revealed == null || revealed.isEmpty()) {
            return known;
        }
        for (Card c : owner.getCardsIn(ZoneType.Hand)) {
            if (revealed.contains(c)) {
                known.add(c);
            }
        }
        return known;
    }

    /**
     * The opponent's card most worth naming: a card seen in their hand counts four times, every unseen copy once (it
     * may be in the hand), and for an exile, a copy in the graveyard half (it could come back).
     */
    private static Scored bestOpponentName(final Player ai, final SpellAbility sa, final Player opp, final String valid,
            final Predicate<Card> ok, final boolean exile) {
        if (opp == null) {
            return null;
        }
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        final CardCollection known = knownInHand(ai, opp);
        for (Card c : valid(filter(unseen(ai, opp), ok), ai, sa, valid)) {
            if (c.isLand() && !"".equals(valid)) {
                continue;
            }
            final int w = known.contains(c) ? 4 : 1;
            score.merge(c.getName(), value(c) * w, Integer::sum);
            copies.merge(c.getName(), 1, Integer::sum);
        }
        if (exile) {
            for (Card c : valid(filter(opp.getCardsIn(ZoneType.Graveyard), ok), ai, sa, valid)) {
                score.merge(c.getName(), value(c) / 2, Integer::sum);
                copies.merge(c.getName(), 0, Integer::sum);
            }
        }
        return best(score, copies, 0);
    }

    private static Scored best(final Map<String, Integer> score, final Map<String, Integer> copies, final double odds) {
        String best = null;
        int bestScore = Integer.MIN_VALUE;
        for (Map.Entry<String, Integer> e : score.entrySet()) {
            if (e.getValue() > bestScore || e.getValue() == bestScore && e.getKey().compareTo(best) < 0) {
                bestScore = e.getValue();
                best = e.getKey();
            }
        }
        return best == null ? null : new Scored(best, bestScore, copies.getOrDefault(best, 0), odds);
    }

    /** The name most likely on top of the player's library (Lammastide Weave: weighted by the life it would gain). */
    private static Scored topGuess(final Player ai, final SpellAbility sa, final Player p) {
        final CardCollectionView pool = p == ai ? ai.getCardsIn(ZoneType.Library) : unseen(ai, p);
        final CardCollectionView cards = valid(pool, ai, sa, valid(sa));
        if (cards.isEmpty()) {
            return null;
        }
        final boolean byManaValue = hasSub(sa, ApiType.GainLife);
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        for (Card c : cards) {
            score.merge(c.getName(), byManaValue ? c.getCMC() : 1, Integer::sum);
            copies.merge(c.getName(), 1, Integer::sum);
        }
        final Scored s = best(score, copies, 0);
        return new Scored(s.name, s.score, s.copies, s.copies / (double) pool.size());
    }

    /**
     * The card of its own library the bot most wants: the best nonland card it can cast next turn, a card with several
     * copies preferred (less likely to be among the six exiled first).
     */
    private static Scored ownBest(final Player ai, final SpellAbility sa, final String valid) {
        final CardCollectionView library = ai.getCardsIn(ZoneType.Library);
        final int mana = ai.getLandsInPlay().size() + 1; // castable next turn, after a land drop
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        for (Card c : valid(library, ai, sa, valid)) {
            if (c.isLand() || c.getCMC() > mana) {
                continue;
            }
            copies.merge(c.getName(), 1, Integer::sum);
            score.put(c.getName(), value(c));
        }
        final double exiled = Math.min(1.0, 6.0 / Math.max(1, library.size()));
        score.replaceAll((n, v) -> (int) (v * (1 - Math.pow(exiled, copies.get(n)))));
        return best(score, copies, 0);
    }

    /**
     * Spoils of the Vault: the best card whose expected dig (library / (copies + 1) cards, a life each) the bot can
     * afford: at most a third of its life and never below 8. Score 0 when nothing is affordable.
     */
    private static Scored spoilsName(final Player ai, final SpellAbility sa) {
        final CardCollectionView library = ai.getCardsIn(ZoneType.Library);
        final Map<String, Integer> copies = new HashMap<>();
        final Map<String, Integer> worth = new HashMap<>();
        for (Card c : valid(library, ai, sa, valid(sa))) {
            if (!c.isLand()) {
                copies.merge(c.getName(), 1, Integer::sum);
                worth.put(c.getName(), value(c));
            }
        }
        final int budget = Math.min(ai.getLife() / 3, ai.getLife() - 8);
        final Map<String, Integer> score = new HashMap<>();
        for (Map.Entry<String, Integer> e : copies.entrySet()) {
            final double expectedLoss = (library.size() + 1.0) / (e.getValue() + 1) - 1;
            score.put(e.getKey(), expectedLoss <= budget ? worth.get(e.getKey()) : 0);
        }
        return best(score, copies, 0);
    }

    /** The name with the most copies in the pool, the best card on a tie. */
    private static Scored mostCopies(final CardCollectionView pool, final Player ai, final SpellAbility sa, final String valid) {
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        for (Card c : valid(pool, ai, sa, valid)) {
            if (c.isLand() && c.isBasicLand()) {
                continue; // a land drop at best
            }
            copies.merge(c.getName(), 1, Integer::sum);
            score.merge(c.getName(), 10000 + Math.min(value(c), 9999), (a, b) -> a + 10000);
        }
        return best(score, copies, 0);
    }

    /** The name with the fewest copies in the pool (Tunnel Vision mills the deepest, Mindblaze counts surest). */
    private static Scored fewestCopies(final CardCollectionView pool, final Player ai, final SpellAbility sa,
            final String valid, final Predicate<Card> ok) {
        final Map<String, Integer> copies = new HashMap<>();
        final Map<String, Integer> worth = new HashMap<>();
        for (Card c : valid(filter(pool, ok), ai, sa, valid)) {
            copies.merge(c.getName(), 1, Integer::sum);
            worth.put(c.getName(), value(c));
        }
        final Map<String, Integer> score = new HashMap<>();
        copies.forEach((n, k) -> score.put(n, -k * 100000 + worth.get(n)));
        return best(score, copies, 0);
    }

    /** Cheering Fanatic: the biggest spell in hand the bot can cast this turn once it costs {1} less. */
    private static Scored cheapenName(final Player ai, final SpellAbility sa, final String valid, final Predicate<Card> ok) {
        final int mana = ComputerUtilMana.getAvailableManaEstimate(ai, false);
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        for (Card c : valid(filter(ai.getCardsIn(ZoneType.Hand), ok), ai, sa, valid)) {
            if (c.isLand()) {
                continue;
            }
            final int castable = c.getCMC() - 1 <= mana ? 1000 : 0;
            score.merge(c.getName(), castable + c.getCMC(), Math::max);
            copies.merge(c.getName(), 1, Integer::sum);
        }
        return best(score, copies, 0);
    }

    /**
     * Runed Halo: protection from the opposing card that threatens the bot most. A creature in play or a commander
     * waiting in the command zone counts double; then the best card of theirs it hasn't seen.
     */
    private static Scored protectionName(final Player ai, final SpellAbility sa, final String valid, final Predicate<Card> ok) {
        final Map<String, Integer> score = new HashMap<>();
        final Map<String, Integer> copies = new HashMap<>();
        for (Player opp : ai.getOpponents()) {
            for (Card c : valid(filter(opp.getCardsIn(ZoneType.Battlefield), ok), ai, sa, valid)) {
                if (c.isCreature() || c.isPlaneswalker()) {
                    score.merge(c.getName(), 2 * value(c), Integer::sum);
                    copies.merge(c.getName(), 1, Integer::sum);
                }
            }
            for (Card c : valid(filter(opp.getCardsIn(ZoneType.Command), ok), ai, sa, valid)) {
                if (c.isCommander()) {
                    score.merge(c.getName(), 2 * value(c), Integer::sum);
                    copies.merge(c.getName(), 1, Integer::sum);
                }
            }
        }
        if (score.isEmpty()) {
            for (Player opp : ai.getOpponents()) {
                for (Card c : valid(filter(unseen(ai, opp), ok), ai, sa, valid)) {
                    if (!c.isLand()) {
                        score.merge(c.getName(), value(c), Integer::sum);
                        copies.merge(c.getName(), 1, Integer::sum);
                    }
                }
            }
        }
        return best(score, copies, 0);
    }
}
