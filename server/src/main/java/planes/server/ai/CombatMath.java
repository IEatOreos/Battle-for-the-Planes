package planes.server.ai;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

import forge.ai.AiAttackController;
import forge.ai.ComputerUtilCombat;
import forge.game.Game;
import forge.game.GameType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardLists;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.staticability.StaticAbility;
import forge.game.staticability.StaticAbilityAssignCombatDamageAsUnblocked;
import forge.game.staticability.StaticAbilityBlockRestrict;
import forge.game.staticability.StaticAbilityCantAttackBlock;
import forge.game.staticability.StaticAbilityMode;
import forge.game.zone.ZoneType;

/**
 * Damage sums for a whole attack. There are two, because the two sides need to be wrong in different directions: for the
 * attacker {@link #sureDamage} is never too high, for the defender {@link #heldDamage} is never too low, as it comes from
 * blocks that can really be declared.
 */
public final class CombatMath {
    /** Counts as damage nobody survives: the hit that brings a commander to 21. */
    static final int LOST = 100_000;

    private CombatMath() { }

    /** The damage an attack with these creatures does to the player whatever they block with (tricks aside). */
    public static int sureDamage(final List<Card> attackers, final Player defender) {
        return attack(attackers, hits(attackers, defender), defender).least(null);
    }

    /**
     * The least damage the defender can take from these attackers with these blockers: the most damage is stopped by a
     * matching that takes the hardest hitters first. A creature that can block several is counted that many times. The
     * extra blocker that menace asks for only counts where there aren't enough blockers at all, and all blockers together
     * may stand in front of each trampler, so the sum is never too high for the attacker.
     */
    public static int leastDamage(final List<Card> attackers, final List<Card> blockers, final Player defender) {
        return new Swing(attackers, hits(attackers, defender), blockers, defender, false).least(null);
    }

    /**
     * The damage the defender takes with the best blocks found that can be declared: two creatures for an attacker with
     * menace, and each blocker in front of one trampler only.
     */
    public static int heldDamage(final List<Card> attackers, final List<Card> blockers, final Player defender) {
        final int[] hit = hits(attackers, defender);
        return new Swing(attackers, hit, blockers, defender, false).held(hit, null);
    }

    /** The blocks behind {@link #heldDamage}, as pairs of attacker and blocker, with the pumps Forge expects counted in. */
    static List<Card[]> bestBlocks(final List<Card> attackers, final List<Card> blockers, final Player defender) {
        final int[] hit = new int[attackers.size()];
        for (int a = 0; a < hit.length; a++) {
            hit[a] = ComputerUtilCombat.damageIfUnblocked(attackers.get(a), defender, null, false);
        }
        final boolean[][] plan = new Swing(attackers, hit, blockers, defender, false).blocks(hit, null);
        final List<Card[]> pairs = new ArrayList<>();
        for (int a = 0; a < hit.length; a++) {
            for (int b = 0; b < blockers.size(); b++) {
                if (plan[a][b]) {
                    pairs.add(new Card[] {attackers.get(a), blockers.get(b)});
                }
            }
        }
        return pairs;
    }

    /** An attack right now that hits this hard, against everything the player can block with. */
    static Swing attack(final List<Card> attackers, final int[] hits, final Player defender) {
        final List<Card> blockers = new ArrayList<>();
        for (Card c : defender.getCreaturesInPlay()) {
            if (CombatUtil.canBlock(c)) {
                blockers.add(c);
            }
        }
        // creature lands and vehicles the player can pay for right now, as Forge's own attack logic counts them
        final List<Card> creatures = defender.getCreaturesInPlay();
        for (Card c : AiAttackController.getOpponentCreatures(defender)) {
            if (!creatures.contains(c) && CombatUtil.canBlock(c)) {
                blockers.add(c);
            }
        }
        return new Swing(attackers, hits, blockers, defender, false);
    }

    /**
     * What attackers that are declared, but not yet on their way, will deal: with exalted for one that attacks alone and
     * with what a creature gets for attacking. Battlegrace Angel, 4/4, attacked alone with seven times exalted for 11.
     */
    static int[] declaredHits(final List<Card> attackers, final Player defender, final Player me, final boolean alone) {
        final Combat before = new Combat(me); // Forge leaves out the attack triggers of creatures that are attacking already
        final int exalted = alone ? 0 : CardLists.getAmountOfKeyword(me.getCardsIn(ZoneType.Battlefield), Keyword.EXALTED);
        final int[] hit = new int[attackers.size()];
        for (int a = 0; a < hit.length; a++) {
            final Card attacker = attackers.get(a);
            hit[a] = damage(attacker, defender, Math.max(0, ComputerUtilCombat.attackerDamageBonus(attacker, before, true) - exalted));
        }
        return hit;
    }

