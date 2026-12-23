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

        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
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

        @Override
        public java.util.List<SpellAbility> chooseSpellAbilityToPlay() {
            final boolean real = CarefulPlay.ON && !getGame().isSimulationCopy();
            final boolean mainPhase = getGame().getStack().isEmpty() && getGame().getPhaseHandler().isPlayerTurn(getPlayer())
                    && getGame().getPhaseHandler().getPhase().isMain();
            if (real) {
                planTurn();
            }
            if (real && !mainPhase) {
                final SpellAbility next = FollowUp.next(getPlayer());
                if (next != null) {
                    return java.util.List.of(next);
                }
            }
            // in its own main phase the bot thinks of its careful cards first: the look ahead weighs them against what
            // its other cards would do with the mana
            if (real && mainPhase) {
                final SpellAbility use = LongLook.planned(getPlayer());
                final SpellAbility next = use != null ? use : FollowUp.next(getPlayer());
                if (next != null) {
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
            for (int i = 0; i < 8 && chosen != null && chosen.size() == 1 && unwise(look, chosen.get(0)); i++) {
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
            // nothing from the heuristics: a combat instant only a simulation can judge (SimFallback)
            final SpellAbility sim = SimFallback.choose(getPlayer());
            if (sim == null && real && !mainPhase) {
                final java.util.List<SpellAbility> last = careful();
                if (last != null) {
                    return last;
                }
            }
            if (sim != null) {
                forgetFailedCast(sim);
            }
            return sim == null ? chosen : java.util.List.of(sim);
        }

        /** What Forge's own logic would play, its land for the turn too unless that one waits. */
        private java.util.List<SpellAbility> forgesChoice() {
            if (!HeldLand.holds(player)) {
                return super.chooseSpellAbilityToPlay();
            }
            // as if the land for the turn had been played
            final int played = player.getLandsPlayedThisTurn();
            player.setLandsPlayedThisTurn(played + 100);
            try {
                return super.chooseSpellAbilityToPlay();
            } finally {
                player.setLandsPlayedThisTurn(played);
            }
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
            final boolean main = mine && ph.getPhase() == forge.game.phase.PhaseType.MAIN1 && getGame().getStack().isEmpty();
            final String step = ph.getTurn() + "/" + ph.getPhase();
            if (!upkeep && !main || planned.equals(step)) {
                return;
            }
            for (forge.game.card.Card c : getPlayer().getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
                if (!FreedCards.careful(c) || !mine && !waiting(c)) {
                    continue;
                }
                boolean asks = false;
                for (forge.game.trigger.Trigger t : c.getTriggers()) {
                    asks |= upkeep == (t.getMode() == forge.game.trigger.TriggerType.Phase);
                }
                if (upkeep ? asks || LongLook.deep(c) : asks) {
                    planned = step;
                    LongLook.planTurn(getPlayer(), c, upkeep);
                    return;
                }
            }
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

        /** A play with a careful card that leaves the bot no better off after its next turn. */
        private boolean unwise(final LongLook look, final SpellAbility sa) {
            if (!LongLook.ON || sa.getHostCard() == null || sa.isManaAbility() || sa.usesTargeting() && !sa.isTargetNumberValid()) {
                return false;
            }
            if (!FreedCards.careful(sa.getHostCard())) {
                // a spell a careful card gave the bot to cast is part of that play: not one that takes the mana from a
                // better one which will be gone (Three Wishes: Divination with the Air Elemental beside it)
                return !getGame().isSimulationCopy() && CarefulPlay.played(player) && FollowUp.given(sa)
                        && look.gain(sa, LongLook.DEALS, java.util.Map.of()) < 0;
            }
            // in a copy played out for another decision there is no looking ahead: careful cards stay in hand
            return getGame().isSimulationCopy() || CarefulPlay.waits(sa.getHostCard()) || !look.worth(sa);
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
            // the bot ends the turn (Obeka) because it wants to: Forge's own answer was always no
            final boolean ends = sa != null && sa.getApi() == forge.game.ability.ApiType.EndTurn && sa.getActivatingPlayer() == player
                    && Choices.on(player, sa);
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
            return Choices.yes(player, "binary", sa, given);
        }

        @Override
        public boolean chooseBinary(final SpellAbility sa, final String question, final BinaryChoiceType kind,
                                    final java.util.Map<String, Object> params) {
            return Choices.yes(player, "binary", sa, super.chooseBinary(sa, question, kind, params));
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
            if (Choices.on(player, effectSA) && effectSA.getPayCosts() != null && effectSA.getXManaCostPaid() == null
                    && "Count$xPaid".equals(effectSA.getSVar("X").isEmpty() ? effectSA.getHostCard().getSVar("X") : effectSA.getSVar("X"))) {
                for (forge.game.cost.CostPart part : effectSA.getPayCosts().getCostParts()) {
                    if ("X".equals(part.getAmount()) && part instanceof forge.game.cost.CostPayLife) {
                        // no less life than a player keeps against what the opponent may have in hand, and no more
                        // paid than the card lets it (Nameless Race)
                        int most = Math.max(0, player.getLife() - KEEP);
                        if (effectSA.hasParam("XMax")) {
                            most = Math.min(most, forge.game.ability.AbilityUtils.calculateAmount(effectSA.getHostCard(),
                                    effectSA.getParam("XMax"), effectSA));
                        }
                        final java.util.List<Integer> range = Choices.range(0, most);
                        effectSA.setXManaCostPaid(Choices.number(player, "x", effectSA, 0, range));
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

        @Override
        public <T extends forge.game.GameEntity> T chooseSingleEntityForEffect(final forge.util.collect.FCollectionView<T> optionList,
                final forge.game.player.DelayedReveal delayedReveal, final SpellAbility sa, final String title, final boolean isOptional,
                final Player targetedPlayer, final java.util.Map<String, Object> params) {
            final T given = super.chooseSingleEntityForEffect(optionList, delayedReveal, sa, title, isOptional, targetedPlayer, params);
            if (several || !Choices.on(player, sa)) {
                return given;
            }
            final String code = Choices.ask(player, "entity", sa, Choices.code(given), true, () -> Choices.each(optionList, isOptional));
            if (code.equals("none")) {
                return isOptional ? null : given;
            }
            final T found = Choices.find(optionList, code);
            return found == null ? given : found;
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
            return group("cards", sa, super.chooseCardsForEffect(sourceList, sa, title, min, max, isOptional, params), sourceList,
                    isOptional ? 0 : min, max);
        }

        @Override
        public forge.game.card.CardCollectionView choosePermanentsToSacrifice(final SpellAbility sa, final int min, final int max,
                final forge.game.card.CardCollectionView validTargets, final String message) {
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
                return given;
            }
            if (given != null && given.isLand() && given.getOwner().isOpponentOf(player) && origin.contains(forge.game.zone.ZoneType.Library)
                    && (destination == forge.game.zone.ZoneType.Exile || destination == forge.game.zone.ZoneType.Graveyard)) {
                // out of the opponent's library Forge took lands: the bot takes the best card there (Jester's Cap)
                for (forge.game.card.Card c : fetchList) {
                    given = Choices.worth(c) > Choices.worth(given) ? c : given;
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

        // which creatures attack: a careful one (Flesh Reaver, Rotting Giant) only when that is worth its price ---------

        @Override
        public void declareAttackers(final Player attacker, final forge.game.combat.Combat combat) {
            super.declareAttackers(attacker, combat);
            if (LongLook.looking(getGame()) && attacker == player) {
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
                if (!forge.game.combat.CombatUtil.validateAttackers(combat)) {
                    // one that must attack (Primordial Ooze) can't stay home: Forge would ask again for ever
                    combat.clearAttackers();
                    all.forEach(combat::addAttacker);
                }
                return;
            }
            if (CarefulPlay.ON && !getGame().isSimulationCopy() && attacker == player && FollowUp.attack(player, combat)) {
                return;
            }
            if (!CarefulPlay.ON || getGame().isSimulationCopy() || attacker != player || combat.getAttackers().isEmpty()) {
                return;
            }
            try {
                final java.util.Map<forge.game.card.Card, forge.game.GameEntity> picked = new java.util.LinkedHashMap<>();
                for (forge.game.card.Card c : combat.getAttackers()) {
                    picked.put(c, combat.getDefenderByAttacker(c));
                }
                final java.util.Map<forge.game.card.Card, forge.game.GameEntity> kept = LongLook.attack(player, picked);
                if (kept.size() == picked.size()) {
                    return;
                }
                for (forge.game.card.Card c : picked.keySet()) {
                    if (!kept.containsKey(c)) {
                        combat.removeFromCombat(c);
                    }
                }
                if (!forge.game.combat.CombatUtil.validateAttackers(combat)) {
                    combat.clearAttackers();
                    picked.forEach(combat::addAttacker);
                }
            } catch (RuntimeException ex) {
                // the attack stays as it was
            }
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
