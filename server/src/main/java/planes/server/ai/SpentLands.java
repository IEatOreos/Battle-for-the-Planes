package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.ComputerUtil;
import forge.game.card.Card;
import forge.game.cost.CostSacrifice;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Lands that a careful card lets the bot sacrifice for mana this turn (Rain of Filth): each makes its own mana first and
 * is sacrificed for more only as far as the spell to cast needs it. Forge pays a cost with one ability of a land alone.
 */
final class SpentLands {

    private SpentLands() {
    }

    /** What sacrifices the player's lands for mana. */
    private static List<SpellAbility> given(final Player p) {
        final List<SpellAbility> out = new ArrayList<>();
        for (Card land : p.getCardsIn(ZoneType.Battlefield)) {
            if (!land.isLand()) {
                continue;
            }
            for (SpellAbility ma : land.getManaAbilities()) {
                if (CarefulPlay.gives(land, ma) && ma.getPayCosts() != null && ma.getPayCosts().getCostParts().stream()
                        .anyMatch(c -> c instanceof CostSacrifice && c.payCostFromSource())) {
                    out.add(ma);
                    break;
                }
            }
        }
        return out;
    }

    private static int cost(final SpellAbility sa) {
        return sa.getPayCosts() == null ? 0 : sa.getPayCosts().getTotalMana().getCMC();
    }

    /** Whether tapping and then sacrificing its lands makes enough mana for a spell the player can't pay for otherwise. */
    static boolean cover(final SpellAbility sa, final Player p) {
        final int more = given(p).size();
        return more > 0 && !SimFallback.payable(sa, p) && cost(sa) <= more + p.getManaPool().totalMana() + p.getLandsInPlay().stream()
                .filter(c -> !c.isTapped() && !c.getManaAbilities().isEmpty()).count();
    }

    /** Taps the lands and sacrifices as many as the spell still needs. */
    static void pay(final SpellAbility sa, final Player p) {
        CarefulPlay.tapLands(p);
        for (SpellAbility ma : given(p)) {
            if (p.getManaPool().totalMana() >= cost(sa)) {
                return;
            }
            ma.setActivatingPlayer(p);
            if (ma.canPlay()) {
                ComputerUtil.playNoStack(p, ma, p.getGame(), true);
            }
        }
    }
}
