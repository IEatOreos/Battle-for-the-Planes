package planes.server.ai;

import java.util.EnumSet;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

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
    ;

    /** The ones that earned their place. */
    static final Set<PlaySense> ON = EnumSet.noneOf(PlaySense.class);

    private static final Map<String, Integer> COUNTS = new TreeMap<>();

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

    public static Map<String, Integer> counts() {
        synchronized (COUNTS) {
            return new TreeMap<>(COUNTS);
        }
    }

    public static void resetCounts() {
        synchronized (COUNTS) {
            COUNTS.clear();
        }
    }
}
