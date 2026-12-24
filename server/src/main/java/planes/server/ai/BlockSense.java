package planes.server.ai;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.EnumSet;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.function.Predicate;
import java.util.regex.Pattern;

import com.google.common.collect.Table;
import org.apache.commons.lang3.tuple.Pair;

import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilCost;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CounterEnumType;
import forge.game.combat.AttackingBand;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.cost.Cost;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostReveal;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.staticability.StaticAbility;
import forge.game.staticability.StaticAbilityAssignCombatDamageAsUnblocked;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/**
 * Two things Forge gets wrong once it has chosen its blocks ({@link PlaySense#TEAM_BLOCK} and {@link PlaySense#LATE_CHUMP}):
 * it feeds one creature to an attacker that two would have killed, and it feeds creatures to attackers whose damage the
 * player could still take. Both checks only touch the clear cases and leave Forge's blocks alone otherwise.
 */
final class BlockSense {
    private BlockSense() { }

    /** With less life than this after combat the player counts as in danger, as in Forge's profiles for its best levels. */
    private static final int DANGER = 6;
    /** By how much the attacker must be worth more than the creature that may die for it: about one mana's worth of creature. */
    private static final int GAIN = 20;
    /** Creatures worth less than this (a 1/1, a 2/2 token) are chump blockers and nothing else. */
    private static final int WORTH_KEEPING = 150;
    /** What a creature that works for the player without fighting counts on top of its size. */
    private static final int ENGINE = 25;
    /** Limits for boards full of tokens: this runs on the game thread. */
    private static final int MAX_ATTACKERS = 8;
    private static final int MAX_SPARE = 12;
    private static final int MAX_TRIES = 3;

    /** Abilities on the board that can turn a fight around after blocks. */
    private static final Set<ApiType> TRICKS = EnumSet.of(ApiType.Pump, ApiType.PumpAll, ApiType.PutCounter, ApiType.PutCounterAll,
            ApiType.Animate, ApiType.AnimateAll, ApiType.Regenerate, ApiType.PreventDamage, ApiType.Protection, ApiType.ProtectionAll,
            ApiType.DealDamage, ApiType.DamageAll, ApiType.EachDamage, ApiType.Destroy, ApiType.Fight);
    private static final Pattern FIGHTING_KEYWORD =
            Pattern.compile("First Strike|Double Strike|Indestructible|Deathtouch|Trample|Protection|Prevent|switched|Persist|Undying");
    /** What a creature gets past blockers with, or hits harder with. */
    private static final Pattern EVASION = Pattern.compile("(?i)Double Strike|Trample|Flying|Menace|Fear|Intimidate|Horsemanship|Shadow|Skulk|"
            + "walk|Infect|Toxic|Unblockable|can't be blocked");
    private static final Pattern FIGHTING_COUNTER = Pattern.compile("P1P1|M1M1|SHIELD|INDESTRUCTIBLE|EachFromSource");
    /** What a creature may do as it dies that makes killing it a bad deal. */
    private static final Set<ApiType> PAYBACK = EnumSet.of(ApiType.Sacrifice, ApiType.SacrificeAll, ApiType.Destroy, ApiType.DestroyAll,
            ApiType.DealDamage, ApiType.EachDamage, ApiType.DamageAll, ApiType.GainControl, ApiType.SkipPhase, ApiType.SkipTurn);
    /** Triggers that ask about damage a creature deals. */
    private static final Set<TriggerType> DAMAGE = EnumSet.of(TriggerType.DamageDone, TriggerType.DamageDoneOnce, TriggerType.DamageDealtOnce,
            TriggerType.DamageDoneOnceByController, TriggerType.DamageAll);

    // ------------------------------------------------------------------ two blockers where one is not enough

    /**
     * Adds a second blocker where two kill what one only slows down. Forge looks for chump blocks before it looks for
     * double blocks: on 6 life it put Fledgling Djinn (2/2) in front of Juzam Djinn (5/5) while its Djinn of Wishes (4/4)
     * stood idle, and the two together would have killed the Juzam for the same price. Its search for double blocks also
     * ends at the first attacker that has none, so a second pass looks at the attackers nobody blocks.
     *
     * Creatures that block already stay where they are. True if it changed anything.
     */
    static boolean teamBlock(final Player me, final Combat combat) {
        if (!choosesOwnBlocks(me)) {
            return false;
        }
        final List<Card> targets = new ArrayList<>();
        for (Card a : combat.getAttackers()) {
            if (combat.getDefenderPlayerByAttacker(a) == me && killable(a, combat)) {
                targets.add(a);
            }
        }
        if (targets.isEmpty()) {
            return false;
        }
        final List<Trigger> deaths = deathTriggers(me, false);
        targets.removeIf(a -> avenged(a, deaths));
        final List<Card> spare = spareBlockers(me, combat);
        if (spare.isEmpty()) {
            return false;
        }
        List<Target> best = new ArrayList<>();
        for (Card a : targets) {
            best.add(new Target(a, prize(a, deaths), Math.max(0, a.getNetCombatDamage()), ComputerUtilCombat.getDamageToKill(a, true)));
        }
        best.sort(Comparator.comparingInt(Target::prize).reversed());
        best = best.subList(0, Math.min(MAX_ATTACKERS, best.size()));
        final Board board = new Board(me, combat, spare);
        boolean changed = false;
        for (Target t : best) {
            changed |= rescue(board, t);
        }
        for (Target t : best) {
            changed |= ambush(board, t);
        }
        return changed;
    }

