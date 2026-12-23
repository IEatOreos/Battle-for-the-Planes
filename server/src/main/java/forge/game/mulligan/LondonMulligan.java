package forge.game.mulligan;

import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.player.Player;
import forge.game.zone.ZoneType;

import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

/**
 * Battle for the Planes: the London mulligan in the order the rules give it (rule 103.5c). A redraw shuffles the
 * hand away and draws a full new hand; the cards owed for the mulligans taken so far go to the bottom of the
 * library only once the player keeps, chosen from the hand they keep. Forge's own class (forge-game, same name)
 * asked for and moved them during every redraw, so a player saw six cards and was asked to keep them; this one
 * replaces it in the engine server's jar (the server's own classes come first in the shaded jar).
 *
 * <p>What a player is asked when they decide is unchanged in kind: keep or mulligan, now with the real count of
 * cards that keeping costs ({@link #cardsToBottomIfKept}), which the AI already uses to judge its hand and the
 * client shows as "Keep 6". {@link #bottomIfKept} gives that count to the bridge for the prompt. Free mulligans
 * (more than two players, Brawl) owe nothing for the first redraw, as before. Other mulligan rules are untouched.
 */
public class LondonMulligan extends AbstractMulligan {
    /** How many cards each player (by id) owes to the bottom if they keep the hand they hold now. */
    private static final Map<Integer, Integer> OWED = new ConcurrentHashMap<>();

    public LondonMulligan(Player p, boolean firstMullFree) {
        super(p, firstMullFree);
        OWED.remove(p.getId());
    }

    /** The cards player <code>playerId</code> would put on the bottom by keeping now (0 when none or unknown). */
    public static int bottomIfKept(int playerId) {
        Integer n = OWED.get(playerId);
        return n == null ? 0 : n;
    }

    @Override
    public boolean canMulligan() {
        return !kept && tuckCardsDuringMulligan() <= player.getMaxHandSize();
    }

    @Override
    public int handSizeAfterNextMulligan() {
        return player.getMaxHandSize();
    }

    /** A redraw draws a whole new hand; nothing goes to the bottom yet (see {@link #keep}). */
    @Override
    public void mulliganDraw() {
        player.drawCards(handSizeAfterNextMulligan());
        OWED.put(player.getId(), cardsToBottomIfKept());
    }

    @Override
    public int tuckCardsDuringMulligan() {
        if (timesMulliganed == 0) {
            return 0;
        }

        int extraCard = firstMulliganFree ? 1 : 0;
        return timesMulliganed - extraCard;
    }

    @Override
    public int cardsToBottomIfKept() {
        return Math.max(0, tuckCardsDuringMulligan());
    }

    /** Keeping: the player chooses the cards they owe from this hand, and those go to the bottom of the library. */
    @Override
    public void keep() {
        super.keep();
        int owed = Math.min(cardsToBottomIfKept(), player.getZone(ZoneType.Hand).size());
        if (owed > 0) {
            CardCollection hand = new CardCollection(player.getCardsIn(ZoneType.Hand));
            for (final Card c : player.getController().tuckCardsViaMulligan(hand, owed)) {
                player.getGame().getAction().moveToLibrary(c, -1, null);
            }
        }
        OWED.remove(player.getId());
    }
}
