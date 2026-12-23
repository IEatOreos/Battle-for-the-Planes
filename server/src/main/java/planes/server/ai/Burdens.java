package planes.server.ai;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.spellability.SpellAbility;

/**
 * Permanents nobody wants to keep: they hurt their controller, and all they do for it is go to an opponent (Jinxed Ring,
 * Jinxed Idol, Jinxed Choker). One in play counts against whoever has it.
 */
final class Burdens {

    private static final int PRICE = -45;
    /** With no creature to pay with it stays where it is, and hurts every turn. */
    private static final int STAYS = -75;

    static int price(final Card c) {
        return c.getController().getCreaturesInPlay().isEmpty() ? STAYS : PRICE;
    }

    private Burdens() {
    }

    static boolean is(final Card c) {
        if (c.isCreature() || c.isLand() || c.isEnchantingCard()) {
            return false;
        }
        for (SpellAbility sa : c.getNonManaAbilities()) {
            if (sa.isActivatedAbility() && sa.getApi() == ApiType.GainControl && "Self".equals(sa.getParam("Defined"))
                    && sa.getParamOrDefault("ValidTgts", "").contains("Opponent")) {
                return true;
            }
        }
        return false;
    }
}
