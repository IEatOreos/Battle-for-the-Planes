package planes.server.ai;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.lang.reflect.Field;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collection;
import java.util.List;

import forge.StaticData;
import forge.card.CardAiHints;
import forge.card.CardRules;

/**
 * Cards whose "AI:RemoveDeck:All" flag we clear because the bots now play them (resources/planes/ai/freed-cards.txt).
 *
 * The flag keeps a card out of every deck built for a bot and stops the normal AI from casting it. A card is only
 * listed once the bench (planes.server.BotBench) shows the bot casting it at a sensible time.
 */
public final class FreedCards {
    private FreedCards() { }

    static final String RESOURCE = "/planes/ai/freed-cards.txt";

    /**
     * Cards the bots can use (the bench shows them casting each one) but that were not checked to be good plays: their
     * flag is cleared too, unless the system property planes.ai.usable is false or the environment variable
     * PLANES_AI_USABLE is "off", which keeps them out of the bots' hands and decks.
     */
    static final String USABLE = "/planes/ai/usable-cards.txt";

    /** The card names in freed-cards.txt, in order. */
    public static List<String> names() {
        return names(RESOURCE);
    }

    /** The card names in usable-cards.txt, in order. */
    public static List<String> usableNames() {
        return names(USABLE);
    }

    /** Whether the cards of usable-cards.txt lose their flag too. */
    public static boolean usableOn() {
        return !"false".equalsIgnoreCase(System.getProperty("planes.ai.usable"))
                && !"off".equalsIgnoreCase(System.getenv("PLANES_AI_USABLE"));
    }

    private static List<String> names(final String resource) {
        final List<String> names = new ArrayList<>();
        try (InputStream in = FreedCards.class.getResourceAsStream(resource)) {
            if (in == null) {
                return names;
            }
            final BufferedReader r = new BufferedReader(new InputStreamReader(in, StandardCharsets.UTF_8));
            for (String line; (line = r.readLine()) != null; ) {
                line = line.trim();
                if (!line.isEmpty() && !line.startsWith("#")) {
                    names.add(line);
                }
            }
        } catch (IOException ex) {
            System.err.println("[planes] Could not read " + resource + ": " + ex);
        }
        return names;
    }

    /** Cards whose flag was cleared here (freed, or tried on the bench). */
    private static final java.util.Set<String> CLEARED = java.util.concurrent.ConcurrentHashMap.newKeySet();

    /**
     * True for a card Forge flagged: one freed here or tried on the bench, or one still flagged. Logic that narrows what
     * Forge does (such as a costly pump only when it wins something) applies to these alone, so the cards Forge already
     * plays keep its play.
     */
    public static boolean forgeFlagged(final forge.game.card.Card c) {
        if (c.getName().isEmpty() && !c.isFaceDown()) {
            return false; // no card at all: the rules ask with a stand-in (the legend rule), and Forge has no rules for that
        }
        // a face-down morph goes by its face-up name
        return CLEARED.contains(c.getName()) || c.isFaceDown()
                && CLEARED.contains(c.getState(forge.card.CardStateName.Original).getName())
                || forge.ai.ComputerUtilCard.isCardRemAIDeck(c);
    }

    /** For the bench: every card plays as it would in freed-cards.txt, without the looser rules of usable-only cards. */
    private static final boolean AS_FREED = Boolean.getBoolean("planes.ai.asfreed");

    /** The names in freed-cards.txt: the cards checked to be good plays. */
    private static volatile java.util.Set<String> freedSet;

    /**
     * A flagged card the bots may use that was not checked to be a good play (usable-cards.txt, or one on the bench that
     * is not in freed-cards.txt): the simulation casts it when it leaves the bot no worse off, not only when it gains.
     */
    public static boolean usableOnly(final forge.game.card.Card c) {
        if (AS_FREED || !forgeFlagged(c)) {
            return false;
        }
        java.util.Set<String> freed = freedSet;
        if (freed == null) {
            freedSet = freed = new java.util.HashSet<>(names());
        }
        final String name = c.isFaceDown() ? c.getState(forge.card.CardStateName.Original).getName() : c.getName();
        return !freed.contains(name);
    }

    /** Checked cards that keep the careful play they were checked with (resources/planes/ai/careful-cards.txt). */
    static final String CAREFUL = "/planes/ai/careful-cards.txt";
    private static volatile java.util.Set<String> carefulSet;

    /**
     * A flagged card played only when a longer look ahead ({@link LongLook}) says so: every usable-only card, and the
     * checked cards of careful-cards.txt.
     */
    static boolean careful(final forge.game.card.Card c) {
        if (!forgeFlagged(c)) {
            return false;
        }
        java.util.Set<String> set = carefulSet;
        if (set == null) {
            carefulSet = set = new java.util.HashSet<>(names(CAREFUL));
        }
        final String name = c.isFaceDown() ? c.getState(forge.card.CardStateName.Original).getName() : c.getName();
        return set.contains(name) || usableOnly(c);
    }

    static void apply() {
        int freed = 0;
        for (String name : names()) {
            freed += unflag(name) ? 1 : 0;
        }
        int usable = 0;
        if (usableOn()) {
            for (String name : usableNames()) {
                usable += unflag(name) ? 1 : 0;
            }
        }
        System.out.println("[planes] Bot logic installed; " + freed + " cards freed for the bots"
                + (usable > 0 ? ", and " + usable + " more they can use (not checked as good plays)." : "."));
    }

    /** Clears the AI:RemoveDeck:All flag of every card with this name; false if there is no such card. */
    public static boolean unflag(final String name) {
        return setFlag(name, false);
    }

    /** Sets the AI:RemoveDeck:All flag of a card (the bench uses it to compare with and without). */
    public static boolean setFlag(final String name, final boolean removedFromAiDecks) {
        final StaticData data = StaticData.instance();
        // with lazy loading the script may not be read yet, and reading it later would bring the flag back
        data.attemptToLoadCard(name);
        final CardRules rules = data.getCommonCards().getRules(name, true);
        if (rules == null) {
            System.err.println("[planes] The bot card lists name an unknown card: " + name);
            return false;
        }
        if (!removedFromAiDecks) {
            CLEARED.add(name);
        }
        setRemoved(rules, removedFromAiDecks);
        return true;
    }

    static void setRemoved(final CardRules rules, final boolean value) {
        try {
            final CardAiHints hints = rules.getAiHints();
            final Field f = CardAiHints.class.getDeclaredField("isRemovedFromAIDecks");
            f.setAccessible(true);
            f.setBoolean(hints, value);
        } catch (ReflectiveOperationException | RuntimeException ex) {
            System.err.println("[planes] Could not change the AI flag of " + rules.getName() + ": " + ex);
        }
    }

    /** For the bench: the flag of several cards at once. */
    public static void setFlags(final Collection<String> names, final boolean value) {
        for (String n : names) {
            setFlag(n, value);
        }
    }
}
