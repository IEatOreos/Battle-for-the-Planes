package planes.server;

import forge.ai.AiProps;
import forge.ai.ComputerUtilAbility;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilMana;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseHandler;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.regex.Pattern;

/**
 * The AI personalities: three play styles with a character of their own, offered beside aggressive, balanced and
 * defensive. Like those, a personality is style, not skill: it changes what the AI likes to do, never how well it
 * thinks (lookahead, planning and slips stay the skill level's), and it never cheats (no hidden cards, no extra
 * resources). A personality is two things:
 * <ul>
 *   <li><b>Settings</b>: a Forge AI profile of its own (see {@link #overlay}), laid over a Forge profile file, the way
 *       the plain styles are.</li>
 *   <li><b>Habits</b>: a few decisions Forge's settings can't express, made by the AI's controller
 *       ({@link AiSkill.SkilledController}) through a {@link Mind}.</li>
 * </ul>
 *
 * <p>The three:
 * <ul>
 *   <li><b>Gambler</b>: risky attacks into trades and open mana; now and then it throws in every creature it held
 *       back; it keeps riskier hands; and it plays its coin-flip and dice cards whenever it can, not only when Forge
 *       thinks the odds are right. It loses more often than a Balanced AI by design.</li>
 *   <li><b>Control Mage</b>: counters more spells; casts its instant removal and card draw on your turn (after you
 *       declare attackers, at your end step, or in response) instead of its own; and won't tap out below the cost of
 *       its cheapest counterspell or removal, though never two of its turns in a row, so it still develops.</li>
 *   <li><b>Hoarder</b>: plays its creatures and tokens, blocks, and keeps its creatures home until one big swing:
 *       an attack that is lethal, or one with at least two more attackers than you have blockers that gets a third
 *       of your life through, and only if your crack-back can't kill it. Then it sends everything. Until then only
 *       creatures you have nothing to block with may attack (they risk nothing). It grows impatient: from its ninth
 *       turn one more attacker than you have blockers, getting a sixth of your life through, is enough, and when it
 *       has no swing it attacks the way Forge would.</li>
 * </ul>
 */
final class AiPersonality {
    static final String GAMBLER = "gambler", CONTROL_MAGE = "control-mage", HOARDER = "hoarder";
    /** The personalities, in the order the AI Opponent page shows them. */
    static final String[] IDS = {GAMBLER, CONTROL_MAGE, HOARDER};

    /** Percent chance, per combat, that the Gambler sends in the creatures Forge kept home. */
    static final int GAMBLER_ALL_IN_PERCENT = 35;
    /** The Control Mage holds mana up for an answer unless its life is at this or lower. */
    static final int CONTROL_DESPERATE_LIFE = 8;
    /** The Hoarder's own turn from which it attacks the way Forge would. */
    static final int HOARDER_PATIENCE_TURNS = 9;
    /** A Hoarder's swing needs this many more attackers than the defender has blockers (or to be lethal)... */
    static final int HOARDER_SWING_MARGIN = 2;
    /** ... and to get this share of the defender's life through (a third), and at least this much damage. */
    static final int HOARDER_SWING_LIFE_DIVISOR = 3, HOARDER_SWING_MIN_DAMAGE = 6;

    private AiPersonality() { }

    static boolean is(String style) {
        if (style == null) {
            return false;
        }
        for (String id : IDS) {
            if (id.equals(style)) {
                return true;
            }
        }
        return false;
    }

    /** A personality by any of its spellings ("Control Mage", "controlmage", "gambler"), or null. */
    static String find(String s) {
        if (s == null) {
            return null;
        }
        String t = s.trim().toLowerCase(Locale.ROOT).replace(' ', '-').replace('_', '-');
        return switch (t) {
            case "gambler" -> GAMBLER;
            case "control-mage", "controlmage", "mage" -> CONTROL_MAGE;
            case "hoarder" -> HOARDER;
            default -> null;
        };
    }

    static String label(String id) {
        return switch (id) {
            case GAMBLER -> "Gambler";
            case CONTROL_MAGE -> "Control Mage";
            case HOARDER -> "Hoarder";
            default -> id;
        };
    }