    /** An attacker, what it is worth to be rid of it, the damage it deals and the damage that kills it. */
    private record Target(Card card, int prize, int power, int need) { }

    /** What stays the same while {@link #teamBlock} looks at one attacker after another. */
    private static final class Board {
        final Player me;
        final Combat combat;
        /** Creatures that could block and don't, the hardest hitters first. */
        final List<Card> spare;
        final Map<Card, Integer> worth = new HashMap<>();
        final Map<Card, Integer> hit = new HashMap<>();
        /** The one creature worth more than every other, if there is one. */
        final Card best;
        final int margin;
        /** Other players' triggers that a further blocker may set off. */
        final List<Trigger> alarms = new ArrayList<>();
        private final Map<Player, Boolean> tricks = new HashMap<>();

        Board(final Player me, final Combat combat, final List<Card> spare) {
            this.me = me;
            this.combat = combat;
            this.spare = spare;
            Card top = null;
            boolean shared = false;
            for (Card c : me.getCreaturesInPlay()) {
                final int value = worth(c);
                worth.put(c, value);
                if (top == null || value > worth.get(top)) {
                    top = c;
                    shared = false;
                } else if (value == worth.get(top)) {
                    shared = true;
                }
            }
            best = shared ? null : top;
            // with several opponents a trade helps the ones who take no part in it
            margin = me.getOpponents().size() > 1 ? 2 * GAIN : GAIN;
            for (Card c : me.getGame().getCardsIn(List.of(ZoneType.Battlefield, ZoneType.Command))) {
                if (c.getController() == me) {
                    continue;
                }
                for (Trigger t : c.getTriggers()) {
                    switch (t.getMode()) {
                        case AttackerBlocked, AttackerBlockedByCreature, AttackerBlockedOnce, Blocks -> alarms.add(t);
                        default -> { }
                    }
                }
            }
        }

        boolean tricks(final Player p) {
            return tricks.computeIfAbsent(p, BlockSense::hasTrick);
        }

        /** Not to be risked: a commander or the best creature in normal times, and in danger only a commander for something smaller. */
        boolean precious(final Fighter f, final int prize, final boolean danger) {
            return danger ? f.card().isCommander() && f.worth() > prize : f.card() == best || f.card().isCommander();
        }

        boolean alarmed(final Card attacker, final Card blocker) {
            for (Trigger t : alarms) {
                if (t.getMode() == TriggerType.AttackerBlockedOnce
                        || ComputerUtilCombat.combatTriggerWillTrigger(attacker, blocker, t, combat)) {
                    return true;
                }
            }
            // in both directions: Phyrexian Obliterator makes a player pay for every point of damage it takes
            return damageTrigger(attacker, attacker, blocker) || damageTrigger(attacker, blocker, attacker);
        }

        /** Little life would be left if this attacker got through, or a commander is about to deal its last damage. */
        boolean danger(final Card attacker) {
            if (!me.canLoseLife() || me.cantLoseForZeroOrLessLife()) {
                return false;
            }
            int left = ComputerUtilCombat.lifeThatWouldRemain(me, combat);
            if (!combat.getBlockers(attacker).isEmpty() && combat.getDefenderByAttacker(attacker) == me) {
                final int stopped = ComputerUtilCombat.damageIfUnblocked(attacker, me, combat, true);
                left -= attacker.hasKeyword(Keyword.TRAMPLE)
                        ? Math.min(stopped, ComputerUtilCombat.totalShieldDamage(attacker, combat.getBlockers(attacker))) : stopped;
            }
            return left < DANGER || !ComputerUtilCombat.getLifeThreateningCommanders(me, combat).isEmpty();
        }
    }

    /** What a blocker brings to a fight: the damage it deals (and how much of it early), and how much it takes to kill it. */
    private record Fighter(Card card, int worth, int hit, int early, boolean deadly, int soak) { }

    /** A block that looks good, with its price: the less the better, and nothing above zero is worth it. */
    private record Plan(int price, Fighter x, Fighter y) { }

    /** Pass 1: a creature that blocks alone without killing the attacker gets a partner that makes it a kill. */
    private static boolean rescue(final Board board, final Target a) {
        final List<Card> blockers = board.combat.getBlockers(a.card());
        if (blockers.size() != 1) {
            return false;
        }
        final Card b = blockers.get(0);
        if (b.getController() != board.me || board.combat.getAttackersBlockedBy(b).size() != 1) {
            return false;
        }
        if (leavesSoon(b) || ComputerUtilCard.hasActiveUndyingOrPersist(b) || ComputerUtil.canRegenerate(board.me, b)) {
            return false; // no loss if it dies, or it doesn't: the sums below would count it as lost
        }
        final Fighter first = guess(b, a.card(), board);
        final List<Fighter[]> pairs = new ArrayList<>();
        for (Card s : board.spare) {
            pairs.add(new Fighter[] {first, guess(s, a.card(), board)});
        }
        return carryOut(board, a, pairs, true);
    }

