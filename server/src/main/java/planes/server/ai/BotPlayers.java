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

        /** An easy level: only what repairs a fault, no better judgement. */
        protected final void repairsOnly() {
            final java.util.Set<PlaySense> some = java.util.EnumSet.noneOf(PlaySense.class);
            some.addAll(senses);
            some.retainAll(PlaySense.REPAIRS);
            senses = some;
        }

        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
            repairMarkers();
            final long timeout = java.util.concurrent.TimeUnit.SECONDS.toNanos(getGame().getAITimeout());
            final long deadline = System.nanoTime() + timeout;
            java.util.List<SpellAbility> chosen = forgeChoice();
            if (!getGame().isSimulationCopy()) {
                // after a few refusals the bot passes: Forge would try a play it can't make over and over
                for (int i = 0; refused(chosen); i++) {
                    chosen = i < 6 && System.nanoTime() - deadline < timeout ? forgeChoice() : null;
                }
                loopGuard.release();
            }
            if (chosen != null && UpkeepGate.blocks(chosen)) {
                chosen = null;
            }
            if (chosen != null && !chosen.isEmpty() && !untargeted(chosen)) {
                return chosen;
            }
            // nothing from the heuristics: a combat instant only a simulation can judge (SimFallback). Not inside a
            // lookahead's own copy: that started simulations within every simulation.
            SpellAbility sim = null;
            if (!getGame().isSimulationCopy()) {
                try (GhostMemory aside = putGhostsAside()) {
                    sim = SimFallback.choose(getPlayer());
                } catch (RuntimeException ex) { // costs the bot this play, not everybody the game
                    System.err.println("[planes] simulated play failed: " + ex);
                }
            }
            if (sim != null) {
                forgetFailedCast(sim);
                return java.util.List.of(sim);
            }
            if ((chosen == null || chosen.isEmpty()) && !getGame().isSimulationCopy()) {
                final SpellAbility more = endOfTurnPlay(deadline);
                if (more != null) {
                    return java.util.List.of(more);
                }
            }
            return chosen;
        }

        private java.util.List<SpellAbility> forgeChoice() {
            try (GhostMemory aside = putGhostsAside()) {
                return super.chooseSpellAbilityToPlay();
            }
        }

        private final LoopGuard loopGuard = new LoopGuard();

        /** The chosen play is a mistake one of the senses knows: it is barred, and the AI chooses again. */
        private boolean refused(final java.util.List<SpellAbility> chosen) {
            if (chosen == null || chosen.isEmpty() || chosen.get(0) == null) {
                return false;
            }
            final SpellAbility sa = chosen.get(0);
            try {
                if (senses.contains(PlaySense.LOOP_GUARD) && loopGuard.refuses(sa, getPlayer(), getAi())) {
                    PlaySense.count("loop-guard", getPlayer(), String.valueOf(sa.getHostCard()));
                    return true;
                }
                if (senses.contains(PlaySense.HOLD_X) && XSense.tooSmall(sa, getPlayer(), getAi())) {
                    getAi().noteFailedCast(forge.ai.AiController.castKey(sa));
                    PlaySense.count("hold-x", getPlayer(), String.valueOf(sa.getHostCard()));
                    return true;
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] check of the chosen play failed: " + ex);
            }
            return false;
        }

        private final FetchSense fetch = new FetchSense();

        @Override
        public forge.game.card.Card chooseSingleCardForZoneChange(final forge.game.zone.ZoneType destination,
                final java.util.List<forge.game.zone.ZoneType> origin, final SpellAbility sa, final forge.game.card.CardCollection fetchList,
                final forge.game.player.DelayedReveal delayedReveal, final String selectPrompt, final boolean isOptional, final Player decider) {
            final forge.game.card.Card picked = super.chooseSingleCardForZoneChange(destination, origin, sa, fetchList, delayedReveal,
                    selectPrompt, isOptional, decider);
            if (picked == null || decider != getPlayer() || !senses.contains(PlaySense.FETCH_COLOR)
                    || !origin.contains(forge.game.zone.ZoneType.Library)) {
                return picked;
            }
            try {
                final forge.game.card.Card better = fetch.better(picked, fetchList, sa, getPlayer());
                if (better != picked && better != null && !getGame().isSimulationCopy()) {
                    PlaySense.count("fetch-color", getPlayer(), sa.getHostCard() + " takes " + better + " instead of " + picked);
                }
                return better == null ? picked : better;
            } catch (RuntimeException ex) {
                System.err.println("[planes] land search check failed: " + ex);
                return picked;
            }
        }

        @Override
        public boolean pilotsNonAggroDeck() {
            if (super.pilotsNonAggroDeck()) {
                return true;
            }
            // low life even with everybody at home: the careful check would keep the whole team back every turn while a
            // flyer nobody can block wins the game. Forge's own check for a deadly attack decides then, and HOLD_BACK after it
            return senses.contains(PlaySense.HOME_GUARD) && !getAi().getBoolProperty(forge.ai.AiProps.PLAY_AGGRO)
                    && forge.ai.ComputerUtil.predictNextCombatsRemainingLife(getPlayer(), false, true, 0, null) != Integer.MIN_VALUE;
        }

        private int spentTurn = -1;
        private final java.util.Set<Integer> spent = new java.util.HashSet<>();
        private final java.util.Map<Integer, Integer> heldBodies = new java.util.HashMap<>();

        /** Forge's AI is done with its turn: a land or a permanent it would have left in hand for no good reason. */
        private SpellAbility endOfTurnPlay(final long deadline) {
            if (!getGame().getPhaseHandler().is(forge.game.phase.PhaseType.MAIN2, getPlayer()) || !getGame().getStack().isEmpty()) {
                return null;
            }
            try {
                if (senses.contains(PlaySense.LAND_DROP)) {
                    final SpellAbility land = LandSense.landDrop(getPlayer());
                    if (land != null) {
                        PlaySense.count("land-drop", getPlayer(), String.valueOf(land.getHostCard()));
                        return land;
                    }
                }
                final int turn = getGame().getPhaseHandler().getTurn();
                if (turn != spentTurn) {
                    spentTurn = turn;
                    spent.clear();
                }
                if (System.nanoTime() - deadline >= 0) {
                    return null; // Forge ran out of time on these cards, so would this
                }
                SpellAbility spell;
                String why = "spend-mana";
                final Object limit = forge.util.AITimeoutTracker.arm(deadline, false);
                try {
                    spell = senses.contains(PlaySense.SPEND_MANA) ? SpendSense.choose(getPlayer(), getAi()) : null;
                    if (spell == null && senses.contains(PlaySense.SPEND_BODY)) {
                        spell = SpendSense.body(getPlayer(), getAi(), heldBodies);
                        why = "spend-body";
                    }
                } catch (forge.util.AITimeoutTracker.Expired ex) {
                    return null;
                } finally {
                    forge.util.AITimeoutTracker.disarm(limit);
                }
                // once a turn for each card: a cast that fails would come back for ever
                if (spell != null && !UpkeepGate.blocks(java.util.List.of(spell)) && spent.add(spell.getHostCard().getId())) {
                    PlaySense.count(why, getPlayer(), String.valueOf(spell.getHostCard()));
                    return spell;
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

        private void finishAttack(final Player attacker, final forge.game.combat.Combat combat) {
            if (getGame().isSimulationCopy()) {
                return;
            }
            sense(PlaySense.HOLD_BACK, combat, () -> CombatSense.holdBack(attacker, combat));
            finishKill(attacker, combat);
        }

        /** Also after a personality changed the attack. What it risks is its own business, a sure kill is one for everybody. */
        protected final void finishKill(final Player attacker, final forge.game.combat.Combat combat) {
            sense(PlaySense.SURE_KILL, combat, () -> CombatSense.sureKill(attacker, combat));
        }

        @Override
        public void declareBlockers(final Player defender, final forge.game.combat.Combat combat) {
            super.declareBlockers(defender, combat);
            if (getGame().isSimulationCopy()) {
                return;
            }
            sense(PlaySense.TEAM_BLOCK, combat, () -> BlockSense.teamBlock(defender, combat));
            sense(PlaySense.LATE_CHUMP, combat, () -> BlockSense.lateChump(defender, combat));
            sense(PlaySense.LAST_STAND, combat, () -> CombatSense.lastStand(defender, combat));
        }

        private static String describe(final forge.game.combat.Combat combat) {
            final StringBuilder s = new StringBuilder();
            for (forge.game.card.Card a : combat.getAttackers()) {
                s.append(s.length() == 0 ? "" : ", ").append(a);
                if (!combat.getBlockers(a).isEmpty()) {
                    s.append(" blocked by ").append(combat.getBlockers(a));
                }
            }
            return s.length() == 0 ? "no attack" : s.toString();
        }

        /** Runs one of the combat checks, if this bot has it. */
        private void sense(final PlaySense which, final forge.game.combat.Combat combat, final java.util.function.BooleanSupplier check) {
            if (!senses.contains(which)) {
                return;
            }
            try {
                final String before = describe(combat);
                if (check.getAsBoolean()) {
                    PlaySense.count(which.name().toLowerCase(java.util.Locale.ROOT).replace('_', '-'), getPlayer(),
                            before + " became " + describe(combat));
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] " + which + " check failed: " + ex);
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