    static int[] hits(final List<Card> attackers, final Player defender) {
        final int[] hit = new int[attackers.size()];
        for (int a = 0; a < hit.length; a++) {
            hit[a] = damage(attackers.get(a), defender, 0);
        }
        return hit;
    }

    /**
     * What the creature deals as it stands, with this much more power. Forge's own estimate also counts pumps it might get,
     * and gives every attacker in a group the exalted bonus that only a lone attacker has.
     */
    static int damage(final Card attacker, final Player defender, final int bonus) {
        final int power = attacker.getNetCombatDamage() + bonus;
        if (power <= 0 || attacker.isInfectDamage(defender) || !defender.canLoseLife()
                || ComputerUtilCombat.isCombatDamagePrevented(attacker, defender, power)) {
            return 0;
        }
        final int dealt = ComputerUtilCombat.predictDamageTo(defender, power, attacker, true);
        return attacker.hasDoubleStrike() ? dealt * 2 : dealt;
    }

    /** The damage the player already has from this commander, or -1 if the creature is none or the format doesn't count it. */
    static int commanderDamage(final Card attacker, final Player defender) {
        return attacker.isCommander() && defender.getGame().getRules().hasAppliedVariant(GameType.Commander)
                ? defender.getCommanderDamage(attacker) : -1;
    }

    /** The damage, with {@link #LOST} on top if it is the end by commander damage. dealt: the commander's damage so far, or -1. */
    static int price(final int damage, final int dealt) {
        return damage + (damage > 0 && dealt >= 0 && dealt + damage >= 21 ? LOST : 0);
    }

    /**
     * One attack on one player, looked at once so that many choices of attackers and blockers can be compared: asking Forge
     * whether a creature can block another goes through every card in the game.
     */
    static final class Swing {
        final List<Card> attackers;
        final List<Card> blockers;
        /** What each attacker deals to the player when nobody blocks it. */
        final int[] hit;
        /** Which attacker (first index) can be blocked by which creature at all. */
        final boolean[][] can;
        /** The same without blocks that cost something or don't stop the damage. */
        final boolean[][] stops;
        /** How many creatures an attacker needs in front of it, and how many it allows. */
        final int[] min;
        final int[] max;
        final boolean[] tramples;
        /** The damage a trampler has to give to a blocker. */
        final int[][] soak;
        /** The most that blocks can take away from an attacker's damage. */
        final int[] most;
        /** How many attackers a creature can block. */
        final int[] times;
        /** The damage the player already has from this commander, or -1. */
        final int[] commander;
        /** How many creatures may block at all (Silent Arbiter). */
        private int allowed = Integer.MAX_VALUE;

        /** An empty table, every attacker with one point of damage. */
        Swing(final int attackers, final int blockers) {
            this(Collections.emptyList(), new int[attackers], Collections.emptyList(), blockers);
            Arrays.fill(hit, 1);
            Arrays.fill(most, 1);
        }

        private Swing(final List<Card> attackers, final int[] hit, final List<Card> blockers, final int width) {
            this.attackers = attackers;
            this.blockers = blockers;
            this.hit = hit;
            can = new boolean[hit.length][width];
            stops = new boolean[hit.length][width];
            soak = new int[hit.length][width];
            min = new int[hit.length];
            max = new int[hit.length];
            most = new int[hit.length];
            commander = new int[hit.length];
            tramples = new boolean[hit.length];
            times = new int[width];
            Arrays.fill(min, 1);
            Arrays.fill(max, Integer.MAX_VALUE);
            Arrays.fill(times, 1);
            Arrays.fill(commander, -1);
        }

