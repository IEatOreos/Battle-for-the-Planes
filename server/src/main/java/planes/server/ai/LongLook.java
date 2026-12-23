package planes.server.ai;

import java.util.Collections;
import java.util.List;
import java.util.Random;
import java.util.Set;
import java.util.WeakHashMap;

import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.ai.simulation.HiddenInfoShuffler;
import forge.ai.PlayerControllerAi;
import forge.game.Game;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;
import forge.util.MyRandom;

/**
 * The second opinion on a "careful" card (FreedCards.careful): one whose cost comes later than the turn it is cast
 * (Measure of Wickedness, Plague Reaver, Ancestral Knowledge), or that only sometimes does anything. A copy of the
 * game is played on through the opponent's turn and the bot's own next turn, triggers, combats and both players' next
 * few casts (by the heuristics) included, once with the play and once without; hidden cards are dealt anew, a few
 * times, so the bot plans on nothing it can't see. The play is made only when it leaves the bot better off: what the
 * bot would do with the mana and the cards otherwise counts too.
 */
final class LongLook {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");
    static final boolean ON = !Boolean.getBoolean("planes.ai.nolonglook");

    /** How many deals are played out for a play that looks good in the first. */
    static final int DEALS = 3;
    /** What a play must gain: more than the card spent on it. */
    static final int GAIN = Integer.getInteger("planes.ai.longgain", 15);
    /** One game won or lost; a board's difference is held under it, so that one lucky deal can't hide a loss. */
    private static final int GAME = 3000;
    private static final int BOARD = 1000;
    private static final int HARM = 100;
    /** What winning a turn sooner is worth. */
    private static final int SOON = 100;
    /** What each card short of this many left in the library costs the bot: it loses when it has to draw from none. */
    private static final int LIBRARY = 8;

    /** How many spells a player may cast in one main phase of a look ahead. */
    private static final int PLAYS = 3;
    /** A decision that has taken this long is made without looking any further: the card stays in hand. */
    private static final long LIMIT = Long.getLong("planes.ai.looklimit", 8000L) * 1_000_000L;

    /** The copies being played out: their players play by the heuristics alone, and leave careful cards alone. */
    private static final Set<Game> LOOKING = Collections.synchronizedSet(Collections.newSetFromMap(new WeakHashMap<>()));

    static boolean looking(final Game g) {
        return LOOKING.contains(g);
    }

    private final Player ai;
    private final Integer[] without = new Integer[DEALS];
    private final long start = System.nanoTime();

    /** A look ahead from the bot's present position; one of these per decision, so doing nothing is played out once. */
    LongLook(final Player ai) {
        this.ai = ai;
    }

    /** Whether the play, its targets and X set, is worth making. */
    boolean worth(final SpellAbility sa) {
        return gain(sa, DEALS) >= (sa.isLandAbility() ? 0 : GAIN);
    }

    /** What the play gains over not making it, on average; Integer.MIN_VALUE if a copy can't make it. */
    int gain(final SpellAbility sa, final int deals) {
        return gain(sa, deals, null);
    }

    /** As above, with the first deal's gain if it was played out already. */
    int gain(final SpellAbility sa, final int deals, final Integer first) {
        long sum = 0;
        for (int i = 0; i < deals; i++) {
            final int d = i == 0 && first != null ? first : one(sa, i);
            // a play that does harm in the first deal is not looked at in the others
            if (d == Integer.MIN_VALUE || i == 0 && d < -HARM) {
                return d;
            }
            sum += d;
        }
        final int g = (int) (sum / deals);
        if (DEBUG) {
            System.out.println("[look] " + sa.getHostCard() + (sa.isSpell() ? "" : " (ability)")
                    + (sa.getXManaCostPaid() == null ? "" : " X=" + sa.getXManaCostPaid()) + " " + sa.getTargets()
                    + " gains " + g + " over " + deals + " after " + (System.nanoTime() - start) / 1_000_000 + " ms");
        }
        return g;
    }

