package planes.server.ai;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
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
        /** Whether the bot taps all its lands for mana first: the spell untaps them (Early Harvest). */
        boolean tap;
        int score;
        int gain = Integer.MIN_VALUE;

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
            if (x != null) {
                sa.setXManaCostPaid(x);
            }
            if (modes == null) {
                return Aim.set(sa, aim);
            }
            chain(sa, modes);
            return Aim.set(sa, aim);
        }

        void unset() {
            FLOATS.remove(sa);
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
            return (tap ? "all mana, then " : "") + sa.getHostCard() + (sa.isSpell() ? "" : " (ability)") + (x == null ? "" : " X=" + x)
                    + (modes == null ? "" : " modes " + modes.stream().map(m -> m.getSVar("CharmOrder")).toList()) + " " + aim;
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

    private static boolean untapsLands(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.UntapAll && (s.getParamOrDefault("ValidCards", "").contains("Land")
                    || s.getParamOrDefault("ValidCards", "").contains("Permanent"))) {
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

    /** Whether the bot has a careful card it could play or use now: nothing else here costs any time. */
    private static List<Card> cards(final Player ai) {
        final List<Card> out = new ArrayList<>();
        for (ZoneType z : List.of(ZoneType.Hand, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile)) {
            for (Card c : ai.getCardsIn(z)) {
                if (FreedCards.careful(c)) {
                    out.add(c);
                } else if (z == ZoneType.Battlefield && !given(c).isEmpty()) {
                    out.add(c);
                }
            }
        }
        return out;
    }

    /** The abilities a permanent has from a careful card (Oblivion Crown on a Grizzly Bears). */
    private static List<SpellAbility> given(final Card c) {
        List<SpellAbility> out = List.of();
        for (SpellAbility sa : c.getNonManaAbilities()) {
            final Card from = sa.getGrantorStatic() != null ? sa.getGrantorStatic().getHostCard() : sa.getOriginalHost();
            if (sa.isActivatedAbility() && from != null && from != c && FreedCards.careful(from)) {
                if (out.isEmpty()) {
                    out = new ArrayList<>();
                }
                out.add(sa);
            }
        }
        return out;
    }

    /** What the play window allows: everything in the bot's own main phase, else what is as fast as an instant. */
    private static boolean window(final Player ai, final SpellAbility respondTo) {
        final Game game = ai.getGame();
        final PhaseType phase = game.getPhaseHandler().getPhase();
        if (respondTo != null) {
            return true;
        }
        if (game.getPhaseHandler().isPlayerTurn(ai)) {
            return phase == PhaseType.MAIN1 || phase == PhaseType.MAIN2 || phase == PhaseType.COMBAT_DECLARE_BLOCKERS
                    || phase == PhaseType.COMBAT_DECLARE_ATTACKERS;
        }
        return phase == PhaseType.UPKEEP || phase == PhaseType.COMBAT_BEGIN || phase == PhaseType.COMBAT_DECLARE_ATTACKERS
                || phase == PhaseType.COMBAT_DECLARE_BLOCKERS || phase == PhaseType.END_OF_TURN;
    }

    /** What the opponent has on top of the stack, for the bot to answer, or null. */
    private static SpellAbility toAnswer(final Player ai) {
        final Game game = ai.getGame();
        final SpellAbility top = game.getStack().isEmpty() ? null : game.getStack().peekAbility();
        return top != null && top.isSpell() && top.getActivatingPlayer() != null && top.getActivatingPlayer().isOpponentOf(ai) ? top : null;
    }

    /** The play to make now, ready to go, or null. */
    static SpellAbility choose(final Player ai) {
        final Game game = ai.getGame();
        if (!ON || game.isGameOver() || game.isSimulationCopy() || !ai.isInGame()) {
            return null;
        }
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
        final String when = game.getPhaseHandler().getTurn() + "/" + phase + (top == null ? "" : "/" + top.getId());
        final String state = when + "/" + state(ai);
        final Map<String, Integer> tried = TRIED.computeIfAbsent(game, g -> new HashMap<>());
        final List<Way> ways = new ArrayList<>();
        for (Card c : cards) {
            // once for each state of the board, and a few times a phase
            if (tried.containsKey(state + "/" + c.getId()) || tried.getOrDefault(when + "/" + c.getId(), 0) >= TIMES) {
                continue;
            }
            tried.put(state + "/" + c.getId(), 1);
            tried.merge(when + "/" + c.getId(), 1, Integer::sum);
            for (SpellAbility sa : plays(c, ai)) {
                if (early(sa, phase, mine, top != null)) {
                    ways.addAll(ways(sa, ai));
                }
            }
        }
        if (ways.isEmpty()) {
            return null;
        }
        return best(ai, ways, phase == PhaseType.MAIN1 && mine && top == null);
    }

    /** Whether this moment is one to think of the play at: some moments are only for what must come then. */
    private static boolean early(final SpellAbility sa, final PhaseType phase, final boolean mine, final boolean answer) {
        if (answer) {
            return true;
        }
        if (mine && phase == PhaseType.COMBAT_DECLARE_ATTACKERS) {
            // cards for this step alone (Tears of Rage): others wait for the blocks
            return sa.getRestrictions() != null && sa.getRestrictions().getPhases() != null
                    && sa.getRestrictions().getPhases().contains(PhaseType.COMBAT_DECLARE_ATTACKERS);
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

    /** Everything the bot could do with the card now, other than play it as a land or face down. */
    private static List<SpellAbility> plays(final Card c, final Player ai) {
        final List<SpellAbility> out = new ArrayList<>();
        final List<SpellAbility> all = FreedCards.careful(c) ? c.getAllPossibleAbilities(ai, false) : given(c);
        for (SpellAbility sa : all) {
            if (sa.isLandAbility() || sa.isManaAbility() || sa.isCastFaceDown() || sa.getApi() == null || sa.isTrigger()) {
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
            for (Aim.Targets t : Aim.all(sa, ai, 40)) {
                out.add(new Way(sa, x, null, t));
                if (untapsLands(sa) && ai.getGame().getPhaseHandler().getPhase().isMain()) {
                    final Way w = new Way(sa, x, null, t);
                    w.tap = true;
                    out.add(w);
                }
            }
        }
        sa.setXManaCostPaid(null);
        return out;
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
    private static List<Integer> xs(final SpellAbility sa, final Player ai) {
        final List<Integer> out = new ArrayList<>();
        if (sa.getPayCosts() == null) {
            out.add(null);
            return out;
        }
        int max = -1;
        boolean life = false;
        if (sa.getPayCosts().getTotalMana().countX() > 0) {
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
                most = count(ai, e.getFrom().get(0), part, sa);
            } else if (part instanceof CostRemoveCounter r) {
                most = sa.getHostCard().getCounters(r.counter);
            } else {
                continue;
            }
            max = max < 0 ? most : Math.min(max, most);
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
            if (sa.getHostCard().getOracleText().contains("X or less") || sa.getHostCard().getOracleText().contains("mana value X")) {
                values.add(0);
            }
        }
        for (int x : values) {
            if (x >= 0 && x <= max && out.size() < 14 && !(life && x == 0)) {
                out.add(x);
            }
        }
        return out;
    }

    private static int count(final Player ai, final ZoneType zone, final CostPart part, final SpellAbility sa) {
        int n = CardLists.getValidCards(ai.getCardsIn(zone), part.getType().split(";"), ai, sa.getHostCard(), sa).size();
        if (zone == ZoneType.Hand && sa.isSpell() && ai.getCardsIn(zone).contains(sa.getHostCard()) && "Card".equals(part.getType())) {
            n--;
        }
        return n;
    }

    // choosing --------------------------------------------------------------------------------------------------------

    private static SpellAbility best(final Player ai, final List<Way> ways, final boolean firstMain) {
        final Game game = ai.getGame();
        final LongLook look = new LongLook(ai);
        final int base = SimFallback.playOut(game, ai, null, null, true);
        // the copies of this turn are shared out evenly over what there is to try
        final Map<SpellAbility, List<Way>> bySa = new LinkedHashMap<>();
        for (Way w : ways) {
            bySa.computeIfAbsent(w.sa, s -> new ArrayList<>()).add(w);
        }
        final List<Way> scored = new ArrayList<>();
        int left = COPIES;
        for (int i = 0; left > 0 && i < COPIES; i++) {
            boolean any = false;
            for (List<Way> list : bySa.values()) {
                if (i >= list.size() || left <= 0) {
                    continue;
                }
                any = true;
                final Way w = list.get(i);
                if (!w.set()) {
                    w.unset();
                    continue;
                }
                left--;
                w.score = SimFallback.playOut(game, ai, w.sa, w.sa.getHostCard(), true);
                w.unset();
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
        if (DEBUG) {
            scored.sort((a, b) -> Integer.compare(b.score, a.score));
            System.out.println("[careful] turn " + game.getPhaseHandler().getTurn() + " " + game.getPhaseHandler().getPhase() + ": "
                    + scored.size() + " of " + ways.size() + " ways, this turn " + base + ", best " + scored.stream().limit(6)
                    .map(w -> w + ": " + w.score).toList());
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
        final List<Way> looked = new ArrayList<>();
        for (Way w : pick) {
            if (look.late()) {
                break;
            }
            w.gain = w.set() ? look.first(w.sa) : Integer.MIN_VALUE;
            w.unset();
            if (DEBUG) {
                System.out.println("[careful]   " + w + " first " + w.gain);
            }
            if (w.gain != Integer.MIN_VALUE) {
                looked.add(w);
            }
        }
        looked.sort((a, b) -> Integer.compare(b.gain, a.gain));
        Way best = null;
        int bestGain = Integer.MIN_VALUE;
        final Map<Card, Integer> bases = new HashMap<>();
        Map<String, String> answers = Map.of();
        for (Way w : looked.subList(0, Math.min(FULL, looked.size()))) {
            if (!w.set()) {
                w.unset();
                continue;
            }
            int gain = look.gain(w.sa, LongLook.DEALS, null);
            final Map<String, String> with = look.answers();
            if (gain >= 0 && gain < LongLook.bar(w.sa) && (look.now(w.sa) || w.sa.isSpell() && look.winsAnyway()
                    && w.score - bases.computeIfAbsent(w.sa.getHostCard(), h -> SimFallback.playOut(game, ai, null, h, true)) >= SURE)) {
                gain = LongLook.bar(w.sa);
            }
            if (gain >= LongLook.bar(w.sa) && gain > bestGain && firstMain && !ai.getCreaturesInPlay().isEmpty()
                    && look.betterLater(w.sa)) {
                // better after combat: it is looked at again then
                if (DEBUG) {
                    System.out.println("[careful]   " + w + " waits for the second main phase");
                }
                gain = Integer.MIN_VALUE;
            }
            w.unset();
            if (gain >= LongLook.bar(w.sa) && gain > bestGain) {
                best = w;
                bestGain = gain;
                answers = with;
            }
        }
        if (best == null || !best.set()) {
            return null;
        }
        look.answers(answers);
        look.plan(best.sa.getHostCard());
        if (best.tap) {
            FLOATS.remove(best.sa);
            tapLands(ai);
        }
        if (DEBUG) {
            System.out.println("[careful] plays " + best + " for " + bestGain + " with " + answers);
        }
        return best.sa;
    }
}
