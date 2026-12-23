package planes.server.ai;

import forge.ai.ComputerUtilCard;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.player.Player;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;
import forge.util.Expressions;

/**
 * A permanent sacrificed in the upkeep if its owner has another beside it (Reclusive Wight): what would be the other one
 * stays in hand unless it is clearly better.
 */
final class Alone {

    /** What losing a card on the way costs. */
    private static final int CARD = 40;

    private Alone() {
    }

    /** Whether this card, once in play, makes the bot sacrifice something that it could keep otherwise. */
    static boolean leaves(final Player p, final Card played) {
        return played != null && played.isPermanent() && lost(p, played) != null;
    }

    /** Whether what would be lost is worth more than the card: for the copies, which don't look ahead themselves. */
    static boolean better(final Player p, final Card played) {
        final Card gone = lost(p, played);
        return gone != null && worth(played) < worth(gone) + CARD;
    }

    private static int worth(final Card c) {
        return c.isCreature() ? ComputerUtilCard.evaluateCreature(c) : 90 + 15 * c.getCMC();
    }

    private static Card lost(final Player p, final Card played) {
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : FreedCards.careful(c) ? c.getTriggers() : java.util.List.<Trigger>of()) {
                if (t.getMode() != TriggerType.Phase || !"Upkeep".equals(t.getParam("Phase")) || !t.hasParam("IsPresent")
                        || !t.getParamOrDefault("PresentCompare", "GE1").startsWith("GE") || t.ensureAbility() == null
                        || t.ensureAbility().getApi() != ApiType.Sacrifice || t.ensureAbility().hasParam("SacValid")) {
                    continue;
                }
                final String[] what = t.getParam("IsPresent").split(",");
                final int now = CardLists.getValidCards(p.getCardsIn(ZoneType.Battlefield), what, p, c, null).size();
                final String most = t.getParamOrDefault("PresentCompare", "GE1");
                final int n = Integer.parseInt(most.substring(2));
                if (played.isValid(what, p, c, null) && !Expressions.compare(now, most, n) && Expressions.compare(now + 1, most, n)) {
                    return c;
                }
            }
        }
        return null;
    }
}
