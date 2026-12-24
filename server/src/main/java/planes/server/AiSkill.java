package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.ai.AiProfileUtil;
import forge.ai.AiProps;
import forge.ai.LobbyPlayerAi;
import forge.ai.PlayerControllerAi;
import forge.game.Game;
import forge.game.phase.PhaseHandler;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

import java.lang.reflect.Field;
import java.util.EnumMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;

/**
 * How well an AI plays (its skill) and how it likes to play (its style), kept apart.
 *
 * <p>Skill is a hidden level from 1 (Novice) to 6 (Master). It belongs to the AI, never to its rank: in ranked
 * play every player, human or AI, starts each season Unranked and climbs, so a Master AI and a Novice AI can sit
 * at the same rank on the first day of a season. Nothing here reads a rank. The "rating" of a level is a
 * matchmaking number (Elo-like) for the ranked bots that come later: an AI's expected result against another AI
 * or a player can be worked out from it without playing the game.
 *
 * <p>The levers, from weakest to strongest (none of them cheat: no AI sees hidden cards or gets extra resources):
 * <ul>
 *   <li><b>Lookahead</b> (Forge's Flat Monte Carlo): before a main-phase play the AI plays out a few candidate
 *       plays in a copy of the game and keeps the best. Off for Novice and Apprentice, light for Adept, then
 *       Forge's own Default, Hard and Hardest settings.</li>
 *   <li><b>Planning</b>: land drops planned against the hand and commander, mulligans by the deck's plan.
 *       Off for Novice.</li>
 *   <li><b>Slips</b>: a Novice, Apprentice or Adept sometimes forgets a spell it meant to cast that turn, keeps
 *       an attacker home, or misses a block (never when its life is low). Land drops and answers are untouched.</li>
 *   <li><b>Danger sense</b>: how early the AI starts playing safe when its life is low.</li>
 *   <li><b>Deck</b>: harder AIs bring stronger decks (see {@link DeckPower}).</li>
 * </ul>
 *
 * <p>Style is one of Forge's AI personalities: aggressive (Forge's Reckless: attacks into trades, races),
 * balanced (Default) or defensive (Cautious: holds back, guards its life). "auto" plays the deck the way it is
 * built (see {@link DeckPower.Rating#style}). Each skill-and-style pair becomes a Forge AI profile of its own,
 * made at run time from Forge's profile files: the style's file, with the skill's settings laid over it.
 *
 * <p>Three more styles are personalities, with habits of their own as well as settings: Gambler, Control Mage and
 * Hoarder (see {@link AiPersonality}). They are style too: any skill level can have one.
 */
final class AiSkill {
    /** The skill levels, weakest first. Index + 1 is the level. */
    static final Level[] LEVELS = {
        new Level(1, "novice", "Novice", 1000, 30, "Default",
                "Learning the game. Doesn't look ahead, plans its lands loosely, often forgets a spell and attacks timidly."),
        new Level(2, "apprentice", "Apprentice", 1150, 20, "Default",
                "Knows the basics. Doesn't look ahead yet, now and then forgets a spell, holds back attackers or misses a block."),
        new Level(3, "adept", "Adept", 1300, 8, "Default",
                "A solid player. Thinks a move or two ahead and rarely slips."),
        new Level(4, "veteran", "Veteran", 1450, 0, "Default",
                "Forge's standard AI: plays out its options before it acts. A fair, all-round opponent."),
        new Level(5, "expert", "Expert", 1600, 0, "Hard",
                "Looks further ahead and plays safer when its life is low. Turns take a little longer."),
        new Level(6, "master", "Master", 1750, 0, "Hardest",
                "Forge's strongest settings: the deepest lookahead and the most careful play. Expect long turns."),
    };

    /** The level a game gets when nothing (or something unknown) is asked for. */
    static final int DEFAULT_LEVEL = 4;

    static final String AUTO = "auto", AGGRESSIVE = "aggressive", BALANCED = "balanced", DEFENSIVE = "defensive";
    /** The plain styles ("random" picks one of the last three). The personalities follow them in {@link #stylesJson}. */
    static final String[] STYLES = {AUTO, AGGRESSIVE, BALANCED, DEFENSIVE};

