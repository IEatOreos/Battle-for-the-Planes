package planes.server.ai;

import java.util.List;

import forge.ai.AiCostDecision;
import forge.game.ability.AbilityUtils;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardLists;
import forge.game.card.CardPredicates;
import forge.game.cost.CostExile;
import forge.game.cost.CostPart;
import forge.game.cost.ICostVisitor;
import forge.game.cost.PaymentDecision;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Which cards are exiled to pay for what a careful card does as it resolves (Forsaken City: "you may exile a card from your
 * hand"): Forge exiles the one of the least power, a Shivan Dragon before a Darksteel Colossus. The cost's part is
 * replaced by one that exiles the cards the look ahead found best, for this one payment.
 */
final class CostPicks {

    private CostPicks() {
    }

    /** Asks about each such part of the cost and puts the picks in; what is returned puts the cost back as it was. */
    static Runnable ask(final Player me, final SpellAbility sa) {
        final List<CostPart> parts = sa.getPayCosts() == null ? List.of() : sa.getPayCosts().getCostParts();
        Runnable undo = () -> { };
        for (int i = 0; i < parts.size() && Choices.on(me, sa); i++) {
            if (!(parts.get(i) instanceof CostExile e) || e.payCostFromSource() || e.getFrom().size() != 1
                    || e.getFrom().get(0) == ZoneType.Library || e.zoneRestriction != 1 || "All".equals(e.getType())
                    || e.getType().contains("+")) {
                continue;
            }
            final int amount = AbilityUtils.calculateAmount(sa.getHostCard(), e.getAmount(), sa);
            final CardCollection from = CardLists.filter(CardLists.getValidCards(me.getCardsIn(e.getFrom().get(0)), e.getType().split(";"),
                    me, sa.getHostCard(), sa), CardPredicates.canExiledBy(sa, true));
            if (amount < 1 || from.size() <= amount) {
                continue;
            }
            final CardCollection usual = CardLists.filter(from, c -> true);
            CardLists.sortByPowerAsc(usual);
            final String was = Choices.code(usual.subList(0, amount));
            final String code = Choices.ask(me, "exile for " + e.getType(), sa, was, true, () -> Choices.groups(from, amount, amount, me));
            final CardCollection cards = Choices.cards(from, code, amount, amount);
            if (cards != null) {
                final int at = i;
                final Runnable before = undo;
                parts.set(i, new Picked(e, cards));
                undo = () -> {
                    parts.set(at, e);
                    before.run();
                };
            }
        }
        return undo;
    }

    /** The same cost, paid with these cards. */
    private static final class Picked extends CostExile {
        private static final long serialVersionUID = 1L;
        private final transient CardCollectionView cards;

        Picked(final CostExile e, final CardCollectionView cards) {
            super(e.getAmount(), e.getType(), e.getTypeDescription(), new java.util.ArrayList<>(e.getFrom()));
            this.cards = cards;
        }

        @Override
        @SuppressWarnings("unchecked")
        public <T> T accept(final ICostVisitor<T> visitor) {
            for (Card c : cards) {
                if (!c.isInZone(getFrom().get(0))) {
                    return super.accept(visitor);
                }
            }
            return visitor instanceof AiCostDecision ? (T) PaymentDecision.card(cards) : super.accept(visitor);
        }
    }
}
