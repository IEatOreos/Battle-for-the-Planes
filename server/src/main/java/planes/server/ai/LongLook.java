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
import forge.ai.ComputerUtilMana;
import forge.ai.ComputerUtilCard;
import forge.ai.PlayerControllerAi;
import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.ai.simulation.HiddenInfoShuffler;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CounterEnumType;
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
import forge.util.AITimeoutTracker;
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
    /** How many times the card's abilities are used in one copy, and how many are tried out for it. */
    private static final int USES = 12;
    private static final int TRIALS = 60;
    /** How many other answers to what one use of an ability asks are tried in a copy. */
    private static final int REPLIES = 8;
    /** How often one ability is used at once, where using it a single time does nothing. */
    private static final int AGAIN = 6;
    /** How much of a decision's time a copy may be under way before it is given up. */
    private static final double OVER = 1.25;
    /** How many other answers are played out for one play. */
    private static final int ANSWERS = 45;

    /** The copies being played out: their players play by the heuristics alone, and leave careful cards alone. */
    private static final Set<Game> LOOKING = Collections.synchronizedSet(Collections.newSetFromMap(new WeakHashMap<>()));

    /** The "turn" in which the cards of a library came there as a copy was dealt: one with another has been elsewhere since. */
    private static final int THERE = -7;

    /**
     * An opponent's library shuffled in a copy after the bot searched it: any order is as likely as another, so the cards
     * that were in it when the copy was dealt keep the order they had, and only the new ones go in anywhere. The copy without
     * the play draws the same cards then, and what is compared is the play and not the luck of two shuffles (Head Games).
     */
    private static forge.game.card.CardCollectionView asDealt(final Map<Integer, Integer> dealt,
                                                              final forge.game.card.CardCollectionView shuffled) {
        final List<Card> old = new ArrayList<>();
        final List<Card> all = new ArrayList<>();
        shuffled.forEach(all::add);
        for (Card c : all) {
            if (dealt.containsKey(c.getId()) && c.getTurnInZone() == THERE) {
                old.add(c);
            }
        }
        old.sort(java.util.Comparator.comparingInt(c -> dealt.get(c.getId())));
        final List<Card> out = new ArrayList<>(old);
        final Set<Card> kept = new HashSet<>(old);
        for (int i = 0; i < all.size(); i++) {
            if (!kept.contains(all.get(i))) {
                out.add(i * (out.size() + 1) / all.size(), all.get(i));
            }
        }
        return new forge.game.card.CardCollection(out);
    }

    /** Whether the play ends with a search of the library of somebody else, who shuffles it. */
    private static boolean searchesTheirs(final SpellAbility sa) {
        boolean out = false;
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.ChangeZone && "Library".equals(s.getParam("Origin"))) {
                if ("Library".equals(s.getParam("Destination"))) {
                    return false;
                }
                out |= s.usesTargeting() || s.hasParam("DefinedPlayer");
            }
        }
        return out;
    }

    static boolean looking(final Game g) {
        return LOOKING.contains(g);
    }

    /** Attackers that stay home for the rest of a copy (by id): what the bot weighs an attack against. */
    private static final Map<Game, Set<Integer>> HOME = Collections.synchronizedMap(new WeakHashMap<>());

    static boolean home(final Card c) {
        if (cocooned(c)) {
            return true;
        }
        final Set<Integer> ids = HOME.get(c.getGame());
        return ids != null && ids.contains(c.getId());
    }

    /** Copies in which the attack being weighed is declared right now. */
    private static final Set<Game> GIVEN = Collections.synchronizedSet(Collections.newSetFromMap(new WeakHashMap<>()));

    /** Whether this attack destroys creatures left at home that are worth more than it does (Total War). */
    static boolean leavesBehind(final Player p, final forge.game.combat.Combat combat) {
        if (GIVEN.contains(p.getGame())) {
            return false;
        }
        int lost = 0;
        for (Card c : p.getGame().getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : FreedCards.careful(c) ? c.getTriggers() : List.<Trigger>of()) {
                final SpellAbility does = t.getMode() == forge.game.trigger.TriggerType.AttackersDeclared ? t.ensureAbility() : null;
                if (does == null || does.getApi() != ApiType.DestroyAll || !does.getParamOrDefault("ValidCards", "").contains("!attacking")) {
                    continue;
                }
                for (Card home : p.getCreaturesInPlay()) {
                    lost += home.isTapped() || combat.isAttacking(home) || !home.isValid(does.getParam("ValidCards").split(","), c.getController(), c, does)
                            ? 0 : ComputerUtilCard.evaluateCreature(home) - BODY;
                }
            }
        }
        int power = 0;
        for (Card c : combat.getAttackers()) {
            power += c.getNetCombatDamage();
        }
        return lost > 0 && power < p.getWeakestOpponent().getLife() && lost > 6 * power;
    }

    /** Whether its attack would cost its controller an aura that makes it grow at home (Primal Cocoon). */
    private static boolean cocooned(final Card c) {
        for (Card a : c.getAttachedCards()) {
            if (a.getController() != c.getController() || !a.isAura()) {
                continue;
            }
            boolean grows = false;
            boolean gone = false;
            for (Trigger t : a.getTriggers()) {
                final SpellAbility does = t.ensureAbility();
                grows |= does != null && t.getMode() == forge.game.trigger.TriggerType.Phase && does.getApi() == ApiType.PutCounter;
                gone |= does != null && t.getMode() == forge.game.trigger.TriggerType.Attacks && does.getApi() == ApiType.Sacrifice
                        && !does.hasParam("SacValid");
            }
            if (grows && gone) {
                return true;
            }
        }
        return false;
    }

    /** How a copy ended: the bot's score, its score as the opponent's next turn ended, and what the card asked on the way. */
    private record Outcome(int value, int way, List<Choices.Question> asked, int left, List<String> shots) { }

    private final Player ai;
    private final Map<String, Outcome> without = new HashMap<>();
    private final Set<String> abilities = new HashSet<>();
    private final long start = System.nanoTime();
    private final long limit;
    /** The answers the last play looked at did best with. */
    private Map<String, String> answers = Map.of();

    /** A look ahead from the bot's present position; one of these per decision, so doing nothing is played out once. */
    LongLook(final Player ai) {
        this.ai = ai;
        limit = Clock.limit(ai.getGame());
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

    /** A decision that has taken this long is made without looking any further, by what has been seen so far. */
    boolean late() {
        return late(1);
    }

    /** When the search for better answers has to end, as a share of the time: the other deals, and other ways, need some too. */
    private double until = 0.8;

    /** From here on the time left is for this many ways to play a card. */
    void share(final int ways) {
        final double gone = Math.min(1, (System.nanoTime() - start) / (double) limit);
        until = gone + (1 - gone) / ways * (ways == 1 ? 0.8 : 0.7);
    }

    /** Whether this share of the time is gone. */
    boolean late(final double share) {
        return System.nanoTime() - start > limit * share;
    }

    /** The moment that share of the time is gone, for AITimeoutTracker. */
    long deadline(final double share) {
        return start + (long) (limit * share);
    }

    static int bar(final SpellAbility sa) {
        if (sa.isActivatedAbility() && "Self".equals(sa.getParam("Defined")) && "Sacrifice".equals(sa.getParam("AtEOT"))) {
            return 2 * GAIN; // its last use: worth more than a point or two (Deathknell Kami)
        }
        // a careful land with an ordinary one beside it must do better than that (City of Traitors)
        return sa.isLandAbility() ? otherLand(sa) ? GAIN : 0 : sa.isSpell() ? GAIN + CARD * cardsDown(sa) : ABILITY_GAIN;
    }

    /** What a card more than the opponent loses has to bring in: a hand is worth more than the few turns of a copy show. */
    private static final int CARD = 80;

    /** Where each player gives up cards from hand: how many more they are for the bot (Mind Swords, two for the opponent's last one). */
    private static int cardsDown(final SpellAbility sa) {
        if (sa.getApi() != ApiType.ChangeZone || !"Player".equals(sa.getParam("DefinedPlayer")) || !"Hand".equals(sa.getParam("Origin"))
                || "Battlefield".equals(sa.getParam("Destination")) || !sa.hasParam("Mandatory") || sa.getActivatingPlayer() == null) {
            return 0;
        }
        final int each = AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParamOrDefault("ChangeNum", "1"), sa);
        final Player me = sa.getActivatingPlayer();
        final List<Card> hand = me.getCardsIn(ZoneType.Hand).stream().filter(c -> c != sa.getHostCard()).toList();
        // the lands it has no more use for go first
        final int spare = me.getLandsInPlay().size() >= 6 ? (int) hand.stream().filter(Card::isLand).count() : 0;
        final int mine = Math.max(0, Math.min(each, hand.size()) - spare);
        final int theirs = me.getOpponents().stream().mapToInt(o -> Math.min(each, o.getCardsIn(ZoneType.Hand).size())).max().orElse(0);
        return Math.max(0, mine - theirs);
    }

    private static boolean otherLand(final SpellAbility sa) {
        final Player p = sa.getHostCard().getController();
        return p != null && p.getCardsIn(ZoneType.Hand).anyMatch(c -> c.isLand() && c != sa.getHostCard() && !FreedCards.careful(c));
    }

    /** Whether the play, its targets and X set, is worth making; plans its answers if it is. */
    boolean worth(final SpellAbility sa) {
        final int gain = gain(sa, DEALS, Map.of());
        // a land that changes nothing in a game the bot wins anyway stays in hand (Glacial Chasm)
        if (gain < bar(sa) || sa.isLandAbility() && gain == 0 && winsAnyway()) {
            return false;
        }
        plan(sa.getHostCard(), sa);
        CarefulPlay.played(ai, sa);
        return true;
    }

    /** The answers of the last play looked at become the bot's for the rest of this turn. */
    void plan(final Card focus, final SpellAbility sa) {
        Choices.plan(ai, focus.getId(), sa, answers, fought.contains(focus.getId()));
    }

    /** The cards (by id) for which other attacks than Forge's were played out: the attack in the plan is a choice then. */
    private final Set<Integer> fought = new HashSet<>();

    Map<String, String> answers() {
        return answers;
    }

    void answers(final Map<String, String> a) {
        answers = a;
    }

    /** What the play gains in the first deal, with these answers (else as Forge would answer). */
    int first(final SpellAbility sa, final Map<String, String> with) {
        answers = with;
        return TopCards.looks(sa) ? TopCards.gain(sa, ai) : one(sa, 0, answers, false);
    }

    /** The same in the second deal. */
    int second(final SpellAbility sa, final Map<String, String> with) {
        return one(sa, 1, with, false);
    }

    /** Whether the play draws from a library or robs a hand, so that every deal gives it other cards. */
    static boolean draws(final SpellAbility sa) {
        if (robs(sa)) {
            return true;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Draw || DIGS.contains(s.getApi())) {
                return true;
            }
        }
        return false;
    }

    /**
     * What the play gains over not making it, on average, with the best answers found, looking on from these;
     * Integer.MIN_VALUE if a copy can't make it.
     */
    int gain(final SpellAbility sa, final int deals, final Map<String, String> with) {
        answers = with;
        if (TopCards.looks(sa)) {
            final int worth = TopCards.gain(sa, ai);
            each = List.of(worth);
            if (DEBUG) {
                System.out.println("[look] " + name(sa) + " is worth " + worth + " by the cards in the library");
            }
            return worth;
        }
        final int plain = one(sa, 0, answers, false);
        final Outcome byDefault = last;
        int g = Math.max(plain, explore(sa, plain));
        if (g > plain && plain != Integer.MIN_VALUE && byDefault != null && onlyLuck(sa, with, settled(with, byDefault), g - plain)) {
            answers = settled(with, byDefault);
            g = plain;
            won = won(byDefault);
        }
        boolean always = won; // in every deal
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
        final boolean lock = lock(sa) || unseen(sa) || sa.isSpell() && Stacked.by(sa.getHostCard());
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
                if (late()) {
                    break; // cut short: the deals before it say what they say
                }
                return d;
            }
            sum += d;
            always &= won(last);
            low = Math.min(low, d);
            high = Math.max(high, d);
            n++;
            idle += both(d) ? 1 : 0;
            each.add(d);
        }
        if (always && (n > 1 || CarefulPlay.certain(sa))) {
            fought.add(sa.getHostCard().getId()); // its attack wins this turn, whatever is drawn: no other is better
        }
        int avg = (int) (sum / n);
        if (avg < 0 && near != null && !late()) {
            // the best answers of the first deal do harm in others: the next best (Ragamuffyn: a Swamp, and not the Craw Wurm
            // under Pacifism, which was as good where another Swamp came at once)
            final List<Integer> other = new ArrayList<>(List.of(nearly));
            for (int i = 1; i < MORE_DEALS && !late(); i++) {
                final int so = (int) other.stream().mapToInt(d -> d).average().orElse(0);
                if (i >= deals && (so < bar || so >= (Collections.max(other) - Collections.min(other)) / 2)) {
                    break; // clear enough; else a few more, as above (Kaboom! with nothing but free creatures to turn up)
                }
                final int d = one(sa, i, near, false);
                if (d == Integer.MIN_VALUE) {
                    break;
                }
                other.add(d);
            }
            final int mean = (int) other.stream().mapToInt(d -> d).average().orElse(0);
            if (other.size() > 1 && mean > avg) {
                avg = mean;
                answers = near;
                each = other;
                n = other.size();
                low = Collections.min(other);
                high = Collections.max(other);
            }
        }
        if (sa.isSpell() && n >= 5 && low < 0 && avg >= bar && high - low < 1000 && avg < (high - low) / 8
                && each.stream().filter(d -> d < 0).count() > each.stream().filter(d -> d > 0).count()) {
            // some deals speak for it and as many against: that is luck, not a good play (Suppress on its own hand)
            avg = bar - 1;
        }
        avg = avg >= bar ? sameAttack(sa, avg) : avg;
        if (avg > 0 && last != null && lastBase != null && last.value > GAME && lastBase.value > GAME && sa.isSpell()
                && answers.entrySet().stream().anyMatch(e -> e.getKey().contains("|pay|") && e.getValue().equals("no"))) {
            avg = 0; // a permanent it would let go again, in a game it wins without (Peacekeeper)
        }
        if (DEBUG) {
            System.out.println("[look] " + name(sa) + " gains " + avg + " over " + n + " " + each + (answers.isEmpty() ? "" : " with " + answers)
                    + " after " + (System.nanoTime() - start) / 1_000_000 + " ms");
        }
        return avg;
    }

    /**
     * Whether the answers found name other cards of the bot's own library than Forge would, and do no better for it in
     * other deals: the shuffle after the search then happened to come out well (Foresight exiled its Serra Angel, and an
     * Air Elemental was on top).
     */
    private boolean onlyLuck(final SpellAbility sa, final Map<String, String> with, final Map<String, String> given, final int more) {
        boolean searched = false;
        for (Map.Entry<String, String> a : answers.entrySet()) {
            searched |= a.getKey().contains("|zone|") && given.containsKey(a.getKey()) && !a.getValue().equals(given.get(a.getKey()))
                    && ai.getCardsIn(ZoneType.Library).anyMatch(c -> a.getValue().startsWith("c" + c.getId() + ":")
                    || a.getValue().equals("none") && given.get(a.getKey()).startsWith("c" + c.getId() + ":")); // or finding nothing (Shred Memory)
        }
        // or go on flipping coins because the next one happened to be won (Fiery Gambit)
        searched |= Luck.flips(sa);
        if (!searched) {
            return false;
        }
        int sum = 0;
        int n = 0;
        for (int i = 1; i <= (Luck.flips(sa) ? 5 : 3) && !late(); i++) {
            final int a = one(sa, i, answers, false);
            final int b = one(sa, i, with, false);
            if (a == Integer.MIN_VALUE || b == Integer.MIN_VALUE) {
                break;
            }
            sum += a - b;
            n++;
        }
        if (DEBUG) {
            System.out.println("[look]   " + answers + " does better by " + more + ", then by " + sum + " in " + n + " other deals");
        }
        // one win in five is a quarter of nothing, but it is a win; and a coin that is all that is left to win with is
        // flipped (Fiery Gambit)
        return n > 0 && (Luck.flips(sa) ? sum <= 0 : sum < n * Math.min(more, BOARD / 2) / 4);
    }

    /**
     * What the play gains over passing on it but attacking as planned with it: staying at home, or going all out, may be
     * all there is to the gain (Infernal Darkness against a black deck: its Specter had better block).
     */
    private int sameAttack(final SpellAbility sa, final int avg) {
        final Map<String, String> attack = new LinkedHashMap<>(answers);
        attack.keySet().removeIf(k -> !k.contains("|attack|"));
        if (attack.isEmpty()) {
            return avg;
        }
        int sum = 0;
        int n = 0;
        for (int i = 0; i < 2 && !late(); i++) {
            if (one(sa, i, answers, false) == Integer.MIN_VALUE) {
                break;
            }
            final Outcome play = last;
            final Outcome plain = lastBase;
            never = sa.getHostCard().getId(); // nor the same ability a little later (Keldon Battlewagon)
            final Outcome pass;
            try {
                pass = value(null, sa.getHostCard(), i, attack, false, null);
            } finally {
                never = -1;
            }
            sum += difference(play, pass != null && pass.value > plain.value ? pass : plain);
            n++;
        }
        return n == 0 ? avg : Math.min(avg, sum / n);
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
        if (sa.getHostCard().getOracleText().contains("Each player chooses a card in their hand")
                && ai.getOpponents().stream().allMatch(o -> o.getCardsIn(ZoneType.Hand).isEmpty())) {
            return false; // no better moment than while the opponent has none to choose (Stronghold Gambit)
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

    /** The opponent's lands are best gone before its turn: the copies see no hurry where it casts its spells after combat. */
    private boolean takesLand(final SpellAbility sa) {
        return Aim.parts(sa).stream().flatMap(s -> s.getTargets().stream()).anyMatch(
                o -> o instanceof Card c && c.isLand() && c.getController().isOpponentOf(ai));
    }

    /** Whether the play can wait for the end of the opponent's turn: it does no less then, and other uses may come up. */
    boolean canWait(final SpellAbility sa) {
        if (takesLand(sa) && ai.getGame().getPhaseHandler().getPhase() == PhaseType.UPKEEP) {
            return false;
        }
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
        won = won(now);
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
        final Map<Map<String, String>, Integer> gains = new LinkedHashMap<>();
        final Map<Map<String, String>, Outcome> all = new HashMap<>();
        near = null;
        nearly = Integer.MIN_VALUE;
        // every other answer to every question, the best of them kept, and again from there
        for (int round = 0; round < 6 && left > 0 && !won(now); round++) {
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
                    if (left-- <= 0 || late(until) || won(bestEnd)) {
                        break;
                    }
                    final int g = answered(sa, with, best);
                    if (g != Integer.MIN_VALUE && next.key().contains("|attack|")) {
                        fought.add((sa == null ? planning : sa.getHostCard()).getId());
                    }
                    gains.put(with, g);
                    all.put(with, last);
                    if (g > best) {
                        near = chosen;
                        nearly = best;
                    } else if (g > nearly && !named(option).equals(named(chosen.getOrDefault(next.key(), next.given())))) {
                        near = with;
                        nearly = g;
                    }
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
        for (int i = 0; i < sides.size() && !won(now); i++) {
            final Set<String> asked = settled.get(i);
            for (int q = 0; q < 2; q++) {
                final Choices.Question next = open(ends.get(i), asked);
                if (next == null) {
                    break;
                }
                asked.add(next.key());
                for (String option : next.options()) {
                    if (left-- <= 0 || late(until) || won(now)) {
                        break;
                    }
                    final Map<String, String> with = new LinkedHashMap<>(sides.get(i));
                    with.put(next.key(), option);
                    final int g = answered(sa, with, best);
                    if (g != Integer.MIN_VALUE && next.key().contains("|attack|")) {
                        fought.add((sa == null ? planning : sa.getHostCard()).getId());
                    }
                    gains.put(with, g);
                    all.put(with, last);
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
        near = nearly < best - GAIN ? null : near;
        final Map<String, String> soon = sa == null && !won(now) ? soon(chosen, best, gains) : null;
        if (soon != null) {
            chosen = soon;
            now = all.get(soon);
        }
        answers = settled(chosen, now);
        won = won(now);
        return best;
    }

    /**
     * For what is asked every upkeep: the answers that say now what the best ones say only the next time, if they do about
     * as well. The next time the bot would put it off again (World Queller, lands first and the Serra Angel never).
     */
    private static Map<String, String> soon(final Map<String, String> best, final int gain, final Map<Map<String, String>, Integer> gains) {
        for (Map.Entry<String, String> e : best.entrySet()) {
            final int cut = e.getKey().lastIndexOf('|');
            final String kind = e.getKey().substring(0, cut);
            final String first = kind + "|0";
            if (e.getKey().equals(first) || !WORDS.contains(kind.substring(kind.lastIndexOf('|') + 1)) || e.getValue().equals(best.get(first))) {
                continue;
            }
            Map<String, String> out = null;
            for (Map.Entry<Map<String, String>, Integer> g : gains.entrySet()) {
                if (e.getValue().equals(g.getKey().get(first)) && g.getValue() > 0 && g.getValue() >= gain - Math.max(5, gain / 4)
                        && (out == null || g.getValue() > gains.get(out))) {
                    out = g.getKey();
                }
            }
            if (out != null) {
                return out;
            }
        }
        return null;
    }

    /** Whether the best answers of the first deal win this very turn. */
    private boolean won;

    /** Whether the bot has won this very turn: no other answer does better, and the time is short. */
    private static boolean won(final Outcome o) {
        return o != null && o.value >= GAME * 2;
    }

    /** Answers that did about as well in the first deal as the best ones, and what they gained; null if there are none. */
    private Map<String, String> near;
    private int nearly;

    /** An answer without the numbers of its cards: one Swamp is as good as another. */
    private static String named(final String answer) {
        return answer.replaceAll("c\\d+:", "");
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
        final boolean lands = takesLand(sa);
        // the opponent's lands in its upkeep, while the counters last that go away by themselves (Parallax Tide)
        final boolean first = lands && sa.getHostCard().getCounters(CounterEnumType.FADE) > 0;
        // what comes back "at the beginning of the next end step" is too late in that step (Flickerform)
        final boolean before = SimFallback.atEndStep(sa) || SimFallback.effectAtEndStep(sa);
        // or the bot is about to spend the mana on something else (Artificer's Intuition before a Juggernaut)
        final boolean spent = !first && ph.isPlayerTurn(ai) && ph.getPhase().isMain() && spent(sa);
        final boolean end = spent || lands && !ph.isPlayerTurn(ai) && ph.getPhase() == PhaseType.UPKEEP || !first && (ph.isPlayerTurn(ai) ? ph.getPhase() == PhaseType.MAIN2 : !before ? ph.getPhase() == PhaseType.END_OF_TURN
                : ph.getPhase() == PhaseType.COMBAT_DECLARE_ATTACKERS || ph.getPhase() == PhaseType.COMBAT_DECLARE_BLOCKERS);
        // one that can still be used in the opponent's turn waits for it, unless that is worse already
        final int least = ph.isPlayerTurn(ai) && !slow(sa) && !lands && !spent ? 1 : 0;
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

    /** What using the ability now gains if its card is not used again (in the first deal). */
    int only(final SpellAbility sa, final Map<String, String> with) {
        never = sa.getHostCard().getId();
        try {
            final Outcome use = value(sa, sa.getHostCard(), 0, with, false, null);
            final Outcome none = value(null, sa.getHostCard(), 0, Map.of(), false, null);
            final int d = use == null || none == null ? Integer.MIN_VALUE : difference(use, none);
            if (DEBUG) {
                System.out.println("[look] " + name(sa) + " used once: " + d);
            }
            return d;
        } finally {
            never = -1;
        }
    }

    static boolean instant(final Card c) {
        return c.isInstant() || c.hasKeyword(Keyword.FLASH);
    }

    /** Whether a card in hand that the bot casts in its own main phase takes the mana that the ability needs. */
    private boolean spent(final SpellAbility sa) {
        final int cost = sa.getPayCosts() == null || !sa.getPayCosts().hasManaCost() ? 0 : sa.getPayCosts().getTotalMana().getCMC();
        final int mana = cost == 0 ? 0 : ComputerUtilMana.getAvailableManaEstimate(ai);
        return cost > 0 && ai.getCardsIn(ZoneType.Hand).anyMatch(c -> !c.isLand() && !instant(c) && c.getCMC() <= mana && c.getCMC() + cost > mana
                && c.getManaCost().canBePaidWithAvailable(colors(ai)) && !FreedCards.careful(c));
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

    /** How the plays looked at in this decision came out, by deal, play and answers. */
    private final Map<String, Outcome> seen = new HashMap<>();

    /** The ability with its modes, X, targets and number of uses as they are set now. */
    private static String play(final SpellAbility sa) {
        final StringBuilder sb = new StringBuilder();
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            sb.append(System.identityHashCode(s)).append(',');
        }
        return sb.append(sa.getXManaCostPaid()).append(' ').append(Aim.code(Aim.now(sa))).append(' ').append(Repeats.of(sa))
                .append(CarefulPlay.floats(sa)).toString();
    }

    /** Whether the play looked at last wins the game this turn, and not by a card it happened to draw or a coin. */
    boolean wins(final SpellAbility sa) {
        return won(last) && !unseen(sa) && !draws(sa);
    }

    /** What the play gains in one deal. */
    private int one(final SpellAbility sa, final int i, final Map<String, String> with, final boolean second) {
        final boolean later = sa != null && sa.isLandAbility() && otherLand(sa) && !HeldLand.leaves(sa.getHostCard());
        final String key = i + (sa == null ? "" : "/" + turns(sa.getHostCard())) + (notNow == null ? "" : "/not " + notNow.getId())
                + (later ? "/land " + sa.getHostCard().getId() : "");
        Outcome base = without.get(key);
        if (base == null) {
            if (late()) {
                return Integer.MIN_VALUE;
            }
            nextLand = later ? sa : null;
            base = value(null, sa == null ? null : sa.getHostCard(), i, Map.of(), false, null);
            nextLand = null;
            if (base == null) {
                return Integer.MIN_VALUE;
            }
            without.put(key, base);
        }
        lastBase = base;
        // the same play in the same deal comes out the same: it is asked for again by first, gain, betterLater, canWait...
        final String same = second || sa == null || never != -1 ? null : i + " " + play(sa) + " " + with;
        last = same == null ? null : seen.get(same);
        if (last == null) {
            if (late()) {
                return Integer.MIN_VALUE;
            }
            last = value(sa, sa == null ? null : sa.getHostCard(), i, with, second, null);
            if (same != null && last != null) {
                seen.put(same, last);
            }
        }
        if (last != null && sa != null && Luck.flips(sa) && Math.abs(last.value) >= GAME != Math.abs(base.value) >= GAME) {
            // a gamble for the game goes by the chance to win without it: at 2 life behind a Shivan Dragon that nothing
            // stops, a win now for a quarter of a chance to die is no bargain (Game of Chaos)
            return (int) (2 * GAME * (chance(last.value) - chance(base.value)));
        }
        return last == null ? Integer.MIN_VALUE : difference(last, base);
    }

    /** About how likely the bot is to win from a position with this score. */
    private static double chance(final int value) {
        return value >= GAME ? 1 : value <= -GAME ? 0 : 1 / (1 + Math.exp(-value / 150.0));
    }

    /** The careful land that comes down a turn later in the copy where another land is played now (Lake of the Dead). */
    private SpellAbility nextLand;

    private static int difference(final Outcome play, final Outcome pass) {
        final int with = play.value;
        final int without = pass.value;
        final int d = with - without;
        if (d == 0 && with > GAME) {
            // won as soon either way: the play that leaves the opponent less on the way there makes the win surer
            return Math.max(-SOON / 2, Math.min(SOON / 2, (play.way - pass.way) / 2));
        }
        if (d == 0 && with <= -GAME) {
            // of two ways to lose in the same turn, the one that leaves the opponent less
            return Math.max(1 - SOON / 2, Math.min(SOON / 2 - 1, (play.left - pass.left) / 10));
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
    static boolean unseen(final SpellAbility sa) {
        if (Luck.flips(sa) || Luck.picks(sa)) {
            return true;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (DIGS.contains(s.getApi())) {
                return true;
            }
        }
        for (Trigger t : sa.isSpell() && sa.getHostCard().isPermanent() ? sa.getHostCard().getTriggers() : List.<Trigger>of()) {
            // as it enters (Ancestral Knowledge)
            if (t.getMode() == TriggerType.ChangesZone && "Battlefield".equals(t.getParam("Destination")) && t.getParamOrDefault("ValidCard", "").contains("Self")
                    && t.ensureAbility() != null && DIGS.contains(t.ensureAbility().getApi())) {
                return true;
            }
        }
        return robs(sa);
    }

    private static final Set<ApiType> DIGS = java.util.EnumSet.of(ApiType.Dig, ApiType.DigMultiple, ApiType.DigUntil,
            ApiType.RearrangeTopOfLibrary, ApiType.Scry);

    /** Whether the spell takes cards from the opponent's hand. */
    static boolean robs(final SpellAbility sa) {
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
        Outcome base = look.value(null, focus, 0, Map.of(), false, null);
        if (upkeep && base != null && look.gone && focus.isInPlay()) {
            // it won't last as long as the look does, whatever is answered now: the turns it has left are what counts
            // (Crovax with one counter, and one Ornithopter to feed him)
            look.fewer = 1;
            final Outcome sooner = look.value(null, focus, 0, Map.of(), false, null);
            if (sooner == null || look.gone) {
                look.fewer = 0;
            } else {
                base = sooner;
            }
        }
        if (base == null || base.asked.isEmpty()) {
            Choices.plan(ai, focus.getId(), null, null, false);
            return;
        }
        look.without.put("0", base);
        look.last = base;
        look.planning = focus;
        look.explore(null, 0);
        look.plan(focus, null);
    }

    private boolean rewind;
    /** Turns taken off the look ahead, and whether the card looked at had left the table at the end of the last copy. */
    private int fewer;
    private boolean gone;
    private Card planning;

    /** The card whose play is weighed against not playing it this turn at all, and the copies in which it stays in hand. */
    private Card notNow;
    private static final java.util.Map<Game, int[]> NOT_NOW = Collections.synchronizedMap(new WeakHashMap<>());

    /** Whether the bot is to do without this card this turn, in a copy. */
    static boolean notNow(final Card c) {
        final int[] what = c == null ? null : NOT_NOW.get(c.getGame());
        return what != null && what[0] == c.getId() && what[1] == c.getGame().getPhaseHandler().getTurn();
    }

    /** What a spell gains over leaving it in hand for the turn: one the bot's ordinary logic would cast again and again. */
    int against(final SpellAbility sa) {
        notNow = sa.getHostCard();
        try {
            return gain(sa, DEALS, Map.of());
        } finally {
            notNow = null;
        }
    }

    /**
     * Which of the attackers the bot picked really attack: all, all but the careful ones (Flesh Reaver, Rotting Giant),
     * or none, whichever leaves the bot best off after its next turn. Null if there was no time to tell.
     */
    static Map<Card, GameEntity> attack(final Player ai, final Map<Card, GameEntity> picked) {
        final LongLook look = new LongLook(ai);
        final Set<Map<Card, GameEntity>> ways = new java.util.LinkedHashSet<>();
        ways.add(picked);
        final Map<Card, GameEntity> others = new LinkedHashMap<>(picked);
        Card focus = null;
        for (Card c : picked.keySet()) {
            if (caution(c)) {
                focus = c;
                others.remove(c);
            }
        }
        if (focus != null) {
            ways.add(others);
        } else {
            // what is in play may punish an attack, or the creatures left at home (Total War)
            for (Card c : ai.getGame().getCardsIn(ZoneType.Battlefield)) {
                if (watches(c)) {
                    focus = c;
                }
            }
            if (focus == null) {
                return picked;
            }
            final Map<Card, GameEntity> all = new LinkedHashMap<>(picked);
            final GameEntity foe = picked.values().iterator().next();
            for (Card c : ai.getCreaturesInPlay()) {
                if (!all.containsKey(c) && BotPlayers.attacksFreely(c, foe)) {
                    all.put(c, foe);
                }
            }
            ways.add(all);
        }
        ways.add(Map.of());
        final List<Map<Card, GameEntity>> list = new ArrayList<>(ways);
        // what it asks as it attacks is answered as planned (Soul Seizer: whom to seize)
        final Map<String, String> with = Choices.planned(ai, focus.getId());
        final int[] sum = new int[list.size()];
        for (int deal = 0; deal < 2 && (deal == 0 || !look.late(0.5)); deal++) {
            Outcome all = null;
            final int[] here = new int[list.size()];
            for (int w = 0; w < list.size(); w++) {
                final Outcome o = look.value(null, focus, deal, with, false, list.get(w));
                if (o == null && deal == 0) {
                    return null;
                }
                if (o == null) {
                    here[0] = Integer.MIN_VALUE; // out of time: the first deal says what it says
                    break;
                }
                all = all == null ? o : all;
                here[w] = difference(o, all);
            }
            for (int w = 0; w < list.size() && here[0] != Integer.MIN_VALUE; w++) {
                sum[w] += here[w];
            }
        }
        int best = 0;
        for (int w = 1; w < sum.length; w++) {
            if (sum[w] > sum[best] + (best == 0 ? 2 * GAIN : 0)) {
                best = w;
            }
        }
        if (DEBUG) {
            System.out.println("[look] attack " + list + " " + java.util.Arrays.toString(sum) + " -> " + list.get(best).keySet());
        }
        return list.get(best);
    }

    /** Whether {@link #attack} has something to weigh in this attack. */
    static boolean weighs(final Player ai, final Map<Card, GameEntity> picked) {
        return picked.keySet().stream().anyMatch(LongLook::caution) || ai.getGame().getCardsIn(ZoneType.Battlefield).anyMatch(LongLook::watches);
    }

    /** A careful permanent that does something as creatures attack. */
    private static boolean watches(final Card c) {
        return FreedCards.careful(c) && c.getTriggers().stream().anyMatch(t -> t.getMode() == forge.game.trigger.TriggerType.AttackersDeclared
                || t.getMode() == forge.game.trigger.TriggerType.AttackersDeclaredOneTarget);
    }

    /** A creature that may be gone, or deal other damage, once it attacks: it, or a careful card it wears, does something then. */
    static boolean actsAsItAttacks(final Card c) {
        return acts(c) || c.getAttachedCards().stream().anyMatch(LongLook::acts);
    }

    private static boolean acts(final Card c) {
        return FreedCards.careful(c) && (watches(c) || c.getTriggers().stream().anyMatch(t -> t.getMode() == forge.game.trigger.TriggerType.Attacks)
                || c.getReplacementEffects().stream().anyMatch(r -> r.getMode() == forge.game.replacement.ReplacementType.DamageDone));
    }

    // which careful creatures may block ---------------------------------------------------------------------------------

    /** Creatures that don't block this turn, by id, in the real game and in a copy. */
    private record Stay(int turn, Set<Integer> ids) { }

    private static final Map<Game, Stay> STAY = Collections.synchronizedMap(new WeakHashMap<>());

    /** What the copies of this look keep out of the blocks. */
    private Set<Integer> stay = Set.of();

    static Set<Integer> staying(final Game g) {
        final Stay s = STAY.get(g);
        return s == null || s.turn != g.getPhaseHandler().getTurn() ? Set.of() : s.ids;
    }

    private static final java.util.regex.Pattern BLOCKS = java.util.regex.Pattern.compile("deals (combat )?damage|blocks|blocked");

    /** A careful creature, or one wearing a careful card, that says something about blocks or the damage it deals. */
    static boolean pricedBlock(final Card c) {
        return FreedCards.careful(c) && BLOCKS.matcher(c.getOracleText()).find()
                || c.getAttachedCards().stream().anyMatch(a -> FreedCards.careful(a) && BLOCKS.matcher(a.getOracleText()).find());
    }

    /** Once the opponent's attackers are known: whether a careful creature with a price on fighting blocks (Flesh Reaver at 4 life). */
    static void planBlocks(final Player ai) {
        final Set<Integer> ids = new HashSet<>();
        Card focus = null;
        for (Card c : ai.getCreaturesInPlay()) {
            if (!c.isTapped() && pricedBlock(c)) {
                ids.add(c.getId());
                focus = c;
            }
        }
        if (focus == null) {
            return;
        }
        final LongLook look = new LongLook(ai);
        int sum = 0;
        for (int deal = 0; deal < 2 && (deal == 0 || !look.late(0.5)); deal++) {
            final Outcome block = look.value(null, focus, deal, Map.of(), false, null);
            look.stay = ids;
            final Outcome none = look.value(null, focus, deal, Map.of(), false, null);
            look.stay = Set.of();
            if (block == null || none == null) {
                if (deal == 0) {
                    return;
                }
                break;
            }
            sum += difference(none, block);
        }
        if (DEBUG) {
            System.out.println("[look] " + focus + " does not block: " + sum);
        }
        if (sum > 2 * GAIN) {
            ids.addAll(staying(ai.getGame())); // another bot attacked in the same combat has its own
            STAY.put(ai.getGame(), new Stay(ai.getGame().getPhaseHandler().getTurn(), ids));
        }
    }

    /** An attacker to think twice about: a careful card, or one wearing a careful card. */
    static boolean caution(final Card c) {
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

    /** The first coin of java.util.Random comes up the same for seeds this close together: every deal lost its flip. */
    private static Random luck(final int deal, final long salt) {
        // and every other deal wins it, or eight deals lose six even flips and a fair bet looks like a bad one
        final boolean first = new java.util.SplittableRandom(salt * 1_000_003L + deal / 2).nextBoolean() ^ deal % 2 == 0;
        final java.util.SplittableRandom from = new java.util.SplittableRandom(salt * 1_000_003L + deal * 7919L + 17);
        while (true) {
            final long seed = from.nextLong();
            if (new Random(seed).nextBoolean() == first) {
                return new Random(seed);
            }
        }
    }

    /** The bot's position after its next turn, in a copy of the game where it makes the play now (or passes on it). */
    private Outcome value(final SpellAbility sa, final Card focus, final int deal, final Map<String, String> with,
                          final boolean second, final Map<Card, GameEntity> attack) {
        final Game game = ai.getGame();
        final Random real = MyRandom.getRandom();
        final long seed = game.getPhaseHandler().getTurn() * 31L + deal * 7919L + 17;
        MyRandom.setRandom(new Random(seed));
        final long began = Clock.begin();
        final Object cut = AITimeoutTracker.arm(deadline(OVER), false);
        Game copy = null;
        Choices asking = null;
        try {
            final GameSimulator sim = GameSimulator.forRollout(game, ai, !game.getStack().isEmpty() && !rewind);
            final Game g = copy = sim.getSimulatedGameState();
            SimFallback.leave(game, g);
            g.AI_TIMEOUT = Math.min(g.AI_TIMEOUT, 2);
            LOOKING.add(g);
            if (notNow != null && sa == null && sim.getGameCopier().find(notNow) != null) {
                NOT_NOW.put(g, new int[] {notNow.getId(), game.getPhaseHandler().getTurn()});
            }
            if (!stay.isEmpty()) {
                STAY.put(g, new Stay(game.getPhaseHandler().getTurn(), stay));
            }
            final Player me = sim.getSimulatedAiPlayer();
            HiddenInfoShuffler.shuffle(g, sim.getGameCopier(), ai, new Random(seed));
            final boolean stacked = Stacked.by(focus);
            if (stacked) {
                Stacked.deal(me, deal);
            }
            final List<Card> library = stacked ? Stacked.order(me) : List.of();
            final Map<Integer, Integer> dealt = new HashMap<>();
            for (Player p : me.getOpponents()) {
                int at = 0;
                for (Card c : p.getCardsIn(ZoneType.Library)) {
                    dealt.put(c.getId(), at++);
                    c.setTurnInZone(THERE);
                }
            }
            SimFallback.carryAttacked(game, g);
            SimFallback.carryDamage(game, sim.getGameCopier());
            SimFallback.carryBlocks(game, g);
            SimFallback.carryCasts(game, g);
            Kept.carry(game, sim.getGameCopier());
            Outside.carry(game, sim.getGameCopier());
            FollowUp.carryGrants(game, sim.getGameCopier());
            if (!rewind) {
                SimFallback.carryAbility(game, sim.getGameCopier(), ai);
            }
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
            if (sa == null && attack == null && with.keySet().stream().anyMatch(k -> k.contains("|attack|"))) {
                asked.made(null); // the attack that goes with a play, without the play
            }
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
                MyRandom.setRandom(luck(deal, ph.getTurn() * 31L + ph.getPhase().ordinal()));
                Ransom.resolveStack(g, opp);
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
                GIVEN.add(g);
                ph.devDeclareAttackers();
                GIVEN.remove(g);
            }
            // what it shuffles or flips comes out the same now and in the second main phase, else luck picks the moment
            final Random luck = luck(deal, game.getPhaseHandler().getTurn() * 31L + 29);
            if (sa != null && !second && CarefulPlay.floats(sa)) {
                CarefulPlay.tapLands(me);
            }
            if (sa != null && !second) {
                MyRandom.setRandom(luck);
                if (g.getStack().isEmpty()) {
                    if (!Repeats.apply(sim, sa)) {
                        return null;
                    }
                    if (searchesTheirs(sa)) {
                        // the opponent of a copy is Forge's own player, which shuffles without asking us
                        for (Player o : me.getOpponents()) {
                            o.getZone(ZoneType.Library).setCards(asDealt(dealt, o.getCardsIn(ZoneType.Library)));
                        }
                    }
                } else {
                    // in answer to a spell: what the play gives can be used before that spell resolves (Resuscitate)
                    if (!sim.applySpellAbility(sa, false)) {
                        return null;
                    }
                    GameSimulator.resolveOwnTop(g, me, opp);
                    for (int n = Repeats.of(sa); n > 1 && !g.isGameOver() && sim.applySpellAbility(sa, false); n--) {
                        GameSimulator.resolveOwnTop(g, me, opp);
                    }
                    use.answer(opp);
                }
            }
            if (stacked && !g.isGameOver() && Stacked.shuffled(me, library)) {
                Stacked.deal(me, deal);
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
            int own = Math.max(1, (threatened() ? Math.max(2, turns(what)) : turns(what)) - fewer);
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
                    if (Repeats.apply(sim, sa)) {
                        asked.made(sa);
                    }
                    step.run();
                }
                if (nextLand != null && sa == null && last && ph.getPhase() == PhaseType.MAIN1 && !g.isGameOver()) {
                    MyRandom.setRandom(luck);
                    Ransom.apply(sim, nextLand);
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
                        if (Repeats.apply(sim, sa)) {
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
                    if (i == 0 && here && active == me && sa != null && !g.isGameOver() && !Repeats.apply(sim, sa)) {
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
                    if (!g.isGameOver() && !Repeats.apply(sim, sa)) {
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
            final Card left = what == null ? null : g.findById(what.getId());
            gone = left == null || !left.isInPlay();
            if (g.isGameOver() || !me.isInGame()) {
                // the sooner a win the better, the later a loss
                final int turns = SOON * (ph.getTurn() - turn);
                return new Outcome(me.hasWon() ? GAME * 2 - turns : me.hasLost() ? -GAME * 2 + turns : 0, way, asked.asked,
                        me.hasLost() ? left(g, me, what) : 0, use.shots);
            }
            return new Outcome(Math.max(-GAME + 1, Math.min(GAME - 1, score(g, me, what))), way, asked.asked, 0, use.shots);
        } catch (RuntimeException | StackOverflowError ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return null;
        } finally {
            AITimeoutTracker.disarm(cut);
            Clock.end(game, began);
            if (copy != null) {
                if (!TRACE.isEmpty() && deal == 0 && traced(sa)) {
                    if (asking != null) {
                        asking.asked.forEach(q -> System.out.println("[trace] asked " + q.key() + ": " + q.given() + " of " + q.options()));
                    }
                    trace(copy, name(sa) + (second ? " (second main phase)" : "") + " " + with + (attack == null ? "" : " " + attack.keySet()));
                }
                LOOKING.remove(copy);
                HOME.remove(copy);
                NOT_NOW.remove(copy);
                STAY.remove(copy);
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
        // at three life or less the next burn spell ends it (Strongarm Tactics at 6 life, with nothing to discard)
        int v = hand(me, focus, true) + 2 * me.getLife() + life(me.getLife(), 11, 6) + 8 * Math.min(me.getLife(), 3) + 3 * draws(me, true) + mana(me, LAND, focus)
                - Math.max(0, LIBRARY - me.getCardsIn(ZoneType.Library).size()) * 90;
        if (reanimates(me)) {
            // the next ones for what brings a creature back every turn (Debtors' Knell)
            v += Math.min(2, (int) me.getCardsIn(ZoneType.Graveyard).stream().filter(c -> c.isCreature() && c.getCMC() > 3).count()) * 40;
        }
        for (Card c : me.getCreaturesInPlay()) {
            // the next forced attack kills its owner (Emberwilde Caliph at 1 life)
            if (FreedCards.careful(c) && c.getNetPower() >= me.getLife() && c.getOracleText().contains("attacks each combat if able")
                    && c.getOracleText().contains("you lose that much life") && c.getNetPower() < me.getWeakestOpponent().getLife()) {
                v -= 600;
            }
        }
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
            v -= o.isInGame() && raids(focus) ? threats(o) : 0;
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

    /** Whether a permanent of the player's puts a creature from a graveyard onto the battlefield each turn. */
    private static boolean reanimates(final Player p) {
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : c.getTriggers()) {
                final SpellAbility does = t.getMode() == TriggerType.Phase ? t.ensureAbility() : null;
                if (does != null && does.getApi() == ApiType.ChangeZone && "Graveyard".equals(does.getParam("Origin"))
                        && "Battlefield".equals(does.getParam("Destination")) && does.usesTargeting()) {
                    return true;
                }
            }
        }
        return false;
    }

    /**
     * Of two ways to lose in the same turn, the one that leaves the opponent less is better: the copy is only a guess at
     * what the opponent does and draws. What the boards are worth; {@link #difference} holds it under a turn's delay.
     */
    private static int left(final Game g, final Player me, final Card focus) {
        int v = 0;
        for (Player p : g.getRegisteredPlayers()) {
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                v += (p.isOpponentOf(me) ? -1 : 1) * permanent(c, focus);
            }
            v -= p.isOpponentOf(me) ? 4 * p.getLife() + hand(p, null, false) : 0;
        }
        return v;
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

    /** Whether the card takes cards out of an opponent's library for good (Extract, Jester's Cap). */
    private static boolean raids(final Card c) {
        return c != null && c.getSpellAbilities().stream().anyMatch(sa -> sa.getApi() == ApiType.ChangeZone && sa.usesTargeting()
                && "Library".equals(sa.getParam("Origin")) && "Exile".equals(sa.getParam("Destination")) && !sa.hasParam("RememberChanged"));
    }

    /** How many more cards a player is reckoned to draw in a game. */
    private static final int DRAWN = 8;

    /** What a player's library still holds against the other one: each card for what it does, as far as it will be drawn. */
    private static int threats(final Player p) {
        int sum = 0;
        int n = 0;
        for (Card c : p.getCardsIn(ZoneType.Library)) {
            sum += c.isLand() ? 0 : Math.max(5, Choices.worth(c) - 80);
            n++;
        }
        return n == 0 ? 0 : sum * Math.min(n, DRAWN) / n;
    }

    /** Whether the other player holds the creature down with an Aura, for mana it has (Burden of Guilt). */
    private static boolean heldDown(final Card c) {
        for (Card a : c.getAttachedCards()) {
            if (!a.isAura() || !a.getController().isOpponentOf(c.getController())
                    || c.getNetCombatDamage() <= 0) {
                continue; // (what holding down a wall is good for shows in the attack)
            }
            for (SpellAbility sa : a.getNonManaAbilities()) {
                if (sa.getApi() == ApiType.Tap && "Enchanted".equals(sa.getParam("Defined")) && sa.getPayCosts() != null
                        && sa.getPayCosts().getTotalMana().getCMC() < lands(a.getController())) {
                    return true;
                }
            }
        }
        return false;
    }

    /** An Aura that takes a point of toughness every turn is on the creature (Takklemaggot). */
    private static boolean withers(final Card c) {
        for (Card a : c.getAttachedCards()) {
            for (Trigger t : a.getTriggers()) {
                final String does = t.getMode() == TriggerType.Phase ? a.getSVar(t.getParamOrDefault("Execute", "")) : "";
                if (does.contains("DB$ PutCounter") && does.contains("Defined$ Enchanted") && does.contains("CounterType$ M0M1")) {
                    return true;
                }
            }
        }
        return false;
    }

    /** A creature with that long to live is worth its share of the turns that count; whoever loses it hands the Aura on. */
    private static int withering(final Card c, final int v) {
        final int left = Math.max(1, c.getNetToughness());
        int next = 0;
        for (Player o : c.getController().getOpponents()) {
            for (Card k : o.getCreaturesInPlay()) {
                next = Math.max(next, ComputerUtilCard.evaluateCreature(k) - BODY);
            }
        }
        return (v * left + next * 3 / 2) / (left + 3);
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

    /** A permanent with several things to do every turn (Trading Post): worth more in play than the card it could be turned into. */
    private static boolean engine(final Card c) {
        int n = 0;
        for (SpellAbility sa : c.getNonManaAbilities()) {
            n += sa.isActivatedAbility() && sa.getPayCosts() != null && sa.getPayCosts().hasTapCost() ? 1 : 0;
        }
        return n >= 3;
    }

    /** Whether the opponent has something for it to shoot at: a Torture Chamber facing an empty board only hurts its owner. */
    private static boolean hits(final Card c) {
        for (SpellAbility sa : c.getNonManaAbilities()) {
            if (!sa.isActivatedAbility() || !REPEATS.contains(sa.getApi())) {
                continue;
            }
            final String what = sa.getParamOrDefault("ValidTgts", "Any");
            if (!what.contains("Creature") || what.contains("Any") || what.contains("Player") || what.contains("Opponent")
                    || c.getController().getOpponents().stream().anyMatch(o -> !o.getCreaturesInPlay().isEmpty())) {
                return true;
            }
        }
        return false;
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

    private static final java.util.regex.Pattern FEED = java.util.regex.Pattern.compile("Sac<(\\d+)/(\\w+)>");

    /** Whether the creature can't attack for want of what it eats each time (Leviathan and its last two Islands). */
    private static boolean unfed(final Card c) {
        for (forge.game.staticability.StaticAbility st : c.getStaticAbilities()) {
            if (!st.checkMode(forge.game.staticability.StaticAbilityMode.CantAttackUnless)) {
                continue;
            }
            final java.util.regex.Matcher m = FEED.matcher(st.getParamOrDefault("Cost", ""));
            if (m.find() && c.getController().getCardsIn(ZoneType.Battlefield).stream()
                    .filter(o -> o != c && o.getType().hasStringType(m.group(2))).count() < Integer.parseInt(m.group(1))) {
                return true;
            }
        }
        return false;
    }

    /** A wall that deals no damage while there is no creature for it to stop (Wall of Stone): not worth much of a card or of life. */
    private static boolean stopsNobody(final Card c, final Card focus) {
        return c.getNetPower() <= 0 && c.hasKeyword(Keyword.DEFENDER) && c.getSpellAbilities().stream().allMatch(SpellAbility::isSpell)
                && c.getTriggers().isEmpty() && c.getController().getOpponents().getCreaturesInPlay().isEmpty()
                // one that comes soon counts, or the first creature would make the wall dearer (Scouting Trek for a Hill Giant)
                && c.getController().getOpponents().stream().allMatch(o -> o.getCardsIn(ZoneType.Hand).stream()
                        .noneMatch(h -> h.isCreature() && h.getCMC() <= lands(o) + 1 && (focus == null || h.getId() != focus.getId())));
    }

    /** What a creature in play is worth; none is worth more than any. */
    static int price(final Card c) {
        return c == null ? GAME : permanent(c, null);
    }

    /** What it costs a player with this much life to lose some of it. */
    static int lifePrice(final int life, final int lost) {
        return lost >= life ? GAME : 2 * lost + life(life, 11, 6) - life(life - lost, 11, 6);
    }

    private static int permanent(final Card c, final Card focus) {
        if (Burdens.is(c)) {
            return Burdens.price(c);
        }
        if (c.isCreature() && !stuck(c) && withers(c)) {
            return withering(c, ComputerUtilCard.evaluateCreature(c) - BODY);
        }
        if (c.isCreature() && !stuck(c) && heldDown(c)) {
            // it costs a mana every turn to keep it so
            return (ComputerUtilCard.evaluateCreature(c) - BODY) / 3;
        }
        if (c.isCreature() && unfed(c)) {
            return Math.max(0, ComputerUtilCard.evaluateCreature(c) - BODY) / 4;
        }
        if (c.isCreature()) {
            final int v = ComputerUtilCard.evaluateCreature(c);
            if (stopsNobody(c, focus)) {
                return Math.max(0, v - BODY) / 3;
            }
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
            return focus != null && c.getId() == focus.getId() && (punishes(c) || c.getEnchantingCard() != null && cocooned(c.getEnchantingCard())) ? 45 : 0;
        }
        if (c.isPlaneswalker()) {
            return 50 + 30 * c.getCMC() + 5 * c.getCurrentLoyalty();
        }
        if (c.getSpellAbilities().stream().allMatch(SpellAbility::isSpell) && c.getTriggers().isEmpty() && c.getStaticAbilities().isEmpty()
                && c.getReplacementEffects().isEmpty()) {
            return 5; // it does nothing (Darksteel Relic)
        }
        // the card being weighed is worth what it did, and will do again
        return focus != null && c.getId() == focus.getId() ? 30 + (engine(c) ? SHOOTS : 0) + (shoots(c) > 0 && resolved(c) && hits(c) ? SHOOTS : 0) : 50 + 30 * c.getCMC();
    }

    /** What a player's mana is worth: each source less than the one before, and a colour its cards ask for. */
    private static int mana(final Player p, final int[] each, final Card focus) {
        int n = 0;
        int bodies = 0; // mana from creatures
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
            if (most > 1 && c.isLand() && HeldLand.leaves(c) && p.getCardsIn(ZoneType.Hand).anyMatch(Card::isLand)) {
                most = 1; // gone with the next land (City of Traitors)
            }
            if (c.isCreature()) {
                bodies += Math.max(0, most);
            } else {
                n += Math.max(0, most);
            }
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
        for (int i = n; i < n + bodies; i++) {
            // a third of a land: anything kills it (Llanowar Elves counted for more than a Prodigal Sorcerer)
            v += (i < each.length ? each[i] : 8) / 3;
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
        int more = 0; // the fourth land in hand waits three turns (Sink into Takenuma, with eight Swamps back in hand)
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            // the card being weighed waits for its moment: what it costs to cast doesn't make it worth more
            all.add(focus != null && c.getId() == focus.getId() ? Narrow.held(c, HELD)
                    : c.isLand() && ++more > 3 ? Math.min(6, inHand(c, lands, colors)) : inHand(c, lands, colors));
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
        if (barred(c)) {
            return DEAD; // not while that is in play (Steel Golem and its owner's creatures)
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

    /** What this card is worth to the player once drawn. */
    static int drawn(final Player p, final Card c) {
        return inHand(c, lands(p), colors(p));
    }

    /** Whether a card taken from a library this way is lost to its owner if that is the bot, or a gift to the opponent. */
    static boolean costsOwner(final SpellAbility sa, final Card c, final ZoneType to, final List<ZoneType> from) {
        if (!from.contains(ZoneType.Library) || !sa.hasParam("Mandatory")) {
            return false;
        }
        final Player bot = sa.getActivatingPlayer();
        return bot != null && (to == ZoneType.Hand ? c.getOwner().isOpponentOf(bot) : to == ZoneType.Exile && c.getOwner() == bot
                && !sa.hasParam("RememberChanged") && !sa.hasParam("Imprint") && !sa.hasParam("ExileFaceDown"));
    }

    /** What a card in a library is still good for to its owner: lands little once there are enough, a creature for its body. */
    static int use(final Card c, final Player bot) {
        final Player p = c.getOwner();
        return inHand(c, lands(p), p == bot ? colors(p) : forge.card.MagicColor.ALL_COLORS) * 4 + (c.isLand() ? 0 : Choices.worth(c) / 4);
    }

    /** Whether something the card's own owner has in play keeps it from being cast. */
    private static boolean barred(final Card c) {
        final Player p = c.getOwner();
        for (Card by : p.getCardsIn(ZoneType.Battlefield)) {
            for (forge.game.staticability.StaticAbility st : by.getStaticAbilities()) {
                if (st.checkConditions(forge.game.staticability.StaticAbilityMode.CantBeCast) && c.getFirstSpellAbility() != null
                        && forge.game.staticability.StaticAbilityCantBeCast.applyCantBeCastAbility(st, c.getFirstSpellAbility(), c, p)) {
                    return true;
                }
            }
        }
        return false;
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

    /** An ability with its targets, in words that mean the same in the real game and in a copy. */
    static String shot(final SpellAbility sa, final Aim.Targets t) {
        return key(sa.getHostCard(), sa) + " at " + Aim.code(t);
    }

    /** The shots of others that the copy with this play made right after it, in the first deal. */
    List<String> after(final SpellAbility sa, final Map<String, String> with) {
        final Outcome o = seen.get("0 " + play(sa) + " " + with);
        return o == null ? List.of() : List.copyOf(o.shots);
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
        /** Those shots made in the very step of the play, in order. */
        private final List<String> shots = new ArrayList<>();
        private final PhaseType from;
        /** Whether the look has asked what an ability is good for that does nothing by itself. */
        private boolean wanted;

        Use(final Game g, final Player me, final int focus, final PhaseType hold, final SpellAbility play) {
            this.shot = play != null && CarefulPlay.gives(play.getHostCard(), play) ? play.getDescription() : null;
            this.turn = g.getPhaseHandler().getTurn();
            this.hold = hold;
            this.from = g.getPhaseHandler().getPhase();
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
            final Set<String> alike = new HashSet<>();
            for (Pay pay : pays(all)) {
                final SpellAbility sa = pay.sa();
                sa.setXManaCostPaid(pay.x());
                if (phase == PhaseType.UPKEEP && !answer && !CarefulPlay.locks(sa) && !sa.getDescription().equals(shot) || !answer && CarefulPlay.endsTooSoon(sa, phase)
                        || !answer && phase == PhaseType.MAIN1 && drawsForMana(sa) || !answer && sa.getApi() == ApiType.ChooseSource && !fight()
                        || !sa.canPlay() || !SimFallback.payable(sa, me)) {
                    continue;
                }
                final Card c = sa.getHostCard();
                // a careful permanent that is sacrificed for its ability costs what it does as the bot weighs it
                // (Rumbling Crescendo), not its price as a permanent that stays
                final Card priced = c.isInPlay() && (c.getId() == focus || FreedCards.careful(c)) && !c.isCreature() && sacrificed(sa) ? c : null;
                for (Aim.Targets t : Aim.all(sa, me, 8)) {
                    if (!alike.add(Twins.play(sa, pay.x(), t))) {
                        continue;
                    }
                    if (trials-- <= 0 || late(OVER)) {
                        return false; // or the whole copy is cut short: one that stops using what it has says nothing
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
                            if (score == Integer.MIN_VALUE || tries-- <= 0 || trials-- <= 0 || late(OVER)) {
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
                    } else if (score != Integer.MIN_VALUE && best == null && !Repeats.counts(sa, t, me).isEmpty()) {
                        // the same for one paid with cards from hand, Swamps to tap or counters
                        for (int n : Repeats.counts(sa, t, me)) {
                            trials--;
                            final int some = SimFallback.playOut(g, me, sa, priced, true, n);
                            if (some > base + 2) {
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
            final boolean volley = shot != null && g.getPhaseHandler().getTurn() == turn && phase == from;
            final String first = shot(best, aim);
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
            if (done && volley && times == 1) {
                shots.add(first);
            }
            for (SpellAbility mate : team) {
                final String next = shot(mate, aim);
                if (done && mate.canPlay() && Aim.set(mate, aim) && ComputerUtil.handlePlayingSpellAbility(me, mate, null)) {
                    GameSimulator.resolveStack(g, opp);
                    if (volley) {
                        shots.add(next);
                    }
                }
            }
            return done;
        }

        /** Whether creatures attack: "the next time a source of your choice would deal damage this turn" is for then (Nova Pentacle). */
        private boolean fight() {
            return g.getCombat() != null && !g.getCombat().getAttackers().isEmpty();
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
                if (!own) {
                    FollowUp.shots(me, c).stream().filter(sa -> !out.contains(sa)).forEach(out::add);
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