    static String blurb(String id) {
        return switch (id) {
            case GAMBLER -> "Takes risky attacks, sometimes throws in everything, and loves coin flips and dice.";
            case CONTROL_MAGE -> "Holds counterspells and removal for your turn and keeps mana open instead of tapping out.";
            case HOARDER -> "Builds up a big board and waits, then swings with everything when the attack is big enough.";
            default -> "";
        };
    }

    /**
     * The Forge profile file a personality's settings are laid over. The Hoarder starts from Forge's Default, not
     * Cautious: its own habit keeps creatures home, and on top of Cautious it hardly attacked at all on Easy.
     */
    static String base(String id) {
        return switch (id) {
            case GAMBLER -> "Reckless";
            case CONTROL_MAGE -> "Cautious";
            default -> "Default";
        };
    }

    // ------------------------------------------------------------------ settings

    /**
     * Lays a personality's settings over a profile already made from its base file and the skill's settings. The
     * lookahead's style knobs (how much it values holding mana and how much risk it takes) are set too; its size,
     * time budget and on/off switch stay the skill level's.
     */
    static void overlay(String id, Map<AiProps, String> made) {
        switch (id) {
            case GAMBLER -> {
                put(made, AiProps.PLAY_AGGRO, true);
                put(made, AiProps.CHANCE_TO_ATTACK_INTO_TRADE, 100);
                put(made, AiProps.ATTACK_INTO_TRADE_WHEN_TAPPED_OUT, true);
                put(made, AiProps.CHANCE_TO_ATKTRADE_WHEN_OPP_HAS_MANA, 100);
                put(made, AiProps.RANDOMLY_ATKTRADE_ONLY_ON_LOWER_LIFE_PRESSURE, false);
                put(made, AiProps.TRY_TO_AVOID_ATTACKING_INTO_CERTAIN_BLOCK, false);
                put(made, AiProps.USE_BERSERK_AGGRESSIVELY, true);
                put(made, AiProps.TRY_TO_HOLD_COMBAT_TRICKS_UNTIL_BLOCK, false);
                // doesn't wait to make an X burn spell bigger, and keeps hands a careful player would send back
                put(made, AiProps.HOLD_X_DAMAGE_SPELLS_FOR_MORE_DAMAGE_CHANCE, 25);
                put(made, AiProps.CHANCE_TO_CHAIN_TWO_DAMAGE_SPELLS, 100);
                put(made, AiProps.MULLIGAN_THRESHOLD, 3);
                // rolls the planar die whenever it may (Planechase)
                put(made, AiProps.DEFAULT_MIN_TURN_TO_ROLL_PLANAR_DIE, 1);
                put(made, AiProps.DEFAULT_PLANAR_DIE_ROLL_CHANCE, 100);
                put(made, AiProps.PLANAR_DIE_ROLL_HESITATION_CHANCE, 0);
                // lookahead: little weight on risk or on keeping mana up
                put(made, AiProps.FLAT_MC_RISK_WEIGHT, 30);
                put(made, AiProps.FLAT_MC_HOLD_MANA_WEIGHT, 30);
                put(made, AiProps.FLAT_MC_CONSIDER_HOLDING, false);
            }
            case CONTROL_MAGE -> {
                // counters nearly everything worth a card
                put(made, AiProps.MIN_SPELL_CMC_TO_COUNTER, 0);
                put(made, AiProps.CHANCE_TO_COUNTER_CMC_1, 70);
                put(made, AiProps.CHANCE_TO_COUNTER_CMC_2, 100);
                put(made, AiProps.CHANCE_TO_COUNTER_CMC_3, 100);
                put(made, AiProps.ALWAYS_COUNTER_OTHER_COUNTERSPELLS, true);
                put(made, AiProps.ALWAYS_COUNTER_DAMAGE_SPELLS, true);
                put(made, AiProps.ALWAYS_COUNTER_REMOVAL_SPELLS, true);
                put(made, AiProps.ALWAYS_COUNTER_AURAS, true);
                // flash creatures at the end of your turn or as surprise blockers, not in its own first main phase
                put(made, AiProps.FLASH_ENABLE_ADVANCED_LOGIC, true);
                put(made, AiProps.FLASH_CHANCE_TO_OBEY_AMBUSHAI, 100);
                put(made, AiProps.FLASH_CHANCE_TO_CAST_AS_VALUABLE_BLOCKER, 100);
                put(made, AiProps.FLASH_CHANCE_TO_CAST_FOR_ETB_BEFORE_MAIN1, 0);
                put(made, AiProps.FLASH_CHANCE_TO_RESPOND_TO_STACK_WITH_ETB, 30);
                put(made, AiProps.TRY_TO_HOLD_COMBAT_TRICKS_UNTIL_BLOCK, true);
                put(made, AiProps.CHANCE_TO_HOLD_COMBAT_TRICKS_UNTIL_BLOCK, 100);
                put(made, AiProps.ACTIVELY_DESTROY_ARTS_AND_NONAURA_ENCHS, true);
                put(made, AiProps.PLAY_AGGRO, false);
                put(made, AiProps.CHANCE_TO_ATTACK_INTO_TRADE, 0);
                // lookahead: values open mana highly and takes few risks
                put(made, AiProps.FLAT_MC_CONSIDER_HOLDING, true);
                put(made, AiProps.FLAT_MC_CATEGORY_HOLD, true);
                put(made, AiProps.FLAT_MC_HOLD_MANA_WEIGHT, 220);
                put(made, AiProps.FLAT_MC_RISK_WEIGHT, 140);
            }
            case HOARDER -> {
                put(made, AiProps.PLAY_AGGRO, false);
                put(made, AiProps.CHANCE_TO_ATTACK_INTO_TRADE, 0);
                put(made, AiProps.CHANCE_TO_ATKTRADE_WHEN_OPP_HAS_MANA, 0);
                put(made, AiProps.ATTACK_INTO_TRADE_WHEN_TAPPED_OUT, false);
                // keeps its hoard: blocks when the block is good, rarely trades a creature away on a whim
                put(made, AiProps.MIN_CHANCE_TO_RANDOMLY_TRADE_ON_BLOCK, 10);
                put(made, AiProps.MAX_CHANCE_TO_RANDOMLY_TRADE_ON_BLOCK, 30);
                // makes every token it can
                put(made, AiProps.TOKEN_GENERATION_ABILITY_CHANCE, 100);
                put(made, AiProps.TOKEN_GENERATION_ALWAYS_IF_OPP_ATTACKS, true);
                put(made, AiProps.TOKEN_GENERATION_ALWAYS_IF_FROM_PLANESWALKER, true);
                put(made, AiProps.FLAT_MC_RISK_WEIGHT, 120);
            }
            default -> { }
        }
    }