    private AiSkill() { }

    static final class Level {
        final int level;
        final String id, label, blurb;
        /** Matchmaking rating (for ranked bots, later). */
        final int rating;
        /** Percent chance, per spell and turn in its own main phase, that the AI holds it that turn instead of casting it. */
        final int slipPercent;
        /** The Forge profile file whose lookahead and danger settings this level uses (levels 4-6). */
        final String skillSource;

        Level(int level, String id, String label, int rating, int slipPercent, String skillSource, String blurb) {
            this.level = level;
            this.id = id;
            this.label = label;
            this.rating = rating;
            this.slipPercent = slipPercent;
            this.skillSource = skillSource;
            this.blurb = blurb;
        }
    }

    static Level level(int n) {
        return LEVELS[Math.max(1, Math.min(LEVELS.length, n)) - 1];
    }

    /** A level by id or label ("expert", "Expert"), or by number ("5"). Null if it is none of these. */
    static Level find(String s) {
        if (s == null) {
            return null;
        }
        String t = s.trim().toLowerCase(Locale.ROOT);
        for (Level l : LEVELS) {
            if (l.id.equals(t) || String.valueOf(l.level).equals(t)) {
                return l;
            }
        }
        return null;
    }

    /**
     * The level and style that stand for one of Forge's own AI profiles, so a choice saved before skill levels
     * existed still means the same thing: Default is Veteran, Hard is Expert, Hardest is Master; Reckless and
     * Cautious were Forge's Default skill with a style. Null for anything else.
     */
    static String[] fromForgeProfile(String profile) {
        if (profile == null) {
            return null;
        }
        return switch (profile) {
            case "Default" -> new String[] {"veteran", BALANCED};
            case "Hard" -> new String[] {"expert", BALANCED};
            case "Hardest" -> new String[] {"master", BALANCED};
            case "Reckless" -> new String[] {"veteran", AGGRESSIVE};
            case "Cautious" -> new String[] {"veteran", DEFENSIVE};
            case "Experimental" -> new String[] {"veteran", BALANCED};
            default -> null;
        };
    }

    static String normalizeStyle(String s) {
        if (s == null) {
            return AUTO;
        }
        String t = s.trim().toLowerCase(Locale.ROOT);
        String personality = AiPersonality.find(t);
        if (personality != null) {
            return personality;
        }
        return switch (t) {
            case "aggressive", "aggro", "reckless" -> AGGRESSIVE;
            case "balanced", "default", "normal", "midrange" -> BALANCED;
            case "defensive", "cautious", "control" -> DEFENSIVE;
            default -> AUTO;
        };
    }

    static String styleLabel(String style) {
        if (AiPersonality.is(style)) {
            return AiPersonality.label(style);
        }
        return switch (style) {
            case AGGRESSIVE -> "Aggressive";
            case BALANCED -> "Balanced";
            case DEFENSIVE -> "Defensive";
            default -> "Plays to its deck";
        };
    }

    static String styleBlurb(String style) {
        if (AiPersonality.is(style)) {
            return AiPersonality.blurb(style);
        }
        return switch (style) {
            case AGGRESSIVE -> "Attacks into trades and races you.";
            case BALANCED -> "Trades when it's ahead and blocks when it isn't.";
            case DEFENSIVE -> "Holds back, guards its life total and rarely trades.";
            default -> "Aggressive with a fast deck, defensive with a slow one, balanced otherwise.";
        };
    }

    /** The Forge profile file a style is built on. */
    private static String styleBase(String style) {
        if (AiPersonality.is(style)) {
            return AiPersonality.base(style);
        }
        return switch (style) {
            case AGGRESSIVE -> "Reckless";
            case DEFENSIVE -> "Cautious";
            default -> "Default";
        };
    }

    // ------------------------------------------------------------------ Forge profiles, one per level and style

    /** The settings that make up skill; every other setting is style. */
    private static boolean isSkillSetting(AiProps p) {
        return p.name().startsWith("FLAT_MC_") || p == AiProps.LAND_PLANNER
                || p == AiProps.AI_IN_DANGER_THRESHOLD || p == AiProps.AI_IN_DANGER_MAX_THRESHOLD;
    }

