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

    /**
     * Whether a creature can attack without a price for it (Propaganda, Ghostly Prison). Forge has counted the mana for the
     * attackers it chose; one more that can't be paid for is taken out again, and when that leaves an illegal attack (Mogg
     * Flunkies alone) the bot is asked again, without end.
     */
    public static boolean attacksFreely(final forge.game.card.Card c, final forge.game.GameEntity target) {
        return forge.game.combat.CombatUtil.canAttack(c, target)
                && forge.game.combat.CombatUtil.getAttackCost(c.getGame(), c, target) == null;
    }

    /** A creature with a price on its attack (Flesh Reaver): only a look ahead sends it in. */
    public static boolean cautious(final forge.game.card.Card c) {
        return CarefulPlay.ON && LongLook.caution(c);
    }

    /** A play only a look ahead decides about: a personality doesn't make it on a whim. */
    public static boolean careful(final SpellAbility sa) {
        final forge.game.card.Card c = sa.getHostCard();
        return CarefulPlay.ON && c != null && (FreedCards.careful(c) || CarefulPlay.gives(c, sa));
    }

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
            return new Slave(slave.getGame(), slave, this, master);
        }
    }

    /**
     * Plays the turn of a player the bot controls (Worst Fears): wastes it. No land, no spell, no ability, and no
     * attack but the ones a creature must make; Forge's AI would play the turn as well as it can, against the bot.
     */
    private static final class Slave extends Controller {
        private final Player master;

        Slave(final Game game, final Player p, final LobbyPlayer lp, final Player master) {
            super(game, p, lp);
            this.master = master;
            setSenses(java.util.Set.of()); // no help for a turn that is to be wasted
        }

        /** A card this player is made to cast (Word of Command) is aimed as the bot would aim it: Lava Axe at its owner. */
        @Override
        public boolean playSaFromPlayEffect(final SpellAbility sa) {
            if (sa.usesTargeting()) {
                sa.setActivatingPlayer(master);
                forge.ai.SpellApiToAi.Converter.get(sa).doTrigger(master, sa, true);
                sa.setActivatingPlayer(getPlayer());
                if (sa.isTargetNumberValid() && getGame().getStack().hasLegalTargeting(sa)) {
                    return forge.ai.ComputerUtil.playStack(sa, getPlayer(), getGame());
                }
                sa.resetTargets();
            }
            return super.playSaFromPlayEffect(sa);
        }

        /** Only what hurts the player itself: its Prodigal Sorcerer, or a burn spell from its hand, at its own head. */
        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
            final forge.game.phase.PhaseHandler ph = getGame().getPhaseHandler();
            if (!getGame().getStack().isEmpty() || !ph.isPlayerTurn(getPlayer()) || !ph.getPhase().isMain()) {
                return null;
            }
            for (forge.game.zone.ZoneType z : java.util.List.of(forge.game.zone.ZoneType.Battlefield, forge.game.zone.ZoneType.Hand)) {
                for (forge.game.card.Card c : getPlayer().getCardsIn(z)) {
                    for (SpellAbility sa : c.getAllPossibleAbilities(getPlayer(), true)) {
                        if (sa.getApi() == forge.game.ability.ApiType.DealDamage && !sa.isManaAbility() && Aim.parts(sa).equals(java.util.List.of(sa))
                                && sa.getPayCosts() != null && sa.getPayCosts().getTotalMana().countX() == 0 && sa.canTarget(getPlayer())
                                && SimFallback.payable(sa, getPlayer())) {
                            sa.resetTargets();
                            sa.getTargets().add(getPlayer());
                            if (sa.isTargetNumberValid()) {
                                return java.util.List.of(sa);
                            }
                            sa.resetTargets();
                        }
                    }
                }
            }
            return null;
        }

        @Override
        public void declareAttackers(final Player attacker, final forge.game.combat.Combat combat) {
            super.declareAttackers(attacker, combat);
            final java.util.List<forge.game.card.Card> all = new java.util.ArrayList<>(combat.getAttackers());
            final java.util.Map<forge.game.card.Card, forge.game.GameEntity> picked = new java.util.LinkedHashMap<>();
            all.forEach(c -> picked.put(c, combat.getDefenderByAttacker(c)));
            combat.clearAttackers();
            for (forge.game.card.Card c : all) {
                if (!forge.game.combat.CombatUtil.validateAttackers(combat)) {
                    combat.addAttacker(c, picked.get(c));
                }
            }
        }
    }

    /** Forge's AI controller, with the choices it doesn't make filled in. */
    public static class Controller extends PlayerControllerAi {
        public Controller(final Game game, final Player p, final LobbyPlayer lp) {
            super(game, p, lp);
            Brains.install(this, p, game);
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

        /** Uses still to come of an ability used several times in a row (CarefulPlay). */
        CarefulPlay.Rest rest;

        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
            if (getGame().isSimulationCopy()) {
                return think();
            }
            repairMarkers();
            following = false;
            refusals = 0;
            forgeTook = 0;
            try (GhostMemory aside = putGhostsAside()) {
                return think();
            } catch (RuntimeException | StackOverflowError ex) {
                // whatever goes wrong in a look ahead, the game goes on with Forge's own choice
                System.out.println("[planes] The bot's look ahead failed; it plays on without: " + ex);
                ex.printStackTrace();
                if (getGame().isGameOver()) {
                    return null; // an opponent conceded in the middle of a thought
                }
                try (GhostMemory aside = putGhostsAside()) {
                    return super.chooseSpellAbilityToPlay();
                } catch (RuntimeException | StackOverflowError again) {
                    System.out.println("[planes] Forge's own choice failed as well; the bot passes: " + again);
                    return null;
                }
            } finally {
                loopGuard.release();
            }
        }

        /**
         * One decision. The careful cards come first ({@link CarefulPlay}), then what Forge's own logic would play, past
         * the checks of the play senses, then what only a simulation can judge, and last what Forge left undone.
         */
        private java.util.List<SpellAbility> think() {
            final boolean copy = getGame().isSimulationCopy();
            final boolean real = CarefulPlay.ON && !copy;
            final boolean mainPhase = getGame().getStack().isEmpty() && getGame().getPhaseHandler().isPlayerTurn(getPlayer())
                    && getGame().getPhaseHandler().getPhase().isMain();
            if (real) {
                planTurn();
                planBlocks();
            }
            if (real && !mainPhase) {
                final SpellAbility next = FollowUp.next(getPlayer());
                if (next != null) {
                    following = true;
                    return java.util.List.of(next);
                }
            }
            // in its own main phase the bot thinks of its careful cards first: the look ahead weighs them against what
            // its other cards would do with the mana
            if (real && mainPhase) {
                final SpellAbility use = LongLook.planned(getPlayer());
                final SpellAbility next = use != null ? use : FollowUp.next(getPlayer());
                if (next != null) {
                    following = true;
                    return java.util.List.of(next);
                }
                final java.util.List<SpellAbility> first = careful();
                if (first != null) {
                    return first;
                }
            }
            java.util.List<SpellAbility> chosen = forgesChoice();
            // where Forge would play a careful card, its other targets, X and modes come into it too (Scapegoat, for one of
            // the two creatures it could save)
            if (real && !mainPhase && chosen != null && chosen.size() == 1 && chosen.get(0).getHostCard() != null
                    && FreedCards.careful(chosen.get(0).getHostCard()) && !chosen.get(0).isManaAbility()) {
                final java.util.List<SpellAbility> best = careful();
                if (best != null) {
                    return best;
                }
            }
            // a careful card Forge's own logic would play: only if the longer look agrees, else its next choice
            final LongLook look = new LongLook(getPlayer());
            final java.util.Set<String> judged = new java.util.HashSet<>();
            for (int i = 0; i < 8 && chosen != null && chosen.size() == 1 && (!judged.add(play(chosen.get(0))) || unwise(look, chosen.get(0))); i++) {
                if (chosen.get(0).isLandAbility()) {
                    // a careful land that stays in hand: another one instead, or none
                    stays.add(moment() + chosen.get(0).getHostCard().getId());
                    final SpellAbility land = HeldLand.other(player, chosen.get(0).getHostCard());
                    chosen = land == null || stays.contains(moment() + land.getHostCard().getId()) ? forgesChoice(false) : java.util.List.of(land);
                    continue;
                }
                getAi().noteFailedCast(forge.ai.AiController.castKey(chosen.get(0)));
                chosen = i == 7 ? null : forgesChoice();
            }
            if (chosen != null && UpkeepGate.blocks(chosen)) {
                chosen = null;
            }
            if (chosen != null && !chosen.isEmpty() && !untargeted(chosen)) {
                return chosen;
            }
            if (LongLook.looking(getGame())) {
                return null;
            }
            if (copy) {
                return chosen; // no simulations within a simulation
            }
            // nothing from the heuristics: a combat instant only a simulation can judge (SimFallback)
            SpellAbility sim = null;
            try {
                sim = SimFallback.choose(getPlayer());
            } catch (RuntimeException ex) { // costs the bot this play, not everybody the game
                System.err.println("[planes] simulated play failed: " + ex);
            }
            if (sim == null && (chosen == null || chosen.isEmpty())) {
                // before a card that takes the rest of the hand away has its turn
                final SpellAbility land = lateLand();
                final SpellAbility late = land != null ? land : lateSpell();
                if (late != null) {
                    return java.util.List.of(late);
                }
            }
            if (sim == null && real && (!mainPhase || CarefulPlay.nothingElse(player))) {
                final java.util.List<SpellAbility> last = careful();
                if (last != null) {
                    return last;
                }
            }
            if (sim != null) {
                forgetFailedCast(sim);
                return java.util.List.of(sim);
            }
            return chosen;
        }

        /** How long Forge's logic thought in this decision, and the last time it was asked; and how often its answer was turned down. */
        private long forgeTook;
        private long lastTook;
        private int refusals;

        private long timeout() {
            return java.util.concurrent.TimeUnit.SECONDS.toNanos(getGame().getAITimeout());
        }

        /** What Forge's own logic would play, its land for the turn too unless that one waits. */
        private java.util.List<SpellAbility> forgesChoice() {
            return forgesChoice(!HeldLand.holds(player) && !FollowUp.keepsLand(player));
        }

        /** The same past the checks of the chosen play: after a few refusals the bot passes, or Forge would go on for ever. */
        private java.util.List<SpellAbility> forgesChoice(final boolean land) {
            java.util.List<SpellAbility> chosen = ask(land);
            while (!getGame().isSimulationCopy() && refused(chosen)) {
                chosen = refusals++ < 6 && forgeTook < 2 * timeout() ? ask(land) : null;
            }
            return chosen;
        }

        private java.util.List<SpellAbility> ask(final boolean land) {
            final long began = System.nanoTime();
            final int played = player.getLandsPlayedThisTurn();
            if (!land) { // as if the land for the turn had been played
                player.setLandsPlayedThisTurn(played + 100);
            }
            try {
                return super.chooseSpellAbilityToPlay();
            } finally {
                if (!land) {
                    player.setLandsPlayedThisTurn(played);
                }
                lastTook = System.nanoTime() - began;
                forgeTook += lastTook;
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
                if (senses.contains(PlaySense.HOLD_X) && !planned(sa) && XSense.tooSmall(sa, getPlayer(), getAi())) {
                    getAi().noteFailedCast(forge.ai.AiController.castKey(sa));
                    PlaySense.count("hold-x", getPlayer(), String.valueOf(sa.getHostCard()));
                    return true;
                }
            } catch (RuntimeException ex) {
                System.err.println("[planes] check of the chosen play failed: " + ex);
            }
            return false;
        }

        /** Whether the play chosen last is the one a card was played for this turn (the creature after a ritual). */
        private boolean following;

        protected final boolean followsUp() {
            return following;
        }

        /** The play picked is not made after all, a beginner forgets it: what was planned with it goes too. */
        protected final boolean dropped(final SpellAbility sa) {
            rest = null;
            final forge.game.card.Card focus = Choices.after(player) ? Choices.focus(player) : null;
            if (focus != null && focus == sa.getHostCard()) {
                Choices.drop(player);
            }
            return CarefulPlay.unplayed(player, sa);
        }

        /**
         * Whether this bot would keep the spell in hand in its own main phase, however good it looks: a beginner that forgot
         * it, a personality that waits with it. It is not thought about then.
         */
        protected boolean keeps(final SpellAbility sa) {
            return false;
        }

        /** The creatures (by id) in this combat that attack because a card was played for it, or because the look ahead chose the attack. */
        private final java.util.Set<Integer> sent = new java.util.HashSet<>();

        /** Whether this attacker has a card spent on its attack: the habits of a personality leave it alone. */
        protected final boolean sent(final forge.game.card.Card c) {
            return sent.contains(c.getId());
        }

        /** The same when a personality keeps the card for later: the bot thinks of its other cards now. */
        protected final void held(final SpellAbility sa) {
            final boolean picked = dropped(sa);
            if (sa.getHostCard() != null) {
                CarefulPlay.held(player, sa.getHostCard(), picked);
            }
        }

        /** The land for the turn, where a careful card was picked before it and then not played; null if there is none. */
        protected final java.util.List<SpellAbility> landAlone() {
            final forge.game.card.CardCollection lands = forge.ai.ComputerUtilAbility.getAvailableLandsToPlay(getGame(), getPlayer());
            if (lands == null || lands.isEmpty()) {
                return null;
            }
            try (GhostMemory aside = putGhostsAside()) {
                final java.util.List<SpellAbility> chosen = forgesChoice(); // (two of a land with two faces)
                if (chosen == null || chosen.isEmpty() || !chosen.get(0).isLandAbility()) {
                    final SpellAbility late = lateLand();
                    return late == null ? null : java.util.List.of(late);
                }
                final LongLook look = new LongLook(player);
                if (!unwise(look, chosen.get(0))) {
                    return chosen;
                }
                stays.add(moment() + chosen.get(0).getHostCard().getId());
                final SpellAbility land = HeldLand.other(player, chosen.get(0).getHostCard());
                return land == null || unwise(look, land) ? null : java.util.List.of(land);
            } catch (RuntimeException | StackOverflowError ex) {
                System.err.println("[planes] land without the rest failed: " + ex); // no land this time, but the game goes on
                return null;
            } finally {
                loopGuard.release();
            }
        }

        /** A play the look ahead answers for ({@link CarefulPlay}, {@link Choices}), its X too: the senses have no say in it. */
        private boolean planned(final SpellAbility sa) {
            final forge.game.card.Card c = sa.getHostCard();
            return c != null && (FreedCards.careful(c) || CarefulPlay.gives(c, sa) || Choices.after(player) && Choices.on(player, sa));
        }

        private final FetchSense fetch = new FetchSense();

        /** The land a search takes: one for a color the hand needs, where Forge would take another. */
        private forge.game.card.Card fetched(final forge.game.card.Card picked, final java.util.List<forge.game.zone.ZoneType> origin,
                final SpellAbility sa, final forge.game.card.CardCollection fetchList, final Player decider) {
            if (picked == null || decider != getPlayer() || !senses.contains(PlaySense.FETCH_COLOR) || LongLook.looking(getGame())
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
            // (in a copy of the look ahead only for the bot that looks: it must see the attack it will really make)
            try {
                return senses.contains(PlaySense.HOME_GUARD) && (!LongLook.looking(getGame()) || Choices.recording(getPlayer())) && !getAi().getBoolProperty(forge.ai.AiProps.PLAY_AGGRO)
                        && (guarded || !CarefulPlay.wantsAttack(getPlayer()))
                        && forge.ai.ComputerUtil.predictNextCombatsRemainingLife(getPlayer(), false, true, 0, null) != Integer.MIN_VALUE;
            } catch (forge.util.AITimeoutTracker.Expired ex) {
                throw ex;
            } catch (RuntimeException ex) { // a face-down card without a card behind it, for one
                System.err.println("[planes] the check of the attackers needed at home failed: " + ex);
                return false;
            }
        }

        /** Whether HOME_GUARD has its say about this attack even though a careful card would like one. */
        private boolean guarded;

        /**
         * Forge's attack. Where a careful card is about attacking (Soul Seizer in play, Tears of Rage in hand) HOME_GUARD
         * leaves it alone, or it would keep home what the look ahead is there to judge; but an attack that such a card then
         * has no part in is made with HOME_GUARD after all.
         */
        private void forgesAttack(final Player attacker, final forge.game.combat.Combat combat) {
            super.declareAttackers(attacker, combat);
            if (attacker != player || combat.getAttackers().isEmpty() || !CarefulPlay.wantsAttack(player) || CarefulPlay.trick(player)
                    || combat.getAttackers().stream().anyMatch(LongLook::caution)) {
                return;
            }
            guarded = true;
            try {
                if (pilotsNonAggroDeck()) {
                    combat.clearAttackers();
                    super.declareAttackers(attacker, combat);
                }
            } finally {
                guarded = false;
            }
        }

        private int spentTurn = -1;
        private final java.util.Set<Integer> spent = new java.util.HashSet<>();
        private final java.util.Map<Integer, Integer> heldBodies = new java.util.HashMap<>();

        /** Whether Forge's AI is done with its turn: the time for what it would have left in hand for no good reason. */
        private boolean late() {
            return getGame().getPhaseHandler().is(forge.game.phase.PhaseType.MAIN2, getPlayer()) && getGame().getStack().isEmpty();
        }

        private SpellAbility lateLand() {
            if (!late() || !senses.contains(PlaySense.LAND_DROP) || HeldLand.holds(player) || FollowUp.keepsLand(player)) {
                return null;
            }
            SpellAbility land = null;
            try {
                land = LandSense.landDrop(getPlayer());
            } catch (RuntimeException ex) {
                System.err.println("[planes] late land drop failed: " + ex);
            }
            if (land == null) {
                return null;
            }
            if (unwise(new LongLook(player), land)) {
                stays.add(moment() + land.getHostCard().getId());
                return null;
            }
            PlaySense.count("land-drop", getPlayer(), String.valueOf(land.getHostCard()));
            return land;
        }

        private SpellAbility lateSpell() {
            // these are the cards Forge has looked at already: they get the time it did not use
            final long left = timeout() - lastTook;
            // the mana after a careful play belongs to what was planned with it, if anything was
            if (!late() || left <= 0 || CarefulPlay.played(player) && Choices.pending(player)) {
                return null;
            }
            final int turn = getGame().getPhaseHandler().getTurn();
            if (turn != spentTurn) {
                spentTurn = turn;
                spent.clear();
            }
            SpellAbility spell;
            String why = "spend-mana";
            final Object limit = forge.util.AITimeoutTracker.arm(System.nanoTime() + left, false);
            try {
                spell = senses.contains(PlaySense.SPEND_MANA) ? SpendSense.choose(getPlayer(), getAi()) : null;
                if (spell == null && senses.contains(PlaySense.SPEND_BODY)) {
                    spell = SpendSense.body(getPlayer(), getAi(), heldBodies);
                    why = "spend-body";
                }
            } catch (forge.util.AITimeoutTracker.Expired ex) {
                return null;
            } catch (RuntimeException ex) {
                System.err.println("[planes] late spell failed: " + ex);
                return null;
            } finally {
                forge.util.AITimeoutTracker.disarm(limit);
            }
            // once a turn for each card: a cast that fails would come back for ever
            if (spell == null || UpkeepGate.blocks(spell) || !spent.add(spell.getHostCard().getId()) 
                    || unwise(new LongLook(player), spell)) {
                return null;
            }
            PlaySense.count(why, getPlayer(), String.valueOf(spell.getHostCard()));
            return spell;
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

        /** Also after a personality changed the attack. What it risks is its own business, a sure kill is one for everybody. */
        protected final void finishKill(final Player attacker, final forge.game.combat.Combat combat) {
            sense(PlaySense.SURE_KILL, combat, () -> CombatSense.sureKill(attacker, combat));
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

        /** An ability and its targets: Forge offers the same one again and again, and looking at it once is enough. */
        private static String play(final SpellAbility sa) {
            return System.identityHashCode(sa) + " " + sa.getXManaCostPaid() + " " + Aim.code(Aim.now(sa));
        }

        private java.util.List<SpellAbility> careful() {
            final SpellAbility sa = CarefulPlay.choose(getPlayer());
            if (sa == null) {
                return null;
            }
            forgetFailedCast(sa);
            return java.util.List.of(sa);
        }

        /** The last step this bot planned the answers of its careful permanents for. */
        private String planned = "";

        /**
         * What the bot's careful permanents will ask this turn: thought through as an upkeep trigger waits to resolve, and
         * at the start of the first main phase for what comes later.
         */
        private void planTurn() {
            final forge.game.phase.PhaseHandler ph = getGame().getPhaseHandler();
            if (getGame().isGameOver() || !ph.isPlayerTurn(getPlayer())
                    && (ph.getPhase() != forge.game.phase.PhaseType.UPKEEP || getGame().getStack().isEmpty())) {
                return;
            }
            final boolean mine = ph.isPlayerTurn(getPlayer());
            final boolean upkeep = ph.getPhase() == forge.game.phase.PhaseType.UPKEEP && !getGame().getStack().isEmpty();
            final boolean main = mine && ph.getPhase().isMain() && getGame().getStack().isEmpty();
            final String step = ph.getTurn() + "/" + (main ? "main" : ph.getPhase());
            if (!upkeep && !main || planned.equals(step)) {
                return;
            }
            for (forge.game.card.Card c : getPlayer().getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
                if (!FreedCards.careful(c) || !mine && !waiting(c)) {
                    continue;
                }
                boolean asks = false;
                for (forge.game.trigger.Trigger t : c.getTriggers()) {
                    // what comes at the end step is thought of in the main phase too (Necrodominance)
                    asks |= upkeep == (t.getMode() == forge.game.trigger.TriggerType.Phase && !"End of Turn".equals(t.getParam("Phase")));
                }
                if (upkeep ? asks || LongLook.deep(c) : asks) {
                    planned = step;
                    final Choices was = main && CarefulPlay.played(player) ? Choices.standing(player) : null;
                    LongLook.planTurn(getPlayer(), c, upkeep);
                    // that look doesn't ask about the attack: the one the card just played was meant for stays (Breath of Fury)
                    Choices.keepAttack(player, was);
                    return;
                }
            }
        }

        /** Once the opponent has attacked: whether careful creatures stay out of the blocks. */
        private void planBlocks() {
            final forge.game.phase.PhaseHandler ph = getGame().getPhaseHandler();
            final String step = ph.getTurn() + "/blocks";
            if (ph.getPhase() != forge.game.phase.PhaseType.COMBAT_DECLARE_ATTACKERS || ph.isPlayerTurn(player) || planned.equals(step)
                    || getGame().isGameOver() || !getGame().getStack().isEmpty() || ph.getCombat() == null || ph.getCombat().getAttackers().isEmpty()) {
                return;
            }
            boolean attacked = false;
            for (forge.game.card.Card c : ph.getCombat().getAttackers()) {
                attacked |= ph.getCombat().getDefenderPlayerByAttacker(c) == player;
            }
            if (!attacked) {
                return; // two others fight
            }
            planned = step;
            LongLook.planBlocks(player);
        }

        /** Whether a trigger of this card is on the stack (in the opponent's upkeep: Worms of the Earth asks both players). */
        private boolean waiting(final forge.game.card.Card c) {
            for (forge.game.spellability.SpellAbilityStackInstance si : getGame().getStack()) {
                if (si.getSpellAbility().getHostCard() == c) {
                    return true;
                }
            }
            return false;
        }

        private boolean setsOff(final SpellAbility sa) {
            for (forge.game.card.Card c : player.getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
                for (forge.game.trigger.Trigger t : FreedCards.careful(c) ? c.getTriggers() : java.util.List.<forge.game.trigger.Trigger>of()) {
                    if (t.getMode() == forge.game.trigger.TriggerType.SpellCast && sa.getHostCard().isValid(
                            t.getParamOrDefault("ValidCard", "Card").split(","), player, c, null)) {
                        return true;
                    }
                }
            }
            return false;
        }

        /** Whether a careful permanent of its own goes by how many permanents there are: one land more matters (Chaos Lord). */
        private boolean counted() {
            for (forge.game.card.Card c : player.getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
                if (FreedCards.careful(c) && c.getOracleText().contains("number of permanents is")) {
                    return true;
                }
            }
            return false;
        }

        /** Careful lands the look ahead spoke against: not looked at again in the same phase. */
        private final java.util.Set<String> stays = new java.util.HashSet<>();

        private String moment() {
            return getGame().getPhaseHandler().getTurn() + "/" + getGame().getPhaseHandler().getPhase() + "/";
        }

        /** Whether a look ahead speaks against a play; one that was cut short says nothing. */
        private static boolean harm(final int gain) {
            return gain < 0 && gain != Integer.MIN_VALUE;
        }

        /** A play with a careful card that leaves the bot no better off after its next turn. */
        private boolean unwise(final LongLook look, final SpellAbility sa) {
            if (LongLook.notNow(sa.getHostCard())) {
                return true;
            }
            if (!getGame().isSimulationCopy() && FreedCards.careful(sa.getHostCard()) && getGame().getStack().isEmpty()
                    && getGame().getPhaseHandler().isPlayerTurn(player) && getGame().getPhaseHandler().getPhase().isMain() && keeps(sa)) {
                return true; // it would be held whatever the look says
            }
            if (sa.isLandAbility() && sa.getHostCard() != null && stays.contains(moment() + sa.getHostCard().getId())) {
                return true;
            }
            if (!LongLook.ON || sa.getHostCard() == null || sa.isManaAbility() || sa.usesTargeting() && !sa.isTargetNumberValid()) {
                return false;
            }
            if (sa.isSpell() && !FreedCards.careful(sa.getHostCard()) && Alone.leaves(player, sa.getHostCard())) {
                // it would cost the bot a permanent that wants to be the only one (Reclusive Wight)
                return getGame().isSimulationCopy() ? Alone.better(player, sa.getHostCard()) : harm(look.against(sa));
            }
            if (!getGame().isSimulationCopy() && sa.isSpell() && !FreedCards.careful(sa.getHostCard()) && setsOff(sa)) {
                // a spell that sets off a careful permanent of its own (Celestial Kirin, and a Spirit of its own cost)
                return harm(look.against(sa));
            }
            if (!getGame().isSimulationCopy() && sa.isLandAbility() && !FreedCards.careful(sa.getHostCard()) && counted()) {
                return harm(look.against(sa));
            }
            if (!FreedCards.careful(sa.getHostCard()) && !CarefulPlay.gives(sa.getHostCard(), sa)) {
                // a spell a careful card gave the bot to cast is part of that play: not one that takes the mana from a
                // better one which will be gone (Three Wishes: Divination with the Air Elemental beside it)
                return !getGame().isSimulationCopy() && CarefulPlay.played(player) && FollowUp.given(sa)
                        && harm(look.gain(sa, LongLook.DEALS, java.util.Map.of()));
            }
            // in a copy played out for another decision there is no looking ahead: careful cards stay in hand
            return getGame().isSimulationCopy() || CarefulPlay.waits(sa.getHostCard())
                    || !sa.isLandAbility() && CarefulPlay.looked(player, sa) || !look.worth(sa);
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
            if (activePlayerSAs.stream().noneMatch(sa -> aimable(sa))) {
                super.orderAndPlaySimultaneousSa(activePlayerSAs);
                return;
            }
            for (SpellAbility sa : orderSimultaneousSa(activePlayerSAs)) {
                if (!aimable(sa)) {
                    super.orderAndPlaySimultaneousSa(new java.util.ArrayList<>(java.util.List.of(sa)));
                } else if (aim(sa)) {
                    forge.ai.ComputerUtil.playStack(sa, player, getGame());
                }
            }
        }

        /**
         * What makes a creature resolves before what asks for one: Bitterblossom, whose loss of life hides its token from
         * Forge, feeds Contamination. The first on the stack is the last to resolve.
         */
        @Override
        public java.util.List<SpellAbility> orderSimultaneousSa(final java.util.List<SpellAbility> activePlayerSAs) {
            final java.util.List<SpellAbility> given = super.orderSimultaneousSa(activePlayerSAs);
            final java.util.List<SpellAbility> eats = given.stream().filter(sa -> sa.isTrigger() && FreedCards.careful(sa.getHostCard())
                    && (sa.getApi() == forge.game.ability.ApiType.Sacrifice || sa.getApi() == forge.game.ability.ApiType.SacrificeAll)
                    && (sa.getParamOrDefault("UnlessCost", "") + sa.getParamOrDefault("SacValid", "")).contains("Creature")).toList();
            if (eats.isEmpty() || eats.size() == given.size()) {
                return given;
            }
            final java.util.List<SpellAbility> out = new java.util.ArrayList<>(eats);
            given.stream().filter(sa -> !eats.contains(sa)).forEach(out::add);
            return out;
        }

        /** A trigger of a careful card, with targets to choose, while its choices are looked at or planned. */
        private boolean aimable(final SpellAbility sa) {
            return sa.isTrigger() && !sa.isCopied() && sa.getApi() != forge.game.ability.ApiType.Charm && !sa.hasParam("TargetingPlayer")
                    && Choices.on(player, sa) && !Aim.parts(sa instanceof forge.game.trigger.WrappedAbility w ? w.getWrappedAbility() : sa).isEmpty();
        }

        // what a careful card asks as it resolves: answered by the plan of the look ahead (Choices), else as before ------

        @Override
        public boolean confirmAction(final SpellAbility sa, final forge.game.player.PlayerActionConfirmMode mode, final String message,
                                     final java.util.List<String> options, final forge.game.card.Card cardToShow,
                                     final java.util.Map<String, Object> params) {
            final Boolean more = AsItGoes.goOn(player, sa);
            if (more != null) {
                return more;
            }
            if (sa != null && sa.getApi() == forge.game.ability.ApiType.Shuffle && sa.getActivatingPlayer() == player
                    && TopCards.looks(sa.getRootAbility()) && FreedCards.careful(sa.getHostCard())) {
                // by the cards it has just seen, not by those of a copy (Visions)
                return TopCards.shuffle(sa, player);
            }
            if (Toll.asked(player, sa)) {
                return Toll.pays(player, sa) != null;
            }
            // the bot ends the turn (Obeka) because it wants to: Forge's own answer was always no
            final boolean ends = sa != null && sa.getApi() == forge.game.ability.ApiType.EndTurn && sa.getActivatingPlayer() == player
                    && Choices.on(player, sa);
            if (sa != null && sa.getApi() == forge.game.ability.ApiType.Repeat && sa.hasParam("RepeatOptionalDecider")
                    && FreedCards.careful(sa.getHostCard())) {
                // no question for the look ahead: it would go on for as long as the coin happens to come up right there
                return Foe.flipsAgain(player, sa);
            }
            return Choices.yes(player, "confirm", sa, ends || super.confirmAction(sa, mode, message, options, cardToShow, params));
        }

        @Override
        public boolean confirmTrigger(final forge.game.trigger.WrappedAbility wrapper) {
            final boolean given = super.confirmTrigger(wrapper);
            return wrapper.isMandatory() ? given : Choices.yes(player, "trigger", wrapper, given);
        }

        @Override
        public boolean confirmPayment(final forge.game.cost.CostPart costPart, final String prompt, final SpellAbility sa) {
            return Choices.yes(player, "payment", sa, super.confirmPayment(costPart, prompt, sa));
        }

        @Override
        public boolean payCostToPreventEffect(final forge.game.cost.Cost cost, final SpellAbility sa, final boolean alreadyPaid,
                                              final forge.util.collect.FCollectionView<Player> allPayers) {
            if (!Choices.on(player, sa)) {
                // Forge's logic asks whether the card itself is worth stopping, not what it does: whoever has the mana to
                // stop an opponent's Soul Strings does, and the bot must count on it
                if (!alreadyPaid && sa.getHostCard() != null && FreedCards.careful(sa.getHostCard()) && sa.getActivatingPlayer() != null
                        && sa.getActivatingPlayer().isOpponentOf(player) && cost.hasOnlySpecificCostType(forge.game.cost.CostPartMana.class)) {
                    return forge.ai.ComputerUtilCost.canPayCost(cost, sa, player, true)
                            && new forge.game.cost.CostPayment(cost, sa).payComputerCosts(new forge.ai.AiCostDecision(player, sa, true));
                }
                return super.payCostToPreventEffect(cost, sa, alreadyPaid, allPayers);
            }
            final boolean given = forge.ai.SpellApiToAi.Converter.get(sa).willPayUnlessCost(player, sa, cost, alreadyPaid, allPayers);
            if (!Choices.yes(player, "pay", sa, given)) {
                return false;
            }
            if (!forge.ai.ComputerUtilCost.canPayCost(cost, sa, player, true)) {
                return false;
            }
            return new forge.game.cost.CostPayment(cost, sa).payComputerCosts(new forge.ai.AiCostDecision(player, sa, true));
        }

        @Override
        public boolean chooseBinary(final SpellAbility sa, final String question, final BinaryChoiceType kind, final Boolean defaultVal) {
            boolean given = super.chooseBinary(sa, question, kind, defaultVal);
            if (kind == BinaryChoiceType.UntapOrLeaveTapped) {
                given = UntapLogic.untap(player, sa, given);
            }
            if (kind == BinaryChoiceType.HeadsOrTails) {
                return given; // the call in one copy says nothing of the coin in the game (Karplusan Minotaur at one life)
            }
            return Choices.yes(player, "binary", sa, given);
        }

        @Override
        public boolean chooseBinary(final SpellAbility sa, final String question, final BinaryChoiceType kind,
                                    final java.util.Map<String, Object> params) {
            final boolean given = super.chooseBinary(sa, question, kind, params);
            return kind == BinaryChoiceType.HeadsOrTails ? given : Choices.yes(player, "binary", sa, given);
        }

        @Override
        public boolean chooseCardsPile(final SpellAbility sa, final forge.game.card.CardCollectionView pile1,
                                       final forge.game.card.CardCollectionView pile2, final String faceUp) {
            return Choices.yes(player, "pile", sa, super.chooseCardsPile(sa, pile1, pile2, faceUp));
        }

        @Override
        public Integer announceRequirements(final SpellAbility ability, final int min, final int max, final String announce) {
            final Integer given = super.announceRequirements(ability, min, max, announce);
            if (!Choices.on(player, ability)) {
                return given;
            }
            final java.util.List<Integer> range = Choices.range(Math.max(0, min), Math.min(max, 20));
            return Choices.number(player, "announce", ability, given == null ? min : given, range);
        }

        private int number(final SpellAbility sa, final int given, final int min, final int max) {
            final int luck = Luck.number(sa);
            return luck >= min && luck <= max ? luck
                    : !Choices.on(player, sa) ? given : Choices.number(player, "number", sa, given, Choices.range(min, max));
        }

        @Override
        public int chooseNumber(final SpellAbility sa, final String title, final int min, final int max,
                                final java.util.Map<String, Object> params) {
            return number(sa, super.chooseNumber(sa, title, min, max, params), min, max);
        }

        @Override
        public int chooseNumber(final SpellAbility sa, final String title, final java.util.List<Integer> options, final Player relatedPlayer) {
            return Choices.number(player, "number", sa, super.chooseNumber(sa, title, options, relatedPlayer), options);
        }

        @Override
        public byte chooseColor(final String message, final SpellAbility sa, final forge.card.ColorSet colors) {
            final byte given = super.chooseColor(message, sa, colors);
            if (!Choices.on(player, sa)) {
                return given;
            }
            final java.util.List<Integer> options = new java.util.ArrayList<>();
            for (forge.card.MagicColor.Color c : colors) {
                options.add((int) c.getColorMask());
            }
            if (sa.getApi() == forge.game.ability.ApiType.ChangeText && options.size() == 5) {
                // the word to replace: one the card has
                final String text = TypeLogic.text(sa);
                final java.util.List<Integer> there = options.stream()
                        .filter(n -> TypeLogic.hasColor(text, forge.card.MagicColor.toLongString(n.byteValue()))).toList();
                if (!there.isEmpty()) {
                    return (byte) Choices.number(player, "color", sa, there.contains((int) given) ? given : there.get(0), there);
                }
            }
            return (byte) Choices.number(player, "color", sa, given, options);
        }

        /** The life the bot keeps when a card lets it pay any amount. */
        private static final int KEEP = 5;

        /** An X in the cost of something that happens as another thing does ("as it enters, pay any amount of life"). */
        @Override
        public void playSpellAbilityNoStack(final SpellAbility effectSA, final boolean canSetupTargets) {
            if (Choices.on(player, effectSA) && effectSA.getPayCosts() != null
                    && (effectSA.getXManaCostPaid() == null || effectSA.isTrigger())
                    && "Count$xPaid".equals(effectSA.getSVar("X").isEmpty() ? effectSA.getHostCard().getSVar("X") : effectSA.getSVar("X"))) {
                for (forge.game.cost.CostPart part : effectSA.getPayCosts().getCostParts()) {
                    if ("X".equals(part.getAmount()) && part instanceof forge.game.cost.CostPayLife) {
                        // no less life than a player keeps against what the opponent may have in hand (half of it when it
                        // is that low already), and no more paid than the card lets it (Nameless Race)
                        int most = Math.max(0, player.getLife() - Math.min(KEEP, (player.getLife() + 1) / 2));
                        if (effectSA.hasParam("XMax")) {
                            most = Math.min(most, forge.game.ability.AbilityUtils.calculateAmount(effectSA.getHostCard(),
                                    effectSA.getParam("XMax"), effectSA));
                        }
                        final java.util.List<Integer> range = Choices.range(0, most);
                        // (a trigger comes with the number Forge thinks safe: none at 7 life, for Necrodominance)
                        effectSA.setXManaCostPaid(Choices.number(player, "x", effectSA,
                                effectSA.getXManaCostPaid() == null ? 0 : Math.min(most, effectSA.getXManaCostPaid()), range));
                    }
                }
            }
            final Runnable undo = CostPicks.ask(player, effectSA);
            try {
                super.playSpellAbilityNoStack(effectSA, canSetupTargets);
            } finally {
                undo.run();
            }
        }

        /** Whether several cards are being picked one by one, for a question asked about them as a group. */
        private boolean several;

        @Override
        public <T extends forge.game.GameEntity> java.util.List<T> chooseEntitiesForEffect(
                final forge.util.collect.FCollectionView<T> optionList, final int min, final int max,
                final forge.game.player.DelayedReveal delayedReveal, final SpellAbility sa, final String title,
                final Player targetedPlayer, final java.util.Map<String, Object> params) {
            if (max < 3 || optionList.size() < 3 || !Choices.on(player, sa)
                    || !optionList.stream().allMatch(e -> e instanceof forge.game.card.Card)) {
                return super.chooseEntitiesForEffect(optionList, min, max, delayedReveal, sa, title, targetedPlayer, params);
            }
            final java.util.List<T> given;
            several = true;
            try {
                given = super.chooseEntitiesForEffect(optionList, min, max, delayedReveal, sa, title, targetedPlayer, params);
            } finally {
                several = false;
            }
            final forge.game.card.CardCollection from = new forge.game.card.CardCollection();
            optionList.forEach(e -> from.add((forge.game.card.Card) e));
            final forge.game.card.CardCollection was = new forge.game.card.CardCollection();
            given.forEach(e -> was.add((forge.game.card.Card) e));
            final forge.game.card.CardCollectionView picked = group("entities", sa, was, from, min, max);
            if (picked == was) {
                return given;
            }
            final java.util.List<T> out = new java.util.ArrayList<>();
            for (T e : optionList) {
                if (picked.contains(e)) {
                    out.add(e);
                }
            }
            return out;
        }

        /**
         * Rolls stay as they are (Xenosquirrels, Night Shift of the Living Dead): Forge's AI picks one to change, then never
         * pays for the change, and is asked again without end.
         */
        @Override
        public Integer chooseRollToModify(final java.util.List<Integer> rolls) {
            return null;
        }

        /** Butcher Orgg deals its damage as any other creature when it blocks: Forge's AI can divide only an attacker's. */
        @Override
        public boolean confirmStaticApplication(final forge.game.card.Card hostCard, final forge.game.player.PlayerActionConfirmMode mode,
                final String message, final String logic) {
            if (mode == forge.game.player.PlayerActionConfirmMode.AlternativeDamageAssignment && getGame().getCombat() != null
                    && getGame().getCombat().isBlocking(hostCard)) {
                return false;
            }
            return super.confirmStaticApplication(hostCard, mode, message, logic);
        }

        /** The same for an opponent's Butcher Orgg that blocks beside a creature with banding: then the bot divides its damage. */
        @Override
        public java.util.Map<forge.game.card.Card, Integer> assignCombatDamage(final forge.game.card.Card attacker,
                final forge.game.card.CardCollectionView blockers, final forge.game.card.CardCollectionView remaining, final int damageDealt,
                final forge.game.GameEntity defender, final boolean overrideOrder) {
            final boolean blocks = defender != null && getGame().getCombat() != null
                    && getGame().getCombat().getDefenderPlayerByAttacker(attacker) == null;
            return super.assignCombatDamage(attacker, blockers, remaining, damageDealt, blocks ? null : defender, overrideOrder);
        }

        @Override
        public <T extends forge.game.GameEntity> T chooseSingleEntityForEffect(final forge.util.collect.FCollectionView<T> optionList,
                final forge.game.player.DelayedReveal delayedReveal, final SpellAbility sa, final String title, final boolean isOptional,
                final Player targetedPlayer, final java.util.Map<String, Object> params) {
            if (sa == null) {
                // a question of the rules, not of a card (Butcher Orgg's damage as it blocks): Forge's AI has no answer but an error
                if (delayedReveal != null) {
                    reveal(delayedReveal);
                }
                return optionList.isEmpty() ? null : optionList.get(0);
            }
            final T given = super.chooseSingleEntityForEffect(optionList, delayedReveal, sa, title, isOptional, targetedPlayer, params);
            if (several || !Choices.on(player, sa)) {
                return given;
            }
            final java.util.List<T> worth = sources(sa, optionList);
            final String code = Choices.ask(player, "entity", sa, Choices.code(given), true,
                    () -> worth.isEmpty() ? Choices.each(optionList, isOptional) : Choices.each(worth, isOptional));
            if (code.equals("none")) {
                return isOptional ? null : given;
            }
            final T found = Choices.find(optionList, code);
            return found == null ? given : found;
        }

        /** Of the sources of damage to choose from, what attacks or is on the stack: not the lands. Empty for other choices. */
        private <T extends forge.game.GameEntity> java.util.List<T> sources(final SpellAbility sa, final Iterable<T> all) {
            final java.util.List<T> out = new java.util.ArrayList<>();
            if (sa.getApi() == forge.game.ability.ApiType.ChooseSource) {
                for (T e : all) {
                    if (e instanceof forge.game.card.Card c && (c.isInZone(forge.game.zone.ZoneType.Stack)
                            || getGame().getCombat() != null && (getGame().getCombat().isAttacking(c) || getGame().getCombat().isBlocking(c)))) {
                        out.add(e);
                    }
                }
            }
            return out;
        }

        private forge.game.card.CardCollectionView group(final String kind, final SpellAbility sa,
                final forge.game.card.CardCollectionView given, final forge.game.card.CardCollectionView from, final int min, final int max) {
            if (!Choices.on(player, sa) || from.isEmpty()) {
                return given;
            }
            final String was = given == null ? "none" : Choices.code(given);
            final String code = Choices.ask(player, kind, sa, was, true, () -> Choices.groups(from, min, max, player));
            if (code.equals(was)) {
                return given;
            }
            final forge.game.card.CardCollection cards = Choices.cards(from, code, min, max);
            return cards == null ? given : cards;
        }

        @Override
        public forge.game.card.CardCollectionView chooseCardsForEffect(final forge.game.card.CardCollectionView sourceList, final SpellAbility sa,
                final String title, final int min, final int max, final boolean isOptional, final java.util.Map<String, Object> params) {
            if (sa != null && sa.getApi() == forge.game.ability.ApiType.MultiplePiles && FreedCards.careful(sa.getHostCard())) {
                return Foe.pile(player, sa, sourceList);
            }
            return group("cards", sa, super.chooseCardsForEffect(sourceList, sa, title, min, max, isOptional, params), sourceList,
                    isOptional ? 0 : min, max);
        }

        @Override
        public forge.game.card.CardCollectionView choosePermanentsToSacrifice(final SpellAbility sa, final int min, final int max,
                final forge.game.card.CardCollectionView validTargets, final String message) {
            final forge.game.card.Card c = Toll.asked(player, sa) ? Toll.pays(player, sa) : null;
            if (c != null && validTargets.contains(c)) {
                return new forge.game.card.CardCollection(c);
            }
            return group("sacrifice", sa, super.choosePermanentsToSacrifice(sa, min, max, validTargets, message), validTargets, min, max);
        }

        @Override
        public forge.game.card.CardCollectionView choosePermanentsToDestroy(final SpellAbility sa, final int min, final int max,
                final forge.game.card.CardCollectionView validTargets, final String message) {
            return group("destroy", sa, super.choosePermanentsToDestroy(sa, min, max, validTargets, message), validTargets, min, max);
        }

        @Override
        public forge.game.card.CardCollection chooseCardsToDiscardFrom(final Player p, final SpellAbility sa,
                final forge.game.card.CardCollection validCards, final int min, final int max, final forge.game.player.DelayedReveal reveal) {
            return new forge.game.card.CardCollection(
                    group("discard", sa, super.chooseCardsToDiscardFrom(p, sa, validCards, min, max, reveal), validCards, min, max));
        }

        @Override
        public forge.game.card.Card chooseSingleCardForZoneChange(final forge.game.zone.ZoneType destination,
                final java.util.List<forge.game.zone.ZoneType> origin, final SpellAbility sa, final forge.game.card.CardCollection fetchList,
                final forge.game.player.DelayedReveal delayedReveal, final String selectPrompt, final boolean isOptional, final Player decider) {
            forge.game.card.Card given = super.chooseSingleCardForZoneChange(destination, origin, sa, fetchList, delayedReveal,
                    selectPrompt, isOptional, decider);
            if (!Choices.on(player, sa)) {
                return fetched(given, origin, sa, fetchList, decider);
            }
            if (given != null && given.isLand() && given.getOwner().isOpponentOf(player) && origin.contains(forge.game.zone.ZoneType.Library)
                    && (destination == forge.game.zone.ZoneType.Exile || destination == forge.game.zone.ZoneType.Graveyard)) {
                // out of the opponent's library Forge took lands: the bot takes the best card there (Jester's Cap)
                for (forge.game.card.Card c : fetchList) {
                    given = Choices.worth(c) > Choices.worth(given) ? c : given;
                }
            } else if (given != null && LongLook.costsOwner(sa, given, destination, origin)) {
                // for the opponent's hand (Head Games), or out of the bot's own library for good (Foresight): the card
                // its owner has least use for, where Forge took the best one
                for (forge.game.card.Card c : fetchList) {
                    given = LongLook.use(c, player) < LongLook.use(given, player) ? c : given;
                }
                if (given.getOwner() == player || given.isLand() && given.getOwner().getLandsInPlay().size() >= 4) {
                    return given; // nothing to try: what another card does better in a copy is the luck of its deal
                }
            }
            final String code = Choices.ask(player, "zone", sa, Choices.code(given), true, () -> Choices.each(fetchList, isOptional));
            if (code.equals("none")) {
                return isOptional ? null : given;
            }
            final forge.game.card.Card found = Choices.find(fetchList, code);
            return found == null ? given : found;
        }

        @Override
        public SpellAbility chooseSingleSpellForEffect(final java.util.List<SpellAbility> spells, final SpellAbility sa, final String title,
                final java.util.Map<String, Object> params) {
            final SpellAbility given = super.chooseSingleSpellForEffect(spells, sa, title, params);
            if (!Choices.on(player, sa)) {
                return given;
            }
            final int seen = AsItGoes.top(player, sa, spells);
            if (seen >= 0) {
                return spells.get(seen);
            }
            final boolean words = WordLogic.kinds(sa) && spells.stream().anyMatch(WordLogic::fits);
            final java.util.List<Integer> options = new java.util.ArrayList<>();
            for (int i = 0; i < Math.min(spells.size(), 10); i++) {
                if (!words || WordLogic.fits(spells.get(i))) {
                    options.add(i);
                }
            }
            final int was = spells.indexOf(given);
            final int n = Choices.number(player, "spell", sa, words && !options.contains(was) ? options.get(0) : was, options);
            return n < 0 || n >= spells.size() ? given : spells.get(n);
        }

        @Override
        public forge.game.card.CardCollectionView orderMoveToZoneList(final forge.game.card.CardCollectionView cards,
                final forge.game.zone.ZoneType destinationZone, final SpellAbility source) {
            final forge.game.card.CardCollectionView given = super.orderMoveToZoneList(cards, destinationZone, source);
            if (destinationZone != forge.game.zone.ZoneType.Library || cards.size() < 2 || !Choices.on(player, source)) {
                return given;
            }
            if (source.getApi() == forge.game.ability.ApiType.RearrangeTopOfLibrary && cards.getFirst().getOwner() == player) {
                // by the cards it sees; they go on top one by one, the first to draw last (Spy Network)
                final java.util.List<forge.game.card.Card> best = new java.util.ArrayList<>(TopCards.order(cards, player));
                java.util.Collections.reverse(best);
                return new forge.game.card.CardCollection(best);
            }
            final String how = Choices.ask(player, "order", source, "given", true, () -> Choices.ORDERS);
            return how.equals("given") ? given : Choices.order(cards, how);
        }

        @Override
        public forge.game.card.CounterType chooseCounterType(final java.util.List<forge.game.card.CounterType> options, final SpellAbility sa,
                final String prompt, final java.util.Map<String, Object> params) {
            final forge.game.card.CounterType given = super.chooseCounterType(options, sa, prompt, params);
            final int n = Choices.number(player, "counter", sa, options.indexOf(given), Choices.range(0, options.size() - 1));
            return n < 0 || n >= options.size() ? given : options.get(n);
        }

        @Override
        public Object vote(final SpellAbility sa, final String prompt, final java.util.List<Object> options,
                final com.google.common.collect.ListMultimap<Object, Player> votes, final Player forPlayer, final boolean optional) {
            final Object given = super.vote(sa, prompt, options, votes, forPlayer, optional);
            // Forge's vote may be random: another one in each deal, and in the game. What a tie gives comes about whatever
            // the opponent votes (Bite of the Black Rose)
            int usual = options.indexOf(given);
            if (Choices.on(player, sa)) {
                usual = Math.max(0, java.util.List.of(sa.getParamOrDefault("Choices", "").split(",")).indexOf(sa.getParamOrDefault("VoteTiedAbility", "")));
            }
            final int n = Choices.number(player, "vote", sa, usual,
                    Choices.range(0, Math.min(options.size(), 8) - 1));
            return n < 0 || n >= options.size() ? given : options.get(n);
        }

        @Override
        public String chooseKeywordForPump(final java.util.List<String> options, final SpellAbility sa, final String prompt,
                final forge.game.card.Card tgtCard) {
            final String given = super.chooseKeywordForPump(options, sa, prompt, tgtCard);
            return Choices.on(player, sa) ? Choices.ask(player, "keyword", sa, given, true, () -> options) : given;
        }

        /** The targets of a careful card's trigger: Forge's, or the ones the look ahead did better with. */
        private boolean aim(final SpellAbility sa) {
            final SpellAbility real = sa instanceof forge.game.trigger.WrappedAbility w ? w.getWrappedAbility() : sa;
            boolean ok = getAi().doTrigger(sa, true);
            final java.util.List<Aim.Targets> all = new java.util.ArrayList<>();
            final Aim.Targets now = Aim.now(real);
            final String was = ok ? Aim.code(now) : "failed";
            final String code = Choices.ask(player, "aim", sa, was, true, () -> {
                all.addAll(Aim.all(real, player, 14));
                return all.stream().map(Aim::code).toList();
            });
            if (all.isEmpty() && !code.equals(was)) {
                all.addAll(Aim.all(real, player, 14));
            }
            if (code.equals(was)) {
                return ok && Aim.set(real, now) || ok;
            }
            for (Aim.Targets t : all) {
                if (Aim.code(t).equals(code)) {
                    return Aim.set(real, t);
                }
            }
            return ok && Aim.set(real, now) || ok;
        }

        /** Forge's blocks; in the real game an error of its own costs the bot blocks, not everybody the game. */
        private void forgesBlocks(final Player defender, final forge.game.combat.Combat combat) {
            if (getGame().isSimulationCopy()) {
                super.declareBlockers(defender, combat);
                return;
            }
            try {
                super.declareBlockers(defender, combat);
            } catch (RuntimeException | StackOverflowError ex) {
                System.out.println("[planes] The bot's blocks failed; the ones it had made stand: " + ex);
                ex.printStackTrace();
                if (getGame().isGameOver()) {
                    return;
                }
                try {
                    // as Forge does when its time runs out: what must block does, and no block is left that isn't legal
                    new forge.ai.AiBlockController(defender, defender != player).completeRequiredBlocks(combat);
                } catch (RuntimeException | StackOverflowError again) {
                    for (forge.game.card.Card c : new java.util.ArrayList<>(combat.getAllBlockers())) {
                        if (c.getController() == defender) {
                            combat.undoBlockingAssignment(c);
                        }
                    }
                }
            }
        }

        @Override
        public void declareBlockers(final Player defender, final forge.game.combat.Combat combat) {
            final java.util.List<forge.game.card.Card> out = new java.util.ArrayList<>();
            final java.util.Set<Integer> ids = LongLook.staying(getGame());
            for (forge.game.card.Card c : ids.isEmpty() ? java.util.List.<forge.game.card.Card>of() : player.getCreaturesInPlay()) {
                if (ids.contains(c.getId()) && !c.isTapped()) {
                    out.add(c);
                }
            }
            // as if they were tapped, so that others block in their place
            out.forEach(c -> c.setTapped(true));
            try {
                forgesBlocks(defender, combat);
                Bands.block(player, combat);
                if (!getGame().isSimulationCopy()) {
                    sense(PlaySense.TEAM_BLOCK, combat, () -> BlockSense.teamBlock(defender, combat));
                    // (not a block a card was played for this turn)
                    final boolean played = CarefulPlay.played(player) && Choices.after(player);
                    sense(PlaySense.LATE_CHUMP, combat, () -> BlockSense.lateChump(defender, combat, c -> played && Choices.concerns(player, c)));
                    sense(PlaySense.LAST_STAND, combat, () -> CombatSense.lastStand(defender, combat));
                }
            } finally {
                out.forEach(c -> c.setTapped(false));
            }
            if (!out.isEmpty() && !getGame().isSimulationCopy()) {
                // that was decided at the first attack: at a second one this turn, or after a pump, it may be them or the game
                sense(PlaySense.LAST_STAND, combat, () -> CombatSense.lastStand(defender, combat));
            }
        }

        // which creatures attack: a careful one (Flesh Reaver, Rotting Giant) only when that is worth its price ---------

        @Override
        public void declareAttackers(final Player attacker, final forge.game.combat.Combat combat) {
            if (getGame().isSimulationCopy()) {
                forgesAttack(attacker, combat);
                if (LongLook.looking(getGame()) && attacker == player) {
                    attackInLook(combat);
                }
                return;
            }
            repairMarkers();
            sent.clear();
            try {
                realAttack(attacker, combat);
            } catch (RuntimeException | StackOverflowError ex) {
                System.out.println("[planes] The bot's attack failed; it attacks with what it had chosen, or what it must: " + ex);
                ex.printStackTrace();
                if (getGame().isGameOver()) {
                    return;
                }
                // Forge checks last what it can pay for (Propaganda), and did not come to it
                for (forge.game.card.Card c : new java.util.ArrayList<>(combat.getAttackers())) {
                    if (c.getController() == attacker && forge.game.combat.CombatUtil.getAttackCost(getGame(), c, combat.getDefenderByAttacker(c)) != null) {
                        combat.removeFromCombat(c);
                    }
                }
                if (!forge.game.combat.CombatUtil.validateAttackers(combat)) {
                    // (as Forge does it: only this player's part of a team's attack)
                    for (forge.game.card.Card c : new java.util.ArrayList<>(combat.getAttackers())) {
                        if (c.getController() == attacker) {
                            combat.removeFromCombat(c);
                        }
                    }
                    combat.getAttackConstraints().getLegalAttackers().getLeft().forEach((c, at) -> {
                        if (c.getController() == attacker) {
                            combat.addAttacker(c, at);
                        }
                    });
                }
            }
        }

        private void realAttack(final Player attacker, final forge.game.combat.Combat combat) {
            boolean decided = false; // by a look ahead
            try (GhostMemory aside = putGhostsAside()) {
                forgesAttack(attacker, combat);
                if (CarefulPlay.ON && attacker == player) {
                    // (the attack in a plan may be nothing but what Forge did in the copy: there was no time for others)
                    final boolean plan = FollowUp.attack(player, combat);
                    final boolean chosen = plan && Choices.fought(player);
                    decided = chosen || weigh(combat);
                    // (a creature cast this turn is not in the plan, which was made before it could attack)
                    final int turn = getGame().getPhaseHandler().getTurn();
                    for (forge.game.card.Card c : combat.getAttackers()) {
                        if (CarefulPlay.played(player) && Choices.after(player)
                                && (chosen || (plan || c.getTurnInZone() == turn) && Choices.touched(player, c))) {
                            sent.add(c.getId());
                        }
                    }
                }
            }
            if (!decided) {
                sense(PlaySense.HOLD_BACK, combat, () -> CombatSense.holdBack(attacker, combat));
            }
            finishKill(attacker, combat);
        }

        private void attackInLook(final forge.game.combat.Combat combat) {
            final java.util.Map<forge.game.card.Card, forge.game.GameEntity> all = new java.util.LinkedHashMap<>();
            for (forge.game.card.Card c : combat.getAttackers()) {
                all.put(c, combat.getDefenderByAttacker(c));
            }
            for (forge.game.card.Card c : all.keySet()) {
                if (LongLook.home(c)) {
                    combat.removeFromCombat(c);
                }
            }
            FollowUp.attack(player, combat);
            if (!combat.getAttackers().isEmpty() && LongLook.leavesBehind(player, combat)) {
                combat.clearAttackers();
            }
            if (!forge.game.combat.CombatUtil.validateAttackers(combat)) {
                // one that must attack (Primordial Ooze) can't stay home: Forge would ask again for ever
                combat.clearAttackers();
                all.forEach(combat::addAttacker);
            }
        }

        /** Looks ahead at an attack in which a careful card has a say; true if that decided about the attack. */
        private boolean weigh(final forge.game.combat.Combat combat) {
            if (combat.getAttackers().isEmpty()) {
                return false;
            }
            final java.util.Map<forge.game.card.Card, forge.game.GameEntity> picked = new java.util.LinkedHashMap<>();
            for (forge.game.card.Card c : combat.getAttackers()) {
                picked.put(c, combat.getDefenderByAttacker(c));
            }
            boolean decided = false;
            try {
                final java.util.Map<forge.game.card.Card, forge.game.GameEntity> kept =
                        LongLook.weighs(player, picked) ? LongLook.attack(player, picked) : null;
                if (kept == null) {
                    return false;
                }
                if (kept.keySet().equals(picked.keySet())) {
                    return true;
                }
                for (forge.game.card.Card c : picked.keySet()) {
                    if (!kept.containsKey(c)) {
                        combat.removeFromCombat(c);
                    }
                }
                kept.forEach((c, at) -> {
                    if (!picked.containsKey(c)) {
                        combat.addAttacker(c, at);
                    }
                });
                decided = forge.game.combat.CombatUtil.validateAttackers(combat);
            } catch (RuntimeException ex) {
                System.err.println("[planes] look ahead at the attack failed: " + ex);
            }
            if (!decided) { // the attack stays as it was
                combat.clearAttackers();
                picked.forEach(combat::addAttacker);
            }
            return decided;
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
            final forge.card.ColorSet given = colors(message, sa, min, max, options);
            if (!Choices.on(player, sa) || min > 1 || max < 1) {
                return given;
            }
            // each color alone, and all of them where the card allows it (Prismatic Lace)
            final java.util.Map<String, forge.card.ColorSet> sets = new java.util.LinkedHashMap<>();
            for (final byte c : forge.card.MagicColor.WUBRG) {
                if (options.hasAnyColor(c)) {
                    sets.put(forge.card.MagicColor.toLongString(c), forge.card.ColorSet.fromMask(c));
                }
            }
            if (max >= options.countColors() && options.countColors() > 1) {
                sets.put("all", options);
            }
            final String was = sets.entrySet().stream().filter(e -> e.getValue().getColor() == given.getColor())
                    .map(java.util.Map.Entry::getKey).findFirst().orElse("given");
            return sets.getOrDefault(Choices.ask(player, "colors", sa, was, true, () -> new java.util.ArrayList<>(sets.keySet())), given);
        }

        private forge.card.ColorSet colors(final String message, final SpellAbility sa, final int min, final int max,
                                           final forge.card.ColorSet options) {
            if (Foe.spares(sa) && FreedCards.careful(sa.getHostCard())) {
                final forge.card.ColorSet own = Foe.spared(player);
                if (own != null) {
                    return own;
                }
            }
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
            String given = null;
            try {
                given = TypeLogic.chooseType(player, sa, validTypes);
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            if (given == null) {
                given = super.chooseSomeType(kindOfType, sa, validTypes, isOptional);
            }
            if (!Choices.on(player, sa)) {
                return given;
            }
            if (sa.getApi() == forge.game.ability.ApiType.ChangeText && validTypes.size() == 5) {
                final String text = TypeLogic.text(sa);
                final java.util.List<String> there = validTypes.stream().filter(t -> text.contains(t)).toList();
                if (!there.isEmpty()) {
                    return Choices.ask(player, "type", sa, there.contains(given) ? given : there.get(0), true, () -> there);
                }
            }
            final String was = given == null ? "none" : given;
            final String type = Choices.ask(player, "type", sa, was, true, () -> TypeLogic.some(player, validTypes));
            return type.equals(was) || !validTypes.contains(type) ? given : type;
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
            final java.util.List<forge.game.spellability.AbilitySub> given = super.chooseModeForAbility(sa, possible, min, num, allowRepeat);
            if (!sa.isTrigger() || !Choices.on(player, sa) || num != 1) {
                return given;
            }
            final java.util.List<Integer> options = new java.util.ArrayList<>();
            for (int i = 0; i < possible.size(); i++) {
                options.add(i);
            }
            final int was = given == null || given.isEmpty() ? -1 : possible.indexOf(given.get(0));
            final int n = Choices.number(player, "mode", sa, was, options);
            if (n == was || n < 0) {
                return given;
            }
            final forge.game.spellability.AbilitySub mode = possible.get(n);
            mode.setActivatingPlayer(player);
            return !mode.usesTargeting() || getAi().doTrigger(mode, true) ? new java.util.ArrayList<>(java.util.List.of(mode)) : given;
        }

        @Override
        public int chooseNumber(final SpellAbility sa, final String title, final int min, final int max) {
            try {
                final Integer n = NameCardLogic.chooseNumber(sa);
                if (n != null && n >= min && n <= max) {
                    return number(sa, n, min, max);
                }
            } catch (RuntimeException ex) {
                // fall back to Forge's choice
            }
            return number(sa, super.chooseNumber(sa, title, min, max), min, max);
        }
    }
}
