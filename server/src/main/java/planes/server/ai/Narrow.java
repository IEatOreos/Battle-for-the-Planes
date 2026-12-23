package planes.server.ai;

import java.util.Set;

import forge.game.card.Card;

/**
 * Cards that do nothing at most times (Renounce without something about to be lost, Measure of Wickedness without a card
 * to pass it on with): in hand they are worth less than another card, so the bot doesn't wait for a better moment when a
 * good one is there.
 */
final class Narrow {

    /** One to a line, so that two people can add to it at once. */
    private static final Set<String> CARDS = Set.of("Seedtime", 
            "Aleatory",
            "Dark Deal",
            "Gravebind",
            "Grim Reminder",
            "Marshaling the Troops",
            "Measure of Wickedness",
            "Renounce",
            "Savage Summoning",
            "Simulacrum",
            "Telim'Tor's Edict");

    private Narrow() {
    }

    /** What the card is worth while it waits in hand: {@code usual}, or less for a card of few moments. */
    static int held(final Card c, final int usual) {
        return CARDS.contains(c.getName()) ? usual * 2 / 5 : usual;
    }
}
