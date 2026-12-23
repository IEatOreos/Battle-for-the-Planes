package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.IdentityHashMap;
import java.util.List;
import java.util.Map;
import java.util.stream.Stream;

import forge.ai.ComputerUtilMana;
import forge.ai.simulation.GameSimulator;
import forge.game.CardTraitBase;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.card.CardPredicates;
import forge.game.card.CounterEnumType;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostRemoveCounter;
import forge.game.cost.CostTapType;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * An ability that can be used several times in a row, where a single use does nothing: four Swamps tapped for one damage
 * each on a Serra Angel (Hecatomb), three cards discarded for a blocked Hill Giant (Oblivion Crown), three of five Swamps
 * gone for the opponent's turn (Parallax Tide). The uses are weighed as one play, and made one after the other.
 */
final class Repeats {

    /** At most this many uses in a row. */
    private static final int MOST = 8;
    /** At most this many counters of +1/+1 and the like are tried in a fight. */
    private static final int PUMPS = 5;

    private static final Map<SpellAbility, Integer> TIMES = Collections.synchronizedMap(new IdentityHashMap<>());

    private Repeats() {
    }

    /** This many uses in a row are meant from now on; one is the normal case. */
    static void set(final SpellAbility sa, final int times) {
        if (times > 1) {
            TIMES.put(sa, times);
        } else {
            TIMES.remove(sa);
        }
    }

    static int of(final SpellAbility sa) {
        return TIMES.getOrDefault(sa, 1);
    }

    /** Makes the play in the copy, as often in a row as meant; false if it can't be made. */
    static boolean apply(final GameSimulator sim, final SpellAbility sa) {
        if (!Ransom.apply(sim, sa)) {
            return false;
        }
        final Aim.Targets first = of(sa) > 1 ? Aim.now(sa) : null;
        final List<Card> gone = new ArrayList<>();
        Aim.Targets t = first;
        for (int n = of(sa); n > 1; n--) {
            if (land(sa, t) != null) {
                gone.add(land(sa, t));
                t = next(sa, t, gone);
                if (t == null || !Aim.set(sa, t)) {
                    break;
                }
            }
            if (!sim.applySpellAbility(sa)) {
                break;
            }
        }
        if (!gone.isEmpty()) {
            Aim.set(sa, first);
        }
        return true;
    }

    /** The opponent's land that a use takes away, so that the next one needs another; null for any other ability. */
    private static Card land(final SpellAbility sa, final Aim.Targets t) {
        return (sa.getApi() == ApiType.ChangeZone || sa.getApi() == ApiType.Destroy) && sa.getSubAbility() == null && t != null && t.parts().size() == 1
                && t.parts().get(0).size() == 1 && t.parts().get(0).keySet().iterator().next() instanceof Card c && c.isLand()
                && c.getController().isOpponentOf(sa.getActivatingPlayer()) ? c : null;
    }

    /** The same ability on the next land: one like the last if there is one, but none of these; null if there is none left. */
    private static Aim.Targets next(final SpellAbility sa, final Aim.Targets t, final List<Card> gone) {
        final Card was = land(sa, t);
        Card best = null;
        for (Card c : was.getController().getLandsInPlay()) {
            if (!gone.contains(c) && sa.canTarget(c) && (best == null || worth(c, was) > worth(best, was))) {
                best = c;
            }
        }
        return best == null ? null : new Aim.Targets(List.of(Map.of(best, t.parts().get(0).values().iterator().next())));
    }

    private static int worth(final Card c, final Card was) {
        return (c.isUntapped() ? 2 : 0) + (c.getName().equals(was.getName()) ? 1 : 0);
    }

    /** What the next use in a row is aimed at, once the last one has done its work: the same, or the next land. */
    static Aim.Targets next(final SpellAbility sa, final Aim.Targets t) {
        return land(sa, t) == null ? t : next(sa, t, List.of(land(sa, t)));
    }

