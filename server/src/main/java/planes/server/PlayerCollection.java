package planes.server;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.deck.CardPool;
import forge.deck.Deck;
import forge.deck.DeckSection;
import forge.item.PaperCard;

import java.util.HashMap;
import java.util.Map;

/**
 * The cards the player has earned (from packs, rewards and starter decks), as the client sends them in a
 * "collection" message. The client keeps the collection; the server only uses it to limit the deck editor
 * and to say which of the player's decks hold cards they don't have yet. Before the first message nothing
 * is limited. Basic lands are always free, any number of them. The AI's decks are never limited.
 */
final class PlayerCollection {
    private static volatile Map<String, Integer> owned;

    private PlayerCollection() { }

    /** Takes {@code cards}: an object of card name to copies owned. A missing or null {@code cards} lifts the limit. */
    static void set(JsonObject msg) {
        JsonElement cards = msg.get("cards");
        if (cards == null || cards.isJsonNull()) {
            owned = null;
            return;
        }
        Map<String, Integer> m = new HashMap<>();
        if (cards != null && cards.isJsonObject()) {
            for (Map.Entry<String, JsonElement> e : cards.getAsJsonObject().entrySet()) {
                try {
                    int n = e.getValue().getAsInt();
                    if (n > 0) m.put(e.getKey(), n);
                } catch (RuntimeException ignored) {
                    // not a number: skip it
                }
            }
        }
        owned = m;
    }

    static boolean active() {
        return owned != null;
    }

    static boolean free(PaperCard pc) {
        return pc.getRules() != null && pc.getRules().getType().isBasicLand();
    }

    /** How many copies of this card the player may put in a deck (Integer.MAX_VALUE: no limit). */
    static int allowed(PaperCard pc) {
        Map<String, Integer> m = owned;
        if (m == null || pc == null || free(pc)) {
            return Integer.MAX_VALUE;
        }
        return m.getOrDefault(pc.getName(), 0);
    }

    static boolean owns(PaperCard pc) {
        return allowed(pc) > 0;
    }

    /** Copies in the deck beyond what the player owns (0 when nothing is missing or nothing is limited). */
    static int missing(Deck d) {
        if (owned == null || d == null) {
            return 0;
        }
        Map<String, Integer> need = new HashMap<>();
        Map<String, PaperCard> any = new HashMap<>();
        for (DeckSection s : new DeckSection[] {DeckSection.Main, DeckSection.Sideboard, DeckSection.Commander}) {
            CardPool p = d.get(s);
            if (p == null) continue;
            for (Map.Entry<PaperCard, Integer> e : p) {
                need.merge(e.getKey().getName(), e.getValue(), Integer::sum);
                any.putIfAbsent(e.getKey().getName(), e.getKey());
            }
        }
        int missing = 0;
        for (Map.Entry<String, Integer> e : need.entrySet()) {
            int have = allowed(any.get(e.getKey()));
            if (have != Integer.MAX_VALUE && e.getValue() > have) {
                missing += e.getValue() - have;
            }
        }
        return missing;
    }
}
