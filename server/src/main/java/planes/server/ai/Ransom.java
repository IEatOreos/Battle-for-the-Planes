package planes.server.ai;

import java.util.HashSet;
import java.util.Set;

import forge.ai.simulation.GameSimulator;
import forge.game.Game;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * Spells the opponent can pay to stop (Soul Strings: "unless any player pays {X}"). A copy of the game resolves a play
 * with an opponent of Forge's own, who hardly ever pays; here it is one that does if it has the mana
 * ({@link BotPlayers.Controller#payCostToPreventEffect}), as a player would.
 */
final class Ransom {

    private Ransom() {
    }

    private static boolean asked(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            final String payer = s.hasParam("UnlessCost") ? s.getParamOrDefault("UnlessPayer", "") : "";
            if (payer.contains("Player") || payer.contains("Opponent")) {
                return FreedCards.careful(sa.getHostCard());
            }
        }
        return false;
    }

    /** Makes the play in the copy, as GameSimulator does; false if it can't be made. */
    static boolean apply(final GameSimulator sim, final SpellAbility sa) {
        if (!asked(sa)) {
            return sim.applySpellAbility(sa);
        }
        if (!sim.applySpellAbility(sa, false)) {
            return false;
        }
        final Game g = sim.getSimulatedGameState();
        final Player opp = sim.getSimulatedAiPlayer().getWeakestOpponent();
        opp.runWithController(() -> {
            final Set<Card> changed = new HashSet<>();
            g.getAction().checkStateEffects(false, changed);
            g.getStack().addAllTriggeredAbilitiesToStack();
            while (!g.getStack().isEmpty() && !g.isGameOver()) {
                g.getStack().resolveStack();
                g.getAction().checkStateEffects(false, changed);
                g.getStack().addAllTriggeredAbilitiesToStack();
            }
        }, new BotPlayers.Controller(g, opp, opp.getLobbyPlayer()));
        return true;
    }
}
