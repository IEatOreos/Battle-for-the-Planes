package planes.server;

import forge.game.event.GameEvent;
import forge.game.event.GameEventAttackersDeclared;
import forge.game.event.GameEventBlockersDeclared;
import forge.game.event.GameEventLandPlayed;
import forge.game.event.GameEventSpellAbilityCast;
import forge.game.event.GameEventSpellResolved;
import forge.game.event.GameEventTurnBegan;
import forge.game.event.GameEventTurnPhase;
import forge.game.phase.PhaseType;

/**
 * Sets the pace of an AI vs AI game so a person can follow it. Forge's AIs play as fast as the computer
 * allows; this holds the game thread for a moment after each thing worth seeing (a spell cast, a land,
 * attackers...), long enough for the client to animate it. The speed divides every pause: 1x, 2x, 4x.
 * Speed 0 is a pause: the game waits at the next event until the speed goes up again.
 *
 * Forge's event bus is synchronous, so sleeping in the event handler holds the game where it is.
 */
final class WatchPacer {
    static final int[] SPEEDS = {0, 1, 2, 4};

    /** Pauses at 1x, in milliseconds. */
    private static final int TURN_BEGAN = 700;
    private static final int STEP = 140;
    private static final int COMBAT_STEP = 450;
    private static final int LAND = 600;
    private static final int CAST = 1100;
    private static final int RESOLVE = 650;
    private static final int ATTACK = 1000;
    private static final int BLOCK = 900;

    private volatile int speed;
    private volatile boolean stopped;

    WatchPacer(int speed) {
        this.speed = valid(speed);
    }

    static int valid(int speed) {
        for (int s : SPEEDS) {
            if (s == speed) {
                return s;
            }
        }
        return 1;
    }

    int speed() {
        return speed;
    }

    void setSpeed(int s) {
        speed = valid(s);
    }

    /** The game is being thrown away: let the game thread go and never hold it again. */
    void stop() {
        stopped = true;
    }

    /** Called on the game thread after the event went to the client. */
    void after(GameEvent ev) {
        int ms = pauseFor(ev);
        if (ms <= 0 || stopped) {
            return;
        }
        long waited = 0;
        // Sleep in small steps so a new speed (or a stop) takes effect at once.
        while (!stopped) {
            int s = speed;
            if (s > 0 && waited >= ms / s) {
                return;
            }
            try {
                Thread.sleep(25);
            } catch (InterruptedException ex) {
                Thread.currentThread().interrupt();
                return;
            }
            if (s > 0) {
                waited += 25;
            }
        }
    }

    private static int pauseFor(GameEvent ev) {
        if (ev instanceof GameEventSpellAbilityCast) {
            return CAST;
        }
        if (ev instanceof GameEventSpellResolved) {
            return RESOLVE;
        }
        if (ev instanceof GameEventLandPlayed) {
            return LAND;
        }
        if (ev instanceof GameEventAttackersDeclared a) {
            return a.attackersMap() == null || a.attackersMap().isEmpty() ? 0 : ATTACK;
        }
        if (ev instanceof GameEventBlockersDeclared b) {
            return b.blockers() == null || b.blockers().isEmpty() ? 0 : BLOCK;
        }
        if (ev instanceof GameEventTurnBegan) {
            return TURN_BEGAN;
        }
        if (ev instanceof GameEventTurnPhase p && p.phase() != null) {
            return p.phase() == PhaseType.COMBAT_DAMAGE || p.phase() == PhaseType.COMBAT_FIRST_STRIKE_DAMAGE
                    ? COMBAT_STEP : p.phase() == PhaseType.MAIN1 || p.phase() == PhaseType.MAIN2 || p.phase() == PhaseType.END_OF_TURN
                    ? STEP : 0;
        }
        return 0;
    }
}
