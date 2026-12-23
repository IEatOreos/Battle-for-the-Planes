package planes.server.ai;

import java.util.Comparator;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardPredicates;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * "That player may sacrifice a creature; if they don't, they lose 5 life" (Pillar Tombs of Aku), asked of the opponent of
 * whoever has the card. Forge's player keeps an Ornithopter and takes the five every time; the bot must count on one who
 * gives up what costs less, and waits for the bot's own upkeep to come round.
 */
final class Toll {

    private Toll() {
    }

    /** The life the player loses if it gives up nothing, or 0 if this is no such question. */
    private static int life(final Player p, final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.Sacrifice || !sa.hasParam("Optional") || !"Creature".equals(sa.getParam("SacValid"))
                || !"TriggeredPlayer".equals(sa.getParam("Defined")) || !FreedCards.careful(sa.getHostCard())
                || !sa.getHostCard().getController().isOpponentOf(p)) {
            return 0;
        }
        for (SpellAbility s = sa.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.LoseLife && "TriggeredPlayer".equals(s.getParam("Defined"))
                    && s.getParamOrDefault("LifeAmount", "").matches("\\d+")) {
                return Integer.parseInt(s.getParam("LifeAmount"));
            }
        }
        return 0;
    }

    static boolean asked(final Player p, final SpellAbility sa) {
        return life(p, sa) > 0;
    }

    /** The creature the player gives up: its cheapest, if that is worth less than the life and what the other side pays next; or null. */
    static Card pays(final Player p, final SpellAbility sa) {
        final int lost = life(p, sa);
        final Card least = cheapest(p, sa);
        if (least == null) {
            return null;
        }
        final Player other = sa.getHostCard().getController();
        final Card theirs = cheapest(other, sa);
        final int next = Math.min(LongLook.price(theirs), LongLook.lifePrice(other.getLife(), lost));
        return p.getLife() <= lost || LongLook.price(least) <= LongLook.lifePrice(p.getLife(), lost) + next ? least : null;
    }

    private static Card cheapest(final Player p, final SpellAbility sa) {
        return new CardCollection(p.getCreaturesInPlay()).stream().filter(CardPredicates.canBeSacrificedBy(sa, true))
                .min(Comparator.comparingInt(LongLook::price)).orElse(null);
    }
}
