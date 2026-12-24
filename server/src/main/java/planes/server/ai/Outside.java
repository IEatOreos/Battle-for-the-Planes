package planes.server.ai;

import java.util.List;

import forge.ai.simulation.GameCopier;
import forge.game.Game;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.zone.ZoneType;

/** The bot's cards outside the game, which a copy of the game leaves out: in it Ring of Ma'ruf fetched nothing. */
final class Outside {

    private Outside() {
    }

    static void carry(final Game game, final GameCopier copier) {
        for (Player p : game.getPlayers()) {
            if (p.getCardsIn(ZoneType.Sideboard).isEmpty() || !fetches(p)) {
                continue;
            }
            final Player there = (Player) copier.find(p);
            for (Card c : p.getCardsIn(ZoneType.Sideboard)) {
                if (c.getPaperCard() != null) {
                    there.getZone(ZoneType.Sideboard).add(Card.fromPaperCard(c.getPaperCard(), there));
                }
            }
        }
    }

    /** Whether a careful card of the player's looks there. */
    private static boolean fetches(final Player p) {
        for (ZoneType z : List.of(ZoneType.Hand, ZoneType.Battlefield, ZoneType.Command)) {
            for (Card c : p.getCardsIn(z)) {
                final Card from = c.isImmutable() && c.getEffectSource() != null ? c.getEffectSource() : c;
                if (FreedCards.careful(from) && (from.getSVars().values().stream().anyMatch(s -> s.contains("Origin$ Sideboard"))
                        || from.getSpells().stream().anyMatch(s -> "Sideboard".equals(s.getParam("Origin"))))) {
                    return true;
                }
            }
        }
        return false;
    }
}
