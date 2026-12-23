package planes.server.ai;

import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * "You may choose not to untap": a careful card that holds an opponent's creature for as long as it stays tapped (Ice
 * Floe) stays so, unless a clearly better creature it could hold instead is about. Forge untapped it every turn, and
 * let the creature go.
 */
final class UntapLogic {

    /** How much more another creature must be worth to let go of the one held. */
    private static final int BETTER = 40;

    private UntapLogic() {
    }

    /** Whether to untap it: {@code usual}, or no while it holds something. */
    static boolean untap(final Player me, final SpellAbility sa, final boolean usual) {
        final Card c = sa == null ? null : sa.getHostCard();
        if (!usual || c == null || !FreedCards.careful(c)) {
            return usual;
        }
        int held = 0;
        for (Card effect : me.getCardsIn(ZoneType.Command)) {
            if (effect.isImmutable() && effect.getEffectSource() == c) {
                for (Object o : effect.getRemembered()) {
                    held = Math.max(held, o instanceof Card r && r.isInPlay() && r.isTapped() && r.getController().isOpponentOf(me)
                            ? Choices.worth(r) : 0);
                }
            }
        }
        if (held == 0) {
            return true;
        }
        for (Player o : me.getOpponents()) {
            for (Card other : o.getCreaturesInPlay()) {
                if (!other.isTapped() && !other.isSick() && Choices.worth(other) > held + BETTER) {
                    return true;
                }
            }
        }
        return false;
    }
}