    private static void put(Map<AiProps, String> made, AiProps p, Object v) {
        made.put(p, String.valueOf(v));
    }

    // ------------------------------------------------------------------ habits

    /** What the controller does with the play Forge picked. */
    enum Hold {
        /** Play it. */
        NONE,
        /** Pass priority: the play waits for a later moment this turn (the Control Mage on your turn). */
        PASS,
        /** Not this turn: Forge picks again without it (the Control Mage on its own turn). */
        SKIP
    }

    /** One AI's personality in one game: its habits, and what it remembers between decisions. */
    static final class Mind {
        final String id;
        private final Random rnd = new Random();
        /** The game turn last seen on this AI's own turn, and how many of its own turns it has had. */
        private int lastOwnTurn = -1, ownTurns;
        /** Control Mage: the own turn it last kept mana open on, instead of casting a spell. */
        private int heldManaOnOwnTurn = -10;
        /** Control Mage: cards it already said it was holding this turn (so the log says it once). */
        private final Set<Integer> noted = new HashSet<>();
        private int notedTurn = -1;
        /** Hoarder: it said it had run out of patience. */
        private boolean impatienceNoted;

        Mind(String id) {
            this.id = id;
        }

        boolean gambler() {
            return GAMBLER.equals(id);
        }

        boolean controlMage() {
            return CONTROL_MAGE.equals(id);
        }

        boolean hoarder() {
            return HOARDER.equals(id);
        }

        /** Counts the AI's own turns. */
        private void tick(Game game, Player me) {
            PhaseHandler ph = game.getPhaseHandler();
            if (ph != null && ph.isPlayerTurn(me) && ph.getTurn() != lastOwnTurn) {
                lastOwnTurn = ph.getTurn();
                ownTurns++;
            }
        }

