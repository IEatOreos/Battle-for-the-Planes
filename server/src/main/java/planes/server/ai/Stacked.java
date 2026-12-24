package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.PlayerZone;
import forge.game.zone.ZoneType;

/**
 * The next cards drawn with and without a play that takes cards out of the bot's library and shuffles it (Mana Severance).
 * Two shuffles that know nothing of each other put a land on top of one and not of the other, and that luck weighed
 * more than what the play did to the library. So both are dealt by the same luck: the same place, counted from the lands
 * to the dearest spell, gives a land in both while about as many of the cards are lands. Over the deals each part of the
 * library comes up in turn.
 */
final class Stacked {

    /** How many of the next draws are dealt this way. */
    private static final int DRAWS = 3;

    private Stacked() {
    }

    /** Whether the card's own spell takes any number of cards out of its owner's library. */
    static boolean by(final Card c) {
        if (c == null || !c.isInstant() && !c.isSorcery()) {
            return false;
        }
        for (SpellAbility sa : c.getSpells()) {
            for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
                if (s.getApi() == ApiType.ChangeZone && "Library".equals(s.getParam("Origin")) && "Exile".equals(s.getParam("Destination"))
                        && !s.hasParam("ValidTgts") && !s.getParamOrDefault("ChangeNum", "1").matches("\\d+")) {
                    return true;
                }
            }
        }
        return false;
    }

    /** The order the player's library is in. */
    static List<Card> order(final Player p) {
        final List<Card> out = new ArrayList<>();
        p.getCardsIn(ZoneType.Library).forEach(out::add);
        return out;
    }

    /** Whether the library has been shuffled since it was in this order. */
    static boolean shuffled(final Player p, final List<Card> before) {
        final List<Card> now = order(p);
        final List<Card> then = new ArrayList<>(before);
        then.retainAll(now);
        return !now.equals(then);
    }

    static void deal(final Player p, final int deal) {
        final List<Card> left = order(p);
        left.sort((a, b) -> Integer.compare(a.isLand() ? -1 : a.getCMC(), b.isLand() ? -1 : b.getCMC()));
        final List<Card> top = new ArrayList<>();
        for (int i = 0; i < DRAWS && !left.isEmpty(); i++) {
            // steps of the golden section fall into every part of the library in turn
            final double at = (0.5 + (deal + i * 5) * 0.6180339887) % 1;
            top.add(left.remove((int) (at * left.size())));
        }
        final List<Card> rest = order(p);
        rest.removeAll(top);
        top.addAll(rest);
        ((PlayerZone) p.getZone(ZoneType.Library)).setCards(top);
    }
}
