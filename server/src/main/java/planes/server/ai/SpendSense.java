package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.AiController;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilMana;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.keyword.Keyword;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/** A permanent to cast with mana that would go unused (see {@link PlaySense#SPEND_MANA}). */
final class SpendSense {
    private SpendSense() { }

    static SpellAbility choose(final Player me, final AiController ai) {
        final List<Card> cards = new ArrayList<>(me.getCardsIn(ZoneType.Hand));
        for (Card c : me.getCardsIn(ZoneType.Command)) {
            if (c.isCommander()) {
                cards.add(c);
            }
        }
        // the cheapest instant that is worth keeping mana for
        int held = 0;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            if ((c.isInstant() || c.hasKeyword(Keyword.FLASH)) && c.getCMC() > 0 && (held == 0 || c.getCMC() < held)) {
                held = c.getCMC();
            }
        }
        final int mana = ComputerUtilMana.getAvailableManaEstimate(me);
        SpellAbility best = null;
        int bestCost = -1;
        for (Card c : cards) {
            if (c.isLand() || !c.isPermanent() || c.isInstant() || c.hasKeyword(Keyword.FLASH)) {
                continue;
            }
            for (SpellAbility sa : c.getAllPossibleAbilities(me, true)) {
                if (!sa.isSpell() || c.getCMC() <= bestCost || sa.getPayCosts().getTotalMana().countX() > 0) {
                    continue;
                }
                sa.setActivatingPlayer(me);
                final boolean removal = sa.getApi() == ApiType.Attach && "Curse".equals(c.getSVar("AttachAILogic"));
                if (!removal && held > 0 && c.getCMC() + held > mana) {
                    continue;
                }
                if (!ComputerUtilMana.canPayManaCost(sa, me, 0, false) || ai.canPlaySa(sa) != AiPlayDecision.WillPlay
                        || sa.usesTargeting() && !sa.isTargetNumberValid()) {
                    continue;
                }
                best = sa;
                bestCost = c.getCMC();
            }
        }
        return best;
    }
}