        int ownTurns() {
            return ownTurns;
        }

        private boolean once(Game game, Card c) {
            int turn = game.getPhaseHandler().getTurn();
            if (turn != notedTurn) {
                notedTurn = turn;
                noted.clear();
            }
            return c != null && noted.add(c.getId());
        }

        // -------------------------------------------------------------- spells

        /** Whether the play Forge picked waits (Control Mage). Everything else plays as Forge picked it. */
        Hold hold(Game game, Player me, SpellAbility sa) {
            tick(game, me);
            if (!controlMage() || sa == null || sa.isLandAbility() || sa.isManaAbility() || !sa.isSpell()
                    || sa.getHostCard() == null) {
                return Hold.NONE;
            }
            PhaseHandler ph = game.getPhaseHandler();
            if (ph == null || ph.getPhase() == null) {
                return Hold.NONE;
            }
            Card host = sa.getHostCard();
            boolean answer = isAnswer(sa) && instantSpeed(host);
            if (!ph.isPlayerTurn(me)) {
                // your turn: removal and card draw wait for your attack (or your end step); a response is never held
                if (answer && game.getStack().isEmpty() && !isCounter(sa)
                        && ph.getPhase().isBefore(PhaseType.COMBAT_DECLARE_ATTACKERS)) {
                    if (once(game, host)) {
                        PlanesServer.log(me.getName() + " (Control Mage) waits with " + host.getName() + " until combat or the end of the turn");
                    }
                    return Hold.PASS;
                }
                return Hold.NONE;
            }
            if (!game.getStack().isEmpty() || !ph.getPhase().isMain() || onlyNow(host) || ritual(me)) {
                return Hold.NONE;
            }
            if (answer) {
                // its own turn: instant removal and card draw are for the opponent's turn
                PlanesServer.log(me.getName() + " (Control Mage) keeps " + host.getName() + " for the opponent's turn");
                return Hold.SKIP;
            }
            if (instantSpeed(host)) {
                return Hold.NONE;
            }
            // a sorcery-speed spell: not if it taps the AI out below the cost of its cheapest answer
            Card keep = tapsBelow(me, sa);
            if (keep == null) {
                return Hold.NONE; // it can do both, or it can't cast the answer anyway
            }
            if (heldManaOnOwnTurn == ownTurns - 1) {
                return Hold.NONE; // it held mana up last turn: this turn it develops
            }
            heldManaOnOwnTurn = ownTurns;
            PlanesServer.log(me.getName() + " (Control Mage) keeps " + keep.getCMC() + " mana open for " + keep.getName()
                    + " instead of casting " + host.getName());
            return Hold.SKIP;
        }

        /** The answer in the AI's hand it could not cast any more after this spell, with the land it may still play; or null. */
        private static Card tapsBelow(Player me, SpellAbility sa) {
            Card keep = cheapestAnswer(me, sa.getHostCard());
            if (keep == null || me.getLife() <= CONTROL_DESPERATE_LIFE) {
                return null;
            }
            if (sa.getActivatingPlayer() == null) {
                sa.setActivatingPlayer(me);
            }
            // what it really costs: X, and the tax on a commander
            int cost, mana;
            try {
                cost = sa.getPayCosts() == null ? 0
                        : ComputerUtilMana.calculateManaCost(sa.getPayCosts(), sa, me, true, 0, false).getConvertedManaCost();
                mana = ComputerUtilMana.getAvailableManaEstimate(me);
            } finally {
                forge.game.cost.CostPayment.handleOfferings(sa, true, false); // the creature it would give up for it (emerge) stays usable
            }
            for (Card c : me.getCardsIn(forge.game.zone.ZoneType.Hand)) {
                if (c.isLand() && !c.getManaAbilities().isEmpty() && !c.getOracleText().contains("enters tapped")
                        && me.canPlayLand(c, false, null)) {
                    mana++;
                    break;
                }
            }
            return mana - cost >= keep.getCMC() || mana < keep.getCMC() ? null : keep;
        }

        private static final Pattern FROM_THERE = Pattern.compile(
                "(?i)flashback|escape|jump-start|harmonize|retrace|disturb|aftermath|cast [^.]{0,40} from (your graveyard|exile)");