    /** Pass 2: an attacker nobody blocks runs into two creatures that only kill it together. */
    private static boolean ambush(final Board board, final Target a) {
        if (!board.combat.getBlockers(a.card()).isEmpty()) {
            return false;
        }
        final List<Fighter> able = new ArrayList<>();
        board.spare.forEach(s -> able.add(guess(s, a.card(), board)));
        final List<Fighter[]> pairs = new ArrayList<>();
        for (int i = 0; i < able.size(); i++) {
            for (int j = i + 1; j < able.size(); j++) {
                pairs.add(new Fighter[] {able.get(i), able.get(j)});
            }
        }
        return carryOut(board, a, pairs, false);
    }

    /** Declares the cheapest of these blocks that is worth it, stands up to a closer look and is legal. */
    private static boolean carryOut(final Board board, final Target target, final List<Fighter[]> pairs, final boolean blocking) {
        final Card a = target.card();
        final Map<Card, Boolean> able = new HashMap<>(); // asking whether a creature can block goes through every card in the game
        final Predicate<Fighter> can = f -> able.computeIfAbsent(f.card(), c -> CombatUtil.canBlock(a, c, board.combat));
        // in danger more blocks are worth it, so what fails this fails anyway, and most attackers end here
        pairs.removeIf(p -> price(board, target, p[0], p[1], blocking, true) > 0 || !blocking && !can.test(p[0]) || !can.test(p[1]));
        if (pairs.isEmpty() || board.tricks(a.getController())
                || blocking && ComputerUtilCombat.attackerWouldBeDestroyed(board.me, a, board.combat)) {
            return false;
        }
        final boolean danger = board.danger(a);
        final List<Plan> plans = new ArrayList<>();
        for (Fighter[] p : pairs) {
            final int price = price(board, target, p[0], p[1], blocking, danger);
            if (price <= 0) {
                plans.add(new Plan(price, p[0], p[1]));
            }
        }
        // of two that cost the same, the one that risks less
        plans.sort(Comparator.comparingInt(Plan::price).thenComparingInt(p -> p.x().worth() + p.y().worth()));
        for (Plan plan : plans.subList(0, Math.min(MAX_TRIES, plans.size()))) {
            final Card x = plan.x().card();
            final Card y = plan.y().card();
            if (board.alarmed(a, x) || board.alarmed(a, y)
                    || price(board, target, measure(x, a, board), measure(y, a, board), blocking, danger) > 0) {
                continue;
            }
            final List<Card> add = blocking ? List.of(y) : List.of(x, y);
            if (join(board, a, add)) {
                board.spare.removeAll(add);
                return true;
            }
        }
        return false;
    }

    /**
     * What the block costs at worst (the attacker's controller picks who dies), less what the attacker is worth. Above zero
     * means no. The first of the two may be blocking already: if it dies there anyway, it is no part of the price.
     */
    private static int price(final Board board, final Target a, final Fighter x, final Fighter y, final boolean blocking, final boolean danger) {
        final int no = Integer.MAX_VALUE;
        final int need = a.need();
        if (need <= 0 || y.hit() <= 0 || !x.deadly() && !y.deadly() && x.hit() + y.hit() < need) {
            return no;
        }
        if (!blocking && (x.hit() <= 0 || x.deadly() || y.deadly() || x.hit() >= need || y.hit() >= need)) {
            return no; // one is enough, and Forge has looked at every single block
        }
        if (x.early() + y.early() >= need) {
            return -a.prize(); // dead before it strikes back
        }
        final boolean xDies = x.soak() <= a.power();
        final boolean yDies = y.soak() <= a.power();
        final boolean lost = blocking && xDies;
        if (xDies && !lost && board.precious(x, a.prize(), danger) || yDies && board.precious(y, a.prize(), danger)) {
            return no;
        }
        if (xDies && yDies && x.soak() + y.soak() <= a.power()) {
            // both may die: only next to a creature that is lost already, and only for a much bigger one
            return lost ? x.worth() + y.worth() - 50 - a.prize() : no;
        }
        final int price = Math.max(xDies ? x.worth() : 0, yDies ? y.worth() : 0) - a.prize();
        if (lost) {
            return price - x.worth() + 2 * GAIN;
        }
        return danger ? price : price + board.margin;
    }

    /** A blocker by its printed numbers, which is cheap: enough to see which blocks are worth a closer look. */
    private static Fighter guess(final Card c, final Card a, final Board board) {
        final int hit = board.hit.computeIfAbsent(c, k -> Math.max(0, k.getNetCombatDamage()));
        final boolean twice = c.hasDoubleStrike();
        final int soak = c.hasKeyword(Keyword.INDESTRUCTIBLE) ? Integer.MAX_VALUE / 4 : a.hasKeyword(Keyword.DEATHTOUCH) ? 1
                : Math.max(1, c.getLethalDamage());
        return new Fighter(c, board.worth.getOrDefault(c, 0), twice ? 2 * hit : hit, twice || c.hasFirstStrike() ? hit : 0,
                hit > 0 && c.hasKeyword(Keyword.DEATHTOUCH), soak);
    }

