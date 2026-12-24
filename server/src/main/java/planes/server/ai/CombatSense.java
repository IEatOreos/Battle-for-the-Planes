package planes.server.ai;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Comparator;
import java.util.HashMap;
import java.util.Iterator;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import forge.ai.AiCardMemory;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.GameType;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.combat.AttackRequirement;
import forge.game.combat.AttackingBand;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.replacement.ReplacementEffect;
import forge.game.replacement.ReplacementType;
import forge.game.spellability.SpellAbility;
import forge.game.staticability.StaticAbilityAttackRestrict;
import forge.game.staticability.StaticAbilityCantAttackBlock;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/**
 * The combat decisions that end games: attack with enough when no block can stop it ({@link PlaySense#SURE_KILL}), keep
 * the creatures home without which the next attack is deadly ({@link PlaySense#HOLD_BACK}), and block enough when the
 * blocks Forge chose mean death ({@link PlaySense#LAST_STAND}). Everything else about combat stays Forge's choice.
 */
final class CombatSense {
    private CombatSense() { }

    // ------------------------------------------------------------------------------------------------ sure kill

    /**
     * Adds attackers to a declared attack until it kills a player whatever they block with. Against a last opponent
     * everything that deals damage goes along, so that one removal spell doesn't save them. With more players at the table
     * only as many go as it takes, and none if the others could then kill this player. True if it changed anything.
     */
    static boolean sureKill(final Player me, final Combat combat) {
        if (foreign(me, me.getDeclaresAttackers()) || me.getGame().getRules().hasSharedTeamTurns()) {
            return false; // (a team shares its life and its blockers)
        }
        final List<Player> opponents = me.getOpponents();
        for (Player opp : opponents) {
            if (!opp.isInGame() || !mortal(opp) || punishesAttackers(opp)) {
                continue;
            }
            final List<Card> all = new ArrayList<>();
            for (Card c : combat.getAttackers()) {
                if (combat.getDefenderByAttacker(c) == opp) {
                    all.add(c);
                }
            }
            final int sent = all.size();
            for (Card c : me.getCreaturesInPlay()) {
                if (!all.contains(c) && !c.isTapped() && CombatMath.damage(c, opp, 0) > 0 && CombatUtil.canAttack(c, opp)
                        // Rotting Giant with an empty graveyard goes as it attacks; and while others play on, all that has a price stays
                        && (combat.isAttacking(c) || !(opponents.size() > 1 ? LongLook.caution(c) : LongLook.actsAsItAttacks(c)))
                        && CombatUtil.getAttackCost(me.getGame(), c, opp) == null) {
                    all.add(c);
                }
            }
            final CombatMath.Swing swing = CombatMath.attack(all, CombatMath.hits(all, opp), opp);
            final boolean[] on = new boolean[all.size()];
            for (int a = 0; a < sent; a++) {
                on[a] = true;
            }
            if (kills(swing, on, opp)) {
                return false;
            }
            final List<Integer> more = new ArrayList<>();
            for (int a = sent; a < on.length; a++) {
                more.add(a);
            }
            // those that attack a planeswalker or another player come last
            more.sort(Comparator.<Integer, Boolean>comparing(a -> combat.isAttacking(all.get(a))).thenComparing(a -> -swing.hit[a]));
            for (int a : more) {
                if (opponents.size() > 1 && kills(swing, on, opp)) {
                    break;
                }
                on[a] = true;
            }
            if (more.isEmpty() || !kills(swing, on, opp)) {
                continue;
            }
            if (opponents.size() > 1) {
                for (int i = more.size() - 1; i >= 0; i--) {
                    if (on[more.get(i)]) {
                        on[more.get(i)] = false;
                        on[more.get(i)] = !kills(swing, on, opp);
                    }
                }
            }
            final List<Card> join = new ArrayList<>();
            more.stream().filter(a -> on[a]).forEach(a -> join.add(all.get(a)));
            if (opponents.size() > 1 && exposes(me, combat, join, opp)) {
                continue;
            }
            final Declared before = new Declared(combat);
            boolean legal = false;
            try {
                for (Card c : join) {
                    if (combat.isAttacking(c)) {
                        combat.removeFromCombat(c);
                    }
                    combat.addAttacker(c, opp);
                }
                legal = CombatUtil.validateAttackers(combat);
            } finally {
                if (!legal) {
                    before.restore();
                }
            }
            if (legal) {
                return true;
            }
        }
        return false;
    }

