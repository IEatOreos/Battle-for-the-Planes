package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.WeakHashMap;

import forge.ai.ComputerUtilMana;
import forge.ai.simulation.GameSimulator;
import forge.ai.simulation.GameStateEvaluator;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.card.Card;
import forge.game.cost.Cost;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * The simulation fallback for one-off spells Forge has no logic for (fogs, "prevent all combat damage that creature
 * would deal", shields, odd removal...). When the bot's own logic passes, once blockers are declared (instants) or in
 * its own main phases (sorceries), each such spell in its hand is tried in a copy of the game: cast and
 * resolved, the rest of the combat played out, and scored with Forge's board evaluation. The bot casts the one, with
 * the target, that leaves it clearly better off than not casting anything. Only cards Forge flagged as unplayable for
 * the AI are tried.
 */
public final class SimFallback {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    /** How much better off (Forge's evaluation points) the bot must be: more than a card in hand, with a margin. */
    static final int MARGIN = 40;

    /** Each card is tried once per combat step: game -> "turn/phase" -> tried card ids. */
    private static final Map<Game, Map<String, List<Integer>>> TRIED = Collections.synchronizedMap(new WeakHashMap<>());

    private SimFallback() {
    }

    /** The instant to cast now, its targets set, or null. */
    static SpellAbility choose(final Player ai) {
        final Game game = ai.getGame();
        if (game.isGameOver() || !game.getStack().isEmpty()) {
            return null;
        }
        final PhaseType phase = game.getPhaseHandler().getPhase();
        // after blocks, any turn: combat instants; in the bot's own main phases: sorceries
        final boolean combat = phase == PhaseType.COMBAT_DECLARE_BLOCKERS && game.getCombat() != null;
        final boolean main = (phase == PhaseType.MAIN1 || phase == PhaseType.MAIN2) && game.getPhaseHandler().isPlayerTurn(ai);
        if (!combat && !main) {
            return null;
        }
        final String step = game.getPhaseHandler().getTurn() + "/" + game.getPhaseHandler().getPhase();
        final List<Integer> tried = TRIED.computeIfAbsent(game, g -> new java.util.HashMap<>())
                .computeIfAbsent(step, s -> new ArrayList<>());
        final List<SpellAbility> candidates = new ArrayList<>();
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            // an instant waits for the combat, where what it does is known; a sorcery has only the main phase
            if (!(combat ? c.isInstant() : c.isSorcery()) || !FreedCards.forgeFlagged(c) || tried.contains(c.getId())) {
                continue;
            }
            tried.add(c.getId());
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (sa.isSpell() && fits(sa)) {
                    sa.setActivatingPlayer(ai);
                    if (sa.canPlay() && ComputerUtilMana.canPayManaCost(sa, ai, 0, false)) {
                        candidates.add(sa);
                    }
                }
            }
        }
        if (candidates.isEmpty()) {
            return null;
        }
        final int base = playOut(game, ai, null);
        if (base == Integer.MIN_VALUE) {
            return null;
        }
        SpellAbility best = null;
        GameEntity bestTarget = null;
        int bestScore = base + MARGIN;
        for (SpellAbility sa : candidates) {
            final List<GameEntity> targets = new ArrayList<>();
            if (sa.usesTargeting()) {
                for (Card t : game.getCardsIn(ZoneType.Battlefield)) {
                    if (sa.canTarget(t)) {
                        targets.add(t);
                    }
                }
                for (Player p : game.getPlayers()) {
                    if (sa.canTarget(p)) {
                        targets.add(p);
                    }
                }
            } else {
                targets.add(null);
            }
            for (GameEntity t : targets) {
                sa.resetTargets();
                if (t != null) {
                    sa.getTargets().add(t);
                    if (!sa.isTargetNumberValid()) {
                        continue;
                    }
                }
                final int score = playOut(game, ai, sa);
                if (DEBUG) {
                    System.out.println("[sim] " + sa.getHostCard() + (t != null ? " -> " + t : "") + ": " + score + " vs " + base);
                }
                if (score > bestScore) {
                    bestScore = score;
                    best = sa;
                    bestTarget = t;
                }
            }
            sa.resetTargets();
        }
        if (best != null && bestTarget != null) {
            best.getTargets().add(bestTarget);
        }
        if (DEBUG && best != null) {
            System.out.println("[sim] casts " + best.getHostCard() + (bestTarget != null ? " -> " + bestTarget : ""));
        }
        return best;
    }

    /**
     * The bot's evaluation once the combat is over, in a copy of the game, after casting the spell (or nothing). The
     * combat is played out in that same copy: Forge's evaluation would copy it again, and lose what the spell's
     * effect does there (Forfend's "prevent all damage to creatures" did nothing in the second copy).
     */
    private static int playOut(final Game game, final Player ai, final SpellAbility sa) {
        // the copy draws on its own random numbers, so that trying a spell never changes what happens in the real game
        final java.util.Random real = forge.util.MyRandom.getRandom();
        forge.util.MyRandom.setRandom(new java.util.Random(game.getPhaseHandler().getTurn() * 31L + game.getId()));
        try {
            final GameSimulator sim = new GameSimulator(game, ai);
            if (sa != null && !sim.applySpellAbility(sa)) {
                return Integer.MIN_VALUE;
            }
            final Game g = sim.getSimulatedGameState();
            final Player me = sim.getSimulatedAiPlayer();
            final Player opp = me.getWeakestOpponent();
            final PhaseType now = g.getPhaseHandler().getPhase();
            if (now != null && !now.isAfter(PhaseType.COMBAT_DAMAGE)) {
                // a combat still to come this turn is played out here, for the same reason
                g.getPhaseHandler().devAdvanceToPhase(PhaseType.COMBAT_END, () -> GameSimulator.resolveStack(g, opp));
            }
            return new GameStateEvaluator().getScoreForGameState(g, me).value;
        } catch (RuntimeException ex) {
            if (DEBUG) {
                ex.printStackTrace(System.out);
            }
            return Integer.MIN_VALUE;
        } finally {
            forge.util.MyRandom.setRandom(real);
        }
    }

    /** Paid with mana alone, at most one target in all, no X: the kind of spell one simulation can judge. */
    private static boolean fits(final SpellAbility sa) {
        final Cost cost = sa.getPayCosts();
        if (cost != null) {
            for (CostPart part : cost.getCostParts()) {
                if (!(part instanceof CostPartMana)) {
                    return false;
                }
            }
            if (cost.getTotalMana().countX() > 0) {
                return false;
            }
        }
        if (sa.usesTargeting() && sa.getTargetRestrictions().getMinTargets(sa.getHostCard(), sa) > 1) {
            return false;
        }
        for (AbilitySub sub = sa.getSubAbility(); sub != null; sub = sub.getSubAbility()) {
            if (sub.usesTargeting()) {
                return false;
            }
        }
        return true;
    }
}