    /** How often the player can pay for the ability now, 0 if it is no ability to use over and over. */
    private static int affordable(final SpellAbility sa, final Player me) {
        if (!sa.isActivatedAbility() || sa.getPayCosts() == null || sa.getPayCosts().getCostParts().isEmpty()) {
            return 0;
        }
        final Card host = sa.getHostCard();
        int most = MOST;
        boolean any = false;
        for (CostPart part : sa.getPayCosts().getCostParts()) {
            final Integer amount = part.convertAmount();
            if (part instanceof CostPartMana mana) {
                final int cmc = mana.getMana().getCMC();
                if (mana.getMana().countX() > 0) {
                    return 0;
                }
                if (cmc > 0) {
                    most = Math.min(most, ComputerUtilMana.getAvailableManaEstimate(me) / cmc);
                    any = true;
                }
                continue;
            }
            if (amount == null || amount < 1) {
                return 0;
            }
            if (part instanceof CostTapType) {
                most = Math.min(most, CardLists.filter(CardLists.getValidCards(me.getCardsIn(ZoneType.Battlefield), part.getType().split(";"), me, host, sa),
                        CardPredicates.UNTAPPED).size() / amount);
            } else if (part instanceof CostDiscard && !"Random".equals(part.getType()) && !"Hand".equals(part.getType())) {
                most = Math.min(most, CardLists.getValidCards(me.getCardsIn(ZoneType.Hand), part.getType().split(";"), me, host, sa).size() / amount);
            } else if (part instanceof CostRemoveCounter r) {
                most = Math.min(most, host.getCounters(r.counter) / amount);
            } else {
                return 0;
            }
            any = true;
        }
        return any ? most : 0;
    }

    /**
     * Whether so many uses, and no fewer, leave the opponent, with cards in hand, two lands for its turn, paid with counters
     * that go away by themselves (Parallax Tide): what it could have cast the bot can't know, but it is most likely something.
     * All five at once, and the Tide and the lands were gone and back a turn earlier.
     */
    static boolean strands(final SpellAbility sa, final int times) {
        final Card land = times > 1 ? land(sa, Aim.now(sa)) : null;
        return land != null && sa.getHostCard().getCounters(CounterEnumType.FADE) >= times
                && !land.getController().getCardsIn(ZoneType.Hand).isEmpty() && land.getController().getLandsInPlay().size() - times == 2;
    }

    /** The numbers of uses in a row worth a look at these targets: enough to kill a creature, or a few pumps in a fight. */
    static List<Integer> counts(final SpellAbility sa, final Aim.Targets t, final Player me) {
        final Card land = land(sa, t);
        if (land != null) {
            // in the opponent's upkeep, before it can use them
            final int all = me.getGame().getPhaseHandler().is(PhaseType.UPKEEP, land.getController())
                    ? Math.min(affordable(sa, me), land.getController().getLandsInPlay().size()) : 0;
            return Stream.of(all, land.getController().getLandsInPlay().size() - 2, 2).filter(n -> n > 1 && n <= all).distinct().toList();
        }
        if (sa.getApi() != ApiType.DealDamage && sa.getApi() != ApiType.Pump || sa.getSubAbility() != null) {
            return List.of();
        }
        final int most = affordable(sa, me);
        if (most < 2) {
            return List.of();
        }
        final Card aim = t.parts().size() == 1 && t.parts().get(0).size() == 1 && t.parts().get(0).keySet().iterator().next() instanceof Card c ? c : null;
        final int each = sa.getApi() == ApiType.DealDamage ? amount(sa, "NumDmg") : -amount(sa, "NumDef");
        if (each > 0) {
            if (aim == null || !aim.isCreature()) {
                return List.of();
            }
            final int need = (aim.getNetToughness() - aim.getDamage() + each - 1) / each;
            return need >= 2 && need <= most ? List.of(need) : List.of();
        }
        final PhaseType phase = me.getGame().getPhaseHandler().getPhase();
        if (sa.getApi() != ApiType.Pump || phase != PhaseType.COMBAT_DECLARE_BLOCKERS) {
            return List.of();
        }
        final Card who = aim != null ? aim : sa.getHostCard();
        if (me.getGame().getCombat() == null || !me.getGame().getCombat().isAttacking(who) && !me.getGame().getCombat().isBlocking(who)) {
            return List.of();
        }
        final List<Integer> out = new ArrayList<>();
        for (int n = 2; n <= Math.min(most, PUMPS); n++) {
            out.add(n);
        }
        return out;
    }

    private static int amount(final CardTraitBase sa, final String param) {
        final String n = sa.getParamOrDefault(param, "0").replace("+", "");
        return n.contains("X") ? 0 : AbilityUtils.calculateAmount(sa.getHostCard(), n, sa);
    }
}
