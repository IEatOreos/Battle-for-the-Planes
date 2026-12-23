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

    // an X spell with everything the lands can make -----------------------------------------------------------------------

    /** Lands' abilities that make several mana for another land sacrificed (Lake of the Dead). */
    private static List<SpellAbility> bursts(final Player p) {
        final List<SpellAbility> out = new ArrayList<>();
        for (Card land : p.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility ma : land.isLand() && !land.isTapped() ? land.getManaAbilities() : List.<SpellAbility>of()) {
                ma.setActivatingPlayer(p);
                if (ma.amountOfManaGenerated(true) > 1 && ma.getPayCosts().getTotalMana().isZero() && ma.getPayCosts().getCostParts().stream()
                        .anyMatch(c -> c instanceof CostSacrifice && !c.payCostFromSource()) && ma.canPlay()) {
                    out.add(ma);
                    break;
                }
            }
        }
        return out;
    }

    /** The biggest X the player can pay for with all its lands and what is in its pool. */
    static int most(final SpellAbility sa, final Player p) {
        // "spend only black mana on X"
        final byte only = sa.hasParam("XColor") ? forge.card.MagicColor.fromName(sa.getParam("XColor")) : 0;
        int mana = p.getManaPool().totalMana();
        int right = only == 0 ? 0 : p.getManaPool().getAmountOfColor(only);
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            final int n = !c.isTapped() && !c.getManaAbilities().isEmpty() && (c.isLand() || !c.isSick()) ? 1 : 0;
            mana += n;
            right += (LongLook.makes(c) & only) != 0 ? n : 0;
        }
        for (SpellAbility ma : bursts(p)) {
            final int more = ma.amountOfManaGenerated(true) - 1;
            mana += more;
            right += (LongLook.makes(ma.getHostCard()) & only) != 0 ? more : 0;
        }
        final int left = Math.min(mana - cost(sa), only == 0 ? mana : right - sa.getPayCosts().getTotalMana().getShardCount(
                forge.card.mana.ManaCostShard.valueOf(only)));
        return Math.max(0, left / Math.max(1, sa.getPayCosts().getTotalMana().countX()));
    }

    /** Whether this is a spell for X damage to a player that kills with that much mana, more than Forge would pay for it. */
    static boolean kills(final SpellAbility sa, final Player p) {
        if (sa.isCastFaceDown() || sa.getApi() != forge.game.ability.ApiType.DealDamage || sa.getPayCosts() == null || !sa.canPlay()
                || sa.getPayCosts().getTotalMana().countX() == 0 || !"X".equals(sa.getParam("NumDmg"))
                || !"Count$xPaid".equals(sa.getSVar("X")) || !SimFallback.payable(sa, p)
                || p.getManaPool().totalMana() == 0 && bursts(p).isEmpty()) {
            return false;
        }
        return most(sa, p) >= p.getWeakestOpponent().getLife();
    }

    /** Makes the mana for it: the other lands first, so that one that is tapped already is sacrificed. */
    static void burst(final SpellAbility sa, final Player p) {
        final List<SpellAbility> bursts = bursts(p);
        for (Card land : new ArrayList<>(p.getCardsIn(ZoneType.Battlefield))) {
            if (land.isLand() && !land.isTapped() && !land.getManaAbilities().isEmpty() && bursts.stream().noneMatch(b -> b.getHostCard() == land)) {
                play(land.getManaAbilities().get(0), p);
            }
        }
        for (SpellAbility ma : bursts) {
            play(ma, p);
        }
    }

    private static void play(final SpellAbility ma, final Player p) {
        ma.setActivatingPlayer(p);
        if (ma.canPlay()) {
            ComputerUtil.playNoStack(p, ma, p.getGame(), true);
        }
    }
}
