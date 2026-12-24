package planes.server.ai;

import java.lang.reflect.Field;
import java.util.List;

import forge.ai.AiCardMemory;
import forge.ai.AiController;
import forge.ai.PlayerControllerAi;
import forge.game.Game;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardLists;
import forge.game.card.CardPredicates;
import forge.game.cost.CostPart;
import forge.game.cost.CostTapType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/** Forge's AI, but what it sacrifices to pay for a careful card is a question the look ahead can answer ({@link Choices}). */
final class Brains extends AiController {

    private final Player me;

    private Brains(final Player p, final Game game) {
        super(p, game);
        me = p;
    }

    /** Puts this in the controller's place of its own; Forge's stays if that can't be done. */
    static void install(final PlayerControllerAi controller, final Player p, final Game game) {
        try {
            final Field f = PlayerControllerAi.class.getDeclaredField("brains");
            f.setAccessible(true);
            f.set(controller, new Brains(p, game));
        } catch (ReflectiveOperationException | RuntimeException ex) {
            // Forge changed: its own choices stay
        }
    }

    @Override
    public CardCollectionView chooseSacrificeType(final String type, final SpellAbility ability, final boolean effect, final int amount,
                                                  final CardCollectionView exclude) {
        final CardCollectionView given = super.chooseSacrificeType(type, ability, effect, amount, exclude);
        if (given == null || amount < 1 || !Choices.on(me, ability)) {
            return given;
        }
        CardCollection from = CardLists.getValidCards(me.getCardsIn(ZoneType.Battlefield), type.split(";"),
                ability.getHostCard().getController(), ability.getHostCard(), ability);
        from = CardLists.filter(from, CardPredicates.canBeSacrificedBy(ability, effect));
        if (exclude != null) {
            from.removeAll(exclude);
        }
        final CardCollection list = from;
        final String was = Choices.code(given);
        final String code = Choices.ask(me, "sacrifice for " + type, ability, was, false, () -> Choices.groups(list, amount, amount, me));
        final CardCollection cards = code.equals(was) ? null : Choices.cards(list, code, amount, amount);
        return cards == null ? given : cards;
    }

    @Override
    public CardCollection getCardsToDiscard(final int amount, final String[] types, final SpellAbility ability, final CardCollectionView exclude) {
        if (amount > 0 && types != null && ability != null && chosenInPlay(types)) {
            return chooseInPlay(amount, types, ability);
        }
        final CardCollection given = super.getCardsToDiscard(amount, types, ability, exclude);
        if (amount < 1 || ability == null || !Choices.on(me, ability)) {
            return given;
        }
        final CardCollection list = CardLists.getValidCards(me.getCardsIn(ZoneType.Hand), types, me, ability.getHostCard(), ability);
        if (exclude != null) {
            list.removeAll(exclude);
        }
        if (list.size() <= amount) {
            return given;
        }
        final String was = given == null ? "none" : Choices.code(given);
        final String code = Choices.ask(me, "discard for " + String.join(";", types), ability, was, false,
                () -> Choices.groups(list, amount, amount, me));
        final CardCollection cards = code.equals(was) ? null : Choices.cards(list, code, amount, amount);
        return cards == null ? given : cards;
    }

    /** Creatures kept from being tapped for a cost: Forge taps the weakest, Keldon Battlewagon itself for no power at all. */
    private final CardCollection spared = new CardCollection();

    /** Asked as an ability is about to be paid for: the moment to say what is tapped for it. */
    @Override
    public boolean hasFailedToCast(final SpellAbility sa) {
        for (Card c : spared) {
            AiCardMemory.forgetCard(me, c, AiCardMemory.MemorySet.PAYS_TAP_COST);
        }
        spared.clear();
        if (sa.getPayCosts() != null && Choices.on(me, sa)) {
            for (CostPart part : sa.getPayCosts().getCostParts()) {
                if (part instanceof CostTapType tap && tap.getType().equals("Creature") && "1".equals(tap.getAmount())) {
                    final CardCollection list = CardLists.filter(CardLists.getValidCards(me.getCardsIn(ZoneType.Battlefield), "Creature",
                            me, sa.getHostCard(), sa), CardPredicates.CAN_TAP);
                    if (!tap.canTapSource) {
                        list.remove(sa.getHostCard());
                    }
                    if (list.size() > 1) {
                        CardLists.sortByPowerAsc(list);
                        final Card given = list.get(0);
                        final Card pick = Choices.find(list, Choices.ask(me, "tap", sa, Choices.code(given), true, () -> Choices.each(list, false)));
                        for (Card c : list) {
                            if (c != (pick == null ? given : pick)) {
                                AiCardMemory.rememberCard(me, c, AiCardMemory.MemorySet.PAYS_TAP_COST);
                                spared.add(c);
                            }
                        }
                    }
                }
            }
        }
        return super.hasFailedToCast(sa);
    }

    /** The same question without choosing anything for it. */
    boolean failed(final SpellAbility sa) {
        return super.hasFailedToCast(sa);
    }

    /** Whether a cost asks to choose cards that are not in hand: Forge looks for them there all the same. */
    private static boolean chosenInPlay(final String[] types) {
        for (String t : types) {
            if (t.contains("inZoneBattlefield")) {
                return true;
            }
        }
        return false;
    }

    /** "Choose a creature you control" as a cost (Close Encounter), which costs nothing: the one with the most power. */
    private CardCollection chooseInPlay(final int amount, final String[] types, final SpellAbility ability) {
        final CardCollection list = new CardCollection();
        for (ZoneType z : List.of(ZoneType.Battlefield, ZoneType.Exile)) {
            list.addAll(CardLists.getValidCards(me.getCardsIn(z), types, me, ability.getHostCard(), ability));
        }
        if (list.size() < amount) {
            return new CardCollection();
        }
        CardLists.sortByPowerDesc(list);
        final CardCollection given = new CardCollection(list.subList(0, amount));
        final String was = Choices.code(given);
        final String code = Choices.ask(me, "choose " + String.join(";", types), ability, was, false,
                () -> Choices.groups(list, amount, amount, me));
        final CardCollection cards = code.equals(was) ? null : Choices.cards(list, code, amount, amount);
        return cards == null ? given : cards;
    }
}