        /** A card some effect lets the AI cast from its graveyard or from exile this turn (Past in Flames): it can't wait. */
        private static boolean onlyNow(Card host) {
            return (host.isInZone(forge.game.zone.ZoneType.Graveyard) || host.isInZone(forge.game.zone.ZoneType.Exile))
                    && !host.isForetold() && !host.isPlotted() && !host.isOnAdventure()
                    && !FROM_THERE.matcher(host.getOracleText()).find();
        }

        /** Mana in the pool, of a ritual most likely: it is gone at the end of the phase, and pays for no answer after that. */
        private static boolean ritual(Player me) {
            return me.getManaPool().totalMana() > 1;
        }

        /**
         * Control Mage: whether {@link #hold} would keep this spell for the opponent's turn, or for the mana, whatever it is
         * worth. Asked before the AI thinks long about it, and decides nothing anew.
         */
        boolean keeps(Game game, Player me, SpellAbility sa) {
            tick(game, me);
            PhaseHandler ph = game.getPhaseHandler();
            if (!controlMage() || sa == null || !sa.isSpell() || sa.isLandAbility() || sa.getHostCard() == null
                    || ph == null || !ph.isPlayerTurn(me) || ph.getPhase() == null || !ph.getPhase().isMain()
                    || !game.getStack().isEmpty()) {
                return false;
            }
            Card host = sa.getHostCard();
            if (onlyNow(host) || ritual(me)) {
                return false;
            }
            if (instantSpeed(host)) {
                if (isAnswer(sa) && once(game, host)) {
                    PlanesServer.log(me.getName() + " (Control Mage) keeps " + host.getName() + " for the opponent's turn");
                }
                return isAnswer(sa);
            }
            return heldManaOnOwnTurn == ownTurns && tapsBelow(me, sa) != null;
        }

        /**
         * Gambler: with nothing else to do in its own main phase, a coin-flip or dice card it can cast, once per card
         * and turn. Only ones that need no targets and cost nothing but mana and tapping (no sacrifice, discard or
         * life: it gambles on the flip, not with its board), and not cards Forge's script marks as unplayable for
         * an AI.
         */
        SpellAbility gamble(Game game, Player me, forge.ai.AiController ai) {
            tick(game, me);
            PhaseHandler ph = game.getPhaseHandler();
            if (!gambler() || ph == null || !ph.isPlayerTurn(me) || ph.getPhase() == null || !ph.getPhase().isMain()
                    || !game.getStack().isEmpty()) {
                return null;
            }
            for (SpellAbility sa : ComputerUtilAbility.getSpellAbilities(ComputerUtilAbility.getAvailableCards(game, me), me)) {
                Card host = sa.getHostCard();
                if (host == null || sa.isManaAbility() || sa.isLandAbility() || !isChance(sa) || anyTargets(sa)
                        || sa.costHasManaX() || !onlyManaOrTap(sa) || ComputerUtilCard.isCardRemAIDeck(host)
                        || planes.server.ai.BotPlayers.careful(sa) // the look ahead has turned it down
                        || ai.hasFailedToCast(sa) || !once(game, host)) {
                    continue;
                }
                sa.setActivatingPlayer(me);
                if (!sa.canPlay() || !ComputerUtilMana.canPayManaCost(sa, me, 0, false)) {
                    continue;
                }
                PlanesServer.log(me.getName() + " (Gambler) takes a chance on " + host.getName());
                return sa;
            }
            return null;
        }

        // -------------------------------------------------------------- combat

        /**
         * Gambler and Hoarder change the attack Forge declared.
         *
         * @param sent the attackers a card was just spent on: they stay in the attack
         */
        void attack(Player me, Combat combat, java.util.function.Predicate<Card> sent) {
            Game game = me.getGame();
            tick(game, me);
            if (gambler()) {
                gamblerAttack(me, combat);
            } else if (hoarder()) {
                hoarderAttack(me, combat, sent);
            }
        }

