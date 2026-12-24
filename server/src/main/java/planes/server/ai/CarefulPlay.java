package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.WeakHashMap;

import forge.ai.ComputerUtilMana;
import forge.game.Game;
import forge.game.GameActionUtil;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.ability.effects.CharmEffect;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.cost.CostDiscard;
import forge.game.cost.CostExile;
import forge.game.cost.CostPart;
import forge.game.cost.CostPartMana;
import forge.game.cost.CostPayLife;
import forge.game.cost.CostRemoveCounter;
import forge.game.cost.CostReturn;
import forge.game.cost.CostSacrifice;
import forge.game.cost.CostTapType;
import forge.game.keyword.Keyword;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.OptionalCostValue;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;
import forge.util.AITimeoutTracker;

/**
 * How the bot plays a "careful" card ({@link FreedCards#careful}): every way to play it now (each of its spells and
 * abilities from wherever it is, with its modes, its X and its targets) is tried in a copy of this turn, the best few
 * are looked at a full turn ahead ({@link LongLook}), and the one that leaves the bot clearly better off is played.
 */
final class CarefulPlay {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");
    static final boolean ON = LongLook.ON && !Boolean.getBoolean("planes.ai.nocarefulplay");

    /** Copies of this turn per decision, ways looked at a turn ahead, and ways looked at in full. */
    private static final int COPIES = 110;
    private static final int LOOKS = 9;
    private static final int FULL = 3;
    /** A play that does this much for the board now is made even when the bot expects to win without it. */
    private static final int SURE = 100;
    /** The score of this turn's copy from which it is won. */
    private static final int WON = Integer.MAX_VALUE - 1_000_000;
    /** Copies of this turn in which the best ways are given other answers to what the card asks. */
    private static final int REPLIES = 60;
    /** The share of a decision's time after which no more ways are scored, and after which only the best ones are looked at. */
    private static final double SCORING = 0.4;
    private static final double LOOKING = 0.75;
    /** How often one card is looked at anew in one phase, as the board changes. */
    private static final int TIMES = 4;

    private static final Map<Game, Map<String, Integer>> TRIED = Collections.synchronizedMap(new WeakHashMap<>());

    private CarefulPlay() {
    }

    /** One way to play a card. */
    private static final class Way {
        final SpellAbility sa;
        final Integer x;
        final List<AbilitySub> modes;
        final Aim.Targets aim;
        /** Whether the bot taps all its lands for mana first: the spell untaps them (Early Harvest) or sacrifices them (Mana Seism). */
        boolean tap;
        /** How often in a row an ability is used ({@link Repeats}). */
        int times = 1;
        int score;
        int gain = Integer.MIN_VALUE;
        /** Whether it was looked at in as many deals as it takes. */
        boolean full;
        /** The same ability of others, aimed too, that the look ahead used right after it (Lightning Volley). */
        List<String> mates = List.of();
        /** The answers that did best this turn to what the card asks as it resolves (Mind Bend: which word, and what for it). */
        Map<String, String> with = Map.of();
        /** What it asked in the copy. */
        List<Choices.Question> asked = List.of();

        Way(final SpellAbility sa, final Integer x, final List<AbilitySub> modes, final Aim.Targets aim) {
            this.sa = sa;
            this.x = x;
            this.modes = modes;
            this.aim = aim;
        }

        /** Makes the ability this way: X, modes and targets. */
        boolean set() {
            if (tap) {
                FLOATS.add(sa);
            }
            Repeats.set(sa, times);
            if (x != null) {
                sa.setXManaCostPaid(x);
            }
            if (modes == null) {
                return Aim.set(sa, aim);
            }
            chain(sa, modes);
            return Aim.set(sa, aim);
        }

        /**
         * The targets of the modes themselves too, for the real cast: Forge links the chosen modes to the spell anew as it
         * is cast, and the links it made here, which carry the targets, are gone.
         */
        void aimModes() {
            if (modes == null) {
                return;
            }
            final List<SpellAbility> linked = Aim.parts(sa);
            final List<SpellAbility> own = new ArrayList<>();
            modes.forEach(m -> own.addAll(Aim.parts(m)));
            for (int i = 0; i < own.size() && own.size() == linked.size(); i++) {
                own.get(i).setTargets(linked.get(i).getTargets().clone());
            }
        }

        void unset() {
            FLOATS.remove(sa);
            Repeats.set(sa, 1);
            if (x != null) {
                sa.setXManaCostPaid(null);
            }
            if (modes != null) {
                sa.setChosenList(null);
                sa.setSubAbility(null);
            }
            Aim.clear(sa);
        }

        @Override
        public String toString() {
            return (tap ? "all mana, then " : "") + sa.getHostCard() + (sa.isSpell() ? "" : " (ability)") + (times > 1 ? " " + times + " times" : "")
                    + (x == null ? "" : " X=" + x)
                    + (modes == null ? "" : " modes " + modes.stream().map(m -> m.getSVar("CharmOrder")).toList()) + " " + aim
                    + (with.isEmpty() ? "" : " with " + with);
        }
    }

    private static final Set<SpellAbility> FLOATS = Collections.synchronizedSet(Collections.newSetFromMap(new java.util.IdentityHashMap<>()));

    static boolean floats(final SpellAbility sa) {
        return FLOATS.contains(sa);
    }

    /** Taps the player's lands for mana, the first ability of each. */
    static void tapLands(final Player p) {
        for (Card land : new ArrayList<>(p.getCardsIn(ZoneType.Battlefield))) {
            if (land.isLand() && !land.isTapped() && !land.getManaAbilities().isEmpty()) {
                final SpellAbility ma = land.getManaAbilities().get(0);
                ma.setActivatingPlayer(p);
                if (ma.canPlay()) {
                    forge.ai.ComputerUtil.playNoStack(p, ma, p.getGame(), true);
                }
            }
        }
    }