    /** Somebody else decides for this player (Mindslaver, Master Warcraft), and what is good for the player isn't what they want. */
    private static boolean foreign(final Player me, final Player declares) {
        return me.isControlled() || declares != null && declares != me;
    }

    /** Lifelink counts: at 5 life, 5 sure damage doesn't kill a player whose lifelinker blocks. */
    private static boolean kills(final CombatMath.Swing swing, final boolean[] on, final Player opp) {
        final int damage = swing.least(on);
        return damage >= opp.getLife() && damage >= opp.getLife() + swing.lifelink(on, opp) || swing.commanderKills(on);
    }

    /** With these creatures in the attack too, the opponents who are left could kill the player, and before they couldn't. */
    private static boolean exposes(final Player me, final Combat combat, final List<Card> join, final Player dead) {
        if (!mortal(me) || me.getGame().getPhaseHandler().isPlayerNextTurn(me)) {
            return false;
        }
        final Outlook outlook = new Outlook(me);
        final List<Card> attackers = new ArrayList<>(combat.getAttackers());
        final int before = outlook.margin(outlook.home(attackers), me.getLife(), false);
        attackers.addAll(join);
        outlook.forget(dead);
        return before > 0 && outlook.margin(outlook.home(attackers), me.getLife(), false) <= 0;
    }

    /** Damage can kill this player: no Platinum Angel, no Worship. */
    private static boolean mortal(final Player p) {
        if (!p.canLoseLife() || p.cantLoseForZeroOrLessLife()) {
            return false;
        }
        for (Card c : p.getCardsIn(List.of(ZoneType.Battlefield, ZoneType.Command))) {
            for (ReplacementEffect re : c.getReplacementEffects()) {
                if (re.getMode() == ReplacementType.LifeReduced && re.getParamOrDefault("ValidPlayer", "").startsWith("You")) {
                    return false;
                }
            }
        }
        return true;
    }

