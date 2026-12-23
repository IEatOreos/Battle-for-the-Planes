package planes.server.ai;

import forge.game.Game;

import java.util.Collections;
import java.util.Map;
import java.util.WeakHashMap;

/**
 * How long the bots may think ahead: each decision has its limit, and so have all the decisions of one turn together, or a
 * hand of careful cards would hold up the game at every step (a full board: over a minute a turn).
 */
final class Clock {
    /** One decision, in nanoseconds. */
    static final long DECISION = Long.getLong("planes.ai.looklimit", 8000L) * 1_000_000L;
    /** All decisions of a turn. After that each gets a quick look only, and a little later none. */
    private static final long TURN = DECISION * 5 / 2;
    private static final long QUICK = DECISION / 6;

    /** For each game: the turn, and how long the bots have thought ahead in it so far. */
    private static final Map<Game, long[]> SPENT = Collections.synchronizedMap(new WeakHashMap<>());
    private static final ThreadLocal<int[]> DEPTH = ThreadLocal.withInitial(() -> new int[1]);

    private Clock() { }

    private static long[] spent(final Game game) {
        final long[] t = SPENT.computeIfAbsent(game, g -> new long[2]);
        final int turn = game.getPhaseHandler().getTurn();
        if (t[0] != turn) {
            t[0] = turn;
            t[1] = 0;
        }
        return t;
    }

    /** Thinking begins; what is thought of on the way counts only once. */
    static long begin() {
        DEPTH.get()[0]++;
        return System.nanoTime();
    }

    static void end(final Game game, final long began) {
        if (--DEPTH.get()[0] == 0) {
            spent(game)[1] += System.nanoTime() - began;
        }
    }

    /** How long the next decision may take. */
    static long limit(final Game game) {
        return Math.min(DECISION, Math.max(QUICK, TURN - spent(game)[1]));
    }

    /** Whether the bots have thought long enough this turn. */
    static boolean up(final Game game) {
        return spent(game)[1] > TURN + TURN / 4;
    }
}
