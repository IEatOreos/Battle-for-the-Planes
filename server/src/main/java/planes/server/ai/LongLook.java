package planes.server.ai;

import java.util.ArrayList;
import java.util.Collection;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.WeakHashMap;

import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.PlayerControllerAi;
import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.ai.simulation.HiddenInfoShuffler;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.combat.CombatUtil;
import forge.game.cost.Cost;
import forge.game.cost.CostSacrifice;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.staticability.StaticAbilityCantAttackBlock;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;
import forge.util.MyRandom;

/**
 * The second opinion on a "careful" card (FreedCards.careful): one whose cost comes later than the turn it is cast
 * (Measure of Wickedness, Plague Reaver, Ancestral Knowledge), or that only sometimes does anything. A copy of the
 * game is played on through the opponent's turn and the bot's own next turn, triggers, combats, both players' next few
 * casts (by the heuristics) and the abilities the card brings included, once with the play and once without; hidden
 * cards are dealt anew, a few times, so the bot plans on nothing it can't see. Where the card asks its player something,
 * the copy is played again with the other answers ({@link Choices}). The play is made only when it leaves the bot
 * better off: what the bot would do with the mana and the cards otherwise counts too.
 */
final class LongLook {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");
    static final boolean ON = !Boolean.getBoolean("planes.ai.nolonglook");

    /** The names of the cards (| between) whose first deals are written out move by move. */
    private static final String TRACE = System.getProperty("planes.ai.looktrace", "");

    private static boolean traced(final SpellAbility sa) {
        return sa == null || java.util.Arrays.stream(TRACE.split("\\|")).anyMatch(sa.getHostCard().getName()::contains);
    }

    private static void trace(final Game copy, final String what) {
        System.out.println("[trace] ==== " + what);
        final List<forge.game.GameLogEntry> log = new ArrayList<>(copy.getGameLog().getLogEntries(null));
        Collections.reverse(log);
        for (forge.game.GameLogEntry e : log) {
            System.out.println("[trace]   " + e.message().replace('\n', ' '));
        }
        for (Player p : copy.getPlayers()) {
            System.out.println("[trace]   = " + p + ": life " + p.getLife() + ", hand " + p.getCardsIn(ZoneType.Hand) + ", board "
                    + p.getCardsIn(ZoneType.Battlefield) + ", graveyard " + p.getCardsIn(ZoneType.Graveyard));
        }
    }

    /** How many deals are played out for a play that looks good in the first, and for one whose deals disagree. */
    static final int DEALS = 3;
    private static final int MORE_DEALS = 8;
    private static final int LOCK_DEALS = 5;
    /** What a spell must gain beyond the card spent on it, and an ability, which spends none. */
    static final int GAIN = Integer.getInteger("planes.ai.longgain", 10);
    static final int ABILITY_GAIN = 5;
    /** One game won or lost; a board's difference is held under it, so that one lucky deal can't hide a loss. */
    private static final int GAME = 3000;
    private static final int BOARD = 1000;
    private static final int HARM = 100;
    /** What winning a turn sooner is worth. */
    private static final int SOON = 100;
    /** What each card short of this many left in the library costs the bot: it loses when it has to draw from none. */
    private static final int LIBRARY = 5;

    /** How many spells a player may cast in one main phase of a look ahead. */
    private static final int PLAYS = 3;
    /** A decision that has taken this long is made without looking any further: the card stays in hand. */
    private static final long LIMIT = Long.getLong("planes.ai.looklimit", 8000L) * 1_000_000L;
    /** How many times the card's abilities are used in one copy, and how many are tried out for it. */
    private static final int USES = 12;
    private static final int TRIALS = 60;
    /** How many other answers to what one use of an ability asks are tried in a copy. */
    private static final int REPLIES = 8;
    /** How often one ability is used at once, where using it a single time does nothing. */
    private static final int AGAIN = 6;
    /** How many other answers are played out for one play. */
    private static final int ANSWERS = 45;

    /** The copies being played out: their players play by the heuristics alone, and leave careful cards alone. */
    private static final Set<Game> LOOKING = Collections.synchronizedSet(Collections.newSetFromMap(new WeakHashMap<>()));

    static boolean looking(final Game g) {
        return LOOKING.contains(g);
    }

    /** Attackers that stay home for the rest of a copy (by id): what the bot weighs an attack against. */
    private static final Map<Game, Set<Integer>> HOME = Collections.synchronizedMap(new WeakHashMap<>());

    static boolean home(final Card c) {
        final Set<Integer> ids = HOME.get(c.getGame());
        return ids != null && ids.contains(c.getId());
    }

    /** How a copy ended: the bot's score, its score as the opponent's next turn ended, and what the card asked on the way. */
    private record Outcome(int value, int way, List<Choices.Question> asked) { }

    private final Player ai;
    private final Map<String, Outcome> without = new HashMap<>();
    private final Set<String> abilities = new HashSet<>();
    private final long start = System.nanoTime();
    /** The answers the last play looked at did best with. */
    private Map<String, String> answers = Map.of();