    /** The Forge profile name for a level and a style ("balanced", "aggressive" or "defensive"). */
    static String profileName(Level l, String style) {
        String s = AUTO.equals(style) ? BALANCED : style;
        return "Planes " + l.label + " " + styleLabel(s);
    }

    /**
     * Makes sure Forge knows the profile for this level and style, and returns its name. Forge reads its AI
     * profiles from text files into a private table; the made-up ones are put straight into that table. If that
     * ever fails (a Forge update renames it), the AI falls back to the nearest Forge profile file.
     */
    static synchronized String ensureProfile(Level l, String style) {
        String s = AUTO.equals(style) ? BALANCED : style;
        String name = profileName(l, s);
        Map<String, Map<AiProps, String>> table = table();
        if (table == null) {
            return l.level >= 5 ? l.skillSource : styleBase(s);
        }
        if (table.containsKey(name)) {
            return name;
        }
        Map<AiProps, String> base = table.get(styleBase(s));
        Map<AiProps, String> skill = table.get(l.skillSource);
        Map<AiProps, String> made = new EnumMap<>(AiProps.class);
        if (base != null) {
            made.putAll(base);
        }
        for (AiProps p : AiProps.values()) {
            if (isSkillSetting(p)) {
                String v = skill != null ? skill.get(p) : null;
                made.put(p, v != null ? v : p.getDefault());
            }
        }
        switch (l.level) {
            case 1 -> {
                made.put(AiProps.FLAT_MC_ENABLED, "false");
                made.put(AiProps.FLAT_MC_MULLIGAN, "false");
                made.put(AiProps.FLAT_MC_LAND_CHOICE, "false");
                made.put(AiProps.LAND_PLANNER, "false");
                made.put(AiProps.AI_IN_DANGER_THRESHOLD, "2");
                made.put(AiProps.AI_IN_DANGER_MAX_THRESHOLD, "2");
            }
            case 2 -> {
                made.put(AiProps.FLAT_MC_ENABLED, "false");
                made.put(AiProps.AI_IN_DANGER_THRESHOLD, "3");
                made.put(AiProps.AI_IN_DANGER_MAX_THRESHOLD, "3");
            }
            case 3 -> {
                // a light lookahead: fewer plays compared, fewer and shorter play-outs, own turn only
                made.put(AiProps.FLAT_MC_ENABLED, "true");
                made.put(AiProps.FLAT_MC_MAX_CANDIDATES, "3");
                made.put(AiProps.FLAT_MC_ROLLOUTS_PER_CANDIDATE, "2");
                made.put(AiProps.FLAT_MC_MAX_PLAYOUT_PLAYS, "4");
                made.put(AiProps.FLAT_MC_COMBO_PLAYOUT_PLAYS, "8");
                made.put(AiProps.FLAT_MC_DECISION_BUDGET_MS, "250");
                made.put(AiProps.FLAT_MC_TURN_BUDGET_MS, "1000");
                made.put(AiProps.FLAT_MC_EXTRA_ROUNDS, "0");
                made.put(AiProps.FLAT_MC_EXTRA_CANDIDATES, "1");
                made.put(AiProps.FLAT_MC_STRATEGIC_WEIGHT, "50");
                made.put(AiProps.FLAT_MC_REACTIVE, "false");
                made.put(AiProps.FLAT_MC_OPPONENT_RESPONSES, "false");
            }
            default -> {
                made.put(AiProps.FLAT_MC_ENABLED, "true");
            }
        }
        if (AiPersonality.is(s)) {
            AiPersonality.overlay(s, made);
        }
        table.put(name, made);
        return name;
    }

    /** The same profile with some settings changed (the arena tries settings this way), under a name of its own. */
    static synchronized String variant(String profile, Map<AiProps, String> changes) {
        Map<String, Map<AiProps, String>> table = table();
        if (table == null || changes.isEmpty()) {
            return profile;
        }
        String name = profile + " " + changes;
        if (!table.containsKey(name)) {
            Map<AiProps, String> made = new EnumMap<>(AiProps.class);
            Map<AiProps, String> base = table.get(profile);
            if (base != null) {
                made.putAll(base);
            }
            made.putAll(changes);
            table.put(name, made);
        }
        return name;
    }

