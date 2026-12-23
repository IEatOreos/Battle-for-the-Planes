package planes.server.ai;

import java.util.ArrayList;
import java.util.EnumSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

import forge.game.player.Player;

/**
 * General play decisions the bots make on top of Forge's AI (as opposed to {@link BotLogic}, which is about single
 * effect types). Each one fixes a kind of misplay that showed up in the arena (planes.server.BotArena), and each can be
 * switched off alone, which is how the arena measures whether it wins more games.
 *
 * All that are listed in {@link #ON} are used in normal games; the system property planes.ai.senses ("none", "all" or
 * a comma separated list) overrides that.
 */
public enum PlaySense {
    /**
     * Play a land that would otherwise stay in hand. Forge keeps some lands back for good: the bounce lands (Boros Garrison)
     * wait for a basic land to return, so a bot with only nonbasic lands sat on three lands with one in hand.
     */
    LAND_DROP,
    /**
     * Keep the lookahead working after the monarchy or the initiative has changed hands. The old holder keeps the marker
     * card, Forge can't find it when it copies the game, and every lookahead failed for the rest of that game. The same
     * happened with a permanent that remembers a token which is gone (see {@link GhostMemory}).
     */
    MARKER_REPAIR,
    /**
     * Cast a permanent the bot approves of with mana that would go unused. The lookahead's scoring doesn't see what an
     * aura like Pacifism or Faith's Fetters does to a creature, so the bot held those for the whole game.
     */
    SPEND_MANA,
    /** Attack with enough creatures when no blocks can keep the opponent alive (Forge sent one creature to use exalted). */
    SURE_KILL,
    /** Change the blocks when the ones Forge chose mean death and others don't. */
    LAST_STAND,
    /**
     * Choose again when the chosen play can't be cast. Forge's shortcut for Paradoxical Outcome also matches every "return
     * a card to your hand" spell without a legal target, and the bot tried it up to 999 times and lost its main phase.
     */
    LOOP_GUARD,
    /** Keep an X spell for later when X would be 0 or 1, and pay all it can for one whose X Forge forgot to choose. */
    HOLD_X,
    /** Search for the basic land of a colour that is missing. Forge's count rounds one land of a colour down to none. */
    FETCH_COLOR,
    /**
     * Use Forge's careful check of which creatures stay home as blockers with every deck. Forge skips it for decks with an
     * average mana value below 4, which is most of them.
     */
    HOME_GUARD,
    /** Leave attackers at home without which the next attack would be deadly. */
    HOLD_BACK,
    /** Block with two creatures where that kills the attacker and one alone only dies. */
    TEAM_BLOCK,
    /** Don't throw a creature in front of an attacker while the player's life can take the hit. */
    LATE_CHUMP,
    /** Cast a creature whose enters effect has no target with mana that would go unused: Forge held an 8/8 for four turns. */
    SPEND_BODY,
    ;

    /** Repairs of plain faults. The easy levels get only these: the others are judgement, which is what those levels lack. */
    public static final Set<PlaySense> REPAIRS = EnumSet.of(LAND_DROP, MARKER_REPAIR, LOOP_GUARD, FETCH_COLOR);

    /** The ones that earned their place. */
    static final Set<PlaySense> ON = EnumSet.noneOf(PlaySense.class);

    private static final Map<String, Integer> COUNTS = new TreeMap<>();
    /** What the arena can look up afterwards: turn, player, sense and the cards. Capped, a long match keeps the first ones. */
    private static final List<String> NOTES = new ArrayList<>();
    private static final int MAX_NOTES = 60;

    /** The senses bots have in normal games. */
    public static Set<PlaySense> defaults() {
        final String p = System.getProperty("planes.ai.senses");
        return p == null ? ON : parse(p);
    }

    public static Set<PlaySense> parse(final String s) {
        final Set<PlaySense> set = EnumSet.noneOf(PlaySense.class);
        for (String w : s.split("[,+]")) {
            final String n = w.trim().toUpperCase(Locale.ROOT).replace('-', '_');
            switch (n) {
                case "", "NONE" -> { }
                case "ALL" -> set.addAll(EnumSet.allOf(PlaySense.class));
                case "ON" -> set.addAll(ON);
                default -> set.add(valueOf(n));
            }
        }
        return set;
    }

    /** Counts a decision changed by a sense, for the arena's report. */
    static void count(final String what) {
        synchronized (COUNTS) {
            COUNTS.merge(what, 1, Integer::sum);
        }
    }

    static void count(final String what, final Player who, final String detail) {
        count(what);
        synchronized (COUNTS) {
            if (NOTES.size() < MAX_NOTES) {
                NOTES.add("T" + who.getGame().getPhaseHandler().getTurn() + " " + who.getName() + " " + what + ": " + detail);
            }
        }
    }

    public static List<String> notes() {
        synchronized (COUNTS) {
            return new ArrayList<>(NOTES);
        }
    }

    public static Map<String, Integer> counts() {
        synchronized (COUNTS) {
            return new TreeMap<>(COUNTS);
        }
    }

    public static void resetCounts() {
        synchronized (COUNTS) {
            COUNTS.clear();
            NOTES.clear();
        }
    }
}
