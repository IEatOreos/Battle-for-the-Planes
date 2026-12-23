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
    private static final Set<String> CARDS = Set.of(
            "Aleatory",
            "Cruel Fate",
            "Dark Deal",
            "Extract",
            "Foresight",
            "Gravebind",
            "Grim Reminder",
            "Marshaling the Troops",
            "Measure of Wickedness",
            "Renounce",
            "Savage Summoning",
            "Seedtime",
            "Simulacrum",
            "Spy Network",
            "Telim'Tor's Edict");

    /**
     * Cards that win a game when the turn for them comes (all of the bot's life on one attacker, all of its lands for two
     * big creatures): they are not spent on one Hill Giant, or on two 1/1s for a land.
     */
    private static final Set<String> WINNERS = Set.of(
            "Devastating Summons",
            "Hatred");

    private Narrow() {
    }

    /** What the card is worth while it waits in hand: {@code usual}, less for a card of few moments, more for a winner. */
    static int held(final Card c, final int usual) {
        return WINNERS.contains(c.getName()) ? usual * 4 : CARDS.contains(c.getName()) ? usual * 2 / 5 : usual;
    }
}
