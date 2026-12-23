package planes.server.ai;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/**
 * A land that is sacrificed once its player plays another (City of Traitors) makes two mana: the lands in hand wait, or
 * the bot has less mana than before for a turn or more. They come down when one of them makes a color a spell in hand
 * needs, or when there are enough of them to get past what the City makes.
 */
final class HeldLand {

    /** With this many lands in hand the third one played makes up for the City. */
    private static final int ENOUGH = 3;

    private HeldLand() {
    }

    static boolean holds(final Player p) {
        Card city = null;
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            if (c.isLand() && leaves(c)) {
                city = c;
            }
        }
        if (city == null) {
            return false;
        }
        int lands = 0;
        byte have = colors(p, ZoneType.Battlefield);
        byte more = (byte) (have | colors(p, ZoneType.Hand));
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            if (c.isLand()) {
                lands++;
            } else if (!c.getManaCost().canBePaidWithAvailable(have) && c.getManaCost().canBePaidWithAvailable(more)) {
                return false;
            }
        }
        return lands > 0 && lands < ENOUGH;
    }

    /** Another land to play instead of this one: one that makes a color the bot lacks and its hand needs, else any; null if none. */
    static SpellAbility other(final Player p, final Card not) {
        final byte have = colors(p, ZoneType.Battlefield);
        SpellAbility best = null;
        int most = -1;
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            if (c == not || !c.isLand() || FreedCards.careful(c) || !p.canPlayLand(c, false, null)) {
                continue;
            }
            final byte made = (byte) (have | LongLook.makes(c));
            int casts = 0;
            for (Card o : p.getCardsIn(ZoneType.Hand)) {
                casts += !o.isLand() && o.getManaCost().canBePaidWithAvailable(made) ? 2 : 0;
            }
            casts += c.isBasicLand() ? 1 : 0;
            for (SpellAbility sa : c.getAllPossibleAbilities(p, true)) {
                if (sa.isLandAbility() && casts > most) {
                    best = sa;
                    most = casts;
                }
            }
        }
        return best;
    }

    /** A land that goes when its owner plays another. */
    static boolean leaves(final Card c) {
        for (Trigger t : c.getTriggers()) {
            final SpellAbility sa = t.getMode() == TriggerType.LandPlayed ? t.ensureAbility() : null;
            if (sa != null && sa.getApi() == ApiType.Sacrifice && !sa.hasParam("SacValid")) {
                return true;
            }
        }
        return false;
    }

    private static byte colors(final Player p, final ZoneType zone) {
        byte made = 0;
        for (Card c : p.getCardsIn(zone)) {
            made |= c.isLand() || zone == ZoneType.Battlefield ? LongLook.makes(c) : 0;
        }
        return made;
    }
}