        private void gamblerAttack(Player me, Combat combat) {
            if (rnd.nextInt(100) >= GAMBLER_ALL_IN_PERCENT) {
                return;
            }
            Player target = target(me, combat);
            if (target == null) {
                return;
            }
            List<Card> extra = new ArrayList<>();
            for (Card c : me.getCreaturesInPlay()) {
                // (never one that hurts its own player or dies of the attack, Flesh Reaver: the look ahead kept it home)
                if (!combat.isAttacking(c) && c.getNetCombatDamage() > 0 && planes.server.ai.BotPlayers.attacksFreely(c, target)
                        && !planes.server.ai.BotPlayers.cautious(c)) {
                    extra.add(c);
                }
            }
            // a gamble, not suicide: not when the creatures left home can't stop a lethal crack-back
            if (extra.isEmpty() || !survivesCrackBack(me, combat, extra)) {
                return;
            }
            if (add(combat, extra, target)) {
                PlanesServer.log(me.getName() + " (Gambler) goes for it: " + extra.size() + " more attacker(s) at " + target.getName());
            }
        }

        private void hoarderAttack(Player me, Combat combat, java.util.function.Predicate<Card> sent) {
            List<Card> declared = new ArrayList<>();
            for (Card c : combat.getAttackers()) {
                if (c.getController() == me) {
                    declared.add(c);
                }
            }
            // its best swing: every creature that can attack, at the opponent it hurts most
            Player best = null;
            List<Card> bestAll = null;
            int bestThrough = 0;
            boolean bestLethal = false;
            for (Player opp : me.getOpponents()) {
                if (opp.hasLost() || !combat.getDefenders().contains(opp)) {
                    continue;
                }
                List<Card> all = new ArrayList<>();
                for (Card c : me.getCreaturesInPlay()) {
                    // (one that attacks somebody else already does nothing to this one)
                    if ((combat.isAttacking(c) ? combat.getDefenderPlayerByAttacker(c) == opp
                            : planes.server.ai.BotPlayers.attacksFreely(c, opp) && !planes.server.ai.BotPlayers.cautious(c)) && c.getNetCombatDamage() > 0) {
                        all.add(c);
                    }
                }
                int through = throughDamage(all, opp, combat);
                // (nor does one that attacks a planeswalker kill its player)
                List<Card> face = new ArrayList<>(all);
                face.removeIf(c -> combat.isAttacking(c) && combat.getDefenderByAttacker(c) != opp);
                boolean lethal = canDie(opp) && (face.size() == all.size() ? through : throughDamage(face, opp, combat)) >= opp.getLife();
                boolean patient = ownTurns < HOARDER_PATIENCE_TURNS;
                boolean big = patient
                        ? through >= Math.max(HOARDER_SWING_MIN_DAMAGE, opp.getLife() / HOARDER_SWING_LIFE_DIVISOR)
                                && all.size() >= blockers(opp).size() + HOARDER_SWING_MARGIN
                        : through >= Math.max(HOARDER_SWING_MIN_DAMAGE / 2, opp.getLife() / (2 * HOARDER_SWING_LIFE_DIVISOR))
                                && all.size() > blockers(opp).size();
                if ((lethal || big) && (best == null || (lethal && !bestLethal) || through > bestThrough)) {
                    best = opp;
                    bestAll = all;
                    bestThrough = through;
                    bestLethal = lethal;
                }
            }
            if (best != null) {
                List<Card> extra = new ArrayList<>(bestAll);
                extra.removeIf(combat::isAttacking);
                if (bestLethal || survivesCrackBack(me, combat, extra)) {
                    if (!extra.isEmpty()) {
                        add(combat, extra, best);
                    }
                    PlanesServer.log(me.getName() + " (Hoarder) swings with everything: " + bestAll.size() + " creature(s) at "
                            + best.getName() + (bestLethal ? ", for lethal" : ", about " + bestThrough + " damage through"));
                    return;
                }
            }
            if (declared.isEmpty()) {
                return;
            }
            if (ownTurns >= HOARDER_PATIENCE_TURNS) {
                if (!impatienceNoted) {
                    impatienceNoted = true;
                    PlanesServer.log(me.getName() + " (Hoarder) runs out of patience and attacks as it sees fit");
                }
                return;
            }
            // Forge's own attack stays if it is lethal on its own
            for (Player opp : me.getOpponents()) {
                List<Card> at = new ArrayList<>();
                for (Card c : declared) {
                    if (combat.getDefenderPlayerByAttacker(c) == opp) {
                        at.add(c);
                    }
                }
                if (!at.isEmpty() && canDie(opp) && throughDamage(at, opp, combat) >= opp.getLife()) {
                    return;
                }
            }
            // otherwise the board keeps growing: everything stays home, except attackers the defender has nothing
            // to block with (they risk no creature), as long as the ones at home still hold off the crack-back
            List<Card> home = new ArrayList<>(), free = new ArrayList<>();
            for (Card c : declared) {
                if (sent.test(c)) {
                    continue;
                }
                Player p = combat.getDefenderPlayerByAttacker(c);
                (p != null && unblockable(c, p) ? free : home).add(c);
            }
            if (!free.isEmpty() && !survivesCrackBack(me, combat, List.of())) {
                home.addAll(free);
                free.clear();
            }
            if (home.isEmpty()) {
                return;
            }
            Map<Card, GameEntity> where = new HashMap<>();
            for (Card c : home) {
                where.put(c, combat.getDefenderByAttacker(c));
                combat.removeFromCombat(c);
            }
            if (!CombatUtil.validateAttackers(combat)) {
                // a creature that must attack: put Forge's attack back as it was
                for (Card c : home) {
                    if (!combat.isAttacking(c)) {
                        combat.addAttacker(c, where.get(c));
                    }
                }
                return;
            }
            PlanesServer.log(me.getName() + " (Hoarder) keeps " + home.size() + " attacker(s) home, building up"
                    + (free.isEmpty() ? "" : ", and sends " + free.size() + " that can't be blocked"));
        }