    @SuppressWarnings("unchecked")
    private static Map<String, Map<AiProps, String>> table() {
        try {
            Field f = AiProfileUtil.class.getDeclaredField("loadedProfiles");
            f.setAccessible(true);
            return (Map<String, Map<AiProps, String>>) f.get(null);
        } catch (ReflectiveOperationException | RuntimeException ex) {
            System.err.println("[planes] Could not add AI skill profiles to Forge: " + ex);
            return null;
        }
    }

    /** The settings a made-up profile ended up with (for tests and the log). */
    static String setting(String profile, AiProps p) {
        Map<String, Map<AiProps, String>> t = table();
        Map<AiProps, String> m = t == null ? null : t.get(profile);
        String v = m == null ? null : m.get(p);
        return v != null ? v : p.getDefault();
    }

    // ------------------------------------------------------------------ the AI player

    /** A Forge AI player at a skill level: Forge's AI, with the level's slips. */
    static LobbyPlayerAi player(String name, int avatar, String profile, Level l) {
        return player(name, avatar, profile, l, null);
    }

    /** A Forge AI player at a skill level and in a style: Forge's AI, with the level's slips and the style's habits. */
    static LobbyPlayerAi player(String name, int avatar, String profile, Level l, String style) {
        SkilledPlayer p = new SkilledPlayer(name, l.slipPercent, AiPersonality.is(style) ? style : null);
        p.setAiProfile(profile);
        p.setAvatarIndex(Math.max(0, avatar));
        int sleeves = forge.gui.GuiBase.getInterface().getSleevesCount();
        p.setSleeveIndex(sleeves == 0 ? 0 : new Random().nextInt(sleeves));
        return p;
    }

    static final class SkilledPlayer extends planes.server.ai.BotPlayers.Bot {
        private final int slipPercent;
        /** The personality, or null for a plain style. */
        private final String personality;

        SkilledPlayer(String name, int slipPercent, String personality) {
            super(name);
            this.slipPercent = slipPercent;
            this.personality = personality;
        }

        @Override
        public Player createIngamePlayer(Game game, final int id) {
            // as Forge's own LobbyPlayerAi does it, with our controller in place of the plain one
            Player ai = new Player(getName(), game, id);
            ai.setFirstController(new SkilledController(game, ai, this, slipPercent,
                    personality == null ? null : new AiPersonality.Mind(personality)));
            return ai;
        }
    }

    /**
     * Forge's AI controller with a beginner's slips and a personality's habits (see {@link AiPersonality}), either
     * of which may be missing. Slips come first: a spell the AI forgot is not looked at again. Then the personality
     * may hold the play Forge picked: for a later moment this turn (Forge's choice is passed), or for the rest of the
     * turn (Forge picks again without it, so the AI still makes its other plays). The Gambler casts a chance card when
     * Forge finds nothing to do, and the Gambler and Hoarder change Forge's attacks.
     *
     * <p>Slips. Combat: some attackers stay home, some blocks are missed
     * (see below). Spells: in its own main phase, with nothing on the stack, it sometimes forgets a spell it meant
     * to cast: the beginner who never gets round to casting the second spell. One roll per spell
     * and turn; a spell it slipped on stays in its hand for the rest of that turn (each time the AI picks it
     * again, it passes instead), so the slip costs a whole turn of that spell, not just a move to the second main
     * phase. Land drops, responses and every other decision are Forge's own. The copies of the game the
     * lookahead plays in use Forge's plain controller, so slips only happen in the real game.
     */
    static class SkilledController extends planes.server.ai.BotPlayers.Controller {
        /** Forge's picks the personality may set aside in one decision before it lets the AI pass. */
        private static final int MAX_SKIPS = 6;
        private final int slipPercent;
        private final AiPersonality.Mind mind;
        private final Random rnd = new Random();
        /** The turn the rolls below belong to. */
        private int turn = -1;
        /** Cards rolled for this turn (by card id), and whether the AI slipped on them. */
        private final Map<Integer, Boolean> rolled = new java.util.HashMap<>();

