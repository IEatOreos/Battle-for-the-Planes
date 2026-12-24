package planes.server.ai;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Spells that keep the next one from being countered (Overmaster, Insist): the opponents of the look ahead never counter
 * anything, so there they do nothing, but they come before the spell they protect while the opponent could answer it.
 */
final class Shield {

    private Shield() {
    }

    /** Whether the bot will cast something this turn that this protects, and pays for both. */
    static boolean first(final Player ai, final SpellAbility sa) {
        if (sa.getApi() != ApiType.DelayedTrigger || !"SpellCast".equals(sa.getParam("Mode")) || !sa.hasParam("ThisTurn")
                || !sa.hasParam("ValidCard") || !ai.getGame().getPhaseHandler().isPlayerTurn(ai)) {
            return false;
        }
        boolean threat = false;
        for (Player o : ai.getOpponents()) {
            threat |= !o.getCardsIn(ZoneType.Hand).isEmpty() && o.getLandsInPlay().stream().filter(c -> !c.isTapped()).count() >= 2;
        }
        if (!threat) {
            return false;
        }
        int mana = 0;
        for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
            mana += !c.isTapped() && !c.getManaAbilities().isEmpty() ? 1 : 0;
        }
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (c != sa.getHostCard() && c.isValid(sa.getParam("ValidCard").split(","), ai, sa.getHostCard(), sa)
                    && c.getCMC() + sa.getHostCard().getCMC() <= mana) {
                for (SpellAbility s : c.getSpells()) {
                    s.setActivatingPlayer(ai);
                    if (s.canPlay() && SimFallback.payable(s, ai)) {
                        return true;
                    }
                }
            }
        }
        return false;
    }
}
