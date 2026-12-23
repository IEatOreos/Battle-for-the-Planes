package planes.server.ai;

import java.util.function.Predicate;

import forge.LobbyPlayer;
import forge.card.ICardFace;
import forge.ai.LobbyPlayerAi;
import forge.ai.PlayerControllerAi;
import forge.game.Game;
import forge.game.GameObject;
import forge.game.player.Player;
import forge.game.player.PlayerController;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.TargetChoices;

/**
 * Bot players whose controller answers the questions Forge's AI leaves unanswered while an effect resolves (new
 * targets for a redirected spell, for now). Some effect types need this as well as their {@link BotLogic} class:
 * the class decides whether to cast, the controller makes the choices at resolution.
 */
public final class BotPlayers {
    private BotPlayers() { }

    /** The same bot (name, portrait, sleeve, AI profile), with our controller. Anything else is returned as it is. */
    public static LobbyPlayer wrap(final LobbyPlayer player) {
        if (!(player instanceof LobbyPlayerAi ai) || player instanceof Bot) {
            return player;
        }
        final Bot bot = new Bot(ai.getName());
        bot.setAvatarIndex(ai.getAvatarIndex());
        bot.setSleeveIndex(ai.getSleeveIndex());
        bot.setAiProfile(ai.getAiProfile());
        return bot;
    }

    /** A Forge AI lobby player that makes {@link Controller}s. */
    public static class Bot extends LobbyPlayerAi {
        public Bot(final String name) {
            super(name, null);
        }

        @Override
        public Player createIngamePlayer(final Game game, final int id) {
            final Player p = new Player(getName(), game, id);
            p.setFirstController(new Controller(game, p, this));
            return p;
        }

        @Override
        public PlayerController createMindSlaveController(final Player master, final Player slave) {
            return new Controller(slave.getGame(), slave, this);
        }
    }

    /** Forge's AI controller, with the choices it doesn't make filled in. */
    public static class Controller extends PlayerControllerAi {
        public Controller(final Game game, final Player p, final LobbyPlayer lp) {
            super(game, p, lp);
        }

        /** The general play decisions this bot makes (see {@link PlaySense}). */
        private java.util.Set<PlaySense> senses = PlaySense.defaults();

        public void setSenses(final java.util.Set<PlaySense> senses) {
            this.senses = senses;
        }

        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
            repairMarkers();
            java.util.List<SpellAbility> chosen;
            try (GhostMemory aside = putGhostsAside()) {
                chosen = super.chooseSpellAbilityToPlay();
            }
            if (chosen != null && UpkeepGate.blocks(chosen)) {
                chosen = null;
            }
            if (chosen != null && !chosen.isEmpty() && !untargeted(chosen)) {
                return chosen;
            }
            // nothing from the heuristics: a combat instant only a simulation can judge (SimFallback)
            final SpellAbility sim = SimFallback.choose(getPlayer());
            if (sim != null) {
                forgetFailedCast(sim);
                return java.util.List.of(sim);
            }
            if ((chosen == null || chosen.isEmpty()) && !getGame().isSimulationCopy()) {
                final SpellAbility more = endOfTurnPlay();
                if (more != null) {
                    return java.util.List.of(more);
                }
            }
            return chosen;
        }

        private int spentTurn = -1;
        private final java.util.Set<Integer> spent = new java.util.HashSet<>();

        /** Forge's AI is done with its turn: a land or a permanent it would have left in hand for no good reason. */
        private SpellAbility endOfTurnPlay() {
            if (!getGame().getPhaseHandler().is(forge.game.phase.PhaseType.MAIN2, getPlayer()) || !getGame().getStack().isEmpty()) {
                return null;
            }
            try {
                if (senses.contains(PlaySense.LAND_DROP)) {
                    final SpellAbility land = LandSense.landDrop(getPlayer());
                    if (land != null) {
                        PlaySense.count("land-drop");
                        return land;
                    }
                }
                if (senses.contains(PlaySense.SPEND_MANA)) {
                    final SpellAbility spell = SpendSense.choose(getPlayer(), getAi());
                    final int turn = getGame().getPhaseHandler().getTurn();
                    if (turn != spentTurn) {
                        spentTurn = turn;
                        spent.clear();
                    }
                    // once a turn for each card: a cast that fails would come back for ever
                    if (spell != null && spent.add(spell.getHostCard().getId())) {
                        PlaySense.count("spend-mana");
                        return spell;
                    }
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] end of turn play failed: " + ex);
            }
            return null;
        }

        private GhostMemory putGhostsAside() {
            return senses.contains(PlaySense.MARKER_REPAIR) && !getGame().isSimulationCopy()
                    ? GhostMemory.putAside(getGame()) : null;
        }

        private void repairMarkers() {
            if (senses.contains(PlaySense.MARKER_REPAIR) && !getGame().isSimulationCopy()) {
                MarkerRepair.repair(getGame());
            }
        }

        @Override
        public void declareAttackers(final Player attacker, final forge.game.combat.Combat combat) {
            repairMarkers();
            try (GhostMemory aside = putGhostsAside()) {
                super.declareAttackers(attacker, combat);
            }
            finishAttack(attacker, combat);
        }

