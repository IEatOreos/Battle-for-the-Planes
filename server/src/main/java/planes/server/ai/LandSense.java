package planes.server.ai;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.trigger.Trigger;
import forge.game.zone.ZoneType;

/** The land drop Forge's AI leaves out (see {@link PlaySense#LAND_DROP}). */
final class LandSense {
    /** With this many lands in play a land kept back is no loss. */
    private static final int ENOUGH = 7;

    private LandSense() { }

    /** A land to play at the end of the bot's second main phase, when nothing else is left to do; null if there is none. */
    static SpellAbility landDrop(final Player me) {
        if (!me.getGame().getPhaseHandler().is(PhaseType.MAIN2, me) || !me.getGame().getStack().isEmpty()) {
            return null;
        }
        final int lands = me.getLandsInPlay().size();
        if (lands >= ENOUGH) {
            return null;
        }
        SpellAbility best = null;
        int bestScore = 0;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if (!c.isLand() || c.isModal() || c.hasKeyword(Keyword.CYCLING) && lands >= 5 || !me.canPlayLand(c, false, null)) {
                continue;
            }
            if (c.getType().isLegendary() && me.isCardInPlay(c.getName())) {
                continue;
            }
            final boolean bounce = returnsALand(c);
            if (bounce && lands < 1 || c.getManaAbilities().isEmpty()) {
                continue;
            }
            for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
                if (sa.isLandAbility()) {
                    sa.setActivatingPlayer(me);
                    final int score = bounce ? 3 : 2;
                    if (score > bestScore) {
                        bestScore = score;
                        best = sa;
                    }
                }
            }
        }
        return best;
    }

    /** A bounce land: as it enters, a land goes back to its owner's hand. */
    private static boolean returnsALand(final Card c) {
        for (Trigger t : c.getTriggers()) {
            final SpellAbility sa = t.ensureAbility();
            if (sa != null && sa.getApi() == ApiType.ChangeZone && "Hand".equals(sa.getParam("Destination"))
                    && String.valueOf(sa.getParam("ChangeType")).startsWith("Land")) {
                return true;
            }
        }
        return false;
    }
}