        /** nextTurn: the attack comes after the blockers have untapped and healed. */
        Swing(final List<Card> attackers, final int[] hit, final List<Card> blockers, final Player defender, final boolean nextTurn) {
            this(attackers, hit, blockers, blockers.size());
            final Game game = defender.getGame();
            final List<StaticAbility> evasion = new ArrayList<>();
            boolean costs = false;
            final CardCollection sources = new CardCollection(attackers);
            sources.addAll(blockers);
            sources.addAll(game.getCardsIn(ZoneType.STATIC_ABILITIES_SOURCE_ZONES));
            for (Card c : sources) {
                for (StaticAbility st : c.getStaticAbilities()) {
                    if (st.checkConditions(StaticAbilityMode.CantBlockBy)) {
                        evasion.add(st);
                    }
                    costs |= st.checkMode(StaticAbilityMode.CantBlockUnless);
                }
            }
            final boolean[] able = new boolean[blockers.size()];
            for (int b = 0; b < able.length; b++) {
                final Card blocker = blockers.get(b);
                able[b] = CombatUtil.canBlock(blocker, nextTurn);
                times[b] = blocker.canBlockAny() ? Math.max(1, hit.length) : 1 + Math.max(0, blocker.canBlockAdditional());
            }
            for (int a = 0; a < hit.length; a++) {
                final Card attacker = attackers.get(a);
                tramples[a] = attacker.hasKeyword(Keyword.TRAMPLE);
                min[a] = CombatUtil.getMinNumBlockersForAttacker(attacker, defender);
                max[a] = StaticAbilityCantAttackBlock.getMinMaxBlocker(attacker, defender).getRight();
                commander[a] = commanderDamage(attacker, defender);
                final boolean ignoresBlocks = StaticAbilityAssignCombatDamageAsUnblocked.assignCombatDamageAsUnblocked(attacker, true)
                        || StaticAbilityAssignCombatDamageAsUnblocked.assignCombatDamageAsUnblocked(attacker, false);
                final boolean deadly = attacker.hasKeyword(Keyword.DEATHTOUCH);
                final List<StaticAbility> own = evasion.stream().filter(st -> st.matchesValidParam("ValidAttacker", attacker)).toList();
                int guards = 0;
                int tough = 0;
                int first = 0;
                for (int b = 0; b < able.length; b++) {
                    final Card blocker = blockers.get(b);
                    can[a][b] = able[b]
                            && own.stream().noneMatch(st -> StaticAbilityCantAttackBlock.applyCantBlockByAbility(st, attacker, blocker));
                    if (!can[a][b]) {
                        continue;
                    }
                    stops[a][b] = !ignoresBlocks && (!costs || CombatUtil.getBlockCost(game, blocker, attacker) == null);
                    guards++;
                    if (tramples[a]) {
                        final int body = nextTurn ? blocker.getNetToughness() : ComputerUtilCombat.shieldDamage(attacker, blocker);
                        soak[a][b] = Math.max(0, deadly ? Math.min(1, body) : body);
                        tough += Math.max(0, blocker.getNetToughness()) + blocker.getKeywordMagnitude(Keyword.BUSHIDO);
                        if ((blocker.hasFirstStrike() || blocker.hasDoubleStrike()) && blocker.getNetCombatDamage() > 0) {
                            first += blocker.hasKeyword(Keyword.DEATHTOUCH) ? attacker.getNetToughness() : blocker.getNetCombatDamage();
                        }
                    }
                }
                if (guards < min[a]) {
                    most[a] = 0; // two creatures are needed and there is one
                } else if (!tramples[a]) {
                    most[a] = hit[a];
                } else if (first < attacker.getNetToughness() - attacker.getDamage()) {
                    most[a] = Math.min(hit[a], tough);
                } else { // first strikers may kill it before it deals its damage, or its second damage
                    most[a] = attacker.hasDoubleStrike() ? Math.min(hit[a], (hit[a] + 1) / 2 + tough)
                            : attacker.hasFirstStrike() ? Math.min(hit[a], tough) : hit[a];
                }
            }
            allowed = StaticAbilityBlockRestrict.blockRestrictNum(defender);
        }

        /** The damage the chosen attackers (null: all) do whatever the defender blocks, never too high. */
        int least(final boolean[] on) {
            int total = 0;
            final List<Integer> order = new ArrayList<>();
            for (int a = 0; a < hit.length; a++) {
                if (on == null || on[a]) {
                    total += hit[a];
                    if (most[a] > 0) {
                        order.add(a);
                    }
                }
            }
            order.sort((x, y) -> most[y] - most[x]);
            final boolean[][] plan = new boolean[hit.length][times.length];
            final int[] left = times.clone();
            for (int a : order) {
                if (place(a, can, plan, left, new boolean[times.length])) {
                    total -= most[a];
                }
            }
            return total;
        }