        /** The opponent the Gambler throws its extra creatures at: the one Forge attacked most, else the lowest life. */
        private Player target(Player me, Combat combat) {
            Map<Player, Integer> count = new HashMap<>();
            for (Card c : combat.getAttackers()) {
                Player p = combat.getDefenderPlayerByAttacker(c);
                if (c.getController() == me && p != null) {
                    count.merge(p, 1, Integer::sum);
                }
            }
            Player best = null;
            for (Player opp : me.getOpponents()) {
                if (opp.hasLost() || !combat.getDefenders().contains(opp)) {
                    continue;
                }
                if (best == null) {
                    best = opp;
                    continue;
                }
                int a = count.getOrDefault(opp, 0), b = count.getOrDefault(best, 0);
                if (a > b || (a == b && opp.getLife() < best.getLife())) {
                    best = opp;
                }
            }
            return best;
        }
    }

    // ------------------------------------------------------------------ helpers

    /** Adds attackers; takes them all out again if that makes the attack illegal. */
    private static boolean add(Combat combat, List<Card> extra, Player target) {
        List<Card> added = new ArrayList<>();
        for (Card c : extra) {
            if (!combat.isAttacking(c) && planes.server.ai.BotPlayers.attacksFreely(c, target)) {
                combat.addAttacker(c, target);
                added.add(c);
            }
        }
        if (!added.isEmpty() && !CombatUtil.validateAttackers(combat)) {
            for (Card c : added) {
                combat.removeFromCombat(c);
            }
            return false;
        }
        return !added.isEmpty();
    }

    private static boolean canDie(Player p) {
        return p.canLoseLife() && !p.cantLoseForZeroOrLessLife();
    }

    /** Whether none of the defender's creatures could block this attacker. */
    private static boolean unblockable(Card attacker, Player defender) {
        for (Card b : blockers(defender)) {
            if (CombatUtil.canBlock(attacker, b)) {
                return false;
            }
        }
        return true;
    }

    /** The creatures a player could block with right now. */
    private static List<Card> blockers(Player p) {
        List<Card> list = new ArrayList<>();
        for (Card c : p.getCreaturesInPlay()) {
            if (CombatUtil.canBlock(c)) {
                list.add(c);
            }
        }
        return list;
    }

    /**
     * Roughly the damage an attack gets through if the defender blocks its biggest blockable attackers, one blocker
     * each. Attackers none of the defender's creatures can block always get through.
     */
    static int throughDamage(List<Card> attackers, Player opp, Combat combat) {
        List<Card> blockers = blockers(opp);
        List<Integer> blockable = new ArrayList<>();
        int through = 0;
        for (Card a : attackers) {
            int d = ComputerUtilCombat.damageIfUnblocked(a, opp, combat, true);
            boolean canBeBlocked = false;
            for (Card b : blockers) {
                if (CombatUtil.canBlock(a, b)) {
                    canBeBlocked = true;
                    break;
                }
            }
            if (canBeBlocked) {
                blockable.add(d);
            } else {
                through += d;
            }
        }
        blockable.sort((x, y) -> y - x);
        for (int i = Math.min(blockers.size(), blockable.size()); i < blockable.size(); i++) {
            through += blockable.get(i);
        }
        return through;
    }