    /** The same with everything Forge knows about prevented and replaced damage, protection and shields. */
    private static Fighter measure(final Card c, final Card a, final Board board) {
        int hit = c.getNetCombatDamage() <= 0 ? 0 : Math.max(0, ComputerUtilCombat.dealsDamageAsBlocker(a, c));
        if (hit > 0 && ComputerUtilCombat.isCombatDamagePrevented(c, a, hit)) {
            hit = 0;
        }
        final int power = Math.max(0, a.getNetCombatDamage());
        final int soak = power <= 0 || ComputerUtilCombat.isCombatDamagePrevented(a, c, power) ? Integer.MAX_VALUE / 4
                : ComputerUtilCombat.getEnoughDamageToKill(c, power, a, true);
        return new Fighter(c, board.worth.getOrDefault(c, 0), hit, c.hasDoubleStrike() ? hit / 2 : c.hasFirstStrike() ? hit : 0,
                hit > 0 && c.hasKeyword(Keyword.DEATHTOUCH), soak);
    }

    /** Adds these blockers to the attacker, if the whole block is legal and kills it. Otherwise all is as before. */
    private static boolean join(final Board board, final Card a, final List<Card> more) {
        final Combat combat = board.combat;
        final List<Card> added = new ArrayList<>();
        boolean good = false;
        try {
            for (Card c : more) {
                if (!CombatUtil.canBlock(a, c, combat) || CombatUtil.getBlockCost(board.me.getGame(), c, a) != null) {
                    return false;
                }
                added.add(c);
                combat.addBlocker(a, c);
            }
            good = CombatUtil.canAttackerBeBlockedWithAmount(a, combat.getBlockers(a).size(), combat)
                    && CombatUtil.validateBlocks(combat, board.me) == null
                    && ComputerUtilCombat.attackerWouldBeDestroyed(board.me, a, combat);
            return good;
        } finally {
            if (!good) {
                added.forEach(combat::undoBlockingAssignment);
            }
        }
    }

    /** An attacker the plain sums are right for, and whose death is worth something. */
    private static boolean killable(final Card a, final Combat combat) {
        if (a.hasFirstStrike() || a.hasDoubleStrike() || a.hasKeyword(Keyword.INDESTRUCTIBLE) || a.hasKeyword(Keyword.RAMPAGE)
                || a.hasKeyword(Keyword.FLANKING) || a.hasKeyword(Keyword.BUSHIDO) || a.hasKeyword(Keyword.BANDING)
                || a.hasKeyword(Keyword.BANDSWITH) || ComputerUtilCard.hasActiveUndyingOrPersist(a)
                || a.isWitherDamage()) { // it leaves its mark on both blockers, whichever of them dies
            return false;
        }
        if (a.hasSVar("SacMe") || leavesSoon(a) || a.isEquippedBy("Godsend") || a.getCounters(CounterEnumType.SHIELD) > 0
                || a.getShieldCount() > 0 && a.canBeShielded()) {
            return false;
        }
        for (Card aura : a.getEnchantedBy()) {
            if (aura.hasKeyword(Keyword.UMBRA_ARMOR)) {
                return false;
            }
        }
        return alone(a, combat) && CombatUtil.canAttackerBeBlockedWithAmount(a, 2, combat);
    }

    /** Creatures that stand idle, can still block, and hit back. */
    private static List<Card> spareBlockers(final Player me, final Combat combat) {
        final List<Card> spare = new ArrayList<>();
        for (Card c : me.getCreaturesInPlay()) {
            if (c.getNetCombatDamage() > 0 && !combat.isBlocking(c) && CombatUtil.canBlock(c, combat)
                    && !"True".equals(c.getSVar("SacrificeEndCombat")) && !hasTrigger(c, TriggerType.Blocks)
                    && !LongLook.pricedBlock(c)) { // Flesh Reaver's own damage, which the look ahead weighs
                spare.add(c);
            }
        }
        spare.sort(Comparator.comparingInt(Card::getNetCombatDamage).reversed());
        return spare.size() > MAX_SPARE ? new ArrayList<>(spare.subList(0, MAX_SPARE)) : spare;
    }

    /**
     * What it is worth to be rid of the attacker. Forge's value of a creature counts a pump until end of turn and the
     * equipment, which stays: a 1/1 with a sword is no reason to give up a 3/3.
     */
    private static int prize(final Card a, final List<Trigger> deaths) {
        final Set<Long> passing = new HashSet<>(Set.of(0L)); // boosts of spells and abilities; a static ability's have its id
        for (Card gear : a.getEquippedBy()) {
            for (StaticAbility st : gear.getStaticAbilities()) {
                passing.add((long) st.getId());
            }
        }
        int value = ComputerUtilCard.evaluateCreature(a);
        for (Table.Cell<Long, Long, Pair<Integer, Integer>> boost : a.getPTBoostTable().cellSet()) {
            if (passing.contains(boost.getColumnKey())) {
                value -= 15 * Math.max(0, boost.getValue().getLeft()) + 10 * Math.max(0, boost.getValue().getRight());
            }
        }
        for (Trigger t : deaths) {
            value -= mourns(t, a) ? 2 * GAIN : 0;
        }
        return value;
    }

