package planes.server.ai;

import java.util.HashSet;
import java.util.Set;

import forge.ai.simulation.GameSimulator;
import forge.game.Game;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.util.AITimeoutTracker;

/**
 * Spells the opponent can pay to stop (Soul Strings: "unless any player pays {X}"). A copy of the game resolves a play
 * with an opponent of Forge's own, who hardly ever pays; here it is one that does if it has the mana
 * ({@link BotPlayers.Controller#payCostToPreventEffect}), as a player would.
 */
final class Ransom {

    private Ransom() {
    }

    private static boolean asked(final SpellAbility sa) {
        if (Foe.asked(sa)) {
            return FreedCards.careful(sa.getHostCard());
        }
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
        resolve(g, sim.getSimulatedAiPlayer().getWeakestOpponent());
        return true;
    }

    /** Resolves what waits in the copy, with an opponent who answers a careful card's toll ({@link Toll}) as a player would. */
    static void resolveStack(final Game g, final Player opp) {
        final Player me = opp == null ? null : opp.getWeakestOpponent();
        for (Card c : me == null ? java.util.List.<Card>of() : me.getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
            for (forge.game.trigger.Trigger t : FreedCards.careful(c) ? c.getTriggers() : java.util.List.<forge.game.trigger.Trigger>of()) {
                if (t.getMode() == forge.game.trigger.TriggerType.Phase && Toll.asked(opp, t.ensureAbility())) {
                    resolve(g, opp);
                    return;
                }
            }
        }
        GameSimulator.resolveStack(g, opp);
    }

    private static void resolve(final Game g, final Player opp) {
        opp.runWithController(() -> {
            AITimeoutTracker.check();
            final Set<Card> changed = new HashSet<>();
            g.getAction().checkStateEffects(false, changed);
            g.getStack().addAllTriggeredAbilitiesToStack();
            while (!g.getStack().isEmpty() && !g.isGameOver()) {
                AITimeoutTracker.check();
                g.getStack().resolveStack();
                g.getAction().checkStateEffects(false, changed);
                g.getStack().addAllTriggeredAbilitiesToStack();
            }
        }, new BotPlayers.Controller(g, opp, opp.getLobbyPlayer()));
    }
}