        /** Called again after a personality changed the attack. */
        protected final void finishAttack(final Player attacker, final forge.game.combat.Combat combat) {
            if (!senses.contains(PlaySense.SURE_KILL) || getGame().isSimulationCopy()) {
                return;
            }
            try {
                if (CombatSense.sureKill(attacker, combat)) {
                    PlaySense.count("sure-kill");
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] sure kill check failed: " + ex);
            }
        }

        @Override
        public void declareBlockers(final Player defender, final forge.game.combat.Combat combat) {
            super.declareBlockers(defender, combat);
            if (!senses.contains(PlaySense.LAST_STAND) || getGame().isSimulationCopy()) {
                return;
            }
            try {
                if (CombatSense.lastStand(defender, combat)) {
                    PlaySense.count("last-stand");
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] last stand check failed: " + ex);
            }
        }

        /**
         * A cast Forge's own logic tried this turn without targets (Memory Plunder, Carom) is barred for the rest of the
         * turn; the simulation's try, with its targets set, is a new one.
         */
        private void forgetFailedCast(final SpellAbility sa) {
            try {
                final java.lang.reflect.Field f = forge.ai.AiController.class.getDeclaredField("failedCasts");
                f.setAccessible(true);
                ((java.util.Map<?, ?>) f.get(getAi())).remove(forge.ai.AiController.castKey(sa));
            } catch (ReflectiveOperationException | RuntimeException ex) {
                // Forge changed: the bar stays, as before
            }
        }

        /**
         * A flagged card Forge's logic says it will play but leaves without its target (Ember Gale: "Evasion" logic, a
         * player to target): the cast fails, and the card is barred for the turn before the simulation could aim it.
         */
        private static boolean untargeted(final java.util.List<SpellAbility> chosen) {
            if (chosen.size() != 1) {
                return false;
            }
            final SpellAbility sa = chosen.get(0);
            return sa.usesTargeting() && !sa.isTargetNumberValid() && sa.getHostCard() != null
                    && FreedCards.forgeFlagged(sa.getHostCard());
        }

        @Override
        public TargetChoices chooseNewTargetsFor(final SpellAbility ability, final Predicate<GameObject> filter, final boolean optional) {
            try {
                return RetargetLogic.chooseNewTargets(player, ability, filter);
            } catch (RuntimeException ex) {
                return null; // as Forge's AI: the targets stay as they were
            }
        }

        @Override
        public void orderAndPlaySimultaneousSa(final java.util.List<SpellAbility> activePlayerSAs) {
            for (SpellAbility sa : activePlayerSAs) {
                try {
                    ExchangeLogic.preAim(player, sa);
                } catch (RuntimeException ex) {
                    // Forge decides as before
                }
            }
            super.orderAndPlaySimultaneousSa(activePlayerSAs);
        }

        @Override
        public String chooseCardName(final SpellAbility sa, final Predicate<ICardFace> cpp, final String valid, final String message) {
            try {
                final String name = NameCardLogic.chooseName(player, sa, cpp, valid);
                if (name != null && !name.isEmpty()) {
                    return name;
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseCardName(sa, cpp, valid, message);
        }

        @Override
        public forge.card.ColorSet chooseColors(final String message, final SpellAbility sa, final int min, final int max,
                                                final forge.card.ColorSet options) {
            try {
                final String color = min <= 1 && max >= 1 ? ColorLogic.chooseColor(player, sa) : null;
                if (color != null && options.hasAnyColor(forge.card.MagicColor.fromName(color))) {
                    return forge.card.ColorSet.fromNames(color);
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseColors(message, sa, min, max, options);
        }

        @Override
        public String chooseProtectionType(final SpellAbility sa, final java.util.List<String> choices) {
            try {
                final String gain = ProtectLogic.chooseProtection(player, sa, choices);
                if (gain != null) {
                    return gain;
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseProtectionType(sa, choices);
        }

        @Override
        public String chooseSomeType(final String kindOfType, final SpellAbility sa, final java.util.Collection<String> validTypes,
                                     final boolean isOptional) {
            try {
                final String t = TypeLogic.chooseType(player, sa, validTypes);
                if (t != null) {
                    return t;
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseSomeType(kindOfType, sa, validTypes, isOptional);
        }

        @Override
        public java.util.List<forge.game.spellability.AbilitySub> chooseModeForAbility(final SpellAbility sa,
                final java.util.List<forge.game.spellability.AbilitySub> possible, final int min, final int num, final boolean allowRepeat) {
            try {
                if (sa.getActivatingPlayer() == null || sa.isTrigger()) {
                    final java.util.List<forge.game.spellability.AbilitySub> best = CharmLogic.chooseMode(player, sa, possible, min, num);
                    if (best != null) {
                        return best;
                    }
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseModeForAbility(sa, possible, min, num, allowRepeat);
        }

        @Override
        public int chooseNumber(final SpellAbility sa, final String title, final int min, final int max) {
            try {
                final Integer n = NameCardLogic.chooseNumber(sa);
                if (n != null && n >= min && n <= max) {
                    return n;
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return super.chooseNumber(sa, title, min, max);
        }
    }
}