    /**
     * Somebody else pays when this creature dies: Keiga takes the best creature, Grave Pact asks for one, Stalking Vengeance
     * deals the dead creature's power to a player. Or it comes right back.
     */
    private static boolean avenged(final Card a, final List<Trigger> deaths) {
        for (Trigger t : deaths) {
            if (mourns(t, a) && (burns(t.ensureAbility(), 0) || anyPart(t.ensureAbility(), BlockSense::paysBack, 0))) {
                return true;
            }
        }
        return false;
    }

    private static boolean paysBack(final SpellAbility sa) {
        if (sa.getApi() == ApiType.ChangeZone) {
            return "Battlefield".equals(sa.getParam("Destination")) && sa.getParamOrDefault("Origin", "Graveyard").contains("Graveyard");
        }
        return sa.getApi() != null && PAYBACK.contains(sa.getApi());
    }

    // ------------------------------------------------------------------ chump blocks that can wait

    /**
     * Takes back a chump block the player doesn't need yet. As soon as an attack would leave less than 6 life, Forge feeds
     * a creature to it: on 13 life it gave its Skyhunter Skirmisher (flying, double strike) to a lone Knight of the
     * Reliquary (9/9) rather than go to 4, with the opponent on 7. The creature can still do that next turn, and until then
     * it can attack or block together with another.
     *
     * Only where the life is surely safe: enough of it is left, the opponents have shown nothing that takes life without
     * combat, and their creatures can't finish the player next turn. One block in a combat, the one that stops the least
     * damage. True if it changed anything.
     */
    static boolean lateChump(final Player me, final Combat combat, final Predicate<Card> meant) {
        if (!choosesOwnBlocks(me) || !me.canLoseLife() || me.cantLoseForZeroOrLessLife()
                || me.isMonarch() || me.hasInitiative()) { // any combat damage would hand those over
            return false;
        }
        final List<Trigger> deaths = deathTriggers(me, true);
        final List<Card> chumped = new ArrayList<>();
        for (Card a : combat.getAttackersOf(me)) {
            final List<Card> blockers = combat.getBlockers(a);
            if (blockers.size() == 1 && !meant.test(a) && !meant.test(blockers.get(0)) && justDies(blockers.get(0), a, me, combat, deaths) && harmless(a, me, combat)) {
                chumped.add(a);
            }
        }
        if (chumped.isEmpty() || bleeds(me)) {
            return false;
        }
        for (Player p : me.getOpponents()) {
            if (surprises(p, combat) || hasReach(p)) {
                return false;
            }
        }
        final Map<Card, Integer> hit = new HashMap<>();
        chumped.forEach(a -> hit.put(a, ComputerUtilCombat.damageIfUnblocked(a, me, combat, false)));
        chumped.sort(Comparator.comparingInt(hit::get));
        for (Card a : chumped.subList(0, Math.min(MAX_TRIES, chumped.size()))) {
            final Card b = combat.getBlockers(a).get(0);
            boolean good = false;
            combat.undoBlockingAssignment(b);
            try {
                good = survives(me, combat) && CombatUtil.validateBlocks(combat, me) == null;
            } finally {
                if (!good) {
                    combat.addBlocker(a, b);
                }
            }
            if (good) {
                return true;
            }
        }
        return false;
    }

    /** The blocker dies, the attacker doesn't, and nothing about it makes that a good deal. */
    private static boolean justDies(final Card b, final Card a, final Player me, final Combat combat, final List<Trigger> deaths) {
        if (b.getController() != me || combat.getAttackersBlockedBy(b).size() != 1 || !alone(a, combat)
                || worth(b) < WORTH_KEEPING) {
            return false;
        }
        if (b.hasSVar("SacMe") || b.hasSVar("SacMeAfterBlock") || leavesSoon(b) || ComputerUtilCard.hasActiveUndyingOrPersist(b)
                || b.hasKeyword(Keyword.LIFELINK) || b.isWitherDamage() || hasTrigger(b, TriggerType.Blocks)) {
            return false;
        }
        for (Trigger t : deaths) { // a card, a token or a drain for the dead creature; two life are no reason to lose one
            if (mourns(t, b) && anyPart(t.ensureAbility(), sa -> sa.getApi() != ApiType.GainLife, 0)) {
                return false;
            }
        }
        for (Trigger t : b.getTriggers()) {
            if (DAMAGE.contains(t.getMode())) {
                return false;
            }
        }
        // with the abilities both sides can pay for (a blocker that regenerates or pumps itself is no chump)
        return ComputerUtilCombat.blockerWouldBeDestroyed(me, b, combat) && !ComputerUtilCombat.attackerWouldBeDestroyed(me, a, combat)
                && ComputerUtilCombat.canDestroyBlocker(me, b, a, combat, false, true)
                && !ComputerUtilCombat.canDestroyAttacker(me, a, b, combat, false, true);
    }