        SkilledController(Game game, Player p, forge.LobbyPlayer lp, int slipPercent, AiPersonality.Mind mind) {
            super(game, p, lp);
            this.slipPercent = slipPercent;
            this.mind = mind;
            if (slipPercent > 0) {
                repairsOnly();
            }
        }

        /**
         * The lookahead's copies of the game reuse this player, so they get this controller too: there it plays as
         * Forge's plain AI, without slips or habits (they are the real game's, and the copies don't share its memory).
         */
        private boolean copy() {
            return getGame().isSimulationCopy();
        }

        @Override
        public List<SpellAbility> chooseSpellAbilityToPlay() {
            final int floating = getPlayer().getManaPool().totalMana();
            final List<SpellAbility> plays = super.chooseSpellAbilityToPlay();
            if (copy()) {
                return plays;
            }
            try {
                return slipsAndHabits(plays, floating);
            } catch (RuntimeException ex) {
                PlanesServer.log("slips and habits failed (the play stands): " + ex);
                return plays;
            }
        }

        private List<SpellAbility> slipsAndHabits(List<SpellAbility> plays, int floating) {
            for (int skips = 0; plays != null && !plays.isEmpty(); skips++) {
                SpellAbility first = plays.get(0);
                int pool = getPlayer().getManaPool().totalMana();
                if (pool > floating || followsUp()) {
                    // the mana for it was made as it was chosen, or a card was cast for it: too late to forget it, or to hold it
                    return plays;
                }
                // (nor does anybody forget what to do with the mana of a ritual)
                if (slipPercent > 0 && pool <= 1 && slips(getGame(), getPlayer(), first)) {
                    dropped(first);
                    return landAlone();
                }
                AiPersonality.Hold hold = mind == null ? AiPersonality.Hold.NONE : mind.hold(getGame(), getPlayer(), first);
                if (hold == AiPersonality.Hold.NONE) {
                    return plays;
                }
                held(first);
                if (hold == AiPersonality.Hold.PASS || skips >= MAX_SKIPS) {
                    return null;
                }
                // not this turn: Forge treats it as a play that can't be made this turn, and picks again
                getAi().noteFailedCast(forge.ai.AiController.castKey(first));
                floating = getPlayer().getManaPool().totalMana();
                plays = super.chooseSpellAbilityToPlay();
                if (plays != null && !plays.isEmpty() && plays.get(0) == first) {
                    return null;
                }
            }
            if (mind != null) {
                SpellAbility chance = mind.gamble(getGame(), getPlayer(), getAi());
                if (chance != null) {
                    return new java.util.ArrayList<>(List.of(chance));
                }
            }
            return plays;
        }

        /**
         * Combat slips: a beginner is too timid with its attacks. Each attacker the AI picked stays home with the
         * slip chance, unless that would make the attack illegal (a creature that must attack).
         */
        @Override
        public void declareAttackers(Player attacker, forge.game.combat.Combat combat) {
            // review sandbox only: an attack a recording fixture planned (SandboxPlans; off in real games)
            if (!copy() && SandboxPlans.declare(attacker, combat)) {
                return;
            }
            super.declareAttackers(attacker, combat);
            if (copy()) {
                return;
            }
            if (mind != null) {
                try {
                    mind.attack(attacker, combat, this::sent);
                    finishKill(attacker, combat);
                } catch (RuntimeException ex) {
                    PlanesServer.log("personality attack failed (Forge's attack stands): " + ex);
                }
            }
            if (slipPercent <= 0) {
                return;
            }
            List<forge.game.card.Card> held = new java.util.ArrayList<>();
            Map<forge.game.card.Card, forge.game.GameEntity> where = new java.util.HashMap<>();
            for (forge.game.card.Card c : combat.getAttackers()) {
                if (c.getController() == attacker && rnd.nextInt(100) < slipPercent) {
                    where.put(c, combat.getDefenderByAttacker(c));
                    held.add(c);
                }
            }
            for (forge.game.card.Card c : held) {
                combat.removeFromCombat(c);
            }
            if (!held.isEmpty() && !forge.game.combat.CombatUtil.validateAttackers(combat)) {
                for (forge.game.card.Card c : held) {
                    combat.addAttacker(c, where.get(c));
                }
                held.clear();
            }
            if (!held.isEmpty()) {
                PlanesServer.log(attacker.getName() + " slips: keeps " + held.size() + " attacker(s) home");
            }
        }

