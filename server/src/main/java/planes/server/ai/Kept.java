package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.simulation.GameCopier;
import forge.game.Game;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/** Cards a permanent keeps in exile until its controller takes them back into hand (Gustha's Scepter): not lost, only away. */
final class Kept {

    /** What such a card is worth less than one in hand: the tap it takes to have it back, and what may happen to its keeper. */
    static final int LESS = 6;

    private Kept() {
    }

    static List<Card> cards(final Player p) {
        final List<Card> out = new ArrayList<>();
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            if (c.hasRemembered() && givesBack(c)) {
                for (Object o : c.getRemembered()) {
                    if (o instanceof Card k && k.isInZone(ZoneType.Exile) && k.getOwner() == p) {
                        out.add(k);
                    }
                }
            }
        }
        return out;
    }

    /** Which permanent each exiled card went away with, which a copy of the game leaves out: in it nothing came back. */
    static void carry(final Game game, final GameCopier copier) {
        for (Card c : game.getCardsIn(ZoneType.Exile)) {
            final Card by = c.getExiledWith();
            final Card there = by == null ? null : copier.find(c);
            final Card with = by == null ? null : copier.find(by);
            if (there != null && with != null) {
                there.setExiledWith(with);
                with.addExiledCard(there);
            }
        }
    }

    private static boolean givesBack(final Card c) {
        for (SpellAbility sa : c.getNonManaAbilities()) {
            if (sa.isActivatedAbility() && sa.getApi() == ApiType.ChangeZone && "Exile".equals(sa.getParam("Origin"))
                    && "Hand".equals(sa.getParam("Destination")) && sa.getParamOrDefault("ChangeType", "").contains("IsRemembered")) {
                return true;
            }
        }
        return false;
    }
}
