package planes.server.ai;

import java.util.Map;

import forge.ai.PlayerControllerAi;
import forge.ai.ability.CountersPutAi;
import forge.ai.ability.RollDiceAi;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * Dice are Forge's to roll. This only stops a copy of the game in which a player may change a roll (Xenosquirrels, Night
 * Shift of the Living Dead): Forge's AI picks a card for it, never pays for the change and is asked again without end. In a
 * copy the other players have Forge's plain controller, which can't be told to leave the roll alone as the bot's own does
 * ({@link BotPlayers.Controller#chooseRollToModify}); the error ends that copy, and the look ahead does without it.
 */
public class RollLogic extends RollDiceAi {

    @Override
    protected Card chooseSingleCard(final Player ai, final SpellAbility sa, final Iterable<Card> options, final boolean isOptional,
            final Player targetedPlayer, final Map<String, Object> params) {
        checkRoll(ai, sa, options);
        return super.chooseSingleCard(ai, sa, options, isOptional, targetedPlayer, params);
    }

    /** Whether the question is which card changes a roll: only those two cards have a price for it. */
    private static void checkRoll(final Player ai, final SpellAbility sa, final Iterable<Card> options) {
        if (ai.getController() instanceof PlayerControllerAi && !(ai.getController() instanceof BotPlayers.Controller)) {
            for (Card c : options) {
                if (c.hasSVar("RollModifyCost")) {
                    throw new IllegalStateException("a roll that Forge's AI would change for ever: " + sa.getHostCard());
                }
            }
        }
    }

    /** Clay Golem rolls its die as a cost, and the question then comes to the logic of what is paid for: its counters. */
    static final class AsCost extends CountersPutAi {
        @Override
        protected Card chooseSingleCard(final Player ai, final SpellAbility sa, final Iterable<Card> options, final boolean isOptional,
                final Player targetedPlayer, final Map<String, Object> params) {
            checkRoll(ai, sa, options);
            return super.chooseSingleCard(ai, sa, options, isOptional, targetedPlayer, params);
        }
    }
}
