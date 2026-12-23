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
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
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

    /** The name of a card whose first deals are written out move by move. */
    private static final String TRACE = System.getProperty("planes.ai.looktrace", "");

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

    /** How a copy ended: the bot's score, and what the card asked on the way. */
    private record Outcome(int value, List<Choices.Question> asked) { }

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
        if (gain(sa, DEALS, null) < bar(sa)) {
            return false;
        }
        plan(sa.getHostCard());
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

    /** What the play gains in the first deal, answered as Forge would. */
    int first(final SpellAbility sa) {
        answers = Map.of();
        return one(sa, 0, answers, false);
    }

    /** What the play gains over not making it, on average, with the best answers found; Integer.MIN_VALUE if a copy can't make it. */
    int gain(final SpellAbility sa, final int deals, final Integer first) {
        answers = Map.of();
        int g = first != null ? first : one(sa, 0, answers, false);
        g = Math.max(g, explore(sa, g));
        // a play that does harm in the first deal is not looked at in the others
        if (g == Integer.MIN_VALUE || g < -HARM) {
            return g;
        }
        long sum = g;
        int low = g;
        int high = g;
        int n = 1;
        final int bar = bar(sa);
        for (int i = 1; i < (high - low > 400 ? MORE_DEALS : deals); i++) {
            // two deals that say no are enough; and out of time, what the deals so far say goes
            if (i > 1 && high < bar && sum / n < bar / 2 || late()) {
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
        }
        final int avg = (int) (sum / n);
        if (DEBUG) {
            System.out.println("[look] " + name(sa) + " gains " + avg + " over " + n + (answers.isEmpty() ? "" : " with " + answers)
                    + " after " + (System.nanoTime() - start) / 1_000_000 + " ms");
        }
        return avg;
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
        Map<String, String> chosen = new HashMap<>();
        final Set<Map<String, String>> tried = new HashSet<>();
        final List<Map<String, String>> sides = new ArrayList<>();
        final List<Outcome> ends = new ArrayList<>();
        // every other answer to every question, the best of them kept, and again from there
        for (int round = 0; round < 6 && left > 0; round++) {
            Map<String, String> bestHere = null;
            Outcome bestEnd = null;
            int questions = 0;
            for (Choices.Question next : now.asked) {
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
                    } else if (g != Integer.MIN_VALUE && sides.size() < 4 && open(last, keys(now)) != null) {
                        // no better by itself, but it leads to a question the card hadn't asked: a target for the
                        // trigger, then whether to do it at all
                        sides.add(with);
                        ends.add(last);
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
            final Set<String> asked = keys(now);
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
                        ends.set(i, last);
                        sides.set(i, with);
                    }
                }
            }
        }
        answers = chosen;
        return best;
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
        final boolean end = ph.getPhase() == (ph.isPlayerTurn(ai) ? PhaseType.MAIN2 : PhaseType.END_OF_TURN);
        // one that can still be used in the opponent's turn waits for it, unless that is worse already
        final int least = ph.isPlayerTurn(ai) && !slow(sa) ? 1 : 0;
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
            final int use = last.value;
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
            sum += difference(use, none.value);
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
        final String key = i + (sa != null && deep(sa.getHostCard()) ? "deep" : "");
        Outcome base = without.get(key);
        if (base == null) {
            base = value(null, sa == null ? null : sa.getHostCard(), i, Map.of(), false, null);
            if (base == null) {
                return Integer.MIN_VALUE;
            }
            without.put(key, base);
        }
        last = value(sa, sa == null ? null : sa.getHostCard(), i, with, second, null);
        return last == null ? Integer.MIN_VALUE : difference(last.value, base.value);
    }

    private static int difference(final int with, final int without) {
        final int d = with - without;
        if (d > GAME && with > GAME) {
            // of two ways to win, the one that wins sooner
            return Math.max(GAME / 2, with - GAME);
        }
        return Math.abs(with) >= GAME || Math.abs(without) >= GAME ? Math.max(-GAME, Math.min(GAME, d))
                : Math.max(-BOARD, Math.min(BOARD, d));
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
        return c.hasKeyword(Keyword.CUMULATIVE_UPKEEP) || c.hasKeyword(Keyword.ECHO) || c.hasKeyword(Keyword.FADING)
                || c.hasKeyword(Keyword.VANISHING);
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
            Integer all = null;
            for (int w = 0; w < ways.size(); w++) {
                final Outcome o = look.value(null, focus, deal, Map.of(), false, ways.get(w));
                if (o == null) {
                    return picked;
                }
                all = all == null ? o.value : all;
                sum[w] += difference(o.value, all);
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
            final Use use = new Use(g, me, sa == null ? -1 : sa.getHostCard().getId(), attack == null && !rewind ? ph.getPhase() : null);
            final Runnable step = () -> {
                if (g.isGameOver() || !me.isInGame()) {
                    return;
                }
                // the same luck in every step, whatever the play used up of it
                MyRandom.setRandom(new Random((seed * 1_000L + ph.getTurn()) * 31L + ph.getPhase().ordinal()));
                GameSimulator.resolveStack(g, opp);
                use.now(opp);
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
            if (sa != null && !second && CarefulPlay.floats(sa)) {
                CarefulPlay.tapLands(me);
            }
            if (sa != null && !second && !sim.applySpellAbility(sa)) {
                return null;
            }
            step.run();
            // the rest of this turn, the opponent's, and the bot's own next one (two for a card whose cost comes late)
            int own = deep(what) ? 2 : 1;
            for (int i = 0; i < 7 && !g.isGameOver() && me.isInGame(); i++) {
                final Player active = ph.getPlayerTurn();
                final boolean last = i > 0 && active == me && --own == 0;
                if (ph.getPhase().isBefore(PhaseType.MAIN1)) {
                    ph.devAdvanceToPhase(PhaseType.MAIN1, step);
                    step.run();
                }
                if (ph.getPhase() == PhaseType.MAIN1) {
                    cast(g, active, step);
                }
                if (ph.getPhase().isBefore(PhaseType.MAIN2) && !g.isGameOver()) {
                    ph.devAdvanceToPhase(PhaseType.MAIN2, step);
                    step.run();
                }
                if (ph.getPhase() == PhaseType.MAIN2) {
                    if (i == 0 && second && sa != null && !g.isGameOver() && CarefulPlay.floats(sa)) {
                        CarefulPlay.tapLands(me);
                    }
                    if (i == 0 && second && sa != null && !g.isGameOver() && !sim.applySpellAbility(sa)) {
                        return null;
                    }
                    cast(g, active, step);
                }
                if (g.isGameOver()) {
                    break;
                }
                if (last) {
                    ph.devAdvanceToPhase(PhaseType.END_OF_TURN, step);
                    step.run();
                    break;
                }
                if (!ph.devAdvanceThroughTurnEnd(PhaseType.MAIN1, step)) {
                    break;
                }
                step.run();
            }
            if (g.isGameOver() || !me.isInGame()) {
                // the sooner a win the better, the later a loss
                final int turns = SOON * (ph.getTurn() - turn);
                return new Outcome(me.hasWon() ? GAME * 2 - turns : me.hasLost() ? -GAME * 2 + turns : 0, asked.asked);
            }
            return new Outcome(Math.max(-GAME + 1, Math.min(GAME - 1, score(g, me, what))), asked.asked);
        } catch (RuntimeException ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return null;
        } finally {
            if (copy != null) {
                if (!TRACE.isEmpty() && deal == 0 && (sa == null || sa.getHostCard().getName().contains(TRACE))) {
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
        int v = hand(me, focus) + 2 * me.getLife() + life(me.getLife(), 11, 6) + 3 * draws(me) + mana(me, LAND)
                - Math.max(0, LIBRARY - me.getCardsIn(ZoneType.Library).size()) * 90;
        for (Player o : me.getOpponents()) {
            if (!o.isInGame()) {
                continue;
            }
            v -= hand(o, null) * 4 / 5 + 2 * o.getLife() + life(o.getLife(), 9, 5) + 2 * draws(o) + mana(o, THEIR_LAND)
                    + 15 * o.getPoisonCounters()
                    - Math.max(0, 4 - o.getCardsIn(ZoneType.Library).size()) * 60 - 30 * o.getPoisonCounters();
        }
        for (Card c : g.getCardsIncludePhasingIn(ZoneType.Battlefield)) {
            if (c.isPhasedOut() && c.isWontPhaseInNormal()) {
                continue;
            }
            v += (c.getController().isOpponentOf(me) ? -1 : 1) * permanent(c, focus);
        }
        if (!TRACE.isEmpty()) {
            System.out.println("[score] " + v + " = hand " + hand(me, focus) + ", life " + (2 * me.getLife() + life(me.getLife(), 11, 6)) + ", draws "
                    + 3 * draws(me) + ", mana " + mana(me, LAND) + "; theirs: " + me.getOpponents().stream().map(o -> "hand " + hand(o, null) * 4 / 5
                    + ", life " + (2 * o.getLife() + life(o.getLife(), 9, 5)) + ", draws " + 2 * draws(o) + ", mana " + mana(o, THEIR_LAND)).toList()
                    + "; board " + g.getCardsIncludePhasingIn(ZoneType.Battlefield).stream().filter(c -> permanent(c, focus) != 0)
                    .map(c -> c + "=" + (c.getController().isOpponentOf(me) ? -1 : 1) * permanent(c, focus)).toList());
        }
        return v;
    }

    /** Forge's price for being a creature at all, eighty points, is too much for a 1/1. */
    private static final int BODY = 40;

    private static int permanent(final Card c, final Card focus) {
        if (c.isCreature()) {
            final int v = ComputerUtilCard.evaluateCreature(c);
            return ComputerUtilCard.isUselessCreature(c.getController(), c) ? Math.max(0, Math.min(v - BODY, v / 4)) : v - BODY;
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
            return 0; // its worth shows in what it is on
        }
        if (c.isPlaneswalker()) {
            return 50 + 30 * c.getCMC() + 5 * c.getCurrentLoyalty();
        }
        // the card being weighed is worth what it did
        return focus != null && c.getId() == focus.getId() ? 30 : 50 + 30 * c.getCMC();
    }

    /** What a player's mana is worth: each source less than the one before, and a colour its cards ask for. */
    private static int mana(final Player p, final int[] each) {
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
                asked |= c.isLand() ? 0 : c.getManaCost().getColorProfile();
            }
        }
        int v = 25 * Integer.bitCount(asked & made & 31);
        for (int i = 0; i < n; i++) {
            v += i < each.length ? each[i] : 8;
        }
        return v;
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

    private static int hand(final Player p, final Card focus) {
        final List<Integer> all = new ArrayList<>();
        final int lands = lands(p);
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            // the card being weighed waits for its moment: what it costs to cast doesn't make it worth more
            all.add(focus != null && c.getId() == focus.getId() ? HELD : inHand(c, lands));
        }
        all.sort(Collections.reverseOrder());
        int v = 0;
        for (int i = 0; i < Math.min(all.size(), p.getMaxHandSize()); i++) {
            v += all.get(i);
        }
        return v;
    }

    /** What a card is worth in hand: a land while there are few, a spell the more the sooner it can be cast. */
    private static int inHand(final Card c, final int lands) {
        if (c.isLand()) {
            return lands < 4 ? 30 : lands < 6 ? 20 : 6;
        }
        final int cost = Math.min(c.getCMC(), 6);
        final int wait = c.getCMC() - lands;
        return wait <= 0 ? 25 + 8 * cost : wait == 1 ? 25 + 6 * cost : wait <= 3 ? 25 + 3 * cost : c.getCMC() < 9 ? 20 : 10;
    }

    /** What the next card drawn is worth, on average. */
    private static int draws(final Player p) {
        final Collection<Card> library = new ArrayList<>();
        p.getCardsIn(ZoneType.Library).forEach(library::add);
        if (library.isEmpty()) {
            return 0;
        }
        final int lands = lands(p);
        int sum = 0;
        for (Card c : library) {
            sum += inHand(c, lands);
        }
        return sum / library.size();
    }

    // playing the copy on --------------------------------------------------------------------------------------------

    /** The active player's casts (and land) in its main phase of the copy, as its heuristics choose them. */
    private static void cast(final Game g, final Player p, final Runnable step) {
        if (!(p.getController() instanceof PlayerControllerAi pc)) {
            return;
        }
        for (int i = 0; i < PLAYS && !g.isGameOver() && p.isInGame(); i++) {
            final List<SpellAbility> next = pc.chooseSpellAbilityToPlay();
            if (next == null || next.isEmpty()) {
                return;
            }
            i -= next.get(0).isLandAbility() ? 1 : 0;
            pc.playChosenSpellAbility(next.get(0));
            step.run();
        }
    }

    private static String key(final Card c, final SpellAbility sa) {
        return c.getId() + ":" + sa.getDescription();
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

        Use(final Game g, final Player me, final int focus, final PhaseType hold) {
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

        private boolean once(final Player opp) {
            Integer base = null;
            SpellAbility best = null;
            Aim.Targets aim = null;
            int bestScore = 0;
            final PhaseType phase = g.getPhaseHandler().getPhase();
            final boolean held = hold != null && g.getPhaseHandler().getTurn() == turn && g.getPhaseHandler().getPhase() == hold;
            for (Card c : new ArrayList<>(me.getCardsIn(ZoneType.Battlefield))) {
                if (c.getId() == never) {
                    continue;
                }
                final boolean own = c.getId() == focus || FreedCards.careful(c);
                for (SpellAbility sa : c.getNonManaAbilities()) {
                    if (!sa.isActivatedAbility() || abilities.contains(key(c, sa)) && (!own || held && c.getId() != focus)) {
                        continue;
                    }
                    sa.setActivatingPlayer(me);
                    if (phase == PhaseType.UPKEEP && !CarefulPlay.locks(sa) || !sa.canPlay() || !SimFallback.payable(sa, me)) {
                        continue;
                    }
                    for (Aim.Targets t : Aim.all(sa, me, 8)) {
                        if (trials-- <= 0 || late()) {
                            return false;
                        }
                        if (!Aim.set(sa, t)) {
                            continue;
                        }
                        if (base == null) {
                            base = SimFallback.playOut(g, me, null, null, true);
                            if (base == Integer.MIN_VALUE) {
                                return false;
                            }
                            bestScore = base;
                        }
                        final int score = SimFallback.playOut(g, me, sa, null, true);
                        if (score > bestScore + (best == null ? 2 : 0)) {
                            bestScore = score;
                            best = sa;
                            aim = t;
                        }
                    }
                    Aim.clear(sa);
                }
            }
            if (best == null || !Aim.set(best, aim)) {
                return false;
            }
            final boolean done = ComputerUtil.handlePlayingSpellAbility(me, best, null);
            GameSimulator.resolveStack(g, opp);
            return done;
        }
    }
}