    /**
     * Whether the AI still lives through the opponents' next attack if <code>leaving</code> attack as well: their
     * creatures' damage (all of it, unblocked, a worst case) against its life, less what its creatures that stay
     * home (or attack with vigilance) can block, one attacker each, biggest first.
     */
    private static boolean survivesCrackBack(Player me, Combat combat, List<Card> leaving) {
        List<Integer> theirs = new ArrayList<>();
        for (Player opp : me.getOpponents()) {
            if (opp.hasLost()) {
                continue;
            }
            for (Card c : opp.getCreaturesInPlay()) {
                if (!c.hasKeyword(Keyword.DEFENDER) && c.getNetCombatDamage() > 0) {
                    theirs.add(c.getNetCombatDamage() * (c.hasDoubleStrike() ? 2 : 1));
                }
            }
        }
        int home = 0;
        for (Card c : me.getCreaturesInPlay()) {
            boolean attacks = combat.isAttacking(c) || leaving.contains(c);
            if (!attacks || c.hasKeyword(Keyword.VIGILANCE)) {
                home++;
            }
        }
        theirs.sort((x, y) -> y - x);
        int damage = 0;
        for (int i = Math.min(home, theirs.size()); i < theirs.size(); i++) {
            damage += theirs.get(i);
        }
        return damage < me.getLife();
    }

    private static boolean instantSpeed(Card c) {
        return c.isInstant() || c.hasKeyword(Keyword.FLASH);
    }

    /** A counterspell, removal or card draw: what a Control Mage keeps for the opponent's turn. */
    static boolean isAnswer(SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            ApiType api = s.getApi();
            if (api == null) {
                continue;
            }
            switch (api) {
                case Counter, Destroy, DestroyAll, DealDamage, DamageAll, Sacrifice, Draw -> {
                    return true;
                }
                case ChangeZone, ChangeZoneAll -> {
                    String from = s.getParamOrDefault("Origin", "");
                    String to = s.getParamOrDefault("Destination", "");
                    if (from.contains("Battlefield") && (to.equals("Exile") || to.equals("Hand") || to.equals("Library")
                            || to.equals("Graveyard"))) {
                        return true;
                    }
                }
                default -> { }
            }
        }
        return false;
    }

    private static boolean isCounter(SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Counter) {
                return true;
            }
        }
        return false;
    }

    /** The cheapest instant-speed answer in the AI's hand, other than <code>except</code> (not an X spell: its cost says little). */
    private static Card cheapestAnswer(Player me, Card except) {
        Card best = null;
        for (Card c : me.getCardsIn(forge.game.zone.ZoneType.Hand)) {
            if (c == except || c.isLand() || !instantSpeed(c) || c.getManaCost().countX() > 0) {
                continue;
            }
            for (SpellAbility sa : c.getSpells()) {
                if (isAnswer(sa) && (best == null || c.getCMC() < best.getCMC())) {
                    best = c;
                    break;
                }
            }
        }
        return best;
    }

    /** A coin flip or a die roll, anywhere in the ability. */
    static boolean isChance(SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.FlipCoin || s.getApi() == ApiType.RollDice) {
                return true;
            }
        }
        return false;
    }

    /** Whether an ability costs only mana and tapping (or untapping) its card. */
    private static boolean onlyManaOrTap(SpellAbility sa) {
        forge.game.cost.Cost cost = sa.getPayCosts();
        if (cost == null) {
            return true;
        }
        for (forge.game.cost.CostPart part : cost.getCostParts()) {
            if (!(part instanceof forge.game.cost.CostPartMana) && !(part instanceof forge.game.cost.CostTap)
                    && !(part instanceof forge.game.cost.CostUntap)) {
                return false;
            }
        }
        return true;
    }

    private static boolean anyTargets(SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting()) {
                return true;
            }
        }
        return false;
    }
}