    /** A look ahead from the bot's present position; one of these per decision, so doing nothing is played out once. */
    LongLook(final Player ai) {
        this.ai = ai;
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility sa : c.getNonManaAbilities()) {
                abilities.add(key(c, sa));
            }
            if (c.isFaceDown()) {
                // turning it up is one of them
                for (SpellAbility sa : c.getState(forge.card.CardStateName.Original).getNonManaAbilities()) {
                    abilities.add(key(c, sa));
                }
            }
        }
        if (!CarefulPlay.played(ai)) {
            for (SpellAbility sa : FollowUp.elsewhere(ai)) {
                abilities.add(key(sa.getHostCard(), sa));
            }
        }
    }

    boolean late() {
        return System.nanoTime() - start > LIMIT;
    }

    static int bar(final SpellAbility sa) {
        return sa.isLandAbility() ? 0 : sa.isSpell() ? GAIN : ABILITY_GAIN;
    }

    /** Whether the play, its targets and X set, is worth making; plans its answers if it is. */
    boolean worth(final SpellAbility sa) {
        final int gain = gain(sa, DEALS, Map.of());
        // a land that changes nothing in a game the bot wins anyway stays in hand (Glacial Chasm)
        if (gain < bar(sa) || sa.isLandAbility() && gain == 0 && winsAnyway()) {
            return false;
        }
        plan(sa.getHostCard());
        CarefulPlay.played(ai.getGame());
        return true;
    }

    /** The answers of the last play looked at become the bot's for the rest of this turn. */
    void plan(final Card focus) {
        Choices.plan(ai, focus.getId(), answers);
    }

    Map<String, String> answers() {
        return answers;
    }

    void answers(final Map<String, String> a) {
        answers = a;
    }

    /** What the play gains in the first deal, with these answers (else as Forge would answer). */
    int first(final SpellAbility sa, final Map<String, String> with) {
        answers = with;
        return one(sa, 0, answers, false);
    }

    /**
     * What the play gains over not making it, on average, with the best answers found, looking on from these;
     * Integer.MIN_VALUE if a copy can't make it.
     */
    int gain(final SpellAbility sa, final int deals, final Map<String, String> with) {
        answers = with;
        int g = one(sa, 0, answers, false);
        g = Math.max(g, explore(sa, g));
        // a play that does harm in the first deal is not looked at in the others, unless what it does depends on a hand
        // the bot can't see (Abandon Hope against two lands)
        if (g == Integer.MIN_VALUE || g < -HARM && !unseen(sa)) {
            return g;
        }
        each = new ArrayList<>();
        each.add(g);
        long sum = g;
        int low = g;
        int high = g;
        int n = 1;
        // a deal the bot wins either way (it draws the Bolt it would have searched for) says nothing
        int idle = both(g) ? 1 : 0;
        final int bar = bar(sa);
        // what a lock is worth depends on the hand it locks: a few more hands are dealt before it is given up
        final boolean lock = lock(sa) || unseen(sa);
        for (int i = 1; i < MORE_DEALS; i++) {
            // a gain smaller than what the luck of the deal makes of it is believed only after a few more; so is a play
            // that some deals speak for and some against (Skulltap: which two cards it draws)
            final boolean luck = high - low > 400 || sum / n >= bar && sum / n < (high - low) / 2
                    || high > bar && low < 0 && sum / n > (low - high) / 2 || idle > 0 && idle < 3 && i < deals + idle;
            if (i >= (lock ? LOCK_DEALS : deals) && !luck) {
                break;
            }
            // two deals that say no are enough; and out of time, what the deals so far say goes
            if (i - idle >= (lock ? LOCK_DEALS : 2) && high < bar && sum / n < bar / 2 || late()) {
                break;
            }
            final int d = one(sa, i, answers, false);
            if (d == Integer.MIN_VALUE) {
                return d;
            }
            sum += d;
            low = Math.min(low, d);
            high = Math.max(high, d);
            n++;
            idle += both(d) ? 1 : 0;
            each.add(d);
        }
        final int avg = (int) (sum / n);
        if (DEBUG) {
            System.out.println("[look] " + name(sa) + " gains " + avg + " over " + n + " " + each + (answers.isEmpty() ? "" : " with " + answers)
                    + " after " + (System.nanoTime() - start) / 1_000_000 + " ms");
        }
        return avg;
    }

    /** What the last play looked at gained in each deal. */
    private List<Integer> each = List.of();

    List<Integer> each() {
        return each;
    }

    /** What one play gains over another in the deals both were looked at in: a lucky deal more or less decides nothing. */
    static int ahead(final List<Integer> one, final List<Integer> other) {
        int sum = 0;
        for (int i = 0; i < Math.min(one.size(), other.size()); i++) {
            sum += one.get(i) - other.get(i);
        }
        return sum;
    }

    /** An enchantment or artifact that changes the rules while the opponent has cards the bot can't see. */
    private boolean lock(final SpellAbility sa) {
        final Card c = sa.getHostCard();
        if (!sa.isSpell() || c.isCreature() || c.isAura() || !c.isPermanent()
                || c.getStaticAbilities().isEmpty() && c.getReplacementEffects().isEmpty()) {
            return false;
        }
        for (Player o : ai.getOpponents()) {
            if (!o.getCardsIn(ZoneType.Hand).isEmpty()) {
                return true;
            }
        }
        return false;
    }

    /** Whether the play does better in the bot's second main phase, after its attack, with the answers found. */
    boolean betterLater(final SpellAbility sa) {
        int sum = 0;
        for (int i = 0; i < DEALS; i++) {
            final int now = one(sa, i, answers, false);
            final int after = one(sa, i, answers, true);
            if (now == Integer.MIN_VALUE || after == Integer.MIN_VALUE) {
                return false;
            }
            sum += after - now;
            if (Math.abs(after - now) > 200) {
                break;
            }
        }
        return sum > 5;
    }

    /**
     * Whether another card in hand could be cast this turn but for the mana, or the land, that the play takes, and the
     * play does better at the start of the bot's next turn, after that card: then that comes first (Restless Dreams for a
     * Memnite with the land that a Sengir Vampire needs, a Leviathan that enters tapped before a Serra Angel).
     */
    boolean crowdsOut(final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        if (!sa.isSpell() || !ph.isPlayerTurn(ai) || !ph.getPhase().isMain() || !ai.getGame().getStack().isEmpty() || sa.getPayCosts() == null) {
            return false;
        }
        int mana = 0;
        boolean drop = false;
        int most = 0;
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            mana += !c.isTapped() && !c.getManaAbilities().isEmpty() ? 1 : 0;
        }
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            drop |= c.isLand() && ai.getLandsPlayedThisTurn() == 0;
        }
        mana += drop ? 1 : 0;
        final int cost = sa.getPayCosts().getTotalMana().getCMC() + (sa.getXManaCostPaid() == null ? 0
                : sa.getXManaCostPaid() * sa.getPayCosts().getTotalMana().countX());
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            most = Math.max(most, c != sa.getHostCard() && !c.isLand() && c.isPermanent() && c.getCMC() <= mana ? c.getCMC() : 0);
        }
        if (most == 0 || most + cost <= mana) {
            return false;
        }
        int sum = 0;
        for (int i = 0; i < DEALS; i++) {
            final int now = one(sa, i, answers, false);
            nextTurn = true;
            int after;
            try {
                after = one(sa, i, answers, true);
                if (!answers.isEmpty()) {
                    // what the plan says of a trigger is meant for another turn
                    after = Math.max(after, one(sa, i, Map.of(), true));
                }
            } finally {
                nextTurn = false;
            }
            if (now == Integer.MIN_VALUE || after == Integer.MIN_VALUE) {
                return false;
            }
            sum += after - now;
        }
        return sum > 5 * DEALS;
    }

    /** Whether a play made later comes at the start of the bot's next turn. */
    private boolean nextTurn;
    /** Whether a play made later comes once the opponent's attackers are declared, or not at all without any. */
    private boolean atAttack;

    /** At the beginning of the opponent's combat: whether the play does as much once they have attacked (a blocker that gains flying). */
    boolean betterAtAttack(final SpellAbility sa) {
        if (ai.getGame().getPhaseHandler().getPhase() != PhaseType.COMBAT_BEGIN || ai.getGame().getPhaseHandler().isPlayerTurn(ai)
                || CarefulPlay.locks(sa)) {
            return false;
        }
        int sum = 0;
        for (int i = 0; i < DEALS; i++) {
            final int now = one(sa, i, answers, false);
            final int after;
            atAttack = true;
            // nor used on the way there
            never = sa.getHostCard().getId();
            try {
                after = one(sa, i, answers, true);
            } finally {
                atAttack = false;
                never = -1;
            }
            if (now == Integer.MIN_VALUE || after == Integer.MIN_VALUE) {
                return false;
            }
            sum += after - now;
        }
        return sum >= -5 * DEALS;
    }

    /** Whether the play can wait for the end of the opponent's turn: it does no less then, and other uses may come up. */
    boolean canWait(final SpellAbility sa) {
        int sum = 0;
        for (int i = 0; i < DEALS; i++) {
            final int now = one(sa, i, answers, false);
            // not used in between either, or an ability that must tap an attacker looks as good at the end (Burden of Guilt)
            never = sa.getHostCard().getId();
            final int after;
            try {
                after = one(sa, i, answers, true);
            } finally {
                never = -1;
            }
            if (now == Integer.MIN_VALUE || after == Integer.MIN_VALUE) {
                return false;
            }
            sum += after - now;
        }
        return sum >= -5 * DEALS;
    }

    private static String name(final SpellAbility sa) {
        return sa == null ? "(nothing)" : sa.getHostCard() + (sa.isSpell() ? "" : " (ability)")
                + (sa.getXManaCostPaid() == null ? "" : " X=" + sa.getXManaCostPaid()) + " " + Aim.now(sa);
    }

    /**
     * Plays the first deal again with other answers to what the card asked, one question at a time, keeping what does
     * better: the answers are left in {@link #answers}, the best gain is returned.
     */
    private int explore(final SpellAbility sa, final int given) {
        Outcome now = last;
        if (given == Integer.MIN_VALUE || now == null || now.asked.isEmpty()) {
            return given;
        }
        int best = given;
        int left = ANSWERS;
        Map<String, String> chosen = new LinkedHashMap<>(answers);
        final Set<Map<String, String>> tried = new HashSet<>();
        final List<Map<String, String>> sides = new ArrayList<>();
        final List<Outcome> ends = new ArrayList<>();
        final List<Set<String>> settled = new ArrayList<>();
        // every other answer to every question, the best of them kept, and again from there
        for (int round = 0; round < 6 && left > 0; round++) {
            Map<String, String> bestHere = null;
            Outcome bestEnd = null;
            int questions = 0;
            for (Choices.Question next : mixed(now.asked)) {
                if (next.options().isEmpty() || chosen.containsKey(next.key()) && round > 0 || ++questions > 5) {
                    continue;
                }
                for (String option : next.options()) {
                    final Map<String, String> with = new LinkedHashMap<>(chosen);
                    with.put(next.key(), option);
                    if (!tried.add(with)) {
                        continue;
                    }
                    if (left-- <= 0 || late()) {
                        break;
                    }
                    final int g = answered(sa, with, best);
                    if (g > best) {
                        best = g;
                        bestHere = with;
                        bestEnd = last;
                    } else if (g != Integer.MIN_VALUE && sides.size() < 4) {
                        // no better by itself, but it leads to a question the card hadn't asked: a target for the
                        // trigger, then whether to do it at all. Or as good, but with another answer to a later one, which
                        // may have cost what the first gained (Serendib Djinn: the Mountain now, but then the Island)
                        // once an ability has been used what comes after it is another question, though it goes by the
                        // same name
                        final Set<String> same = next.key().contains("|use|") ? new HashSet<>(with.keySet()) : keys(now);
                        if (g == best) {
                            for (Choices.Question q : last.asked) {
                                if (!with.containsKey(q.key()) && now.asked.stream().anyMatch(o -> o.key().equals(q.key())
                                        && !o.given().equals(q.given()))) {
                                    same.remove(q.key());
                                }
                            }
                        }
                        if (open(last, same) != null) {
                            sides.add(with);
                            ends.add(last);
                            settled.add(same);
                        }
                    }
                }
            }
            if (bestHere == null) {
                break;
            }
            chosen = bestHere;
            now = bestEnd;
        }
        for (int i = 0; i < sides.size(); i++) {
            final Set<String> asked = settled.get(i);
            for (int q = 0; q < 2; q++) {
                final Choices.Question next = open(ends.get(i), asked);
                if (next == null) {
                    break;
                }
                asked.add(next.key());
                for (String option : next.options()) {
                    if (left-- <= 0 || late()) {
                        break;
                    }
                    final Map<String, String> with = new LinkedHashMap<>(sides.get(i));
                    with.put(next.key(), option);
                    final int g = answered(sa, with, best);
                    if (g > best) {
                        best = g;
                        chosen = with;
                        now = last;
                        ends.set(i, last);
                        sides.set(i, with);
                    }
                }
            }
        }
        answers = settled(chosen, now);
        return best;
    }

    /**
     * The words, colours, numbers and cards searched for that the copy named by default go into the plan too: the real
     * game may name others (Trait Doctoring: which land type to replace; Scheming Symmetry found a land instead of the
     * Bolt), and the plan is only as good as they are.
     * And what it gave up of what is in play: Serendib Djinn had a Mountain in the copy, an Island in the game.
     */
    private Map<String, String> settled(final Map<String, String> chosen, final Outcome end) {
        final Map<String, String> out = new LinkedHashMap<>(chosen);
        for (Choices.Question q : end.asked) {
            if (q.turn() == ai.getGame().getPhaseHandler().getTurn() && (q.key().contains("|type|") || q.key().contains("|color|")
                    || q.key().contains("|number|") || q.key().contains("|zone|") || q.key().contains("|spell|") || open(q))) {
                out.putIfAbsent(q.key(), q.given());
            }
        }
        return out;
    }

    /** The questions with the first of each kind before the second: ten lands to look for hid what to do after that. */
    private static List<Choices.Question> mixed(final List<Choices.Question> asked) {
        final List<Choices.Question> out = new ArrayList<>(asked);
        out.sort(java.util.Comparator.comparingInt(q -> {
            final String n = q.key().substring(q.key().lastIndexOf('|') + 1);
            return n.matches("\\d{1,4}") ? Integer.parseInt(n) : 0;
        }));
        return out;
    }

    private static final Set<String> WORDS = Set.of("type", "color", "colors", "keyword", "counter");

    /** Whether the answer names a word, a player or something in play: nothing that was dealt anew in the copy. */
    private boolean open(final Choices.Question q) {
        final String[] key = q.key().split("\\|");
        if (key.length > 1 && WORDS.contains(key[1])) {
            return true;
        }
        for (String one : q.given().split(";")) {
            final boolean there = one.matches("p\\d+") || one.matches("(?s)c\\d+:.*") && ai.getGame().getCardsIn(ZoneType.Battlefield).anyMatch(
                    c -> one.startsWith("c" + c.getId() + ":"));
            if (!there) {
                return false;
            }
        }
        return true;
    }

    private static Set<String> keys(final Outcome o) {
        final Set<String> out = new HashSet<>();
        o.asked.forEach(q -> out.add(q.key()));
        return out;
    }

    private static Choices.Question open(final Outcome o, final Set<String> done) {
        for (Choices.Question one : o.asked) {
            if (!done.contains(one.key()) && !one.options().isEmpty()) {
                return one;
            }
        }
        return null;
    }

    private int answered(final SpellAbility sa, final Map<String, String> with, final int best) {
        final int g = one(sa, 0, with, false);
        if (DEBUG) {
            System.out.println("[look]   " + name(sa) + " answering " + with + ": " + g + " (best " + best + ")");
        }
        return g;
    }

    /**
     * For an ability that can wait: whether this is the last moment of its turn to use it, using it now is no worse than
     * using it later, and using it is better than never doing so. The copy that passes now uses it next turn, and so
     * would the next one: without this the bot would put it off for ever.
     */
    boolean now(final SpellAbility sa) {
        final PhaseHandler ph = ai.getGame().getPhaseHandler();
        // the opponent's lands are best gone before its turn: the copies see no hurry where it casts its spells after combat
        final boolean lands = Aim.parts(sa).stream().flatMap(s -> s.getTargets().stream()).anyMatch(
                o -> o instanceof Card c && c.isLand() && c.getController().isOpponentOf(ai));
        // what comes back "at the beginning of the next end step" is too late in that step (Flickerform)
        final boolean before = SimFallback.atEndStep(sa) || SimFallback.effectAtEndStep(sa);
        final boolean end = lands && !ph.isPlayerTurn(ai) && ph.getPhase() == PhaseType.UPKEEP
                || (ph.isPlayerTurn(ai) ? ph.getPhase() == PhaseType.MAIN2 : !before ? ph.getPhase() == PhaseType.END_OF_TURN
                : ph.getPhase() == PhaseType.COMBAT_DECLARE_ATTACKERS || ph.getPhase() == PhaseType.COMBAT_DECLARE_BLOCKERS);
        // one that can still be used in the opponent's turn waits for it, unless that is worse already
        final int least = ph.isPlayerTurn(ai) && !slow(sa) && !lands ? 1 : 0;
        if (sa.isSpell() || !end) {
            return false;
        }
        int sum = 0;
        int n = 0;
        for (int i = 0; i < 2 && !late(); i++) {
            final int later = one(sa, i, answers, false);
            if (later < least || last == null) {
                return false;
            }
            final Outcome use = last;
            never = sa.getHostCard().getId();
            final Outcome none;
            try {
                none = value(null, sa.getHostCard(), i, Map.of(), false, null);
            } finally {
                never = -1;
            }
            if (none == null) {
                return false;
            }
            sum += difference(use, none);
            n++;
        }
        if (DEBUG) {
            System.out.println("[look] " + name(sa) + " now rather than never: " + (n == 0 ? 0 : sum / n));
        }
        return n > 0 && sum / n >= GAIN;
    }

    private static boolean slow(final SpellAbility sa) {
        return sa.getRestrictions() != null && (sa.getRestrictions().isSorcerySpeed() || sa.getRestrictions().getPlayerTurn());
    }

    /** The card whose abilities the copy doesn't use at all, or -1. */
    private int never = -1;

    /** Whether the bot won with the play and without it in the deal looked at last. */
    private boolean both(final int gain) {
        return lastBase != null && lastBase.value > GAME && gain > -GAME / 2;
    }

    private Outcome lastBase;

    /** Whether the bot wins in the first deal with the play and without it. */
    boolean winsAnyway() {
        final Outcome base = without.values().stream().findFirst().orElse(null);
        return base != null && last != null && base.value > GAME && last.value > GAME;
    }

    /** What happened in the copy that made the play, the last time one was played out. */
    private Outcome last;

    /** What the play gains in one deal. */
    private int one(final SpellAbility sa, final int i, final Map<String, String> with, final boolean second) {
        if (late()) {
            return Integer.MIN_VALUE;
        }
        final String key = i + (sa == null ? "" : "/" + turns(sa.getHostCard()));
        Outcome base = without.get(key);
        if (base == null) {
            base = value(null, sa == null ? null : sa.getHostCard(), i, Map.of(), false, null);
            if (base == null) {
                return Integer.MIN_VALUE;
            }
            without.put(key, base);
        }
        lastBase = base;
        last = value(sa, sa == null ? null : sa.getHostCard(), i, with, second, null);
        return last == null ? Integer.MIN_VALUE : difference(last, base);
    }

    private static int difference(final Outcome play, final Outcome pass) {
        final int with = play.value;
        final int without = pass.value;
        final int d = with - without;
        if (d == 0 && with > GAME) {
            // won as soon either way: the play that leaves the opponent less on the way there makes the win surer
            return Math.max(-SOON / 2, Math.min(SOON / 2, (play.way - pass.way) / 2));
        }
        if (d > GAME && with > GAME) {
            // of two ways to win, the one that wins sooner
            return Math.max(GAME / 2, with - GAME);
        }
        if (without <= -GAME && Math.abs(with) < GAME) {
            // of two ways not to lose, the one that leaves the bot better off (Thieves' Auction: which card first)
            return GAME - BOARD / 4 + Math.max(-BOARD, Math.min(BOARD, with)) / 4;
        }
        if (without <= -GAME && with > -GAME && with < GAME) {
            // of two ways to stay alive, the one that leaves the bot better off (Volcano Hellion: enough damage to the Craw
            // Wurm, and not twenty to itself)
            return GAME * 2 / 3 + (Math.max(-BOARD, Math.min(BOARD, with)) + BOARD) * 2 / 5;
        }
        return Math.abs(with) >= GAME || Math.abs(without) >= GAME ? Math.max(-GAME, Math.min(GAME, d))
                : Math.max(-BOARD, Math.min(BOARD, d));
    }

    /**
     * In the opponent's turn: whether its creatures could kill the bot with their next attack, which comes after the end
     * of the usual look ahead (Simulacrum at 5 life, facing a Mahamoti Djinn).
     */
    private boolean threatened() {
        if (ai.getGame().getPhaseHandler().isPlayerTurn(ai)) {
            return false;
        }
        int power = 0;
        for (Player o : ai.getOpponents()) {
            for (Card c : o.getCreaturesInPlay()) {
                power += Math.max(0, c.getNetCombatDamage());
            }
        }
        return power >= ai.getLife();
    }

    /** An upkeep to pay or a clock that ticks: its cost shows a turn later than other cards'. */
    static boolean deep(final Card c) {
        if (c == null) {
            return false;
        }
        for (Trigger t : c.getTriggers()) {
            if (t.getMode() == TriggerType.Phase) {
                return true;
            }
        }
        // a card taken from the opponent's hand would have been cast a turn or two later: the mana it leaves them
        // casts the next one meanwhile
        for (SpellAbility sa : c.getSpellAbilities()) {
            if (robs(sa)) {
                return true;
            }
        }
        return c.hasKeyword(Keyword.CUMULATIVE_UPKEEP) || c.hasKeyword(Keyword.ECHO) || c.hasKeyword(Keyword.FADING)
                || c.hasKeyword(Keyword.VANISHING);
    }

    /** Casts the spell the play was made with again, bought back again, at the same targets; false if it can't be. */
    private static boolean again(final Player me, final SpellAbility sa, final java.util.function.UnaryOperator<Card> find) {
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if (c.getId() != sa.getHostCard().getId()) {
                continue;
            }
            for (SpellAbility plain : c.getSpells()) {
                plain.setActivatingPlayer(me);
                for (forge.game.spellability.OptionalCostValue v : forge.game.GameActionUtil.getOptionalCostValues(plain)) {
                    final SpellAbility more = forge.game.GameActionUtil.addOptionalCosts(plain, List.of(v));
                    more.setActivatingPlayer(me);
                    if (!more.isBuyback() || !more.canPlay() || !SimFallback.payable(more, me)) {
                        continue;
                    }
                    if (more.usesTargeting()) {
                        more.clearTargets();
                        for (forge.game.GameObject o : sa.getTargets()) {
                            final forge.game.GameObject t = o instanceof Card k ? find.apply(k)
                                    : o instanceof Player p ? me.getGame().getPlayer(p.getId()) : null;
                            if (t == null || !more.canTarget(t)) {
                                return false;
                            }
                            more.getTargets().add(t);
                        }
                    }
                    return ComputerUtil.handlePlayingSpellAbility(me, more, null);
                }
            }
        }
        return false;
    }

    /** How many of the bot's own turns the look ahead goes on for. */
    private static int turns(final Card c) {
        int n = deep(c) ? 2 : 1;
        if (c != null && c.getSVars().values().stream().anyMatch(s -> s.contains("ChangeZoneAll | ChangeType$ Land ")
                || s.contains("DestroyAll | ValidCards$ Land "))) {
            // with no lands left the creatures in play decide, and they take a few turns (Realm Razer)
            return 3;
        }
        if (c != null && n == 2) {
            // a clock that strikes with its third counter (Consuming Ferocity)
            for (Trigger t : c.getTriggers()) {
                final String does = t.getMode() == TriggerType.Phase ? c.getSVar(t.getParamOrDefault("Execute", "")) : "";
                if (does.contains("DB$ PutCounter") && c.getSVars().values().stream().anyMatch(s -> s.contains("SVarCompare$ GE3"))) {
                    n = 3;
                }
            }
        }
        if (c != null && (c.isInstant() || c.isSorcery())) {
            // a card put third from the top is drawn three turns later (Long-Term Plans)
            for (SpellAbility sa : c.getSpells()) {
                if (sa.getApi() == ApiType.ChangeZone && "Library".equals(sa.getParam("Destination"))
                        && sa.getParamOrDefault("LibraryPosition", "").matches("[12]")) {
                    n = Math.max(n, 1 + Integer.parseInt(sa.getParam("LibraryPosition")));
                }
            }
        }
        return n;
    }

    /** Whether what the play does depends on cards the bot can't see, or on luck: a hand it robs, the top of a library, a coin. */
    private static boolean unseen(final SpellAbility sa) {
        if (Luck.flips(sa)) {
            return true;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (DIGS.contains(s.getApi())) {
                return true;
            }
        }
        return robs(sa);
    }

    private static final Set<ApiType> DIGS = java.util.EnumSet.of(ApiType.Dig, ApiType.DigMultiple, ApiType.DigUntil,
            ApiType.RearrangeTopOfLibrary, ApiType.Scry);

    /** Whether the spell takes cards from the opponent's hand. */
    private static boolean robs(final SpellAbility sa) {
        String aimed = "";
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            aimed += s.getParamOrDefault("ValidTgts", "");
            // a card chosen from the hand the spell looked at, too (Specter's Shriek)
            final String who = s.getParamOrDefault("ValidTgts", "") + s.getParamOrDefault("Defined", "").replace("ChosenCard", aimed)
                    + s.getParamOrDefault("DefinedPlayer", "");
            if ((s.getApi() == ApiType.Discard || (s.getApi() == ApiType.ChangeZone || s.getApi() == ApiType.ChangeZoneAll)
                    && "Hand".equals(s.getParam("Origin")) && !"Battlefield".equals(s.getParam("Destination")))
                    && (who.contains("Opponent") || who.contains("Player") || who.contains("Targeted"))) {
                return true;
            }
            if (s.getApi() == ApiType.Vote && s.getAdditionalAbilityList("Choices").stream().anyMatch(LongLook::robs)) {
                return true;
            }
        }
        return false;
    }

    /**
     * What to answer this turn when a careful permanent asks (its upkeep trigger, a "you may" as it attacks), found by
     * playing the turn out: from the upkeep if its trigger is on the stack now.
     */
    static void planTurn(final Player ai, final Card focus, final boolean upkeep) {
        final LongLook look = new LongLook(ai);
        look.rewind = upkeep;
        final Outcome base = look.value(null, focus, 0, Map.of(), false, null);
        if (base == null || base.asked.isEmpty()) {
            Choices.plan(ai, focus.getId(), null);
            return;
        }
        look.without.put("0", base);
        look.last = base;
        look.planning = focus;
        look.explore(null, 0);
        Choices.plan(ai, focus.getId(), look.answers);
    }

    private boolean rewind;
    private Card planning;

    /**
     * Which of the attackers the bot picked really attack: all, all but the careful ones (Flesh Reaver, Rotting Giant),
     * or none, whichever leaves the bot best off after its next turn.
     */
    static Map<Card, GameEntity> attack(final Player ai, final Map<Card, GameEntity> picked) {
        final LongLook look = new LongLook(ai);
        final List<Map<Card, GameEntity>> ways = new ArrayList<>();
        ways.add(picked);
        final Map<Card, GameEntity> others = new LinkedHashMap<>(picked);
        Card focus = null;
        for (Card c : picked.keySet()) {
            if (caution(c)) {
                focus = c;
                others.remove(c);
            }
        }
        if (focus == null) {
            return picked;
        }
        ways.add(others);
        if (!others.isEmpty()) {
            ways.add(Map.of());
        }
        final int[] sum = new int[ways.size()];
        for (int deal = 0; deal < 2; deal++) {
            Outcome all = null;
            for (int w = 0; w < ways.size(); w++) {
                final Outcome o = look.value(null, focus, deal, Map.of(), false, ways.get(w));
                if (o == null) {
                    return picked;
                }
                all = all == null ? o : all;
                sum[w] += difference(o, all);
            }
        }
        int best = 0;
        for (int w = 1; w < sum.length; w++) {
            if (sum[w] > sum[best] + (best == 0 ? 2 * GAIN : 0)) {
                best = w;
            }
        }
        if (DEBUG) {
            System.out.println("[look] attack " + ways + " " + java.util.Arrays.toString(sum) + " -> " + ways.get(best).keySet());
        }
        return ways.get(best);
    }

    /** An attacker to think twice about: a careful card, or one wearing a careful card. */
    private static boolean caution(final Card c) {
        if (FreedCards.careful(c)) {
            return true;
        }
        for (Card a : c.getAttachedCards()) {
            if (FreedCards.careful(a)) {
                return true;
            }
        }
        return false;
    }

    /** The bot's position after its next turn, in a copy of the game where it makes the play now (or passes on it). */
    private Outcome value(final SpellAbility sa, final Card focus, final int deal, final Map<String, String> with,
                          final boolean second, final Map<Card, GameEntity> attack) {
        final Game game = ai.getGame();
        final Random real = MyRandom.getRandom();
        final long seed = game.getPhaseHandler().getTurn() * 31L + deal * 7919L + 17;
        MyRandom.setRandom(new Random(seed));
        Game copy = null;
        Choices asking = null;
        try {
            final GameSimulator sim = GameSimulator.forRollout(game, ai, !game.getStack().isEmpty() && !rewind);
            final Game g = copy = sim.getSimulatedGameState();
            LOOKING.add(g);
            final Player me = sim.getSimulatedAiPlayer();
            HiddenInfoShuffler.shuffle(g, sim.getGameCopier(), ai, new Random(seed));
            SimFallback.carryAttacked(game, g);
            SimFallback.carryDamage(game, sim.getGameCopier());
            SimFallback.carryBlocks(game, g);
            SimFallback.carryCasts(game, g);
            Kept.carry(game, sim.getGameCopier());
            FollowUp.carryGrants(game, sim.getGameCopier());
            for (Player p : game.getPlayers()) {
                // time counters of suspended cards, which the copy leaves out
                for (Card c : p.getCardsIn(ZoneType.Exile)) {
                    final Card there = c.getCounters().isEmpty() ? null : sim.getGameCopier().find(c);
                    if (there != null && there.getCounters().isEmpty()) {
                        there.setCounters(com.google.common.collect.HashMultiset.create(c.getCounters()));
                    }
                }
            }
            final Card what = focus != null ? focus : planning;
            final Choices asked = asking = Choices.record(me, what == null ? -1 : what.getId(), with);
            final PhaseHandler ph = g.getPhaseHandler();
            final Player opp = me.getWeakestOpponent();
            final int turn = ph.getTurn();
            // what the bot has already is not used in this very step but by the play looked at: that is what is being decided
            final Use use = new Use(g, me, sa == null ? -1 : sa.getHostCard().getId(), attack == null && !rewind ? ph.getPhase() : null, sa);
            final Runnable step = () -> {
                if (g.isGameOver() || !me.isInGame()) {
                    return;
                }
                // the same luck in every step, whatever the play used up of it
                MyRandom.setRandom(new Random((seed * 1_000L + ph.getTurn()) * 31L + ph.getPhase().ordinal()));
                GameSimulator.resolveStack(g, opp);
                use.now(opp);
                theirs(g, me, opp);
                regenerate(g, opp, me);
                regenerate(g, me, opp);
            };
            if (rewind) {
                // the bot's upkeep once more, its triggers with it
                ph.devModeSet(PhaseType.UNTAP, ph.getPlayerTurn(), turn);
            }
            if (attack != null) {
                final Map<Card, GameEntity> mapped = new LinkedHashMap<>();
                for (Map.Entry<Card, GameEntity> e : attack.entrySet()) {
                    mapped.put(sim.getGameCopier().find(e.getKey()), sim.getGameCopier().find(e.getValue()));
                }
                if (ph.getCombat() == null || !(me.getController() instanceof PlayerControllerAi pc)) {
                    return null;
                }
                ph.getCombat().clearAttackers();
                pc.getAi().setAttackOverride(mapped);
                final Set<Integer> ids = new HashSet<>();
                for (Card c : ai.getCreaturesInPlay()) {
                    if (caution(c) && !attack.containsKey(c)) {
                        ids.add(c.getId());
                    }
                }
                HOME.put(g, ids);
                ph.devDeclareAttackers();
            }
            // what it shuffles or flips comes out the same now and in the second main phase, else luck picks the moment
            final Random luck = new Random(seed * 1_000_003L);
            if (sa != null && !second && CarefulPlay.floats(sa)) {
                CarefulPlay.tapLands(me);
            }
            if (sa != null && !second) {
                MyRandom.setRandom(luck);
                if (g.getStack().isEmpty()) {
                    if (!Ransom.apply(sim, sa)) {
                        return null;
                    }
                } else {
                    // in answer to a spell: what the play gives can be used before that spell resolves (Resuscitate)
                    if (!sim.applySpellAbility(sa, false)) {
                        return null;
                    }
                    GameSimulator.resolveOwnTop(g, me, opp);
                    use.answer(opp);
                }
            }
            if (sa != null && !second) {
                asked.made(sa);
            }
            step.run();
            if (sa != null && !second && ph.getPlayerTurn() != me && !g.isGameOver() && me.getController() instanceof PlayerControllerAi pc) {
                // what the play lets the bot cast in the opponent's turn
                final SpellAbility next = FollowUp.next(me);
                if (next != null) {
                    pc.playChosenSpellAbility(next);
                    step.run();
                }
            }
            // the rest of this turn, the opponent's, and the bot's own next one (two for a card whose cost comes late)
            int own = threatened() ? Math.max(2, turns(what)) : turns(what);
            int way = 0;
            final boolean[] ended = {false};
            boolean theirs = false; // an extra turn of the bot's comes on top of these
            final boolean here = second && !nextTurn && !atAttack;
            boolean wait = second && nextTurn;
            for (int i = 0; i < 7 && !g.isGameOver() && me.isInGame(); i++) {
                final Player active = ph.getPlayerTurn();
                theirs |= active != me;
                final boolean last = i > 0 && active == me && theirs && --own == 0;
                if (ph.getPhase().isBefore(PhaseType.MAIN1)) {
                    ph.devAdvanceToPhase(PhaseType.MAIN1, step);
                    step.run();
                }
                if (wait && i > 0 && active == me && ph.getPhase() == PhaseType.MAIN1 && !g.isGameOver()) {
                    // the play of last turn, if it can still be made
                    wait = false;
                    MyRandom.setRandom(luck);
                    if (Ransom.apply(sim, sa)) {
                        asked.made(sa);
                    }
                    step.run();
                }
                if (ph.getPhase() == PhaseType.MAIN1) {
                    if (i > 0 && active == me && sa != null && sa.isBuyback() && !g.isGameOver()
                            && again(me, sa, c -> sim.getGameCopier().find(c))) {
                        // bought back: the same again, as long as it can be paid for (Walk the Aeons)
                        step.run();
                    }
                    cast(g, active, step);
                }
                if (second && atAttack && i == 0 && !g.isGameOver() && ph.getPhase().isBefore(PhaseType.COMBAT_DECLARE_ATTACKERS)) {
                    ph.devAdvanceToPhase(PhaseType.COMBAT_DECLARE_ATTACKERS, step);
                    if (!g.isGameOver() && ph.getCombat() != null && !ph.getCombat().getAttackers().isEmpty()) {
                        GameSimulator.resolveStack(g, opp);
                        MyRandom.setRandom(luck);
                        if (Ransom.apply(sim, sa)) {
                            asked.made(sa);
                        }
                        step.run();
                    }
                }
                if (ph.getPhase().isBefore(PhaseType.MAIN2) && !g.isGameOver()) {
                    ph.devAdvanceToPhase(PhaseType.MAIN2, step);
                    step.run();
                }
                if (ph.getPhase() == PhaseType.MAIN2) {
                    if (i == 0 && here && sa != null && !g.isGameOver() && CarefulPlay.floats(sa)) {
                        CarefulPlay.tapLands(me);
                    }
                    if (i == 0 && here && active == me && sa != null) {
                        MyRandom.setRandom(luck);
                    }
                    if (i == 0 && here && active == me && sa != null && !g.isGameOver() && !Ransom.apply(sim, sa)) {
                        return null;
                    }
                    if (i == 0 && here && active == me && sa != null) {
                        asked.made(sa);
                        step.run();
                    }
                    cast(g, active, step);
                }
                if (i == 0 && here && active != me && sa != null && !g.isGameOver()) {
                    // at the end of the opponent's turn
                    ph.devAdvanceToPhase(PhaseType.END_OF_TURN, step);
                    step.run();
                    MyRandom.setRandom(luck);
                    if (!g.isGameOver() && !Ransom.apply(sim, sa)) {
                        return null;
                    }
                    asked.made(sa);
                    step.run();
                }
                if (g.isGameOver()) {
                    break;
                }
                if (last) {
                    ph.devAdvanceToPhase(PhaseType.END_OF_TURN, step);
                    step.run();
                    break;
                }
                if (active != me) {
                    way = score(g, me, what);
                }
                if (!ph.devAdvanceThroughTurnEnd(PhaseType.MAIN1, i > 0 ? step : () -> {
                    if (ph.getTurn() != turn && !ended[0]) {
                        ended[0] = true;
                        FollowUp.endTurn(game, sim.getGameCopier());
                    }
                    step.run();
                })) {
                    break;
                }
                step.run();
            }
            if (g.isGameOver() || !me.isInGame()) {
                // the sooner a win the better, the later a loss
                final int turns = SOON * (ph.getTurn() - turn);
                return new Outcome(me.hasWon() ? GAME * 2 - turns : me.hasLost() ? -GAME * 2 + turns + left(g, me, what) : 0, way, asked.asked);
            }
            return new Outcome(Math.max(-GAME + 1, Math.min(GAME - 1, score(g, me, what))), way, asked.asked);
        } catch (RuntimeException ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return null;
        } finally {
            if (copy != null) {
                if (!TRACE.isEmpty() && deal == 0 && traced(sa)) {
                    if (asking != null) {
                        asking.asked.forEach(q -> System.out.println("[trace] asked " + q.key() + ": " + q.given() + " of " + q.options()));
                    }
                    trace(copy, name(sa) + (second ? " (second main phase)" : "") + " " + with + (attack == null ? "" : " " + attack.keySet()));
                }
                LOOKING.remove(copy);
                HOME.remove(copy);
                Choices.forget(copy);
            }
            MyRandom.setRandom(real);
        }
    }

    // what a position is worth ---------------------------------------------------------------------------------------

    /**
     * How good the bot's position is, about thirty points to a card. Not Forge's own evaluation: that counts a land the
     * bot will never need as much as a creature (up to three hundred, for the colour and the count), a card in hand as
     * two points of life, and a 1/1 as half an Angel, and the bot would trade by those prices.
     */
    static int score(final Game g, final Player me, final Card focus) {
        // what lasts "until end of turn" (a pump, a borrowed creature) is worth nothing any more once the combat is over
        for (Card c : g.getCardsIn(ZoneType.Battlefield)) {
            c.setDamage(0);
        }
        g.getEndOfTurn().executeUntil();
        g.getAction().checkStateEffects(true);
        if (g.isGameOver() || !me.isInGame()) {
            return me.hasWon() ? GAME - 1 : 1 - GAME;
        }
        int v = hand(me, focus, true) + 2 * me.getLife() + life(me.getLife(), 11, 6) + 3 * draws(me, true) + mana(me, LAND, focus)
                - Math.max(0, LIBRARY - me.getCardsIn(ZoneType.Library).size()) * 90;
        for (Player o : me.getOpponents()) {
            if (!o.isInGame()) {
                continue;
            }
            v -= hand(o, null, false) * 4 / 5 + 2 * o.getLife() + life(o.getLife(), 9, 5) + 2 * draws(o, false) + mana(o, THEIR_LAND, null)
                    + 15 * o.getPoisonCounters()
                    - Math.max(0, 4 - o.getCardsIn(ZoneType.Library).size()) * 60
                    // it loses as it draws next
                    - (o.getCardsIn(ZoneType.Library).isEmpty() ? BOARD / 2 : 0) - 30 * o.getPoisonCounters();
        }
        for (Player o : me.getOpponents()) {
            v += o.isInGame() && barren(o) ? BARREN : 0;
        }
        for (Card c : g.getCardsIncludePhasingIn(ZoneType.Battlefield)) {
            if (c.isPhasedOut() && c.isWontPhaseInNormal()) {
                continue;
            }
            v += (c.getController().isOpponentOf(me) ? -1 : 1) * permanent(c, focus);
        }
        if (!TRACE.isEmpty()) {
            System.out.println("[score] " + v + " = hand " + hand(me, focus, true) + ", life " + (2 * me.getLife() + life(me.getLife(), 11, 6)) + ", draws "
                    + 3 * draws(me, true) + ", mana " + mana(me, LAND, focus) + "; theirs: " + me.getOpponents().stream().map(o -> "hand " + hand(o, null, false) * 4 / 5
                    + ", life " + (2 * o.getLife() + life(o.getLife(), 9, 5)) + ", draws " + 2 * draws(o, false) + ", mana " + mana(o, THEIR_LAND, null)).toList()
                    + "; board " + g.getCardsIncludePhasingIn(ZoneType.Battlefield).stream().filter(c -> permanent(c, focus) != 0)
                    .map(c -> c + "=" + (c.getController().isOpponentOf(me) ? -1 : 1) * permanent(c, focus)).toList());
        }
        return v;
    }

    /**
     * Of two ways to lose in the same turn, the one that leaves the opponent less is better: the copy is only a guess at
     * what the opponent does and draws. A tenth of what the boards are worth, held under a turn's delay.
     */
    private static int left(final Game g, final Player me, final Card focus) {
        int v = 0;
        for (Player p : g.getRegisteredPlayers()) {
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                v += (p.isOpponentOf(me) ? -1 : 1) * permanent(c, focus);
            }
            v -= p.isOpponentOf(me) ? 4 * p.getLife() + hand(p, null, false) : 0;
        }
        return Math.max(1 - SOON / 2, Math.min(SOON / 2 - 1, v / 10));
    }

    /** What it is worth that a player can't win any more: with time, any small edge wins (Jester's Cap). */
    private static final int BARREN = 150;

    /** Whether a player has nothing but lands left to draw or play, and nothing in play that can hurt. */
    private static boolean barren(final Player p) {
        for (ZoneType z : List.of(ZoneType.Hand, ZoneType.Library)) {
            for (Card c : p.getCardsIn(z)) {
                if (!c.isLand()) {
                    return false;
                }
            }
        }
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            if (c.isCreature() && c.getNetPower() > 0 || c.isPlaneswalker()
                    || c.getNonManaAbilities().stream().anyMatch(SpellAbility::isActivatedAbility)) {
                return false;
            }
        }
        return true;
    }

    /** Forge's price for being a creature at all, eighty points, is too much for a 1/1. */
    private static final int BODY = 40;

    /** An Aura on an opponent's permanent whose trigger on that has gone off in this copy: it will again. */
    private static boolean punishes(final Card c) {
        if (c.getEnchantingCard() == null || !c.getEnchantingCard().getController().isOpponentOf(c.getController())) {
            return false;
        }
        boolean any = false;
        for (Trigger t : c.getTriggers()) {
            any |= t.getMode() == TriggerType.Taps || t.getMode() == TriggerType.TapsForMana || t.getMode() == TriggerType.AbilityCast
                    || t.getMode() == TriggerType.Attacks || t.getMode() == TriggerType.Untaps;
        }
        return any && resolved(c);
    }

    /** Whether an ability or trigger of the card has resolved in this copy. */
    private static boolean resolved(final Card c) {
        for (forge.game.GameLogEntry e : c.getGame().getGameLog().getLogEntries(forge.game.GameLogEntryType.STACK_RESOLVE)) {
            if (e.message().startsWith(c + " - ") && !e.message().contains("Attach ")) {
                return true;
            }
        }
        // a trigger that goes by its own words in the log (Relic Bind's choice of one)
        for (forge.game.GameLogEntry e : c.getGame().getGameLog().getLogEntries(forge.game.GameLogEntryType.STACK_ADD)) {
            if (e.message().startsWith(c.getController() + " triggered " + c.getName())) {
                return true;
            }
        }
        return false;
    }

    /** What an ability is worth that shoots or steals something every turn (Royal Assassin), above the ten points Forge gives it. */
    private static final int SHOOTS = 45;

    private static int shoots(final Card c) {
        for (SpellAbility sa : c.getNonManaAbilities()) {
            if (sa.isActivatedAbility() && sa.getApi() != null && REPEATS.contains(sa.getApi()) && sa.getPayCosts() != null
                    && sa.getPayCosts().hasTapCost() && !sa.getPayCosts().hasSpecificCostType(forge.game.cost.CostSacrifice.class)) {
                return SHOOTS;
            }
        }
        return 0;
    }

    private static final Set<forge.game.ability.ApiType> REPEATS = java.util.EnumSet.of(forge.game.ability.ApiType.Destroy,
            forge.game.ability.ApiType.DealDamage, forge.game.ability.ApiType.GainControl);

    /** A body that deals no damage, stops hardly any and does nothing else (Ornithopter): Forge prices it like a Bear. */
    static boolean idle(final Card c) {
        return c.getNetPower() <= 0 && c.getNetToughness() <= 2 && c.getSpellAbilities().stream().allMatch(SpellAbility::isSpell)
                && c.getTriggers().isEmpty() && c.getStaticAbilities().stream().allMatch(s -> s.getKeyword() != null)
                && c.getReplacementEffects().isEmpty();
    }

    /** A creature whose attack asks for more than its controller has left to sacrifice (Leviathan without two Islands): a wall. */
    private static boolean spent(final Card c) {
        for (Player o : c.getController().getOpponents()) {
            final Cost cost = CombatUtil.getAttackCost(c.getGame(), c, o);
            if (cost == null || cost.getCostParts().stream().noneMatch(p -> p instanceof CostSacrifice)
                    || cost.canPay(new SpellAbility.EmptySa(c, c.getController()), c.getController(), true)) {
                return false;
            }
        }
        return true;
    }

    /** A creature that can neither attack nor block, by a Pacifism too, which Forge's own check doesn't see. */
    static boolean stuck(final Card c) {
        if (ComputerUtilCard.isUselessCreature(c.getController(), c)) {
            return true;
        }
        for (Player o : c.getController().getOpponents()) {
            if (StaticAbilityCantAttackBlock.findCantAttackAbility(c, o) == null) {
                return false;
            }
        }
        return StaticAbilityCantAttackBlock.cantBlock(c);
    }

    private static int permanent(final Card c, final Card focus) {
        if (Burdens.is(c)) {
            return Burdens.PRICE;
        }
        if (c.isCreature()) {
            final int v = ComputerUtilCard.evaluateCreature(c);
            // Forge's price for what it sees is useless is low already
            return stuck(c) ? Math.max(0, Math.min(v - BODY, ComputerUtilCard.isUselessCreature(c.getController(), c) ? v / 4 : v / 10)) + shoots(c)
                    : idle(c) ? (v - BODY) / 2 : v - BODY + shoots(c) - (spent(c) ? 15 * c.getNetPower() + 20 : 0);
        }
        if (c.isLand()) {
            // what it does beside making mana
            int v = 0;
            for (SpellAbility sa : c.getNonManaAbilities()) {
                v += sa.isLandAbility() ? 0 : 15;
            }
            return Math.min(30, v);
        }
        if (c.isEnchantingCard()) {
            // its worth shows in what it is on, or in what it does to an opponent who uses that (Relic Bind)
            return focus != null && c.getId() == focus.getId() && punishes(c) ? 45 : 0;
        }
        if (c.isPlaneswalker()) {
            return 50 + 30 * c.getCMC() + 5 * c.getCurrentLoyalty();
        }
        if (c.getSpellAbilities().stream().allMatch(SpellAbility::isSpell) && c.getTriggers().isEmpty() && c.getStaticAbilities().isEmpty()
                && c.getReplacementEffects().isEmpty()) {
            return 5; // it does nothing (Darksteel Relic)
        }
        // the card being weighed is worth what it did, and will do again
        return focus != null && c.getId() == focus.getId() ? 30 + (shoots(c) > 0 && resolved(c) ? SHOOTS : 0) : 50 + 30 * c.getCMC();
    }

    /** What a player's mana is worth: each source less than the one before, and a colour its cards ask for. */
    private static int mana(final Player p, final int[] each, final Card focus) {
        int n = 0;
        int made = 0;
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            if (c.isLand() && c.getManaAbilities().isEmpty()) {
                continue;
            }
            int most = 0;
            for (SpellAbility m : c.getManaAbilities()) {
                m.setActivatingPlayer(p);
                most = Math.max(most, m.amountOfManaGenerated(true) - m.getPayCosts().getTotalMana().getCMC());
                for (forge.game.spellability.AbilityManaPart part : m.getAllManaParts()) {
                    final String makes = part.mana(m);
                    for (int i = 0; i < 5; i++) {
                        made |= makes.contains("Any") || makes.indexOf("WUBRG".charAt(i)) >= 0 ? 1 << i : 0;
                    }
                }
            }
            n += Math.max(0, most);
        }
        int asked = 0;
        for (ZoneType z : List.of(ZoneType.Hand, ZoneType.Library)) {
            for (Card c : p.getCardsIn(z)) {
                // not for the card being weighed: once it is cast its color would seem lost
                asked |= c.isLand() || focus != null && c.getId() == focus.getId() ? 0 : c.getManaCost().getColorProfile();
            }
        }
        int v = 25 * Integer.bitCount(asked & made & 31);
        for (int i = 0; i < n; i++) {
            v += i < each.length ? each[i] : 8;
        }
        final int more = moreMana(p);
        for (int i = n * 2; i < n * 2 + more; i++) {
            v += (i / 2 < each.length ? each[i / 2] : 8) / 2;
        }
        return v;
    }

    /**
     * The mana the player's lands make beyond their own because of something in play (Mana Flare, Winter's Night), in
     * halves: a land that then stays tapped a turn has only made its mana sooner.
     */
    private static int moreMana(final Player p) {
        int halves = 0;
        for (Card c : p.getGame().getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : c.getTriggers()) {
                final String does = t.getMode() == TriggerType.TapsForMana ? c.getSVar(t.getParamOrDefault("Execute", "")) : "";
                // not mana for one purpose alone (Snowfall's, for cumulative upkeep): that shows in what it pays
                if (!does.contains("DB$ Mana") || does.contains("RestrictValid$") || !t.hasParam("ValidCard")
                        || c.getController() != p && t.getParamOrDefault("Activator", "").contains("You")) {
                    continue;
                }
                final boolean stays = c.getSVars().values().stream().anyMatch(s -> s.contains("doesn't untap"));
                for (Card land : p.getCardsIn(ZoneType.Battlefield)) {
                    if (land.isLand() && land.isValid(t.getParam("ValidCard").split(","), c.getController(), c, null)) {
                        halves += stays ? 1 : 2;
                    }
                }
            }
        }
        return halves;
    }

    /** What each of a player's lands is worth, the first to the seventh. */
    private static final int[] THEIR_LAND = {110, 110, 90, 60, 40, 25, 15};
    private static final int[] LAND = {100, 100, 80, 50, 35, 25, 15};

    private static final int HELD = 31;

    private static int lands(final Player p) {
        int n = 0;
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            n += c.isLand() ? 1 : 0;
        }
        return n;
    }

    private static int life(final int life, final int low, final int mid) {
        return life <= 0 ? 0 : low * Math.min(life, 5) + mid * Math.max(0, Math.min(life - 5, 5)) + 2 * Math.max(0, Math.min(life - 10, 10));
    }

    private static int hand(final Player p, final Card focus, final boolean own) {
        final List<Integer> all = new ArrayList<>();
        final int lands = lands(p);
        final byte colors = own ? colors(p) : forge.card.MagicColor.ALL_COLORS;
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            // the card being weighed waits for its moment: what it costs to cast doesn't make it worth more
            all.add(focus != null && c.getId() == focus.getId() ? Narrow.held(c, HELD) : inHand(c, lands, colors));
        }
        all.sort(Collections.reverseOrder());
        int v = 0;
        for (int i = 0; i < Math.min(all.size(), p.getMaxHandSize()); i++) {
            v += all.get(i);
        }
        for (Card c : Kept.cards(p)) {
            // a tap away from the hand
            v += Math.max(0, inHand(c, lands, colors) - Kept.LESS);
        }
        return v;
    }

    /** What a card is worth in hand: a land while there are few, a spell the more the sooner it can be cast. */
    private static int inHand(final Card c, final int lands, final byte colors) {
        // one its owner put away face down (Gustha's Scepter) goes by its face
        final forge.game.card.CardState face = c.isFaceDown() && !c.isInPlay() ? c.getState(forge.card.CardStateName.Original) : null;
        if (face == null ? c.isLand() : face.getType().isLand()) {
            return lands < 4 ? 30 : lands < 6 ? 20 : 6;
        }
        final forge.card.mana.ManaCost cost0 = face == null ? c.getManaCost() : face.getManaCost();
        if (!cost0.canBePaidWithAvailable(colors)) {
            return DEAD; // nothing the player owns will ever make its color
        }
        final int cmc = face == null ? c.getCMC() : cost0.getCMC();
        if (cmc >= 9) {
            // hardly ever cast: a land more or less doesn't make it a better card
            return cmc <= lands ? 73 : 20;
        }
        final int cost = Math.min(cmc, 6);
        final int wait = cmc - lands;
        return wait <= 0 ? 25 + 8 * cost : wait == 1 ? 25 + 6 * cost : wait <= 3 ? 25 + 3 * cost : 20;
    }

    /** It still pays for what costs a card, and hides what the bot has. */
    private static final int DEAD = 14;

    /**
     * The colors the bot's lands can make, those in its hand and library too, and what else it has in play: a card of
     * another color is dead in its hand. Of the opponent's it can't know that: the lands may be in the library.
     */
    private static byte colors(final Player p) {
        int made = 0;
        for (ZoneType z : List.of(ZoneType.Battlefield, ZoneType.Hand, ZoneType.Library)) {
            for (Card c : p.getCardsIn(z)) {
                if (z != ZoneType.Battlefield && !c.isLand()) {
                    continue;
                }
                made |= makes(c);
                if (made == forge.card.MagicColor.ALL_COLORS) {
                    return (byte) made;
                }
            }
        }
        return (byte) made;
    }

    /** The colors a card's own mana abilities make. */
    static byte makes(final Card c) {
        int made = 0;
        for (SpellAbility m : c.getManaAbilities()) {
            for (forge.game.spellability.AbilityManaPart part : m.getAllManaParts()) {
                final String makes = part.mana(m);
                for (int i = 0; i < 5; i++) {
                    made |= makes.contains("Any") || makes.contains("Chosen") || makes.contains("Combo")
                            || makes.indexOf("WUBRG".charAt(i)) >= 0 ? forge.card.MagicColor.WUBRG[i] : 0;
                }
            }
        }
        return (byte) made;
    }

    /** What the next card drawn is worth, on average. */
    private static int draws(final Player p, final boolean own) {
        final Collection<Card> library = new ArrayList<>();
        p.getCardsIn(ZoneType.Library).forEach(library::add);
        if (library.isEmpty()) {
            return 0;
        }
        final int lands = lands(p);
        final byte colors = own ? colors(p) : forge.card.MagicColor.ALL_COLORS;
        int sum = 0;
        for (Card c : library) {
            sum += inHand(c, lands, colors);
        }
        return sum / library.size();
    }

    // playing the copy on --------------------------------------------------------------------------------------------

    /** The active player's casts (and land) in its main phase of the copy, as its heuristics choose them. */
    private static void cast(final Game g, final Player p, final Runnable step) {
        if (!(p.getController() instanceof PlayerControllerAi pc)) {
            return;
        }
        final SpellAbility first = FollowUp.next(p);
        if (first != null) {
            pc.playChosenSpellAbility(first);
            step.run();
        }
        for (int i = first == null ? 0 : 1; i < PLAYS && !g.isGameOver() && p.isInGame(); i++) {
            final List<SpellAbility> next = pc.chooseSpellAbilityToPlay();
            if (next == null || next.isEmpty()) {
                return;
            }
            i -= next.get(0).isLandAbility() ? 1 : 0;
            pc.playChosenSpellAbility(next.get(0));
            step.run();
        }
    }

    /** At the end of the bot's turn the opponent uses what it has left untapped, a Rod of Ruin: as its heuristics choose. */
    private static void theirs(final Game g, final Player me, final Player opp) {
        if (g.getPhaseHandler().getPhase() != PhaseType.END_OF_TURN || !g.getPhaseHandler().isPlayerTurn(me) || g.isGameOver()
                || !opp.isInGame() || !(opp.getController() instanceof PlayerControllerAi pc)) {
            return;
        }
        boolean any = false;
        for (Card c : opp.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility sa : c.getNonManaAbilities()) {
                any |= !c.isTapped() && !c.isLand() && sa.isActivatedAbility() && sa.getPayCosts() != null && sa.getPayCosts().hasTapCost();
            }
        }
        if (!any) {
            return;
        }
        final List<SpellAbility> next = pc.chooseSpellAbilityToPlay();
        if (next != null && !next.isEmpty() && next.get(0).isActivatedAbility() && next.get(0).getHostCard().isInPlay()) {
            pc.playChosenSpellAbility(next.get(0));
            GameSimulator.resolveStack(g, me);
        }
    }

    /** Once the blocks are known, a player regenerates its creatures that would die in this combat, as in the game. */
    private static void regenerate(final Game g, final Player p, final Player other) {
        if (g.getPhaseHandler().getPhase() != PhaseType.COMBAT_DECLARE_BLOCKERS || g.isGameOver() || !p.isInGame()
                || g.getCombat() == null || !(p.getController() instanceof PlayerControllerAi pc)) {
            return;
        }
        for (int i = 0; i < 3; i++) {
            boolean any = false;
            for (Card c : p.getCreaturesInPlay()) {
                if (!g.getCombat().isAttacking(c) && !g.getCombat().isBlocking(c)
                        || !forge.ai.ComputerUtilCombat.combatantWouldBeDestroyed(p, c, g.getCombat())) {
                    continue;
                }
                for (SpellAbility sa : c.getNonManaAbilities()) {
                    any |= sa.getApi() == ApiType.Regenerate && sa.isActivatedAbility();
                }
            }
            final List<SpellAbility> next = any ? pc.chooseSpellAbilityToPlay() : null;
            if (next == null || next.isEmpty() || next.get(0).getApi() != ApiType.Regenerate) {
                return;
            }
            pc.playChosenSpellAbility(next.get(0));
            GameSimulator.resolveStack(g, other);
        }
    }

    private static String key(final Card c, final SpellAbility sa) {
        return c.getId() + ":" + sa.getDescription();
    }

    /** The ability of the card just played, and its targets, that the look ahead chose to use right after, or null. */
    private static Object[] wanted(final Player me, final Card c) {
        final Map<String, Object[]> could = new LinkedHashMap<>();
        for (SpellAbility sa : c.getNonManaAbilities()) {
            sa.setActivatingPlayer(me);
            if (sa.isActivatedAbility() && could.size() < 3 && sa.canPlay() && SimFallback.payable(sa, me)) {
                for (Aim.Targets t : Aim.all(sa, me, 2)) {
                    could.put("use" + could.size(), new Object[] {sa, t});
                }
            }
        }
        final String code = could.isEmpty() ? null : Choices.askFocus(me, "use", "none", () -> new ArrayList<>(could.keySet()));
        return code == null ? null : could.get(code);
    }

    /** The same in the real game, ready to play. */
    static SpellAbility planned(final Player me) {
        final Card c = Choices.after(me) ? Choices.focus(me) : null;
        final Object[] pick = c == null || !c.isInPlay() || c.getController() != me ? null : wanted(me, c);
        return pick != null && Aim.set((SpellAbility) pick[0], (Aim.Targets) pick[1]) ? (SpellAbility) pick[0] : null;
    }

    /**
     * What the card is for, when that is an ability it has or gives (Burden of Guilt, Banishing Knack, Sacred Mesa):
     * at the moments a player would, the copy tries each such ability and uses the one that helps most.
     */
    private final class Use {
        private final Game g;
        private final Player me;
        private final int focus;
        private final int turn;
        private final PhaseType hold;
        private int uses = USES;
        private int trials = TRIALS;
        private boolean busy;
        /** The given ability the play uses (a shot from Brawl), or null: the other creatures' shots go with it. */
        private final String shot;
        /** Whether the look has asked what an ability is good for that does nothing by itself. */
        private boolean wanted;

        Use(final Game g, final Player me, final int focus, final PhaseType hold, final SpellAbility play) {
            this.shot = play != null && CarefulPlay.gives(play.getHostCard(), play) ? play.getDescription() : null;
            this.turn = g.getPhaseHandler().getTurn();
            this.hold = hold;
            this.g = g;
            this.me = me;
            this.focus = focus;
        }

        void now(final Player opp) {
            final PhaseType phase = g.getPhaseHandler().getPhase();
            final boolean mine = g.getPhaseHandler().isPlayerTurn(me);
            if (busy || g.isGameOver() || !me.isInGame() || !g.getStack().isEmpty() || !(mine
                    ? phase == PhaseType.MAIN1 || phase == PhaseType.MAIN2 || phase == PhaseType.COMBAT_DECLARE_BLOCKERS
                    : phase == PhaseType.UPKEEP || phase == PhaseType.COMBAT_BEGIN || phase == PhaseType.COMBAT_DECLARE_ATTACKERS
                    || phase == PhaseType.COMBAT_DECLARE_BLOCKERS || phase == PhaseType.END_OF_TURN)) {
                return;
            }
            busy = true;
            try {
                for (int i = 0; i < 6 && uses > 0 && trials > 0 && !g.isGameOver() && once(opp); i++) {
                    uses--;
                }
            } finally {
                busy = false;
            }
        }

        /** Whether something happens to the card, or because of it, at the bot's end step. */
        private static boolean atEnd(final Card c) {
            for (Trigger t : c.getTriggers()) {
                if (t.getMode() == TriggerType.Phase && t.getParamOrDefault("Phase", "").contains("End of Turn")) {
                    return true;
                }
            }
            return false;
        }

        /** Whether using the ability sacrifices the card it is on. */
        private static boolean sacrificed(final SpellAbility sa) {
            return sa.getPayCosts() != null && sa.getPayCosts().getCostParts().stream()
                    .anyMatch(p -> p instanceof forge.game.cost.CostSacrifice && p.payCostFromSource());
        }

        /** With the opponent's spell still on the stack: what the play just made possible, if it helps. */
        void answer(final Player opp) {
            busy = true;
            try {
                for (int i = 0; i < 4 && uses > 0 && trials > 0 && !g.isGameOver() && !g.getStack().isEmpty()
                        && opp.equals(g.getStack().peekAbility().getActivatingPlayer()) && once(opp); i++) {
                    uses--;
                }
            } finally {
                busy = false;
            }
        }

        /** An ability, and the X to pay for it. */
        private record Pay(SpellAbility sa, Integer x) { }

        /** Those with an X with the most the bot can pay, and a little less (Whetwheel: the last cards of a library). */
        private List<Pay> pays(final List<SpellAbility> of) {
            final List<Pay> out = new ArrayList<>();
            for (SpellAbility sa : of) {
                sa.setActivatingPlayer(me);
                final List<Integer> all = CarefulPlay.xs(sa, me);
                all.subList(0, Math.min(3, all.size())).forEach(x -> out.add(new Pay(sa, x)));
            }
            return out;
        }

        private boolean once(final Player opp) {
            final boolean answer = !g.getStack().isEmpty();
            final Map<Integer, Integer> bases = new HashMap<>();
            SpellAbility best = null;
            Aim.Targets aim = null;
            Integer bestX = null;
            int times = 1;
            List<SpellAbility> team = List.of();
            int bestGain = 2;
            Map<String, String> replies = Map.of();
            final PhaseType phase = g.getPhaseHandler().getPhase();
            final boolean held = hold != null && g.getPhaseHandler().getTurn() == turn && g.getPhaseHandler().getPhase() == hold;
            final List<SpellAbility> all = candidates(held);
            for (Pay pay : pays(all)) {
                final SpellAbility sa = pay.sa();
                sa.setXManaCostPaid(pay.x());
                if (phase == PhaseType.UPKEEP && !answer && !CarefulPlay.locks(sa) || !answer && CarefulPlay.endsTooSoon(sa, phase)
                        || !answer && phase == PhaseType.MAIN1 && drawsForMana(sa) || !sa.canPlay() || !SimFallback.payable(sa, me)) {
                    continue;
                }
                final Card c = sa.getHostCard();
                // a careful permanent that is sacrificed for its ability costs what it does as the bot weighs it
                // (Rumbling Crescendo), not its price as a permanent that stays
                final Card priced = c.isInPlay() && (c.getId() == focus || FreedCards.careful(c)) && !c.isCreature() && sacrificed(sa) ? c : null;
                for (Aim.Targets t : Aim.all(sa, me, 8)) {
                    if (trials-- <= 0 || late()) {
                        return false;
                    }
                    if (!Aim.set(sa, t)) {
                        continue;
                    }
                    // what ends the turn saves the bot from what its end step would do
                    final boolean ends = CarefulPlay.endsTurn(sa);
                    // or for what the end step does to the card itself (Voodoo Doll is destroyed if it is untapped then)
                    final boolean last = phase == PhaseType.MAIN2 && (c.getId() == focus || FreedCards.careful(c)) && atEnd(c);
                    final int base = bases.computeIfAbsent(ends || last ? -2 : priced == null ? -1 : c.getId(),
                            k -> ends || last ? SimFallback.playToEnd(g, me) : SimFallback.playOut(g, me, null, priced, true));
                    if (base == Integer.MIN_VALUE) {
                        return false;
                    }
                    final List<Choices.Question> asked = new ArrayList<>();
                    int score = last ? SimFallback.playToEnd(g, me, sa) : SimFallback.playOut(g, me, sa, priced, true, Map.of(), asked);
                    // what the ability asks as it resolves, answered otherwise: which card Grinning Totem finds
                    Map<String, String> with = Map.of();
                    int tries = REPLIES;
                    for (Choices.Question q : asked.subList(0, Math.min(2, asked.size()))) {
                        Map<String, String> better = with;
                        for (String option : q.options()) {
                            if (score == Integer.MIN_VALUE || tries-- <= 0 || trials-- <= 0 || late()) {
                                break;
                            }
                            final Map<String, String> other = new HashMap<>(with);
                            other.put(q.key(), option);
                            final int s = SimFallback.playOut(g, me, sa, priced, true, other, null);
                            if (s > score) {
                                score = s;
                                better = other;
                            }
                        }
                        with = better;
                    }
                    if (score != Integer.MIN_VALUE && score - base > bestGain) {
                        bestGain = score - base;
                        best = sa;
                        aim = t;
                        times = 1;
                        bestX = pay.x();
                        team = List.of();
                        replies = with;
                    } else if (score != Integer.MIN_VALUE && again(sa) && best == null) {
                        // once is not enough: a blocker that lives, or an attacker that kills, only after a few pumps
                        final int most = SimFallback.playOut(g, me, sa, priced, true, AGAIN);
                        trials--;
                        for (int n = 2; most > base + 2 && n <= AGAIN; n++) {
                            final int some = n == AGAIN ? most : SimFallback.playOut(g, me, sa, priced, true, n);
                            if (some >= most) {
                                bestGain = some - base;
                                best = sa;
                                aim = t;
                                times = n;
                                bestX = pay.x();
                                break;
                            }
                        }
                    } else if (score != Integer.MIN_VALUE && best == null && sa.getApi() == ApiType.DealDamage) {
                        // one shot doesn't kill it: two or three do
                        final List<SpellAbility> mates = mates(sa, t, all);
                        for (int n = 1; n <= mates.size() && best == null; n++) {
                            trials--;
                            final int some = SimFallback.playOut(g, me, sa, priced, true, mates.subList(0, n));
                            if (some > base + 2) {
                                bestGain = some - base;
                                best = sa;
                                aim = t;
                                team = new ArrayList<>(mates.subList(0, n));
                            }
                        }
                        mates.forEach(Aim::clear);
                    }
                }
                sa.setXManaCostPaid(null);
                Aim.clear(sa);
            }
            if (best == null && !answer && phase == PhaseType.MAIN1 && g.getPhaseHandler().isPlayerTurn(me) && !wanted) {
                // nothing it does shows this turn; what it leads to may (the opponent handed the Jinxed Ring, then its
                // creature killed): a question to try both ways
                wanted = true;
                final Card c = candidates(held).stream().map(SpellAbility::getHostCard).filter(h -> h.getId() == focus).findFirst().orElse(null);
                final Object[] pick = c == null ? null : wanted(me, c);
                if (pick != null) {
                    best = (SpellAbility) pick[0];
                    aim = (Aim.Targets) pick[1];
                }
            }
            if (best != null && bestX != null) {
                best.setXManaCostPaid(bestX);
            }
            if (best == null || !Aim.set(best, aim)) {
                return false;
            }
            boolean done = false;
            Choices.hint(me, times == 1 ? replies : Map.of());
            for (int n = 0; n < times && (n == 0 || best.canPlay() && Aim.set(best, aim)); n++) {
                if (!ComputerUtil.handlePlayingSpellAbility(me, best, null)) {
                    break;
                }
                done = true;
                if (answer) {
                    GameSimulator.resolveOwnTop(g, me, opp);
                } else {
                    GameSimulator.resolveStack(g, opp);
                }
            }
            Choices.hint(me, Map.of());
            for (SpellAbility mate : team) {
                if (done && mate.canPlay() && Aim.set(mate, aim) && ComputerUtil.handlePlayingSpellAbility(me, mate, null)) {
                    GameSimulator.resolveStack(g, opp);
                }
            }
            return done;
        }

        /** The same ability on up to two other creatures, aimed at the same thing. */
        private List<SpellAbility> mates(final SpellAbility sa, final Aim.Targets t, final List<SpellAbility> all) {
            final List<SpellAbility> out = new ArrayList<>();
            for (SpellAbility o : all) {
                if (o.getHostCard() != sa.getHostCard() && o.getApi() == sa.getApi() && out.size() < 2) {
                    o.setActivatingPlayer(me);
                    if (o.canPlay() && SimFallback.payable(o, me) && Aim.set(o, t)) {
                        out.add(o);
                    }
                }
            }
            return out;
        }

        /** The abilities to try now: the card's own, what it gave others, and what it lets the bot cast from a graveyard. */
        private List<SpellAbility> candidates(final boolean held) {
            final List<SpellAbility> out = new ArrayList<>();
            for (Card c : new ArrayList<>(me.getCardsIn(ZoneType.Battlefield))) {
                if (c.getId() == never) {
                    continue;
                }
                final boolean own = c.getId() == focus || FreedCards.careful(c);
                if (own && c.isFaceDown()) {
                    for (SpellAbility sa : c.getState(forge.card.CardStateName.Original).getNonManaAbilities()) {
                        if (sa.isTurnFaceUp() && !(held && abilities.contains(key(c, sa)))) {
                            out.add(sa);
                        }
                    }
                }
                for (SpellAbility sa : c.getNonManaAbilities()) {
                    if (sa.isActivatedAbility() && !(abilities.contains(key(c, sa)) && (!own && !CarefulPlay.gives(c, sa) || held && c.getId() != focus
                            && !sa.getDescription().equals(shot)))) {
                        out.add(sa);
                    }
                }
            }
            if (FollowUp.when(me) && !(held && CarefulPlay.played(ai))) {
                for (SpellAbility sa : FollowUp.elsewhere(me)) {
                    if (!abilities.contains(key(sa.getHostCard(), sa)) && !FreedCards.careful(sa.getHostCard())) {
                        out.add(sa);
                    }
                }
            }
            return out;
        }

        /** Mana spent on another card before the ones in hand are cast (Infernal Tribute): it is for what is left over. */
        private boolean drawsForMana(final SpellAbility sa) {
            if (sa.getApi() != ApiType.Draw || sa.getPayCosts() == null || !sa.getPayCosts().hasManaCost()
                    || sa.getPayCosts().getTotalMana().isZero()) {
                return false;
            }
            for (Card c : me.getCardsIn(ZoneType.Hand)) {
                if (!c.isLand() && !FreedCards.careful(c) && c.getCMC() <= lands(me)) {
                    return true;
                }
            }
            return false;
        }

        /** An ability that costs mana alone and can be used over and over. */
        private boolean again(final SpellAbility sa) {
            return sa.isActivatedAbility() && sa.getPayCosts() != null && sa.getPayCosts().hasOnlySpecificCostType(
                    forge.game.cost.CostPartMana.class) && sa.getPayCosts().getTotalMana().getCMC() > 0;
        }
    }
}