        /** One of the chosen attackers (null: all) is a commander whose damage reaches 21 whatever the defender blocks. */
        boolean commanderKills(final boolean[] on) {
            for (int a = 0; a < hit.length; a++) {
                if ((on == null || on[a]) && price(hit[a] - most[a], commander[a]) >= LOST) {
                    return true;
                }
            }
            return false;
        }

        /** The life the defender can gain from lifelink while blocking the chosen attackers (null: all). It comes in time to save them. */
        int lifelink(final boolean[] on, final Player defender) {
            int gain = 0;
            for (int b = 0; b < times.length; b++) {
                if (!blockers.get(b).hasKeyword(Keyword.LIFELINK)) {
                    continue;
                }
                for (int a = 0; a < hit.length; a++) {
                    if ((on == null || on[a]) && can[a][b]) {
                        gain += Math.max(0, ComputerUtilCombat.getAttack(blockers.get(b)));
                        break;
                    }
                }
            }
            return gain > 0 && defender.canGainLife() ? gain : 0;
        }

        /** The damage left after the best blocks found with the creatures at home (null: all) if the attackers hit this hard. */
        int held(final int[] hits, final boolean[] home) {
            return taken(blocks(hits, home), hits);
        }

        /**
         * Blocks the defender can declare, for the least damage. Either every creature stops one attacker and what is left
         * over gangs up on those with menace, or the worst of those are taken care of first, whichever comes out better.
         */
        boolean[][] blocks(final int[] hits, final boolean[] home) {
            final int[] free = new int[times.length];
            int count = 0;
            for (int b = 0; b < free.length; b++) {
                if ((home == null || home[b]) && count < allowed && useful(b, hits)) {
                    free[b] = times[b];
                    count++;
                }
            }
            int gangs = 0;
            for (int a = 0; a < hits.length; a++) {
                if (hits[a] > 0 && min[a] > 1 && min[a] <= count) {
                    gangs++;
                }
            }
            boolean[][] best = null;
            for (int first = 0; first <= Math.min(gangs, 4); first++) {
                final boolean[][] plan = plan(hits, free.clone(), first);
                if (best == null || taken(plan, hits) < taken(best, hits)) {
                    best = plan;
                }
            }
            return best;
        }

        /** The creature can stop damage: only those count where a rule limits the number of blockers. */
        private boolean useful(final int b, final int[] hits) {
            for (int a = 0; a < hits.length; a++) {
                if (hits[a] > 0 && stops[a][b]) {
                    return true;
                }
            }
            return false;
        }

        private boolean[][] plan(final int[] hits, final int[] free, final int gangsFirst) {
            final boolean[][] plan = new boolean[hits.length][times.length];
            final List<Integer> gangs = new ArrayList<>();
            final List<Integer> singles = new ArrayList<>();
            final int[] worth = new int[hits.length];
            for (int a = 0; a < hits.length; a++) {
                int body = 0;
                for (int b = 0; b < free.length; b++) {
                    body = Math.max(body, free[b] > 0 && stops[a][b] ? soak[a][b] : 0);
                }
                worth[a] = price(hits[a], commander[a]) - (tramples[a] ? price(Math.max(0, hits[a] - body * min[a]), commander[a]) : 0);
                if (worth[a] > 0 && min[a] <= max[a]) {
                    (min[a] > 1 ? gangs : singles).add(a);
                }
            }
            gangs.sort((x, y) -> worth[y] - worth[x]);
            singles.sort((x, y) -> worth[y] - worth[x]);
            for (int a : gangs.subList(0, Math.min(gangsFirst, gangs.size()))) {
                gangUp(a, hits, plan, free);
            }
            for (int a : singles) {
                place(a, stops, plan, free, new boolean[free.length]);
            }
            for (int a : gangs) {
                if (guards(plan[a]) == 0) {
                    gangUp(a, hits, plan, free);
                }
            }
            for (boolean better = true; better;) {
                better = false;
                for (int a = 0; a < hits.length; a++) {
                    better |= tramples[a] && shield(a, hits, plan, free);
                }
            }
            return plan;
        }

