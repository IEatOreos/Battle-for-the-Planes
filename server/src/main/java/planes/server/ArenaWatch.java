package planes.server;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

import com.google.common.eventbus.Subscribe;
import com.google.gson.JsonArray;
import com.google.gson.JsonObject;

import forge.ai.AiController;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilMana;
import forge.game.Game;
import forge.game.GameObject;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardUtil;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.event.GameEventSpellResolved;
import forge.game.event.GameEventTurnPhase;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;
import planes.server.ai.CombatMath;
import planes.server.ai.FreedCards;

/**
 * Watches one arena game and writes down likely misplays of both bots. It only looks: the checks run on the real board
 * after a bot has decided. A check can be wrong about a single play (a bot may have had a reason), so the counts are for
 * comparing batches of games and for finding examples to look at, not for judging one play.
 */
final class ArenaWatch {
    Game game;
    private final JsonArray misplays = new JsonArray();
    private final Map<String, Seat> seats = new HashMap<>();
    /** The attack going on: the attackers and what they were worth, for judging it when combat is over. */
    private Attack attack;
    private int nextDoneTurn = -1;
    private static final Set<String> UNCHECKED = new HashSet<>(FreedCards.usableNames());

    /** Totals of one bot over the game. */
    private static final class Seat {
        int turns, manaTotal, manaUnspent, turnsWastedPlay, castable, landsMissed, attacks, casts;
    }

    private static final class Attack {
        Player attacker, defender;
        int life;
        final Map<Card, Integer> attackers = new HashMap<>(), blockers = new HashMap<>();
        Set<Card> defenders = new HashSet<>();
    }

    void start(final Game g) {
        game = g;
        g.subscribeToEvents(this);
    }

    private Seat seat(final Player p) {
        return seats.computeIfAbsent(p.getName(), k -> new Seat());
    }

    private JsonObject note(final String kind, final Player who, final Card card, final String detail) {
        final JsonObject o = new JsonObject();
        o.addProperty("kind", kind);
        o.addProperty("who", who.getName());
        o.addProperty("turn", game.getPhaseHandler().getTurn());
        if (card != null) {
            o.addProperty("card", card.getName());
            if (UNCHECKED.contains(card.getName())) {
                o.addProperty("unchecked", true);
            }
        }
        o.addProperty("detail", detail);
        misplays.add(o);
        return o;
    }

    private static Player opponent(final Player p) {
        return p.getStrongestOpponent();
    }

    // ------------------------------------------------------------------------------------------------ main phases

    void chose(final Player me, final AiController ai, final List<SpellAbility> plays) {
        try {
            if (plays != null && !plays.isEmpty()) {
                seat(me).casts++;
                for (SpellAbility sa : plays) {
                    target(me, sa);
                }
                return;
            }
            if (game.isGameOver() || !game.getPhaseHandler().is(PhaseType.MAIN2, me) || !game.getStack().isEmpty()
                    || game.getPhaseHandler().getTurn() == nextDoneTurn) {
                return;
            }
            nextDoneTurn = game.getPhaseHandler().getTurn();
            endOfTurn(me, ai);
        } catch (RuntimeException ex) {
            System.err.println("[arena] watch failed: " + ex);
            ex.printStackTrace();
        }
    }