    /** Whether the lands are better tapped for mana before the spell: it untaps them, or sacrifices them (Mana Seism). */
    private static boolean usesLands(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.UntapAll && (s.getParamOrDefault("ValidCards", "").contains("Land")
                    || s.getParamOrDefault("ValidCards", "").contains("Permanent"))
                    || s.getApi() == ApiType.Sacrifice && s.getParamOrDefault("SacValid", "").startsWith("Land")
                    && "You".equals(s.getParamOrDefault("Defined", "You"))) {
                return true;
            }
        }
        return false;
    }

    private static void chain(final SpellAbility sa, final List<AbilitySub> modes) {
        sa.setSubAbility(null);
        sa.setChosenList(new ArrayList<>(modes));
        CharmEffect.chainAbilities(sa, new ArrayList<>(modes));
    }

    /** Notes in the real game that the bot plays a careful card this turn, so what it gives is looked at as one of them. */
    static void played(final Player ai, final SpellAbility sa) {
        final Map<String, Integer> notes = TRIED.computeIfAbsent(ai.getGame(), g -> new HashMap<>());
        notes.merge(turn(ai, "played "), 1, Integer::sum);
        notes.put(turn(ai, "pick "), System.identityHashCode(sa));
    }

    /** This play was picked just now and is not made after all; false if it is not the one picked last. */
    static boolean unplayed(final Player ai, final SpellAbility sa) {
        final Map<String, Integer> notes = TRIED.get(ai.getGame());
        if (notes == null || !notes.remove(turn(ai, "pick "), System.identityHashCode(sa))) {
            return false;
        }
        notes.computeIfPresent(turn(ai, "played "), (k, n) -> n > 1 ? n - 1 : null);
        return true;
    }

    private static String turn(final Player ai, final String what) {
        return what + ai.getGame().getPhaseHandler().getTurn() + "/" + ai.getId();
    }

    /** Whether the bot played a careful card this turn: the spells castable from a graveyard since then may come from it. */
    static boolean played(final Player ai) {
        final Map<String, Integer> notes = TRIED.get(ai.getGame());
        return notes != null && notes.containsKey(turn(ai, "played "));
    }

    /**
     * A personality holds this card for later (an instant for the opponent's turn): it is not thought of again in the main
     * phases of this turn, and the others that were weighed against it are.
     *
     * @param picked whether the look ahead picked it just now, which may be an ordinary creature for a card that gives it haste
     */
    static void held(final Player ai, final Card c, final boolean picked) {
        final Map<String, Integer> tried = TRIED.get(ai.getGame());
        if (tried == null || !picked && !FreedCards.careful(c)) {
            return;
        }
        tried.put(holding(c), 1);
        final String when = when(ai.getGame(), null);
        tried.remove(when + "/" + state(ai) + "/haste");
        for (Card o : cards(ai)) {
            if (o != c && tried.remove(when + "/" + state(ai) + "/" + o.getId()) != null) {
                tried.computeIfPresent(when + "/" + o.getId(), (k, n) -> n > 1 ? n - 1 : null);
            }
        }
    }

    private static String holding(final Card c) {
        return "hold " + c.getGame().getPhaseHandler().getTurn() + "/" + c.getId();
    }

    /** Whether the bot has decided to keep this card for after combat. */
    static boolean waits(final Card c) {
        final Map<String, Integer> notes = TRIED.get(c.getGame());
        return notes != null && notes.containsKey(waiting(c));
    }

    private static String waiting(final Card c) {
        return "wait " + c.getGame().getPhaseHandler().getTurn() + "/" + c.getGame().getPhaseHandler().getPhase() + "/" + c.getId();
    }

    /** Whether the bot has a careful card it could play or use now: nothing else here costs any time. */
    private static List<Card> cards(final Player ai) {
        final List<Card> out = new ArrayList<>();
        if (played(ai) && FollowUp.when(ai)) {
            for (SpellAbility sa : FollowUp.elsewhere(ai)) {
                if (!FreedCards.careful(sa.getHostCard()) && !out.contains(sa.getHostCard())) {
                    out.add(sa.getHostCard());
                }
            }
        }
        for (ZoneType z : List.of(ZoneType.Hand, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile)) {
            for (Card c : ai.getCardsIn(z)) {
                if (FreedCards.careful(c)) {
                    out.add(c);
                } else if (z == ZoneType.Battlefield && (!given(c).isEmpty() || !FollowUp.shots(ai, c).isEmpty())) {
                    out.add(c);
                }
            }
        }
        return out;
    }

    /** Whether the permanent has this ability from a careful card. */
    static boolean gives(final Card c, final SpellAbility sa) {
        final Card from = sa.getGrantorStatic() != null ? sa.getGrantorStatic().getHostCard() : sa.getOriginalHost();
        return (sa.isActivatedAbility() || sa.isManaAbility()) && from != null && from != c && FreedCards.careful(from);
    }

    /** The abilities a permanent has from a careful card (Oblivion Crown on a Grizzly Bears). */
    private static List<SpellAbility> given(final Card c) {
        List<SpellAbility> out = List.of();
        for (SpellAbility sa : c.getNonManaAbilities()) {
            if (gives(c, sa)) {
                if (out.isEmpty()) {
                    out = new ArrayList<>();
                }
                out.add(sa);
            }
        }
        return out;
    }

    /**
     * As the opponent's combat begins: whether it taps a creature that could attack. Once they have attacked it is too late,
     * though the copy does as well then with the next such ability (Shoving Match, with two creatures to tap the flyers).
     */
    private static boolean tapsAttacker(final SpellAbility sa) {
        return sa.getApi() == ApiType.Tap && sa.getHostCard().getGame().getPhaseHandler().getPhase() == PhaseType.COMBAT_BEGIN
                && Aim.parts(sa).stream().flatMap(s -> s.getTargets().stream()).anyMatch(o -> o instanceof Card c && c.isCreature()
                && !c.isTapped() && c.getController().isOpponentOf(sa.getActivatingPlayer()));
    }

    /** What the play window allows: everything in the bot's own main phase, else what is as fast as an instant. */
    private static boolean window(final Player ai, final SpellAbility respondTo) {
        final Game game = ai.getGame();
        final PhaseType phase = game.getPhaseHandler().getPhase();
        if (respondTo != null) {
            return true;
        }
        if (game.getPhaseHandler().isPlayerTurn(ai)) {
            return phase == PhaseType.UPKEEP || phase == PhaseType.MAIN1 || phase == PhaseType.MAIN2 || phase == PhaseType.COMBAT_DECLARE_BLOCKERS
                    || phase == PhaseType.COMBAT_DECLARE_ATTACKERS;
        }
        return phase == PhaseType.UPKEEP || phase == PhaseType.COMBAT_BEGIN || phase == PhaseType.COMBAT_DECLARE_ATTACKERS
                || phase == PhaseType.COMBAT_DECLARE_BLOCKERS || phase == PhaseType.END_OF_TURN;
    }

    /** What the opponent has on top of the stack, for the bot to answer, or null. */
    private static SpellAbility toAnswer(final Player ai) {
        final Game game = ai.getGame();
        final SpellAbility top = game.getStack().isEmpty() ? null : game.getStack().peekAbility();
        return top != null && top.getActivatingPlayer() != null && top.getActivatingPlayer().isOpponentOf(ai)
                && (top.isSpell() || aimedAt(top, ai)) ? top : null;
    }

    /** Whether an ability is aimed at something the bot has in play: the last moment to use that (Nim Replica, shot at by a Tim). */
    private static boolean aimedAt(final SpellAbility top, final Player ai) {
        return top.isActivatedAbility() && Aim.parts(top).stream()
                .flatMap(s -> s.getTargets().stream()).anyMatch(o -> o instanceof Card c && c.isInPlay() && c.getController() == ai);
    }

    /** The play to make now, ready to go, or null. */
    static SpellAbility choose(final Player ai) {
        final Game game = ai.getGame();
        if (!ON || game.isGameOver() || game.isSimulationCopy() || !ai.isInGame()) {
            return null;
        }
        final Map<String, Integer> notes = TRIED.get(game);
        if (notes != null) {
            notes.remove(turn(ai, "pick ")); // the last one was made
        }
        final long began = Clock.begin();
        try {
            return think(ai);
        } finally {
            Clock.end(game, began);
        }
    }

    private static SpellAbility think(final Player ai) {
        final Game game = ai.getGame();
        final SpellAbility top = toAnswer(ai);
        if (!game.getStack().isEmpty() && top == null || !window(ai, top)) {
            return null;
        }
        final List<Card> cards = cards(ai);
        if (cards.isEmpty()) {
            return null;
        }
        final PhaseType phase = game.getPhaseHandler().getPhase();
        final boolean mine = game.getPhaseHandler().isPlayerTurn(ai);
        final String when = when(game, top);
        final String state = when + "/" + state(ai);
        final SpellAbility rest = goOn(ai, when);
        if (rest != null) {
            return rest;
        }
        if (Clock.up(game)) {
            return null; // the uses above need no thinking
        }
        final Map<String, Integer> tried = TRIED.computeIfAbsent(game, g -> new HashMap<>());
        final List<Way> ways = new ArrayList<>();
        final boolean landFirst = mine && phase == PhaseType.MAIN1 && top == null && land(ai);
        final BotPlayers.Controller habits = mine && top == null && phase.isMain() && ai.getController() instanceof BotPlayers.Controller b ? b : null;
        for (Card c : cards) {
            // once for each state of the board, and a few times a phase
            if (tried.containsKey(state + "/" + c.getId()) || tried.getOrDefault(when + "/" + c.getId(), 0) >= TIMES
                    || mine && top == null && phase.isMain() && tried.containsKey(holding(c))) {
                continue;
            }
            if (mine && top == null && phase.isMain() && !tried.containsKey(LAST + when) && losesHand(c, ai) && others(c, ai)) {
                // what else can be played this turn comes before what takes the hand away (Wormfang Behemoth)
                tried.put(HELD + when, 1);
                tried.put(waiting(c), 1);
                continue;
            }
            tried.put(state + "/" + c.getId(), 1);
            tried.merge(when + "/" + c.getId(), 1, Integer::sum);
            for (SpellAbility sa : plays(c, ai)) {
                if (habits != null && habits.keeps(sa)) {
                    continue; // no thinking about what its personality keeps in hand anyway
                }
                if (mine && endsTurn(sa) && phase == PhaseType.MAIN2 && top == null && !tried.containsKey(LAST + when) && others(null, ai)) {
                    // the rest of the hand first (Obeka)
                    tried.put(HELD + when, 1);
                    tried.remove(state + "/" + c.getId());
                    continue;
                }
                if (early(sa, phase, mine, top != null)) {
                    if (landFirst && sa.getPayCosts() != null && sa.getPayCosts().getTotalMana().countX() > 0) {
                        // the land first: its mana makes X bigger
                        tried.remove(state + "/" + c.getId());
                        continue;
                    }
                    ways.addAll(ways(sa, ai));
                }
            }
        }
        if (mine && phase == PhaseType.MAIN1 && top == null && !tried.containsKey(state + "/haste")) {
            tried.put(state + "/haste", 1);
            FollowUp.withHaste(ai).forEach((sa, with) -> {
                for (Way w : tried.containsKey(holding(sa.getHostCard())) || habits != null && habits.keeps(sa) ? List.<Way>of() : ways(sa, ai)) {
                    w.with = with;
                    ways.add(w);
                }
            });
        }
        if (ways.isEmpty()) {
            return null;
        }
        final Set<String> alike = new HashSet<>();
        ways.removeIf(w -> w.modes == null && !alike.add(Twins.play(w.sa, w.x, w.aim) + w.tap + w.times + w.with));
        final Way best = best(ai, ways, phase == PhaseType.MAIN1 && mine && top == null, !mine && top == null && phase != PhaseType.END_OF_TURN);
        if (best != null && best.times > 1) {
            rest(ai, new Rest(best, best.times - 1, when, List.of()));
            Repeats.set(best.sa, 1); // from here on each use is one by itself
        } else if (best != null && !best.mates.isEmpty()) {
            rest(ai, new Rest(best, 0, when, best.mates));
        }
        if (best == null) {
            for (Way w : ways) {
                if (w.full && w.modes == null) {
                    tried.put(LOOKED + state + "/" + which(w.sa, w.x, w.aim), 1);
                }
            }
        }
        return best == null ? null : best.sa;
    }

    private static final String LOOKED = "looked ";

    private static String when(final Game game, final SpellAbility top) {
        return game.getPhaseHandler().getTurn() + "/" + game.getPhaseHandler().getPhase() + (top == null ? "" : "/" + top.getId());
    }

    private static String which(final SpellAbility sa, final Integer x, final Aim.Targets t) {
        return sa.getHostCard().getId() + "/" + sa.isSpell() + "/" + sa.getOptionalCosts() + "/" + sa.getDescription() + "/" + x + "/" + Aim.code(t);
    }

    /**
     * Whether this very play has been looked at on this board already, and wasn't made. Not another one with the card
     * (Detritivore suspended), nor one there was no time for (Jolting Merfolk on the second blocker).
     */
    static boolean looked(final Player ai, final SpellAbility sa) {
        final Map<String, Integer> tried = TRIED.get(ai.getGame());
        return tried != null && tried.containsKey(LOOKED + when(ai.getGame(), toAnswer(ai)) + "/" + state(ai) + "/" + which(sa, sa.getXManaCostPaid(), Aim.now(sa)));
    }

    /** The uses still to come of an ability used several times in a row, and the moment they were meant for. */
    record Rest(Way way, int left, String when, List<String> mates) { }

    /** They are kept with the bot, so that they go when its game does. */
    private static Rest rest(final Player ai, final Rest next) {
        if (!(ai.getController() instanceof BotPlayers.Controller c)) {
            return null;
        }
        final Rest was = c.rest;
        c.rest = next;
        return was;
    }

    private static SpellAbility goOn(final Player ai, final String when) {
        final Rest r = rest(ai, null);
        if (r != null && r.when.equals(when) && !r.mates.isEmpty()) {
            return mate(ai, r);
        }
        final Aim.Targets aim = r == null || !r.when.equals(when) ? null : Repeats.next(r.way.sa, r.way.aim);
        if (aim == null || !aim.parts().stream().flatMap(m -> m.keySet().stream()).allMatch(o -> !(o instanceof Card c) || c.isInPlay())) {
            return null;
        }
        final Way way = aim == r.way.aim ? r.way : new Way(r.way.sa, r.way.x, r.way.modes, aim);
        if (!way.set()) {
            way.unset();
            return null;
        }
        Repeats.set(way.sa, 1);
        if (!way.sa.canPlay() || !SimFallback.payable(way.sa, ai)) {
            way.unset();
            return null;
        }
        if (r.left > 1) {
            rest(ai, new Rest(way, r.left - 1, when, List.of()));
        }
        return way.sa;
    }

    /** The next creature's shot of the volley the look ahead saw win, ready to go; null once they are done or can't be made. */
    private static SpellAbility mate(final Player ai, final Rest r) {
        for (int i = 0; i < r.mates.size(); i++) {
            for (Card c : ai.getCardsIn(ZoneType.Battlefield)) {
                for (SpellAbility sa : r.mates.get(i).startsWith(c.getId() + ":") ? c.getNonManaAbilities() : List.<SpellAbility>of()) {
                    sa.setActivatingPlayer(ai);
                    if (!FollowUp.forTheTurn(sa) || !sa.canPlay() || !SimFallback.payable(sa, ai)) {
                        continue;
                    }
                    for (Aim.Targets t : Aim.all(sa, ai, 40)) {
                        if (r.mates.get(i).equals(LongLook.shot(sa, t)) && Aim.set(sa, t)) {
                            if (i + 1 < r.mates.size()) {
                                rest(ai, new Rest(r.way, 0, r.when, r.mates.subList(i + 1, r.mates.size())));
                            }
                            return sa;
                        }
                    }
                    Aim.clear(sa);
                }
            }
        }
        return null;
    }

    /** A gain about as good as a card. */
    private static final int GOOD = 40;

    private static final String HELD = "held ";
    private static final String LAST = "last ";

    /** In the second main phase, with nothing else to play: a card held back for the rest of the hand has its turn now. */
    static boolean nothingElse(final Player ai) {
        final Map<String, Integer> tried = TRIED.get(ai.getGame());
        final String when = ai.getGame().getPhaseHandler().getTurn() + "/" + ai.getGame().getPhaseHandler().getPhase();
        return tried != null && ai.getGame().getPhaseHandler().getPhase() == PhaseType.MAIN2 && tried.containsKey(HELD + when)
                && tried.put(LAST + when, 1) == null;
    }

    private static final java.util.regex.Pattern HAND = java.util.regex.Pattern.compile(
            "(exile|discard) (all (the )?cards (from|in) )?your hand", java.util.regex.Pattern.CASE_INSENSITIVE);

    /** A permanent or spell in hand that takes the rest of the hand away as it is played. */
    private static boolean losesHand(final Card c, final Player ai) {
        return c.isInZone(ZoneType.Hand) && c.isPermanent() && HAND.matcher(c.getOracleText()).find()
                && c.getOracleText().indexOf("enters") < c.getOracleText().toLowerCase(java.util.Locale.ROOT).indexOf("your hand")
                && c.getOracleText().contains("enters");
    }

    /** A sorcery that draws a card, in the second main phase with nothing else to do with the mana (False Dawn): waiting gains nothing. */
    private static boolean cantrip(final SpellAbility sa, final Player ai) {
        final Card c = sa.getHostCard();
        if (!sa.isSpell() || !c.isSorcery() || !ai.getGame().getPhaseHandler().is(PhaseType.MAIN2, ai) || others(c, ai)
                || sa.getPayCosts() == null || !sa.getPayCosts().hasOnlySpecificCostType(CostPartMana.class)) {
            return false;
        }
        // nor while an instant in hand needs the mana (Gaea's Blessing with a Counterspell)
        final int mana = ComputerUtilMana.getAvailableManaEstimate(ai);
        for (Card o : ai.getCardsIn(ZoneType.Hand)) {
            if (o != c && LongLook.instant(o) && o.getCMC() <= mana && o.getCMC() + c.getCMC() > mana) {
                return false;
            }
        }
        boolean draws = false;
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.Discard || s.getApi() == ApiType.Sacrifice) {
                return false; // it has a price
            }
            draws |= s.getApi() == ApiType.Draw && "You".equals(s.getParamOrDefault("Defined", "You")) && !s.usesTargeting();
        }
        return draws;
    }

    /** Whether one copy of the turn shows what the play does: no coin, no card that is another one in each deal. */
    static boolean certain(final SpellAbility sa) {
        return !LongLook.unseen(sa) && !LongLook.draws(sa) && !Luck.repeats(sa) && !sa.getHostCard().hasKeyword(Keyword.CASCADE);
    }

    /** Whether it has a price that comes after this turn's combat: a skipped turn (Chronatog), its own end (Crazed Armodon). */
    private static boolean pricedLater(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.hasParam("AtEOT") || s.getApi() == ApiType.SkipTurn || s.getApi() == ApiType.DelayedTrigger) {
                return true;
            }
        }
        return LongLook.deep(sa.getHostCard());
    }

    /** Whether the bot can still play a land, or cast another card and this one too. */
    private static boolean others(final Card c, final Player ai) {
        if (land(ai)) {
            return true;
        }
        final int mana = ComputerUtilMana.getAvailableManaEstimate(ai);
        for (Card o : ai.getCardsIn(ZoneType.Hand)) {
            if (o != c && !o.isLand() && o.getCMC() + (c == null ? 0 : c.getCMC()) <= mana && o.isPermanent()
                    && o.getSpellAbilities().stream().anyMatch(sa -> sa.isSpell() && SimFallback.payable(sa, ai))) {
                return true;
            }
        }
        return false;
    }

    /** Whether the bot is about to play a land: it hasn't this turn, and has one in hand. */
    private static boolean land(final Player ai) {
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (c.isLand() && ai.canPlayLand(c, false, null)) {
                return true;
            }
        }
        return false;
    }

    /** Whether this moment is one to think of the play at: some moments are only for what must come then. */
    private static boolean early(final SpellAbility sa, final PhaseType phase, final boolean mine, final boolean answer) {
        if (answer) {
            return true;
        }
        if (mine && endsTooSoon(sa, phase)) {
            return false;
        }
        if (mine && phase == PhaseType.UPKEEP) {
            // only what can be done in no other step (Armageddon Clock), or changes the draw to come (Ring of Ma'ruf)
            return replacesDraw(sa) || sa.isActivatedAbility() && sa.getRestrictions() != null && sa.getRestrictions().getPhases() != null
                    && sa.getRestrictions().getPhases().contains(PhaseType.UPKEEP);
        }
        if (mine && phase == PhaseType.COMBAT_DECLARE_ATTACKERS) {
            // cards for this step alone (Tears of Rage): others wait for the blocks
            return sa.getRestrictions() != null && sa.getRestrictions().getPhases() != null
                    && sa.getRestrictions().getPhases().contains(PhaseType.COMBAT_DECLARE_ATTACKERS) || beforeBlocks(sa);
        }
        if (!mine && phase == PhaseType.UPKEEP) {
            // before the draw and the lands are used: a lock for the turn, or what must come in the upkeep
            if (locks(sa)) {
                return true;
            }
            return sa.isSpell() && sa.getApi() == ApiType.Charm
                    || sa.getRestrictions() != null && (sa.getRestrictions().getOpponentTurn() || sa.getRestrictions().getPhases() != null);
        }
        return true;
    }

    /** "The next time you would draw a card this turn": too late once the bot has drawn. */
    private static boolean replacesDraw(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            for (String name : s.getParamOrDefault("ReplacementEffects", "").split(",")) {
                if (s.getSVar(name.trim()).contains("Event$ Draw |") && !sa.usesTargeting()) {
                    return true;
                }
            }
        }
        return false;
    }

    /** Something that keeps a creature already attacking from being blocked: too soon in the main phase, too late after the blocks. */
    private static boolean beforeBlocks(final SpellAbility sa) {
        boolean attacking = false;
        boolean unblockable = false;
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            attacking |= (s.getParamOrDefault("ConditionPresent", "") + s.getParamOrDefault("ValidTgts", "")).contains("attacking");
            for (String name : s.getParamOrDefault("StaticAbilities", "").split(",")) {
                unblockable |= s.getSVar(name.trim()).contains("CantBlockBy");
            }
            unblockable |= s.getParamOrDefault("KW", "").contains("Unblockable");
        }
        return attacking && unblockable;
    }

    /** Whether a careful card has a say in the attack to come: a creature that could attack, or a spell for attackers. */
    static boolean wantsAttack(final Player ai) {
        return ON && (ai.getCreaturesInPlay().stream().anyMatch(c -> LongLook.caution(c) && forge.game.combat.CombatUtil.canAttack(c))
                || trick(ai));
    }

    /** A careful spell in hand that is about the attackers (Tears of Rage), and the mana for it. */
    static boolean trick(final Player ai) {
        for (Card c : ai.getCardsIn(ZoneType.Hand)) {
            if (!FreedCards.careful(c) || c.isPermanent()) {
                continue;
            }
            for (SpellAbility sa : c.getSpellAbilities()) {
                if (sa.isSpell() && aboutAttackers(sa) && SimFallback.payable(sa, ai)) {
                    return true;
                }
            }
        }
        return false;
    }

    private static boolean aboutAttackers(final SpellAbility sa) {
        if (sa.getRestrictions() != null && sa.getRestrictions().getPhases() != null
                && sa.getRestrictions().getPhases().contains(PhaseType.COMBAT_DECLARE_ATTACKERS) || beforeBlocks(sa)) {
            return true;
        }
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if ((s.getParamOrDefault("ValidCards", "") + s.getParamOrDefault("RepeatCards", "")).contains("attacking")) {
                return true;
            }
        }
        return false;
    }

    static boolean endsTurn(final SpellAbility sa) {
        return sa.getApi() == ApiType.EndTurn;
    }

    /** The bot ends its own turn (Obeka) only when it has fought and played what it wanted to. */
    static boolean endsTooSoon(final SpellAbility sa, final PhaseType phase) {
        return endsTurn(sa) && phase != PhaseType.MAIN2 && sa.getHostCard().getGame().getPhaseHandler().isPlayerTurn(sa.getActivatingPlayer());
    }

    /** Something that hampers the opponent's turn if it comes before their draw: a tap, a lock, a land taken away. */
    static boolean locks(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (sa.isSpell() ? UPKEEP.contains(s.getApi()) : TAPS.contains(s.getApi())
                    || s.usesTargeting() && s.getParamOrDefault("ValidTgts", "").contains("Land")) {
                return true;
            }
        }
        return false;
    }

    private static final Set<ApiType> TAPS = java.util.EnumSet.of(ApiType.Tap, ApiType.TapAll, ApiType.TapOrUntap,
            ApiType.TapOrUntapAll, ApiType.SkipPhase, ApiType.SkipTurn);

    private static final Set<ApiType> UPKEEP = java.util.EnumSet.of(ApiType.Tap, ApiType.TapAll, ApiType.TapOrUntap,
            ApiType.TapOrUntapAll, ApiType.Effect, ApiType.RearrangeTopOfLibrary, ApiType.Dig, ApiType.SkipPhase, ApiType.SkipTurn);

    /** The board in a few numbers: a card is thought about again when they change. */
    private static String state(final Player ai) {
        final StringBuilder sb = new StringBuilder();
        for (Player p : ai.getGame().getPlayers()) {
            int untapped = 0;
            int counters = 0;
            for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
                untapped += c.isTapped() ? 0 : 1;
                counters += c.getCounters().size() + c.getNetPower();
            }
            sb.append(p.getLife()).append(',').append(p.getCardsIn(ZoneType.Hand).size()).append(',')
                    .append(p.getCardsIn(ZoneType.Battlefield).size()).append(',').append(untapped).append(',').append(counters)
                    .append(',').append(p.getCardsIn(ZoneType.Graveyard).size()).append(';');
        }
        return sb.append(ai.getLandsPlayedThisTurn()).toString();
    }

    /** Whether the card does something as it is turned face up (Shaper Parasite): casting it face down is a way to play it. */
    private static boolean turnsUp(final Card c) {
        return c.getTriggers().stream().anyMatch(t -> t.getMode() == forge.game.trigger.TriggerType.TurnFaceUp);
    }

    /** Everything the bot could do with the card now, other than play it as a land or, for most, face down. */
    private static List<SpellAbility> plays(final Card c, final Player ai) {
        final List<SpellAbility> out = new ArrayList<>();
        // an X Forge's own logic left behind makes a cost that counts it look unpayable (Nahiri's Wrath)
        for (SpellAbility sa : c.getSpellAbilities()) {
            sa.setXManaCostPaid(null);
        }
        final List<SpellAbility> all = FreedCards.careful(c) ? c.getAllPossibleAbilities(ai, false)
                : !c.isInPlay() ? FollowUp.elsewhere(c, ai) : given(c).isEmpty() ? FollowUp.shots(ai, c) : given(c);
        for (SpellAbility sa : all) {
            // what makes mana but is aimed too uses the stack, whatever Forge calls it (Witch Engine)
            if (sa.isLandAbility() || sa.isManaAbility() && Aim.parts(sa).isEmpty() || (sa.isCastFaceDown() ? !turnsUp(c) : sa.getApi() == null) || sa.isTrigger()) {
                continue;
            }
            sa.setActivatingPlayer(ai);
            final Integer x = sa.getXManaCostPaid();
            sa.setXManaCostPaid(null);
            boolean ok;
            try {
                ok = sa.canPlay() && SimFallback.payable(sa, ai) && !UpkeepGate.blocks(sa);
            } catch (RuntimeException ex) {
                ok = false;
            }
            if (ok) {
                out.add(sa);
            } else {
                sa.setXManaCostPaid(x);
            }
            // with an optional cost too, which may be what makes it castable now (Breaking Wave as though it had flash)
            if (sa.isSpell()) {
                // kicker, buyback, entwine: one at a time
                for (OptionalCostValue v : GameActionUtil.getOptionalCostValues(sa)) {
                    final SpellAbility more = GameActionUtil.addOptionalCosts(sa, List.of(v));
                    more.setActivatingPlayer(ai);
                    if (more != sa && more.canPlay() && SimFallback.payable(more, ai)) {
                        out.add(more);
                    }
                }
            }
        }
        return out;
    }

    // the ways to play one ability ------------------------------------------------------------------------------------

    private static List<Way> ways(final SpellAbility sa, final Player ai) {
        final List<Way> out = new ArrayList<>();
        for (Integer x : xs(sa, ai)) {
            if (x != null) {
                sa.setXManaCostPaid(x);
                if (!SimFallback.payable(sa, ai)) {
                    continue;
                }
            }
            if (sa.getApi() == ApiType.Charm && !sa.isEntwine()) {
                for (List<AbilitySub> modes : modes(sa)) {
                    chain(sa, modes);
                    for (Aim.Targets t : Aim.all(sa, ai, 16)) {
                        out.add(new Way(sa, x, modes, t));
                    }
                }
                sa.setSubAbility(null);
                sa.setChosenList(null);
                continue;
            }
            if (sa.getApi() == ApiType.Charm) {
                chain(sa, CharmEffect.makePossibleOptions(sa));
                final List<AbilitySub> all = new ArrayList<>(sa.getChosenList());
                for (Aim.Targets t : Aim.all(sa, ai, 16)) {
                    out.add(new Way(sa, x, all, t));
                }
                sa.setSubAbility(null);
                sa.setChosenList(null);
                continue;
            }
            final boolean words = WordLogic.changes(sa);
            for (Aim.Targets t : Aim.all(sa, ai, 40)) {
                if (words && !WordLogic.sensible(sa, t) || x != null && shrinksForNothing(sa, x, ai, t)) {
                    continue;
                }
                out.add(new Way(sa, x, null, t));
                for (int n : x == null && !sa.isSpell() ? Repeats.counts(sa, t, ai) : List.<Integer>of()) {
                    final Way w = new Way(sa, null, null, t);
                    w.times = n;
                    out.add(w);
                }
                if (usesLands(sa) && ai.getGame().getPhaseHandler().getPhase().isMain()) {
                    final Way w = new Way(sa, x, null, t);
                    w.tap = true;
                    out.add(w);
                }
            }
        }
        sa.setXManaCostPaid(null);
        return out;
    }

    /**
     * Whether "-X/-X until end of turn" does nothing at all: X is 0, or after combat it doesn't kill (Taigam, tapped for it,
     * can't block any more).
     */
    private static boolean shrinksForNothing(final SpellAbility sa, final int x, final Player ai, final Aim.Targets t) {
        if (sa.getApi() != ApiType.Pump || !"-X".equals(sa.getParam("NumDef")) || sa.getSubAbility() != null || sa.hasParam("KW")) {
            return false;
        }
        final PhaseType phase = ai.getGame().getPhaseHandler().getPhase();
        if (x == 0) {
            return true;
        }
        if (phase != PhaseType.UPKEEP && phase != PhaseType.MAIN2 && phase != PhaseType.END_OF_TURN) {
            return false;
        }
        return !t.parts().isEmpty() && t.parts().get(0).keySet().stream().noneMatch(o -> o instanceof Card c && c.getNetToughness() - c.getDamage() <= x);
    }

    /** The modes to choose: every set of as many as the card lets the bot take, a dozen at most. */
    private static List<List<AbilitySub>> modes(final SpellAbility sa) {
        final List<AbilitySub> all = CharmEffect.makePossibleOptions(sa);
        final List<List<AbilitySub>> out = new ArrayList<>();
        final int most = Math.min(all.size(), AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParamOrDefault("CharmNum", "1"), sa));
        final int least = sa.hasParam("MinCharmNum")
                ? AbilityUtils.calculateAmount(sa.getHostCard(), sa.getParam("MinCharmNum"), sa) : most;
        for (int bits = 1; bits < 1 << Math.min(all.size(), 8); bits++) {
            final int n = Integer.bitCount(bits);
            if (n < least || n > most) {
                continue;
            }
            final List<AbilitySub> pick = new ArrayList<>();
            for (int i = 0; i < all.size(); i++) {
                if ((bits & 1 << i) != 0) {
                    pick.add(all.get(i));
                }
            }
            out.add(pick);
        }
        out.sort((a, b) -> Integer.compare(b.size(), a.size()));
        return out.size() > 16 ? out.subList(0, 16) : out;
    }

    /** No X: null. Else the values of X to try, from the most the bot can pay. */
    static List<Integer> xs(final SpellAbility sa, final Player ai) {
        final List<Integer> out = new ArrayList<>();
        if (sa.getPayCosts() == null) {
            out.add(null);
            return out;
        }
        int max = -1;
        boolean life = false;
        boolean other = false;
        final String svar = sa.getSVar("X").isEmpty() ? sa.getHostCard().getSVar("X") : sa.getSVar("X");
        // an X the card itself counts is no choice (the pins on Voodoo Doll: none yet, and nothing to pay)
        if (sa.getPayCosts().getTotalMana().countX() > 0 && (svar.isEmpty() || svar.startsWith("Count$xPaid"))) {
            sa.setXManaCostPaid(null);
            max = ComputerUtilMana.determineLeftoverMana(sa, ai, false);
        }
        for (CostPart part : sa.getPayCosts().getCostParts()) {
            if (!"X".equals(part.getAmount()) || !"Count$xPaid".equals(sa.getSVar("X").isEmpty() ? sa.getHostCard().getSVar("X") : sa.getSVar("X"))) {
                continue;
            }
            final int most;
            if (part instanceof CostPayLife) {
                most = ai.getLife() - 1;
                life = true;
            } else if (part instanceof CostDiscard) {
                most = count(ai, ZoneType.Hand, part, sa);
            } else if (part instanceof CostSacrifice || part instanceof CostTapType || part instanceof CostReturn) {
                most = count(ai, ZoneType.Battlefield, part, sa);
            } else if (part instanceof CostExile e && !e.getFrom().isEmpty()) {
                // "from your graveyard and/or the battlefield" (The Enigma Jewel's craft)
                most = e.getFrom().stream().mapToInt(z -> count(ai, z, part, sa)).sum();
            } else if (part instanceof CostRemoveCounter r) {
                most = sa.getHostCard().getCounters(r.counter);
            } else {
                continue;
            }
            max = max < 0 ? most : Math.min(max, most);
            other = true;
        }
        if (max < 0) {
            out.add(null);
            return out;
        }
        final Set<Integer> values = new LinkedHashSet<>();
        if (life) {
            // enough to win now, or a little
            for (Player o : ai.getOpponents()) {
                values.add(o.getLife());
                for (Card c : ai.getCreaturesInPlay()) {
                    values.add(o.getLife() - c.getNetPower());
                }
            }
            values.addAll(List.of(1, 2, 3, 4, 5, 6, 8, 10, max));
        } else {
            for (int x = max; x >= 1; x -= max > 14 && x < max - 2 ? 2 : 1) {
                values.add(x);
            }
            // "any number of": none is a number too (Devouring Rage without a Spirit)
            if (other || sa.getHostCard().getOracleText().contains("X or less") || sa.getHostCard().getOracleText().contains("mana value X")) {
                values.add(0);
            }
        }
        // "craft with four or more": Forge lets the bot pay with none
        final int least = sa.getPayCosts().getCostMana() == null ? 0 : sa.getPayCosts().getCostMana().getXMin();
        for (int x : values) {
            if (x >= least && x <= max && out.size() < 14 && !(life && x == 0)) {
                out.add(x);
            }
        }
        return out;
    }

    private static int count(final Player ai, final ZoneType zone, final CostPart part, final SpellAbility sa) {
        // "discard X cards at random": any card will do (Devastating Dreams)
        final String type = "Random".equals(part.getType()) ? "Card" : part.getType();
        int n = CardLists.getValidCards(ai.getCardsIn(zone), type.split(";"), ai, sa.getHostCard(), sa).size();
        if (zone == ZoneType.Hand && sa.isSpell() && ai.getCardsIn(zone).contains(sa.getHostCard()) && "Card".equals(type)) {
            n--;
        }
        return n;
    }

    // choosing --------------------------------------------------------------------------------------------------------

    /**
     * The answers to what the card asks that do best this turn, for the ways that ask: with Forge's answers all of them
     * may look alike, and the one that wins never be looked at any further.
     */
    private static void reply(final Player ai, final List<Way> scored, final LongLook look) {
        final List<Way> ask = scored.stream().filter(w -> w.asked.stream().anyMatch(q -> !q.options().isEmpty())).toList();
        // with few ways the look ahead finds the answers itself
        if (ask.size() <= FULL) {
            return;
        }
        int left = REPLIES;
        final int share = Math.max(5, REPLIES / ask.size());
        for (Way w : ask) {
            if (left <= 0 || look.late(SCORING) || !w.set()) {
                w.unset();
                continue;
            }
            int mine = Math.min(left, share);
            left -= mine;
            for (int round = 0; round < 3 && mine > 0; round++) {
                Map<String, String> better = null;
                List<Choices.Question> next = null;
                for (Choices.Question q : w.asked) {
                    if (w.with.containsKey(q.key())) {
                        continue;
                    }
                    for (String option : q.options()) {
                        if (mine-- <= 0 || look.late(SCORING)) {
                            break;
                        }
                        final Map<String, String> with = new LinkedHashMap<>(w.with);
                        with.put(q.key(), option);
                        final List<Choices.Question> asked = new ArrayList<>();
                        final int score = SimFallback.playOut(ai.getGame(), ai, w.sa, w.sa.getHostCard(), true, with, asked);
                        if (score > w.score) {
                            w.score = score;
                            better = with;
                            next = asked;
                        }
                    }
                }
                if (better == null) {
                    break;
                }
                w.with = better;
                w.asked = next;
            }
            w.unset();
        }
    }

    private static final Set<ApiType> HURTS = java.util.EnumSet.of(ApiType.DealDamage, ApiType.Destroy, ApiType.Tap);

    /** Which of two ways as good this turn is looked at first: what hurts is for the opponent's creatures, before the time is up. */
    private static int theirs(final Way w, final Player ai) {
        int n = 0;
        for (Map<forge.game.GameObject, Integer> part : HURTS.contains(w.sa.getApi()) ? w.aim.parts() : List.<Map<forge.game.GameObject, Integer>>of()) {
            for (forge.game.GameObject o : part.keySet()) {
                n += o instanceof Card c ? !c.getController().isOpponentOf(ai) ? -1 : c.isCreature() ? 2 : 1 : o instanceof Player p && p.isOpponentOf(ai) ? 1 : 0;
            }
        }
        return n;
    }

    private static Way best(final Player ai, final List<Way> ways, final boolean firstMain, final boolean theirs) {
        final Game game = ai.getGame();
        final LongLook look = new LongLook(ai);
        // the copies of this turn are shared out evenly over what there is to try
        final Map<SpellAbility, List<Way>> bySa = new LinkedHashMap<>();
        for (Way w : ways) {
            bySa.computeIfAbsent(w.sa, s -> new ArrayList<>()).add(w);
        }
        final List<Way> scored = new ArrayList<>();
        // the longer look needs the better part of the time: what isn't scored by then is left out
        final Object cut = AITimeoutTracker.arm(look.deadline(SCORING), false);
        try {
            int left = COPIES;
            for (int i = 0; left > 0 && i < COPIES; i++) {
                boolean any = false;
                for (List<Way> list : bySa.values()) {
                    if (i >= list.size() || left <= 0 || look.late(SCORING)) {
                        continue;
                    }
                    any = true;
                    final Way w = list.get(i);
                    if (!w.set()) {
                        w.unset();
                        continue;
                    }
                    left--;
                    w.asked = new ArrayList<>();
                    try {
                        w.score = SimFallback.playOut(game, ai, w.sa, w.sa.getHostCard(), true, Map.of(), w.asked);
                    } finally {
                        w.unset();
                    }
                    if (w.score != Integer.MIN_VALUE) {
                        scored.add(w);
                    }
                }
                if (!any) {
                    break;
                }
            }
            if (scored.isEmpty()) {
                return null;
            }
            scored.sort((a, b) -> a.score != b.score ? Integer.compare(b.score, a.score) : Integer.compare(theirs(b, ai), theirs(a, ai)));
            reply(ai, scored, look);
        } finally {
            AITimeoutTracker.disarm(cut);
        }
        if (DEBUG) {
            scored.sort((a, b) -> Integer.compare(b.score, a.score));
            System.out.println("[careful] turn " + game.getPhaseHandler().getTurn() + " " + game.getPhaseHandler().getPhase() + ": "
                    + scored.size() + " of " + ways.size() + " ways" + (look.late(SCORING) ? " (cut short)" : "") + ", best "
                    + scored.stream().limit(6).map(w -> w + ": " + w.score).toList());
        }
        // the best of this turn, but the best way of each ability among them, and of each choice of modes
        final Map<String, Way> kinds = new LinkedHashMap<>();
        scored.sort((a, b) -> Integer.compare(b.score, a.score));
        for (Way w : scored) {
            kinds.putIfAbsent(System.identityHashCode(w.sa) + "/" + (w.modes == null ? "" : w.modes.stream()
                    .map(m -> m.getSVar("CharmOrder")).toList()), w);
        }
        final Set<Way> pick = new LinkedHashSet<>(kinds.values().stream().limit(LOOKS - 2).toList());
        for (Way w : scored) {
            if (pick.size() >= LOOKS) {
                break;
            }
            pick.add(w);
        }
        // an ability used on the way to an attack that is planned already (Jolting Merfolk: cast to tap two blockers) starts
        // from that attack, or the time runs out before it is found again
        for (Way w : pick) {
            if (w.with.isEmpty() && w.sa.isActivatedAbility() && game.getPhaseHandler().is(PhaseType.MAIN1, ai)) {
                final Map<String, String> plan = new LinkedHashMap<>(Choices.planned(ai, w.sa.getHostCard().getId()));
                plan.keySet().removeIf(k -> !k.contains("|attack|"));
                w.with = plan;
            }
        }
        final List<Way> looked = new ArrayList<>();
        for (Way w : pick) {
            if (look.late(looked.isEmpty() ? 1 : LOOKING)) {
                break;
            }
            w.gain = w.set() ? look.first(w.sa, w.with) : Integer.MIN_VALUE;
            final boolean wins = w.gain != Integer.MIN_VALUE && look.wins(w.sa);
            w.unset();
            if (DEBUG) {
                System.out.println("[careful]   " + w + " first " + w.gain);
            }
            if (w.gain != Integer.MIN_VALUE) {
                looked.add(w);
            }
            if (wins) {
                break; // no other way does better than to win this turn
            }
        }
        looked.sort((a, b) -> Integer.compare(b.gain, a.gain));
        if (looked.size() > 1 && (looked.size() > FULL || LongLook.robs(looked.get(0).sa)) && LongLook.draws(looked.get(0).sa)) {
            // which way is best in one deal is a matter of the card it happens to draw there, or of the hand it robs: a second one
            // before the rest are dropped, or the time is up (Gaea's Blessing: two creatures back or all three; Abandon Hope)
            for (Way w : looked.subList(0, Math.min(6, looked.size()))) {
                final int second = w.set() ? look.second(w.sa, w.with) : Integer.MIN_VALUE;
                w.unset();
                w.gain = second == Integer.MIN_VALUE ? w.gain : (w.gain + second) / 2;
            }
            looked.sort((a, b) -> Integer.compare(b.gain, a.gain));
        }
        Way best = null;
        int bestGain = Integer.MIN_VALUE;
        List<Integer> bestEach = List.of();
        final Map<Card, Integer> bases = new HashMap<>();
        Map<String, String> answers = Map.of();
        for (Way w : looked.subList(0, Math.min(FULL, looked.size()))) {
            if (!w.set()) {
                w.unset();
                continue;
            }
            look.share(Math.min(FULL, looked.size()) - looked.indexOf(w));
            int gain = look.gain(w.sa, LongLook.DEALS, w.with);
            w.full = gain != Integer.MIN_VALUE;
            final Map<String, String> with = look.answers();
            final List<Integer> each = look.each();
            if (!w.with.isEmpty() && w.sa.isSpell() && !FreedCards.careful(w.sa.getHostCard()) && !with.entrySet().containsAll(w.with.entrySet())) {
                gain = Integer.MIN_VALUE; // the creature alone is not for this class to cast
            }
            // in its own upkeep there is no later, and the mana is there again next turn: a little is enough, if it never
            // does harm (Grim Reminder back in hand, though a Hypnotic Specter may take it)
            final boolean chance = gain > 0 && !theirs && game.getPhaseHandler().is(PhaseType.UPKEEP, ai) && w.sa.isActivatedAbility()
                    && each.stream().allMatch(d -> d >= 0);
            if (gain >= 0 && gain < LongLook.bar(w.sa) && (chance || cantrip(w.sa, ai) || Repeats.strands(w.sa, w.times) || Shield.first(ai, w.sa) || look.now(w.sa) || w.sa.isSpell() && look.winsAnyway()
                    && !LongLook.deep(w.sa.getHostCard()) // whose price comes after this turn's copy ends (Plague Reaver)
                    && w.score - bases.computeIfAbsent(w.sa.getHostCard(), h -> SimFallback.playOut(game, ai, null, h, true)) >= SURE)) {
                gain = LongLook.bar(w.sa);
            }
            // out of time, one deal says too little against a way seen in several (Abandon Hope for one card, not for three)
            final boolean ahead = best == null || !(look.late() && each.size() < Math.min(LongLook.DEALS, bestEach.size()))
                    && (bestGain == LongLook.bar(best.sa) || gain == LongLook.bar(w.sa) ? gain > bestGain : LongLook.ahead(each, bestEach) > 0);
            if (gain >= LongLook.bar(w.sa) && ahead && firstMain && !ai.getCreaturesInPlay().isEmpty()
                    && look.betterLater(w.sa)) {
                // better after combat: it is looked at again then
                if (DEBUG) {
                    System.out.println("[careful]   " + w + " waits for the second main phase");
                }
                TRIED.computeIfAbsent(game, g -> new HashMap<>()).put(waiting(w.sa.getHostCard()), 1);
                gain = Integer.MIN_VALUE;
            }
            if (gain >= LongLook.bar(w.sa) && ahead && look.crowdsOut(w.sa)) {
                if (DEBUG) {
                    System.out.println("[careful]   " + w + " waits for the next turn");
                }
                gain = Integer.MIN_VALUE;
            }
            if (gain >= LongLook.bar(w.sa) && ahead && theirs && !tapsAttacker(w.sa) && look.betterAtAttack(w.sa)) {
                // once they have attacked they can't think better of it (Trickery Charm on the blocker)
                if (DEBUG) {
                    System.out.println("[careful]   " + w + " waits for the attack");
                }
                gain = Integer.MIN_VALUE;
            }
            if (gain >= LongLook.bar(w.sa) && ahead && theirs && !tapsAttacker(w.sa) && look.canWait(w.sa)) {
                // as good at the end of the opponent's turn: until then something better to do with it may come up
                if (DEBUG) {
                    System.out.println("[careful]   " + w + " waits for the end step");
                }
                gain = Integer.MIN_VALUE;
            }
            w.unset();
            if (gain >= LongLook.bar(w.sa) && ahead) {
                best = w;
                bestGain = gain;
                bestEach = each;
                answers = with;
            }
        }
        if (best != null && best.sa.isActivatedAbility() && bestGain < GOOD) {
            // a small use now, with the big one still to come in the copy, looks better than the big one now; and so again the
            // next time (Taigam: one point off the Craw Wurm, and the Hypnotic Specter lives on)
            int most = best.set() ? look.only(best.sa, answers) : Integer.MIN_VALUE;
            best.unset();
            for (Way w : looked.subList(0, Math.min(5, looked.size()))) {
                if (w == best || most == Integer.MIN_VALUE || w.gain < 0 || w.sa.getHostCard() != best.sa.getHostCard() || !w.set()) {
                    w.unset();
                    continue;
                }
                final int only = look.only(w.sa, w.with);
                if (only > most + LongLook.bar(w.sa) * 2 && look.gain(w.sa, 2, w.with) >= 0) {
                    best = w;
                    most = only;
                    answers = look.answers();
                }
                w.unset();
            }
        }
        final Way w0 = scored.get(0);
        if (best == null && looked.isEmpty() && look.late() && certain(w0.sa)
                && (w0.score > WON || game.getPhaseHandler().is(PhaseType.COMBAT_DECLARE_BLOCKERS) && !pricedLater(w0.sa))) {
            // no time for a longer look, but it wins this turn; or in a fight that is about to be fought, where what it does
            // this turn says most of it (Oblivion Crown's three discards, after a long turn)
            final Way w = w0;
            final int base = SimFallback.playOut(game, ai, null, w.sa.getHostCard(), true);
            if (base != Integer.MIN_VALUE && base <= WON && (long) w.score - base >= SURE) {
                best = w;
                bestGain = (int) Math.min(Integer.MAX_VALUE, (long) w.score - base);
                answers = w.with;
            }
        }
        if (best == null) {
            return null;
        }
        if (!best.set()) {
            best.unset();
            return null;
        }
        best.aimModes();
        best.mates = best.times == 1 && best.sa.isActivatedAbility() && FollowUp.forTheTurn(best.sa) ? look.after(best.sa, answers) : List.of();
        look.answers(answers);
        look.plan(best.sa.getHostCard(), best.sa);
        played(ai, best.sa);
        if (best.tap) {
            FLOATS.remove(best.sa);
            tapLands(ai);
        }
        if (DEBUG) {
            System.out.println("[careful] plays " + best + " for " + bestGain + " with " + answers);
        }
        return best;
    }
}
