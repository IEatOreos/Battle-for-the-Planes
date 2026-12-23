package planes.server.ai;

import java.lang.reflect.Field;

import forge.ai.AiController;
import forge.ai.PlayerControllerAi;
import forge.game.Game;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardLists;
import forge.game.card.CardPredicates;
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
}
