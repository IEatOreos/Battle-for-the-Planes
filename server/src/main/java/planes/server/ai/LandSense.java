package planes.server.ai;

import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.trigger.Trigger;
import forge.game.zone.ZoneType;

/** The land drop Forge's AI leaves out (see {@link PlaySense#LAND_DROP}). */
final class LandSense {
    /** With this many lands in play a land kept back is no loss. */
    private static final int ENOUGH = 7;

    private LandSense() { }

    /** A land to play when nothing else is left to do; null if there is none. */
    static SpellAbility landDrop(final Player me) {
        final int lands = me.getLandsInPlay().size();
        if (lands >= ENOUGH || me.getLandsPlayedThisTurn() >= 3) { // Fastbond and bounce lands: no end to it
            return null;
        }
        // from five lands on Forge keeps a cycling land to cycle it. By now it had the chance this turn; it is a land
        // again when the hand costs more than the lands pay for, or is too full to keep
        int costs = 0;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            costs += c.isLand() ? 0 : c.getCMC();
        }
        final boolean needed = lands < 5 || costs > lands || me.getCardsIn(ZoneType.Hand).size() > me.getMaxHandSize();
        SpellAbility best = null;
        int bestScore = 0;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if (!c.isLand() || c.isModal() || FreedCards.careful(c) || c.hasKeyword(Keyword.CYCLING) && !needed || !me.canPlayLand(c, false, null)) {
                continue;
            }
            if (c.getType().isLegendary() && me.isCardInPlay(c.getName())) {
                continue;
            }
            final boolean bounce = returnsALand(c);
            if (bounce && lands < 1 || c.getManaAbilities().isEmpty()
                    || !bounce && c.hasSVar("NeedsToPlay")) { // a land with a price (Gateway Plaza): Forge decides
                continue;
            }
            for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
                if (sa.isLandAbility()) {
                    sa.setActivatingPlayer(me);
                    // Lotus Field with nothing to give up, or a land under Ankh of Mishra at 2 life
                    if (!bounce && ComputerUtilCard.checkNeedsToPlayReqs(c, sa) != AiPlayDecision.WillPlay
                            || ComputerUtil.getDamageFromETB(me, c) >= me.getLife()) {
                        continue;
                    }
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