    /** An attacker that costs the player life when it gets through, and nothing else. */
    private static boolean harmless(final Card a, final Player me, final Combat combat) {
        return !a.hasKeyword(Keyword.LIFELINK) && !a.hasSVar("LikeLifeLink") && !a.isInfectDamage(me) && !a.hasKeyword(Keyword.TOXIC)
                && !a.hasKeyword(Keyword.POISONOUS) && !a.hasSVar("MustBeBlocked") && !a.hasEncodedCard() && !damageTrigger(a, a, me);
    }

    /** With the blocks as they are now: enough life after this combat, and the opponents' next attacks don't kill either. */
    private static boolean survives(final Player me, final Combat combat) {
        int enough = me.getGame().getRules().hasCommander() ? 4 : 3;
        for (Player p : me.getOpponents()) {
            if (!p.getCardsIn(ZoneType.Hand).isEmpty()) {
                enough++; // out of reach of a Lightning Bolt
                break;
            }
        }
        final int life = ComputerUtilCombat.lifeThatWouldRemain(me, combat);
        if (life < enough || !ComputerUtilCombat.getLifeThreateningCommanders(me, combat).isEmpty()) {
            return false;
        }
        final List<Card> home = new ArrayList<>();
        for (Card c : me.getCreaturesInPlay()) {
            if (CombatUtil.canBlock(c) && !(combat.isBlocking(c) && ComputerUtilCombat.blockerWouldBeDestroyed(me, c, combat))) {
                home.add(c);
            }
        }
        int swing = 0;
        int poison = ComputerUtilCombat.resultingPoison(me, combat);
        // every opponent may attack before the player untaps, and a blocker stops only one of them
        final List<Card> plain = new ArrayList<>();
        final List<Card> evasive = new ArrayList<>(); // what one blocker doesn't stop counts in full
        for (Player p : me.getOpponents()) {
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                if (!c.isCreature()) {
                    swing += c.getType().hasSubtype("Vehicle") ? Math.max(0, c.getCurrentPower()) : 0;
                    continue;
                }
                if (!ComputerUtilCombat.canAttackNextTurn(c, me)
                        || combat.isAttacking(c) && ComputerUtilCombat.attackerWouldBeDestroyed(me, c, combat)) {
                    continue;
                }
                if (c.isCommander()) {
                    final int now = combat.isAttacking(c, me) ? ComputerUtilCombat.getAttack(c) : 0;
                    if (me.getCommanderDamage(c) + now + ComputerUtilCombat.getAttack(c) >= 21) {
                        return false;
                    }
                }
                (c.hasKeyword(Keyword.TRAMPLE) || CombatUtil.getMinNumBlockersForAttacker(c, me) > 1
                        || StaticAbilityAssignCombatDamageAsUnblocked.assignCombatDamageAsUnblocked(c) ? evasive : plain).add(c);
                poison += ComputerUtilCombat.poisonIfUnblocked(c, me);
            }
        }
        swing += CombatMath.heldDamage(plain, home, me) + CombatMath.heldDamage(evasive, new ArrayList<>(), me);
        return life - swing >= 2 && poison < me.getGame().getRules().getPoisonCountersToLose();
    }

    /** The player's own permanents cost life every turn (Fledgling Djinn). */
    private static boolean bleeds(final Player me) {
        for (Card c : me.getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : c.getTriggers()) {
                if (hurtsOwner(t)) {
                    return true;
                }
            }
        }
        return false;
    }

    private static boolean hurtsOwner(final Trigger t) {
        return t.getMode() == TriggerType.Phase && anyPart(t.ensureAbility(), sa -> (sa.getApi() == ApiType.LoseLife || sa.getApi() == ApiType.DealDamage)
                && !sa.usesTargeting() && sa.getParamOrDefault("Defined", "You").matches("You|Player"), 0);
    }

    /**
     * The next attack can be worse than the creatures on the table look now: a land that becomes a creature, a firebreather
     * whose player is out of mana this turn, an equipment that can go to another creature, a pump when something attacks.
     */
    private static boolean surprises(final Player p, final Combat combat) {
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (sa.isActivatedAbility() && !sa.isManaAbility() && anyPart(sa, BlockSense::swells, 0)) {
                    return true;
                }
            }
            for (StaticAbility st : c.getStaticAbilities()) {
                if (c.isEquipment() && st.hasParam("AddPower")) {
                    return true;
                }
            }
            for (Trigger t : c.getTriggers()) {
                final boolean attack = switch (t.getMode()) {
                    case Attacks, AttackersDeclared, AttackersDeclaredOneTarget -> true;
                    default -> false;
                };
                // what this attack has set off already is part of the numbers on the table, except for new creatures each time
                final boolean seen = p == combat.getAttackingPlayer()
                        && (!attack || combat.isAttacking(c) || !t.getParamOrDefault("ValidCard", "").startsWith("Card.Self"));
                if (attack && anyPart(t.ensureAbility(), sa -> sa.getApi() == ApiType.Token || sa.getApi() == ApiType.CopyPermanent, 0)
                        || !seen && (attack || t.getMode() == TriggerType.Phase) && anyPart(t.ensureAbility(), BlockSense::swells, 0)
                        || t.getMode() == TriggerType.ChangesZone && t.getParamOrDefault("ValidCard", "").startsWith("Land")
                        && anyPart(t.ensureAbility(), BlockSense::swells, 0)) {
                    return true;
                }
            }
        }
        return false;
    }

    /** Makes a creature bigger or harder to block, or takes a blocker away. */
    private static boolean swells(final SpellAbility sa) {
        final ApiType api = sa.getApi();
        if (api == ApiType.Pump || api == ApiType.PumpAll) {
            return !sa.getParamOrDefault("NumAtt", "-").startsWith("-") || EVASION.matcher(sa.getParamOrDefault("KW", "")).find();
        }
        if (api == ApiType.PutCounter || api == ApiType.PutCounterAll) {
            return sa.getParamOrDefault("CounterType", "P1P1").contains("P1P1");
        }
        if (api == ApiType.Effect) {
            return EVASION.matcher(sa.getParamOrDefault("StaticAbilities", "")).find();
        }
        if (api == ApiType.Animate || api == ApiType.AnimateAll) {
            return true;
        }
        return sa.usesTargeting() && (api == ApiType.DealDamage || api == ApiType.Destroy || api == ApiType.Tap || api == ApiType.TapOrUntap);
    }

    /** The player has shown something that takes life without combat: a burn spell in the graveyard, a pinger, a drain. */
    private static boolean hasReach(final Player p) {
        for (Card c : p.getCardsIn(List.of(ZoneType.Battlefield, ZoneType.Command, ZoneType.Graveyard))) {
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (burns(sa, 0)) {
                    return true;
                }
            }
            for (Trigger t : c.getTriggers()) {
                if (burns(t.ensureAbility(), 0)) {
                    return true;
                }
            }
        }
        return false;
    }

    private static boolean burns(final SpellAbility root, final int depth) {
        boolean aimed = false; // an earlier part of the ability targets a player
        for (SpellAbility sa = root; sa != null; sa = sa.getSubAbility()) {
            final boolean player = sa.usesTargeting() && sa.getTargetRestrictions().canTgtPlayer();
            aimed |= player;
            final String who = sa.getParamOrDefault("Defined", "You");
            final ApiType api = sa.getApi();
            if (api == ApiType.LoseLife || api == ApiType.SetLife || api == ApiType.Poison) {
                if (player || !who.startsWith("You") && !who.equals("Self")) {
                    return true;
                }
            } else if (api == ApiType.DealDamage || api == ApiType.EachDamage || api == ApiType.DamageAll) {
                if (player || sa.hasParam("ValidPlayers") || who.contains("Player") || who.contains("Opponent") || who.contains("Controller")
                        || who.contains("Owner") || aimed && who.contains("Target")) {
                    return true;
                }
            }
            if (depth < 2) { // the modes of a charm, the branches of a condition
                final List<SpellAbility> parts = new ArrayList<>(sa.getAdditionalAbilities().values());
                sa.getAdditionalAbilityLists().values().forEach(parts::addAll);
                for (SpellAbility part : parts) {
                    if (burns(part, depth + 1)) {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ both

    /** Not when an effect lets somebody else choose the blocks (Odric), and not for a team that blocks as one. */
    private static boolean choosesOwnBlocks(final Player me) {
        return (me.getDeclaresBlockers() == null || me.getDeclaresBlockers() == me) && !me.isControlled()
                && !me.getGame().getRules().hasSharedTeamTurns();
    }

    private static boolean alone(final Card attacker, final Combat combat) {
        final AttackingBand band = combat.getBandOfAttacker(attacker);
        return band != null && band.getAttackers().size() == 1;
    }

    /**
     * What losing the player's own creature means. Forge's value is nearly all power and toughness, so a Tendershoot Dryad
     * is a mere 2/2 to it: a creature that does something while it just stands there counts for more.
     */
    private static int worth(final Card c) {
        final int value = ComputerUtilCard.evaluateCreature(c);
        for (Trigger t : c.getTriggers()) {
            if (t.hasParam("TriggerZones") && t.getParam("TriggerZones").contains("Battlefield")
                    && !t.getParamOrDefault("ValidCard", "").startsWith("Card.Self") && !DAMAGE.contains(t.getMode()) && !hurtsOwner(t)) {
                return value + ENGINE;
            }
        }
        for (StaticAbility st : c.getStaticAbilities()) {
            if (st.hasParam("Affected") && !st.getParam("Affected").startsWith("Card.Self")) {
                return value + ENGINE;
            }
        }
        return value;
    }

    /** The creature is gone after this turn, or as good as gone, whatever happens in combat. */
    private static boolean leavesSoon(final Card c) {
        return c.hasSVar("EndOfTurnLeavePlay") || "True".equals(c.getSVar("SacrificeEndCombat"))
                || c.hasKeyword(Keyword.VANISHING) && c.getCounters(CounterEnumType.TIME) <= 1
                || c.hasKeyword(Keyword.FADING) && c.getCounters(CounterEnumType.FADE) == 0;
    }

    private static boolean hasTrigger(final Card c, final TriggerType mode) {
        for (Trigger t : c.getTriggers()) {
            if (t.getMode() == mode) {
                return true;
            }
        }
        return false;
    }

    /** The triggers that look for creatures that die, on the player's own side or on everybody else's. */
    private static List<Trigger> deathTriggers(final Player me, final boolean own) {
        final List<Trigger> found = new ArrayList<>();
        for (Card c : me.getGame().getCardsIn(List.of(ZoneType.Battlefield, ZoneType.Command))) {
            if (c.getController() == me != own) {
                continue;
            }
            for (Trigger t : c.getTriggers()) {
                if ((t.getMode() == TriggerType.ChangesZone || t.getMode() == TriggerType.ChangesZoneAll)
                        && t.getParamOrDefault("Origin", "Any").matches("Any|.*Battlefield.*")
                        && t.getParamOrDefault("Destination", "Any").matches("Any|.*Graveyard.*")) {
                    found.add(t);
                }
            }
        }
        return found;
    }

    /** One of these triggers goes off when this creature dies. */
    private static boolean mourns(final Trigger t, final Card c) {
        return t.matchesValidParam(t.getMode() == TriggerType.ChangesZoneAll ? "ValidCards" : "ValidCard", c);
    }

    /** True if a part of the ability passes the test: the ones after the first, the modes of a charm, the branches of a condition. */
    private static boolean anyPart(final SpellAbility root, final Predicate<SpellAbility> test, final int depth) {
        for (SpellAbility sa = root; sa != null; sa = sa.getSubAbility()) {
            if (test.test(sa)) {
                return true;
            }
            if (depth < 2) {
                final List<SpellAbility> parts = new ArrayList<>(sa.getAdditionalAbilities().values());
                sa.getAdditionalAbilityLists().values().forEach(parts::addAll);
                for (SpellAbility part : parts) {
                    if (anyPart(part, test, depth + 1)) {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /**
     * Something on the attacker's side happens when this damage is dealt, or when the attacker gets past the blockers (a
     * sword, a renown creature, Coastal Piracy).
     */
    private static boolean damageTrigger(final Card attacker, final Card source, final Object target) {
        final Player owner = attacker.getController();
        final List<Card> sources = new ArrayList<>();
        owner.getCardsIn(List.of(ZoneType.Battlefield, ZoneType.Command)).forEach(sources::add);
        attacker.getAttachedCards().forEach(sources::add);
        for (Card c : sources) {
            for (Trigger t : c.getTriggers()) {
                final TriggerType mode = t.getMode();
                if (target instanceof Player) {
                    if (mode == TriggerType.AttackerUnblockedOnce || mode == TriggerType.LifeLost || mode == TriggerType.LifeLostAll
                            || mode == TriggerType.AttackerUnblocked && t.matchesValidParam("ValidCard", attacker)) {
                        return true;
                    }
                }
                if (DAMAGE.contains(mode) && !"False".equalsIgnoreCase(t.getParam("CombatDamage"))
                        && (mode == TriggerType.DamageDoneOnceByController || t.matchesValidParam("ValidSource", source))
                        && t.matchesValidParam("ValidTarget", target)) {
                    return true;
                }
            }
        }
        return false;
    }

    /** An ability on the board that the player can pay for now and that changes who wins a fight, as anyone can see. */
    private static boolean hasTrick(final Player p) {
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (!sa.isActivatedAbility() || sa.isPwAbility() || sa.isManaAbility() || sa.hasParam("SorcerySpeed")
                        || sa.hasParam("ActivationZone") || !anyPart(sa, BlockSense::turnsFight, 0)) {
                    continue;
                }
                // what is in the hand is not for the bot to know: a card to discard is as good as paid
                final Cost cost = sa.getPayCosts();
                if (cost != null && (cost.hasSpecificCostType(CostDiscard.class) || cost.hasSpecificCostType(CostReveal.class))) {
                    if (!p.getCardsIn(ZoneType.Hand).isEmpty()) {
                        return true;
                    }
                } else if (ComputerUtilCost.canPayCost(sa, p, false)) {
                    return true;
                }
            }
        }
        return false;
    }

    /** One part of such an ability. Temur Sabertooth's first part returns a creature, only the second makes it indestructible. */
    private static boolean turnsFight(final SpellAbility sa) {
        final ApiType api = sa.getApi();
        if (api == null || !TRICKS.contains(api)) {
            return false;
        }
        return switch (api) {
            case Pump, PumpAll -> sa.hasParam("NumAtt") || sa.hasParam("NumDef") || FIGHTING_KEYWORD.matcher(sa.getParamOrDefault("KW", "")).find();
            case PutCounter, PutCounterAll -> FIGHTING_COUNTER.matcher(sa.getParamOrDefault("CounterType", "P1P1")).find();
            case Animate -> sa.usesTargeting() || sa.getHostCard().isCreature(); // Figure of Destiny grows, a land that wakes up doesn't matter
            default -> true;
        };
    }
}