    /** What the play gains in one deal. */
    private int one(final SpellAbility sa, final int i) {
        if (System.nanoTime() - start > LIMIT) {
            return Integer.MIN_VALUE;
        }
        if (without[i] == null) {
            without[i] = value(null, i);
        }
        final Integer with = value(sa, i);
        if (with == null || without[i] == null) {
            return Integer.MIN_VALUE;
        }
        final int d = with - without[i];
        return Math.abs(with) >= GAME || Math.abs(without[i]) >= GAME ? Math.max(-GAME, Math.min(GAME, d))
                : Math.max(-BOARD, Math.min(BOARD, d));
    }

    /** The bot's position after its next turn, in a copy of the game where it makes the play now (or passes on it). */
    private Integer value(final SpellAbility sa, final int deal) {
        final Game game = ai.getGame();
        final Random real = MyRandom.getRandom();
        final long seed = game.getPhaseHandler().getTurn() * 31L + deal * 7919L + 17;
        MyRandom.setRandom(new Random(seed));
        Game copy = null;
        try {
            final GameSimulator sim = GameSimulator.forRollout(game, ai, !game.getStack().isEmpty());
            final Game g = copy = sim.getSimulatedGameState();
            LOOKING.add(g);
            final Player me = sim.getSimulatedAiPlayer();
            HiddenInfoShuffler.shuffle(g, sim.getGameCopier(), ai, new Random(seed));
            SimFallback.carryAttacked(game, g);
            if (sa != null && !sim.applySpellAbility(sa)) {
                return null;
            }
            final PhaseHandler ph = g.getPhaseHandler();
            final Player opp = me.getWeakestOpponent();
            final Runnable step = () -> {
                // the same luck in every step, whatever the play used up of it
                MyRandom.setRandom(new Random((seed * 1_000L + ph.getTurn()) * 31L + ph.getPhase().ordinal()));
                GameSimulator.resolveStack(g, opp);
            };
            step.run();
            // the rest of this turn, the opponent's, and the bot's own next one
            for (int i = 0; i < 4 && !g.isGameOver() && opp != null; i++) {
                final Player active = ph.getPlayerTurn();
                final boolean last = i > 0 && active == me;
                if (ph.getPhase() == PhaseType.MAIN1) {
                    cast(g, active);
                }
                if (ph.getPhase().isBefore(PhaseType.MAIN2)) {
                    ph.devAdvanceToPhase(PhaseType.MAIN2, step);
                    step.run();
                }
                if (ph.getPhase() == PhaseType.MAIN2) {
                    cast(g, active);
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
                final int turns = SOON * (ph.getTurn() - game.getPhaseHandler().getTurn());
                return me.hasWon() ? GAME * 2 - turns : -GAME * 2 + turns;
            }
            int v = new GameStateEvaluator().getScoreForGameState(g, me).value;
            final int left = me.getCardsIn(ZoneType.Library).size();
            if (left < LIBRARY) {
                v -= (LIBRARY - left) * 100;
            }
            return Math.max(-GAME + 1, Math.min(GAME - 1, v));
        } catch (RuntimeException ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return null;
        } finally {
            LOOKING.remove(copy);
            MyRandom.setRandom(real);
        }
    }

    /** The active player's casts (and land) in its main phase of the copy, as its heuristics choose them. */
    private static void cast(final Game g, final Player p) {
        if (!(p.getController() instanceof PlayerControllerAi pc)) {
            return;
        }
        for (int i = 0; i < PLAYS && !g.isGameOver(); i++) {
            final List<SpellAbility> next = pc.chooseSpellAbilityToPlay();
            if (next == null || next.isEmpty()) {
                return;
            }
            i -= next.get(0).isLandAbility() ? 1 : 0;
            pc.playChosenSpellAbility(next.get(0));
            GameSimulator.resolveStack(g, p.getWeakestOpponent());
        }
    }
}