        /**
         * Makes the one change that helps most against a trampler that gets damage through: an idle creature joins the
         * blockers, or one with something else to do does, with or without a smaller one taking its place there.
         */
        private boolean shield(final int a, final int[] hits, final boolean[][] plan, final int[] free) {
            if (through(a, plan[a], hits) == 0) {
                return false;
            }
            final boolean full = guards(plan[a]) >= max[a];
            final int costs = cost(a, plan, hits);
            int most = 0;
            int[] change = null;
            for (int b = 0; b < free.length; b++) {
                if (!stops[a][b] || plan[a][b] || soak[a][b] == 0) {
                    continue;
                }
                for (int o = -1; o < hits.length; o++) { // where the blocker comes from, -1: it is idle
                    if (o < 0 ? free[b] <= 0 : !plan[o][b]) {
                        continue;
                    }
                    final boolean needed = o >= 0 && min[o] > 1 && guards(plan[o]) <= min[o]; // no menace with one blocker
                    final int before = costs + (o < 0 ? 0 : cost(o, plan, hits));
                    for (int x = -1; x < free.length; x++) { // who goes there in return, -1: nobody
                        if (x < 0 ? needed || full : !plan[a][x] || soak[a][x] >= soak[a][b]
                                || (o < 0 ? !full : !stops[o][x] || plan[o][x])) {
                            continue;
                        }
                        trade(plan, a, o, b, x, true);
                        final int gain = before - cost(a, plan, hits) - (o < 0 ? 0 : cost(o, plan, hits));
                        trade(plan, a, o, b, x, false);
                        if (gain > most) {
                            most = gain;
                            change = new int[] {o, b, x};
                        }
                    }
                }
            }
            if (change == null) {
                return false;
            }
            trade(plan, a, change[0], change[1], change[2], true);
            if (change[0] < 0) {
                free[change[1]]--;
                if (change[2] >= 0) {
                    free[change[2]]++;
                }
            }
            return true;
        }

        private static void trade(final boolean[][] plan, final int a, final int o, final int b, final int x, final boolean on) {
            plan[a][b] = on;
            if (x >= 0) {
                plan[a][x] = !on;
            }
            if (o >= 0) {
                plan[o][b] = !on;
                if (x >= 0) {
                    plan[o][x] = on;
                }
            }
        }

        /** Puts as many creatures as it takes in front of an attacker with menace: those with the least else to do. */
        private void gangUp(final int a, final int[] hits, final boolean[][] plan, final int[] free) {
            final List<Integer> team = new ArrayList<>();
            final int[] others = new int[free.length];
            for (int b = 0; b < free.length; b++) {
                if (free[b] > 0 && stops[a][b]) {
                    team.add(b);
                    for (int o = 0; o < hits.length; o++) {
                        others[b] += hits[o] > 0 && stops[o][b] ? 1 : 0;
                    }
                }
            }
            if (team.size() < min[a]) {
                return;
            }
            team.sort((x, y) -> soak[a][y] != soak[a][x] ? soak[a][y] - soak[a][x] : others[x] - others[y]);
            for (int b : team.subList(0, min[a])) {
                plan[a][b] = true;
                free[b]--;
            }
        }

        /** Finds a blocker for the attacker, if need be by giving others a different one (those that need just one). */
        private boolean place(final int a, final boolean[][] able, final boolean[][] plan, final int[] free, final boolean[] seen) {
            for (int b = 0; b < free.length; b++) {
                if (seen[b] || !able[a][b] || plan[a][b]) {
                    continue;
                }
                seen[b] = true;
                if (free[b] > 0) {
                    free[b]--;
                    plan[a][b] = true;
                    return true;
                }
                for (int o = 0; o < plan.length; o++) {
                    if (plan[o][b] && guards(plan[o]) == 1 && place(o, able, plan, free, seen)) {
                        plan[o][b] = false;
                        plan[a][b] = true;
                        return true;
                    }
                }
            }
            return false;
        }

        private static int guards(final boolean[] row) {
            int count = 0;
            for (boolean b : row) {
                count += b ? 1 : 0;
            }
            return count;
        }

        private int through(final int a, final boolean[] row, final int[] hits) {
            final int there = guards(row);
            if (there == 0 || there < min[a]) {
                return hits[a];
            }
            int damage = tramples[a] ? hits[a] : 0;
            for (int b = 0; b < row.length; b++) {
                damage -= row[b] ? soak[a][b] : 0;
            }
            return Math.max(0, damage);
        }

        private int cost(final int a, final boolean[][] plan, final int[] hits) {
            return price(through(a, plan[a], hits), commander[a]);
        }

        private int taken(final boolean[][] plan, final int[] hits) {
            int total = 0;
            for (int a = 0; a < hits.length; a++) {
                total += cost(a, plan, hits);
            }
            return total;
        }
    }
}
