package planes.server.ai;

import java.util.Random;

import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.ai.simulation.HiddenInfoShuffler;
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
 * game is played on through the opponent's turn and the bot's own next turn, triggers and combats included but nothing
 * more cast by either side, once with the play and once without; hidden cards are dealt anew, a few times, so the bot
 * plans on nothing it can't see. The play is made only when it leaves the bot better off.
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
    /** What each card short of this many left in the library costs the bot: it loses when it has to draw from none. */
    private static final int LIBRARY = 8;

    private LongLook() {
    }

    /** Whether the play, its targets and X set, is worth making. */
    static boolean worth(final Player ai, final SpellAbility sa) {
        return gain(ai, sa, DEALS) >= (sa.isLandAbility() ? 0 : GAIN);
    }

    /** What the play gains over not making it, on average; Integer.MIN_VALUE if a copy can't make it. */
    static int gain(final Player ai, final SpellAbility sa, final int deals) {
        long sum = 0;
        for (int i = 0; i < deals; i++) {
            final Integer without = value(ai, null, i);
            final Integer with = value(ai, sa, i);
            if (with == null || without == null) {
                return Integer.MIN_VALUE;
            }
            final int d = with - without;
            sum += Math.abs(with) >= GAME || Math.abs(without) >= GAME ? Math.max(-GAME, Math.min(GAME, d))
                    : Math.max(-BOARD, Math.min(BOARD, d));
        }
        final int g = (int) (sum / deals);
        if (DEBUG) {
            System.out.println("[look] " + sa.getHostCard() + (sa.isSpell() ? "" : " (ability)")
                    + (sa.getXManaCostPaid() == null ? "" : " X=" + sa.getXManaCostPaid()) + " " + sa.getTargets()
                    + " gains " + g + " over " + deals);
        }
        return g;
    }

    /** The bot's position after its next turn, in a copy of the game where it makes the play now (or nothing). */
    private static Integer value(final Player ai, final SpellAbility sa, final int deal) {
        final Game game = ai.getGame();
        final Random real = MyRandom.getRandom();
        final long seed = game.getPhaseHandler().getTurn() * 31L + deal * 7919L + 17;
        MyRandom.setRandom(new Random(seed));
        try {
            final GameSimulator sim = GameSimulator.forRollout(game, ai, !game.getStack().isEmpty());
            final Game g = sim.getSimulatedGameState();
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
            // on through the turns until the bot's own next one, then to its end step
            for (int i = 0; i < 4 && !g.isGameOver() && opp != null; i++) {
                final boolean last = i > 0 && ph.isPlayerTurn(me);
                if (last) {
                    ph.devAdvanceToPhase(PhaseType.END_OF_TURN, step);
                    step.run();
                    break;
                }
                if (!ph.devAdvanceThroughTurnEnd(PhaseType.UPKEEP, step)) {
                    break;
                }
            }
            if (g.isGameOver() || !me.isInGame()) {
                return me.hasWon() ? GAME * 2 : -GAME * 2;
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
            MyRandom.setRandom(real);
        }
    }
}