        /**
         * And it misses blocks: each block the AI picked is left out with half the slip chance, but never when
         * the AI is in danger of dying (at 10 life or less it blocks as well as Forge can).
         */
        @Override
        public void declareBlockers(Player defender, forge.game.combat.Combat combat) {
            super.declareBlockers(defender, combat);
            if (slipPercent <= 0 || copy() || defender.getLife() <= 10) {
                return;
            }
            int missed = 0;
            for (forge.game.card.Card b : new java.util.ArrayList<>(combat.getAllBlockers())) {
                if (b.getController() == defender && rnd.nextInt(200) < slipPercent) {
                    combat.undoBlockingAssignment(b);
                    missed++;
                }
            }
            if (missed > 0) {
                PlanesServer.log(defender.getName() + " slips: misses " + missed + " block(s)");
            }
        }

        @Override
        protected boolean keeps(SpellAbility sa) {
            if (copy() || sa == null || !sa.isSpell() || sa.getHostCard() == null) {
                return false;
            }
            if (turn == getGame().getPhaseHandler().getTurn() && Boolean.TRUE.equals(rolled.get(sa.getHostCard().getId()))) {
                return true; // forgotten this turn
            }
            return mind != null && mind.keeps(getGame(), getPlayer(), sa);
        }

        private boolean slips(Game game, Player me, SpellAbility first) {
            if (first == null || first.isLandAbility() || !first.isSpell() || first.getHostCard() == null
                    || !game.getStack().isEmpty()) {
                return false;
            }
            PhaseHandler ph = game.getPhaseHandler();
            if (ph == null || !ph.isPlayerTurn(me) || ph.getPhase() == null || !ph.getPhase().isMain()) {
                return false;
            }
            if (ph.getTurn() != turn) {
                turn = ph.getTurn();
                rolled.clear();
            }
            int card = first.getHostCard().getId();
            Boolean slip = rolled.get(card);
            if (slip == null) {
                slip = rnd.nextInt(100) < slipPercent;
                rolled.put(card, slip);
                if (slip) {
                    PlanesServer.log(me.getName() + " slips: holds " + first.getHostCard().getName() + " this turn");
                }
            }
            return slip;
        }
    }

    // ------------------------------------------------------------------ what the client can choose from

    static JsonArray levelsJson() {
        JsonArray a = new JsonArray();
        for (Level l : LEVELS) {
            JsonObject o = new JsonObject();
            o.addProperty("level", l.level);
            o.addProperty("id", l.id);
            o.addProperty("label", l.label);
            o.addProperty("blurb", l.blurb);
            o.addProperty("rating", l.rating);
            JsonArray tiers = new JsonArray();
            for (int t : DeckPower.tiersFor(l.level)) {
                tiers.add(t);
            }
            o.add("deckTiers", tiers);
            a.add(o);
        }
        return a;
    }

    /** The plain styles, then the personalities (marked "personality": true). */
    static JsonArray stylesJson() {
        JsonArray a = new JsonArray();
        for (String s : STYLES) {
            JsonObject o = new JsonObject();
            o.addProperty("id", s);
            o.addProperty("label", styleLabel(s));
            o.addProperty("blurb", styleBlurb(s));
            a.add(o);
        }
        for (String s : AiPersonality.IDS) {
            JsonObject o = new JsonObject();
            o.addProperty("id", s);
            o.addProperty("label", styleLabel(s));
            o.addProperty("blurb", styleBlurb(s));
            o.addProperty("personality", true);
            a.add(o);
        }
        return a;
    }
}