    /** The bot is done with its second main phase: what could it still have done? */
    private void endOfTurn(final Player me, final AiController ai) {
        final Seat s = seat(me);
        s.turns++;
        s.manaTotal += ComputerUtilMana.getAvailableManaEstimate(me, false); // the same sum as below, tapped sources too
        final int open = ComputerUtilMana.getAvailableManaEstimate(me);
        s.manaUnspent += open;
        boolean instants = false;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            instants |= c.isInstant() || c.hasKeyword(forge.game.keyword.Keyword.FLASH);
        }
        final List<Card> cards = new ArrayList<>(me.getCardsIn(ZoneType.Hand));
        for (Card c : me.getCardsIn(ZoneType.Command)) {
            if (c.isCommander()) {
                cards.add(c);
            }
        }
        boolean any = false, land = false;
        for (Card c : cards) {
            if (c.isLand()) {
                if (!land && me.canPlayLand(c, false, null)) {
                    land = true;
                    s.landsMissed++;
                    note("missed-land", me, c, me.getLandsInPlay().size() + " lands in play");
                }
                continue;
            }
            for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
                sa.setActivatingPlayer(me);
                if (!sa.isSpell() || !ComputerUtilMana.canPayManaCost(sa, me, 0, false)) {
                    continue;
                }
                final boolean instant = c.isInstant() || c.hasKeyword(forge.game.keyword.Keyword.FLASH);
                AiPlayDecision why;
                try {
                    why = ai.canPlaySa(sa);
                } catch (RuntimeException ex) {
                    why = null;
                }
                final ApiType api = sa.getApi();
                if (!instant && opponent(me).getCreaturesInPlay().isEmpty()
                        && (api == ApiType.DestroyAll || api == ApiType.DamageAll || api == ApiType.Attach && sa.isCurse())) {
                    break; // nothing to sweep, nothing to enchant
                }
                if (!instant) {
                    any = true;
                    s.castable++;
                    final String type = c.isCreature() ? "creature" : c.isPermanent() ? "permanent" : "sorcery";
                    final JsonObject o = note("unused-" + type, me, c, open + " mana open, " + (instants ? "instants in hand, " : "")
                            + cards.size() + " cards, life " + me.getLife() + "-" + opponent(me).getLife());
                    o.addProperty("why", String.valueOf(why));
                    o.addProperty("instants", instants);
                    o.addProperty("mv", c.getCMC());
                    o.addProperty("open", open);
                }
                break;
            }
        }
        if (any) {
            s.turnsWastedPlay++;
        }
    }

    // ------------------------------------------------------------------------------------------------ targets

    private static final Set<ApiType> HARMFUL = Set.of(ApiType.Destroy, ApiType.DealDamage, ApiType.GainControl);

    private void target(final Player me, final SpellAbility sa) {
        final ApiType api = sa.getApi();
        if (api == null || !sa.usesTargeting() || sa.getTargets() == null || sa.getHostCard() == null) {
            return;
        }
        final Card host = sa.getHostCard();
        final List<GameObject> targets = new ArrayList<>(sa.getTargets());
        for (GameObject t : targets) {
            if (HARMFUL.contains(api) && (t == me || t instanceof Card c && c.getController() == me && c.isInPlay())) {
                note("harmed-own", me, host, "targets " + t);
            }
            if ((api == ApiType.Pump || api == ApiType.PutCounter) && !sa.isCurse() && t instanceof Card c && c.isInPlay()
                    && c.getController().isOpponentOf(me)) {
                note("helped-opponent", me, host, "targets " + t);
            }
        }
        if (targets.size() != 1 || !(targets.get(0) instanceof Card aim) || !aim.isInPlay() || !aim.isCreature()
                || !aim.getController().isOpponentOf(me)) {
            return;
        }
        final boolean exile = api == ApiType.ChangeZone && "Exile".equals(sa.getParam("Destination"));
        if (!HARMFUL.contains(api) && !exile) {
            return;
        }
        final int damage = api == ApiType.DealDamage ? forge.game.ability.AbilityUtils.calculateAmount(host, sa.getParam("NumDmg"), sa) : -1;
        final int worth = ComputerUtilCard.evaluateCreature(aim);
        if (damage >= 0 && damage < ComputerUtilCombat.getDamageToKill(aim, false) && !game.getPhaseHandler().inCombat()) {
            note("damage-no-kill", me, host, damage + " to " + aim + " (" + aim.getNetPower() + "/" + aim.getNetToughness() + ")");
            return;
        }
        Card best = null;
        int bestWorth = worth;
        for (Card c : CardUtil.getValidCardsToTarget(sa)) {
            if (c == aim || !c.isCreature() || !c.isInPlay() || !c.getController().isOpponentOf(me)
                    || damage >= 0 && damage < ComputerUtilCombat.getDamageToKill(c, false)
                    || api == ApiType.Destroy && c.hasKeyword(forge.game.keyword.Keyword.INDESTRUCTIBLE)) {
                continue;
            }
            final int w = ComputerUtilCard.evaluateCreature(c);
            if (w > bestWorth) {
                bestWorth = w;
                best = c;
            }
        }
        if (best != null && bestWorth - worth >= 80) {
            note("weak-target", me, host, "took " + aim + " (" + worth + "), not " + best + " (" + bestWorth + ")");
        }
    }

    // ------------------------------------------------------------------------------------------------ combat

    void attacked(final Player me, final Combat combat) {
        try {
            final Player opp = opponent(me);
            if (opp == null) {
                return;
            }
            final List<Card> able = new ArrayList<>();
            for (Card c : me.getCreaturesInPlay()) {
                if (!c.isTapped() && CombatUtil.canAttack(c, opp) && CombatUtil.getAttackCost(game, c, opp) == null) {
                    able.add(c);
                }
            }
            final List<Card> sent = new ArrayList<>();
            for (Card c : combat.getAttackers()) {
                if (combat.getDefenderByAttacker(c) == opp) {
                    sent.add(c);
                }
            }
            final int life = opp.getLife();
            if (opp.canLoseLife() && !opp.cantLoseForZeroOrLessLife()) {
                final int could = CombatMath.sureDamage(able, opp), did = CombatMath.sureDamage(sent, opp);
                if (could >= life && did < life) {
                    note("missed-lethal", me, null, "sure damage " + could + " of " + life + " with " + able + "; attacked with " + sent + " (sure " + did + ")");
                }
            }
            if (combat.getAttackers().isEmpty()) {
                return;
            }
            seat(me).attacks++;
            attack = new Attack();
            attack.attacker = me;
            attack.defender = opp;
            attack.life = life;
            for (Card c : combat.getAttackers()) {
                attack.attackers.put(c, ComputerUtilCard.evaluateCreature(c));
            }
            for (Card c : opp.getCreaturesInPlay()) {
                attack.blockers.put(c, ComputerUtilCard.evaluateCreature(c));
            }
        } catch (RuntimeException ex) {
            System.err.println("[arena] watch failed: " + ex);
            ex.printStackTrace();
        }
    }

    void blocked(final Player me, final Combat combat) {
        try {
            final List<Card> attackers = new ArrayList<>(combat.getAttackersOf(me));
            if (attackers.isEmpty()) {
                return;
            }
            final List<Card> spare = new ArrayList<>();
            for (Card c : me.getCreaturesInPlay()) {
                if (!c.isTapped() && CombatUtil.canBlock(c, combat) && !combat.isBlocking(c)) {
                    spare.add(c);
                }
            }
            final int left = ComputerUtilCombat.lifeThatWouldRemain(me, combat);
            if (ComputerUtilCombat.wouldLoseLife(me, combat) && left < 1 && me.canLoseLife() && !me.cantLoseForZeroOrLessLife()) {
                final List<Card> all = new ArrayList<>(spare);
                for (Card c : combat.getAllBlockers()) {
                    if (c.getController() == me) {
                        all.add(c);
                    }
                }
                final int least = CombatMath.heldDamage(attackers, all, me);
                if (least < me.getLife()) {
                    note("avoidable-death", me, null, "life " + me.getLife() + ", took " + (me.getLife() - left) + " and could have held it to " + least
                            + "; attackers " + attackers + ", spare " + spare + ", blocks " + combat.getAllBlockers());
                }
                return;
            }
            for (Card b : combat.getAllBlockers()) {
                if (b.getController() != me) {
                    continue;
                }
                for (Card a : combat.getAttackersBlockedBy(b)) {
                    if (combat.getBlockers(a).size() != 1) {
                        continue;
                    }
                    final boolean dies = ComputerUtilCombat.blockerWouldBeDestroyed(me, b, combat);
                    final boolean kills = ComputerUtilCombat.attackerWouldBeDestroyed(me, a, combat);
                    final int through = ComputerUtilCombat.damageIfUnblocked(a, me, combat, false);
                    if (dies && !kills && left - through >= Math.max(8, me.getStartingLife() * 2 / 5)
                            && ComputerUtilCard.evaluateCreature(b) > 100) {
                        note("needless-chump", me, b, b + " in front of " + a + " at " + me.getLife() + " life (" + through + " damage)");
                    } else if (dies && kills && ComputerUtilCard.evaluateCreature(b) - ComputerUtilCard.evaluateCreature(a) > 100
                            && left - through >= Math.max(8, me.getStartingLife() * 2 / 5)) {
                        note("bad-trade-block", me, b, b + " for " + a);
                    }
                }
            }
            for (Card a : attackers) {
                if (combat.isBlocked(a) || ComputerUtilCombat.damageIfUnblocked(a, me, combat, false) <= 0
                        && ComputerUtilCard.evaluateCreature(a) < 100) {
                    continue;
                }
                for (Card b : spare) {
                    if (CombatUtil.canBlock(a, b, combat) && !ComputerUtilCombat.canDestroyBlocker(me, b, a, combat, false)
                            && !a.hasStartOfKeyword("Menace")) {
                        final boolean kills = ComputerUtilCombat.canDestroyAttacker(me, a, b, combat, false);
                        note(kills ? "missed-free-kill-block" : "missed-safe-block", me, b, b + " could have blocked " + a + " unharmed; life "
                                + me.getLife() + " to " + left);
                        break;
                    }
                }
            }
        } catch (RuntimeException ex) {
            System.err.println("[arena] watch failed: " + ex);
            ex.printStackTrace();
        }
    }

    @Subscribe
    public void onPhase(final GameEventTurnPhase ev) {
        if (attack == null || ev.phase() == null || !ev.phase().isAfter(PhaseType.COMBAT_DAMAGE) && ev.phase().isAfter(PhaseType.COMBAT_BEGIN)) {
            return;
        }
        final Attack a = attack;
        attack = null;
        int lost = 0, won = 0;
        final List<Card> dead = new ArrayList<>(), killed = new ArrayList<>();
        for (Map.Entry<Card, Integer> e : a.attackers.entrySet()) {
            if (!e.getKey().isInPlay() && !e.getKey().isToken() || e.getKey().isToken() && !a.attacker.getCreaturesInPlay().contains(e.getKey())) {
                lost += e.getValue();
                dead.add(e.getKey());
            }
        }
        for (Map.Entry<Card, Integer> e : a.blockers.entrySet()) {
            if (!a.defender.getCreaturesInPlay().contains(e.getKey())) {
                won += e.getValue();
                killed.add(e.getKey());
            }
        }
        final int dealt = a.life - a.defender.getLife();
        // a point of damage counts for more the less life is left
        final int damageWorth = dealt * (a.life <= 10 ? 30 : 15);
        if (!game.isGameOver() && lost - won - damageWorth >= 120) {
            note("bad-attack", a.attacker, null, "lost " + dead + " (" + lost + ") for " + killed + " (" + won + ") and " + dealt + " damage; life "
                    + a.life);
        }
    }

    @Subscribe
    public void onResolved(final GameEventSpellResolved ev) {
        if (ev.hasFizzled() && ev.spell() != null && ev.spell().getHostCard() != null && ev.spell().getHostCard().getController() != null) {
            for (Player p : game.getPlayers()) {
                if (p.getName().equals(ev.spell().getHostCard().getController().getName())) {
                    note("fizzled", p, null, ev.spell().getHostCard().getName());
                }
            }
        }
    }

    void report(final JsonObject o) {
        o.add("misplays", misplays);
        final JsonObject all = new JsonObject();
        for (Map.Entry<String, Seat> e : seats.entrySet()) {
            final Seat s = e.getValue();
            final JsonObject j = new JsonObject();
            j.addProperty("turns", s.turns);
            j.addProperty("mana", s.manaTotal);
            j.addProperty("unspent", s.manaUnspent);
            j.addProperty("turnsWithUnusedPlay", s.turnsWastedPlay);
            j.addProperty("landsMissed", s.landsMissed);
            j.addProperty("attacks", s.attacks);
            j.addProperty("casts", s.casts);
            all.add(e.getKey(), j);
        }
        o.add("seats", all);
    }
}