    /** Every attacker costs its player life or gives this one some (Revenge of Ravens): Forge judges that attack. */
    private static boolean punishesAttackers(final Player opp) {
        for (Card c : opp.getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : c.getTriggers()) {
                if (t.getMode() != TriggerType.Attacks || !t.hasParam("Attacked")) {
                    continue;
                }
                for (SpellAbility sa = t.ensureAbility(); sa != null; sa = sa.getSubAbility()) {
                    if (sa.getApi() == ApiType.LoseLife && "TriggeredAttackerController".equals(sa.getParam("Defined"))) {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------ hold back

    /**
     * Keeps attackers at home that the player needs to survive the next attack. The bots attacked for four with their two
     * creatures at 10 life and died to exactly 10 from creatures that had been on the table all along; blocking one of the
     * three was enough. It acts only if the attack is no sure kill, the swing back is deadly or a point or two short of it,
     * and creatures of this attack can prevent it. The least useful attackers stay, and no more than it takes.
     * True if it changed anything.
     */
    static boolean holdBack(final Player me, final Combat combat) {
        final List<Card> sent = new ArrayList<>(combat.getAttackers());
        final Game game = me.getGame();
        if (sent.isEmpty() || foreign(me, me.getDeclaresAttackers()) || !mortal(me) || game.getRules().hasSharedTeamTurns()
                || game.getPhaseHandler().isPlayerNextTurn(me)
                || !AiCardMemory.isMemorySetEmpty(me, AiCardMemory.MemorySet.CHOSEN_FOG_EFFECT)
                || combat.getAttackingBands().stream().anyMatch(b -> b.getAttackers().size() > 1)) {
            return false;
        }
        final int life = me.getLife();
        final int reserve = life < 5 ? 1 : 2;
        final Map<Card, Integer> gains = new HashMap<>(); // the life each attacker brings
        int gain = 0;
        for (Card c : sent) {
            if (c.hasKeyword(Keyword.LIFELINK) && me.canGainLife()) {
                gains.put(c, Math.max(0, ComputerUtilCombat.getAttack(c)));
                gain += gains.get(c);
            }
        }
        final Outlook outlook = new Outlook(me);
        if (life + gain - outlook.unblocked() > reserve || StaticAbilityAttackRestrict.globalAttackRestrict(game) != null
                || StaticAbilityAttackRestrict.attackRestrictNum(me) != null) {
            return false; // the usual case: no danger
        }

        // what this attack does
        final Map<Player, CombatMath.Swing> strikes = new HashMap<>();
        final Map<Card, Integer> worth = new HashMap<>();
        final List<Card> killers = new ArrayList<>();
        for (Player opp : me.getOpponents()) {
            final List<Card> group = new ArrayList<>(combat.getAttackersOf(opp));
            if (group.isEmpty()) {
                continue;
            }
            final CombatMath.Swing strike = CombatMath.attack(group, CombatMath.declaredHits(group, opp, me, sent.size() == 1), opp);
            if (mortal(opp) && kills(strike, null, opp)) {
                killers.addAll(group);
                outlook.forget(opp);
                continue;
            }
            strikes.put(opp, strike);
            outlook.weaken(opp, strike);
            for (int a = 0; a < group.size(); a++) {
                worth.put(group.get(a), strike.most[a] < strike.hit[a] ? strike.hit[a] * 2 : strike.hit[a]);
                if (gains.containsKey(group.get(a)) && strike.hit[a] > gains.get(group.get(a))) {
                    gain += strike.hit[a] - gains.put(group.get(a), strike.hit[a]);
                }
            }
        }

        final boolean[] home = outlook.home(sent);
        final int now = outlook.margin(home, life + gain + outlook.lifelink(home), true);
        if (outlook.fronts.isEmpty() || now > reserve) {
            return false;
        }
        final List<Integer> back = new ArrayList<>();
        for (int i = 0; i < home.length; i++) {
            final Card c = outlook.mine.get(i);
            if (!lasting(c, me)) {
                home[i] = false;
            } else if (!home[i] && sent.contains(c) && !killers.contains(c) && !mustAttack(c, combat)) {
                home[i] = true;
                back.add(i);
            }
        }
        int left = life + gain; // with the life from the attackers who go
        for (int i : back) {
            left -= gains.getOrDefault(outlook.mine.get(i), 0);
        }
        int best = outlook.margin(home, left, false);
        for (Iterator<Integer> it = back.iterator(); it.hasNext();) { // a lifelinker may do more good as an attacker
            final int i = it.next();
            final int brings = gains.getOrDefault(outlook.mine.get(i), 0);
            if (brings == 0) {
                continue;
            }
            home[i] = false;
            final int without = outlook.margin(home, left + brings, false);
            if (without >= best) {
                best = without;
                left += brings;
                it.remove();
            } else {
                home[i] = true;
            }
        }
        if (back.isEmpty() || best <= 0) {
            return false; // hopeless: all the more reason to attack
        }
        if (now > 0 && (best <= reserve || winsRace(me, outlook.worst(home), strikes))) {
            return false;
        }

        // the most useful attackers go after all, as long as those at home are enough
        final int goal = Math.min(best, reserve + 1);
        back.sort(Comparator.<Integer>comparingInt(i -> -worth.getOrDefault(outlook.mine.get(i), outlook.mine.get(i).getNetCombatDamage()))
                .thenComparingInt(i -> outlook.mine.get(i).getNetToughness()));
        final List<Card> stay = new ArrayList<>();
        for (int i : back) {
            final int brings = gains.getOrDefault(outlook.mine.get(i), 0);
            home[i] = false;
            if (outlook.margin(home, left + brings, false) < goal) {
                home[i] = true;
                stay.add(outlook.mine.get(i));
            } else {
                left += brings;
            }
        }
        if (stay.isEmpty()) {
            return false;
        }
        final List<Card> rest = new ArrayList<>(sent);
        rest.removeAll(stay);
        if (rest.stream().noneMatch(c -> killers.contains(c) || mustAttack(c, combat)) && wasted(rest, me, combat)) {
            stay.addAll(rest);
        }

        final Declared before = new Declared(combat);
        boolean legal = false;
        try {
            stay.forEach(combat::removeFromCombat);
            legal = CombatUtil.validateAttackers(combat);
        } finally {
            if (!legal) {
                before.restore();
            }
        }
        return legal;
    }

    private static boolean mustAttack(final Card c, final Combat combat) {
        final AttackRequirement r = combat.getAttackConstraints().getRequirements().get(c);
        return r != null && r.hasRequirement();
    }

    /** The creature will still be this player's creature in the next turn: not a crewed vehicle, a manland or a borrowed one. */
    private static boolean lasting(final Card c, final Player me) {
        return c.getOwner() == me && c.getCurrentState().getType().isCreature();
    }

    /** The most dangerous opponent survives this attack, but not the next one, whatever they block with. */
    private static boolean winsRace(final Player me, final Player opp, final Map<Player, CombatMath.Swing> strikes) {
        if (opp == null || !mortal(opp)) {
            return false;
        }
        final List<Card> attackers = new ArrayList<>();
        for (Card c : me.getCreaturesInPlay()) {
            if (lasting(c, me) && !c.hasSVar("EndOfTurnLeavePlay") && ComputerUtilCombat.canAttackNextTurn(c, opp)
                    && CombatUtil.getAttackCost(me.getGame(), c, opp) == null) {
                attackers.add(c);
            }
        }
        final CombatMath.Swing next = new CombatMath.Swing(attackers, CombatMath.hits(attackers, opp), opp.getCreaturesInPlay(), opp, true);
        final CombatMath.Swing strike = strikes.get(opp);
        return next.least(null) - next.lifelink(null, opp) >= opp.getLife() - (strike == null ? 0 : strike.least(null));
    }

    /**
     * Each of these attackers can be blocked by a creature of its own that kills it and lives. That can be fine in an attack
     * with everything, but it is no attack to make with what is left of it.
     */
    private static boolean wasted(final List<Card> attackers, final Player me, final Combat combat) {
        final List<Card> guards = new ArrayList<>(CardLists.filter(me.getOpponents().getCreaturesInPlay(), c -> !c.isTapped()));
        if (attackers.isEmpty() || attackers.size() > guards.size()) {
            return false;
        }
        final CombatMath.Swing swing = new CombatMath.Swing(attackers.size(), guards.size());
        for (int a = 0; a < attackers.size(); a++) {
            final Card attacker = attackers.get(a);
            final Player defender = combat.getDefenderPlayerByAttacker(attacker);
            if (defender == null || CombatUtil.getMinNumBlockersForAttacker(attacker, defender) > 1) {
                return false;
            }
            boolean caught = false;
            for (int g = 0; g < guards.size(); g++) {
                final Card guard = guards.get(g);
                swing.can[a][g] = guard.getController() == defender && CombatUtil.canBlock(attacker, guard)
                        && ComputerUtilCombat.canDestroyAttacker(me, attacker, guard, combat, false)
                        && !ComputerUtilCombat.canDestroyBlocker(me, guard, attacker, combat, false);
                caught |= swing.can[a][g];
            }
            if (!caught) {
                return false;
            }
        }
        return swing.least(null) == 0;
    }

    /** What the opponents' creatures can do to a player before that player's next turn, for any choice of creatures at home. */
    private static final class Outlook {
        private final Player me;
        /** The creatures that can block next turn if they are at home, once {@link #home} has been asked. */
        private final List<Card> mine = new ArrayList<>();
        private final List<Front> fronts = new ArrayList<>();
        private int opponents;

        Outlook(final Player me) {
            this.me = me;
            for (Player opp : me.getOpponents()) {
                opponents++;
                final Front front = new Front(opp, me, mine);
                if (!front.threats.isEmpty()) {
                    fronts.add(front);
                }
            }
        }

        /** Who can block after an attack with these creatures. */
        boolean[] home(final List<Card> attacking) {
            if (mine.isEmpty()) {
                for (Card c : me.getCreaturesInPlay()) {
                    if (!c.hasSVar("EndOfTurnLeavePlay") && CombatUtil.canBlock(c, true)) {
                        mine.add(c);
                    }
                }
            }
            final boolean[] home = new boolean[mine.size()];
            for (int i = 0; i < home.length; i++) {
                final Card c = mine.get(i);
                home[i] = (attacking.contains(c) ? c.attackVigilance() : !c.isTapped())
                        || ComputerUtilCard.willUntap(me, c) || StaticAbilityCantAttackBlock.canBlockTapped(c);
            }
            return home;
        }

        /**
         * The life left after the opponents' next attacks, 1 at most if only a land drop or a lone exalted attacker makes
         * them deadly. hopeful: the opponent loses the creatures that must chump-block this attack.
         */
        int margin(final boolean[] home, final int life, final boolean hopeful) {
            final int known = life - together(fronts.stream().map(f -> f.held(home, hopeful, false)).toList());
            return known > 1 && fronts.stream().anyMatch(Front::surprises)
                    && life <= together(fronts.stream().map(f -> f.held(home, hopeful, true)).toList()) ? 1 : known;
        }

        /** The life that blocks by the creatures at home can gain. */
        int lifelink(final boolean[] home) {
            int gain = 0;
            for (int i = 0; i < home.length; i++) {
                final int blocker = i;
                if (home[i] && mine.get(i).hasKeyword(Keyword.LIFELINK) && fronts.stream().anyMatch(f -> f.meets(blocker))) {
                    gain += Math.max(0, ComputerUtilCombat.getAttack(mine.get(i)));
                }
            }
            return me.canGainLife() ? gain : 0;
        }

        /** The damage if nobody blocks. */
        int unblocked() {
            return together(fronts.stream().map(f -> f.held(new boolean[0], false, true)).toList());
        }

        /** Several opponents: the strongest attack counts in full, the others only by the chance that they pick this player. */
        private int together(final Collection<Integer> attacks) {
            final int most = attacks.stream().mapToInt(Integer::intValue).max().orElse(0);
            return most + (attacks.stream().mapToInt(Integer::intValue).sum() - most) / Math.max(1, opponents);
        }

        /** The opponent whose attack is the worst. */
        Player worst(final boolean[] home) {
            return fronts.stream().max(Comparator.comparingInt(f -> f.held(home, false, true))).map(f -> f.opponent).orElse(null);
        }

        /** This opponent is dead before it can attack. */
        void forget(final Player opp) {
            fronts.removeIf(f -> f.opponent == opp);
            opponents--;
        }

        void weaken(final Player opp, final CombatMath.Swing strike) {
            fronts.stream().filter(f -> f.opponent == opp).forEach(f -> f.weaken(strike));
        }
    }

    /** The attack one opponent can make next turn with the creatures on the table. */
    private static final class Front {
        private static final Pattern PUMP = Pattern.compile("NumAtt\\$ \\+?(\\d+)");

        private final Player opponent;
        private final Player me;
        private final List<Card> mine;
        private final List<Card> threats = new ArrayList<>();
        /** The damage of each: as they are, and after a land drop where landfall makes them bigger. */
        private final int[] hit;
        private final int[] pumped;
        private final boolean[] gone;
        private final int exalted;
        private CombatMath.Swing swing;

        Front(final Player opponent, final Player me, final List<Card> mine) {
            this.opponent = opponent;
            this.me = me;
            this.mine = mine;
            final List<int[]> hits = new ArrayList<>();
            for (Card c : opponent.getCreaturesInPlay()) {
                if (c.hasSVar("EndOfTurnLeavePlay")) {
                    continue;
                }
                final int[] h = {CombatMath.damage(c, me, 0), 0};
                final int bonus = landfall(c);
                h[1] = bonus > 0 ? CombatMath.damage(c, me, bonus) : h[0];
                if (h[1] > 0 && ComputerUtilCombat.canAttackNextTurn(c, me) && CombatUtil.getAttackCost(me.getGame(), c, me) == null) {
                    threats.add(c);
                    hits.add(h);
                }
            }
            hit = hits.stream().mapToInt(h -> h[0]).toArray();
            pumped = hits.stream().mapToInt(h -> h[1]).toArray();
            gone = new boolean[hit.length];
            exalted = CardLists.getAmountOfKeyword(opponent.getCardsIn(ZoneType.Battlefield), Keyword.EXALTED);
        }

        /** The power a land drop gives this creature (Steppe Lynx, Plated Geopede). */
        private static int landfall(final Card c) {
            int bonus = 0;
            for (Trigger t : c.getTriggers()) {
                if (t.getMode() == TriggerType.ChangesZone && "Battlefield".equals(t.getParam("Destination"))
                        && "Land.YouCtrl".equals(t.getParam("ValidCard")) && t.hasParam("Execute")) {
                    final String effect = c.getSVar(t.getParam("Execute"));
                    final Matcher m = PUMP.matcher(effect);
                    if (effect.startsWith("DB$ Pump ") && effect.contains("Defined$ Self") && m.find()) {
                        bonus += Integer.parseInt(m.group(1));
                    }
                }
            }
            return bonus;
        }

        /** The damage with these blockers (none of them if the array is empty); surprise: with a land drop or a lone exalted attacker. */
        int held(final boolean[] home, final boolean hopeful, final boolean surprise) {
            final int[] hits = (surprise ? pumped : hit).clone();
            for (int a = 0; a < hits.length; a++) {
                hits[a] = hopeful && gone[a] ? 0 : hits[a];
            }
            int damage = 0;
            if (home.length > 0) {
                damage = swing().held(hits, home);
            } else {
                for (int a = 0; a < hits.length; a++) {
                    damage += CombatMath.price(hits[a], CombatMath.commanderDamage(threats.get(a), me));
                }
            }
            if (surprise && exalted > 0) {
                for (int a = 0; a < hits.length; a++) {
                    final int[] alone = new int[hits.length];
                    alone[a] = hits[a];
                    if (hits[a] > 0 && (home.length == 0 || swing().held(alone, home) >= hits[a])) {
                        damage = Math.max(damage, hits[a] + exalted * (threats.get(a).hasDoubleStrike() ? 2 : 1));
                    }
                }
            }
            return damage;
        }

        /** Something other than the creatures as they are can make the attack stronger. */
        boolean surprises() {
            return exalted > 0 || !Arrays.equals(hit, pumped);
        }

        /** This creature of the player can block one of the attackers. */
        boolean meets(final int blocker) {
            return Arrays.stream(swing().can).anyMatch(row -> row[blocker]);
        }

        private CombatMath.Swing swing() {
            if (swing == null) {
                swing = new CombatMath.Swing(threats, hit, mine, me, true);
            }
            return swing;
        }

        /**
         * If this attack kills an opponent who doesn't block, they have to, and creatures that die doing it can't attack
         * afterwards. The least dangerous ones are taken off, unless enough others can block and live.
         */
        void weaken(final CombatMath.Swing strike) {
            final List<Integer> hits = new ArrayList<>();
            int total = 0;
            for (int h : strike.hit) {
                hits.add(h);
                total += h;
            }
            hits.sort(Comparator.reverseOrder());
            int needed = 0;
            while (needed < hits.size() && total >= opponent.getLife()) {
                total -= hits.get(needed++);
            }
            final List<Integer> chumps = new ArrayList<>();
            for (int b = 0; b < strike.blockers.size() && needed > 0; b++) {
                final Card blocker = strike.blockers.get(b);
                boolean able = false;
                boolean safe = false;
                for (int a = 0; a < strike.hit.length; a++) {
                    if (strike.can[a][b]) {
                        final Card attacker = strike.attackers.get(a);
                        able = true;
                        safe |= blocker.hasKeyword(Keyword.INDESTRUCTIBLE) || !attacker.hasKeyword(Keyword.DEATHTOUCH)
                                && attacker.getNetCombatDamage() < blocker.getLethalDamage();
                    }
                }
                if (safe) {
                    needed--;
                } else if (able) {
                    chumps.add(threats.indexOf(blocker));
                }
            }
            chumps.sort(Comparator.comparingInt(a -> a < 0 ? 0 : hit[a]));
            for (int a : chumps.subList(0, Math.min(Math.max(0, needed), chumps.size()))) {
                if (a >= 0) {
                    gone[a] = true;
                }
            }
        }
    }

    /** The attack as it was declared, to go back to if a change turns out to be illegal. */
    private static final class Declared {
        private final Combat combat;
        private final List<Card> attackers;
        private final List<GameEntity> defenders = new ArrayList<>();
        private final List<AttackingBand> bands = new ArrayList<>();

        Declared(final Combat combat) {
            this.combat = combat;
            attackers = new ArrayList<>(combat.getAttackers());
            for (Card c : attackers) {
                defenders.add(combat.getDefenderByAttacker(c));
                bands.add(combat.getBandOfAttacker(c));
            }
        }

        void restore() {
            combat.clearAttackers();
            for (int i = 0; i < attackers.size(); i++) {
                combat.addAttacker(attackers.get(i), defenders.get(i), bands.get(i));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ last stand

    /**
     * Blocks that keep the player alive, if the declared ones don't and such blocks exist. First all creatures are free to
     * block anew; if that breaks a rule (one of them has to block something), Forge's blocks stay and the others join in.
     * True if it changed anything.
     */
    static boolean lastStand(final Player me, final Combat combat) {
        if (combat.getAttackersOf(me).isEmpty() || foreign(me, me.getDeclaresBlockers()) || !mortal(me) || survives(me, combat)) {
            return false;
        }
        final List<Card[]> before = new ArrayList<>();
        for (Card b : combat.getAllBlockers()) {
            if (b.getController() == me) {
                for (AttackingBand band : combat.getAttackingBandsBlockedBy(b)) {
                    band.getAttackers().stream().limit(1).forEach(a -> before.add(new Card[] {a, b})); // the band is blocked as one
                }
            }
        }
        boolean saved = false;
        try {
            saved = reblock(me, combat, List.of(), before) || reblock(me, combat, before, List.of());
        } finally {
            if (!saved) {
                clearBlocks(me, combat);
                before.forEach(pair -> combat.addBlocker(pair[0], pair[1]));
            }
        }
        return saved;
    }

    /** Blocks with the best plan next to some fixed blocks; creatures without a part in it go back to the block they had. */
    private static boolean reblock(final Player me, final Combat combat, final List<Card[]> fixed, final List<Card[]> old) {
        clearBlocks(me, combat);
        fixed.forEach(pair -> combat.addBlocker(pair[0], pair[1]));
        final List<Card> open = new ArrayList<>();
        for (Card a : combat.getAttackersOf(me)) {
            if (combat.getBlockers(a).isEmpty()) {
                open.add(a);
            }
        }
        final List<Card> able = new ArrayList<>();
        for (Card c : me.getCreaturesInPlay()) {
            if (CombatUtil.canBlock(c, combat)) {
                able.add(c);
            }
        }
        final List<Card[]> pairs = CombatMath.bestBlocks(open, able, me);
        for (Card[] pair : pairs) {
            block(pair, combat);
        }
        for (Card[] pair : old) {
            if (combat.getAttackersBlockedBy(pair[1]).isEmpty()) {
                block(pair, combat);
            }
        }
        // a rule may have kept one of two blockers from an attacker with menace
        for (Card a : combat.getAttackers()) {
            final int count = combat.getBlockers(a).size();
            if (count > 0 && !CombatUtil.canAttackerBeBlockedWithAmount(a, count, me)) {
                for (Card b : combat.getBlockers(a)) {
                    if (b.getController() == me) {
                        combat.removeBlockAssignment(a, b);
                    }
                }
            }
        }
        return survives(me, combat) && CombatUtil.validateBlocks(combat, me) == null
                && (me.getSharedTeam().size() < 2 || CombatUtil.validateTeamBlock(combat, me) == null);
    }

    private static void block(final Card[] pair, final Combat combat) {
        if (CombatUtil.canBlock(pair[0], pair[1], combat)) {
            combat.addBlocker(pair[0], pair[1]);
        }
    }

    private static void clearBlocks(final Player me, final Combat combat) {
        for (Card b : combat.getAllBlockers()) {
            if (b.getController() == me) {
                combat.undoBlockingAssignment(b);
            }
        }
    }

    private static boolean survives(final Player me, final Combat combat) {
        return ComputerUtilCombat.lifeThatWouldRemain(me, combat) >= 1
                && (!me.getGame().getRules().hasAppliedVariant(GameType.Commander)
                        || ComputerUtilCombat.getLifeThreateningCommanders(me, combat).isEmpty())
                && ComputerUtilCombat.resultingPoison(me, combat) < me.getGame().getRules().getPoisonCountersToLose();
    }
}
