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

    /** The card names in freed-cards.txt, in order. */
    public static List<String> names() {
        final List<String> names = new ArrayList<>();
        try (InputStream in = FreedCards.class.getResourceAsStream(RESOURCE)) {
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
            System.err.println("[planes] Could not read " + RESOURCE + ": " + ex);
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
        // a face-down morph goes by its face-up name
        return CLEARED.contains(c.getName()) || c.isFaceDown()
                && CLEARED.contains(c.getState(forge.card.CardStateName.Original).getName())
                || forge.ai.ComputerUtilCard.isCardRemAIDeck(c);
    }

    static void apply() {
        int freed = 0;
        for (String name : names()) {
            freed += unflag(name) ? 1 : 0;
        }
        System.out.println("[planes] Bot logic installed; " + freed + " cards freed for the bots.");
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
            System.err.println("[planes] freed-cards.txt names an unknown card: " + name);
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
