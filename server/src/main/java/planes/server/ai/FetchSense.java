package planes.server.ai;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

import forge.ai.DomainLands;
import forge.ai.simulation.RampPlan;
import forge.card.CardStateName;
import forge.card.MagicColor;
import forge.card.mana.ManaCost;
import forge.card.mana.ManaCostShard;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CardCollectionView;
import forge.game.card.CardUtil;
import forge.game.cost.CostSacrifice;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Which basic land to search for (see {@link PlaySense#FETCH_COLOR}). Forge counts the lands of each basic type and divides
 * by what is wanted in whole numbers, so one Plains is as good as none, and the tie goes to the first type in the order
 * white, blue, black, red, green: with two Plains in play and nothing that makes red or green, a bot of a red, green and
 * white deck took its third Plains with Sylvan Reclamation and lost with seven cards in hand.
 *
 * One object belongs to one player's controller in one game, so nothing it remembers reaches another game.
 */
final class FetchSense {
    private static final int COLORS = MagicColor.WUBRG.length;
    /** What a card in hand counts when it could be cast within two turns, and when it is further away. */
    private static final double SOON = 2, LATER = 0.5;
    /** The library counts as this many average cards: the ones the player will draw before it matters no more. */
    private static final double DRAWS = 5;
    /** How much better another land has to be: about what two more castable cards in the library are worth. */
    private static final double CLEARLY = 0.25;

    /** The search that is going on, and what it has taken so far: the cards only move when all are chosen. */
    private SpellAbility search;
    private final List<Card> taken = new ArrayList<>();

    FetchSense() { }

    /** A better basic land than the one Forge picked while searching, or that one. */
    Card better(final Card picked, final CardCollection fetchList, final SpellAbility sa, final Player me) {
        if (sa != search) {
            search = sa;
            taken.clear();
        }
        // the same ability may be used again later: what it took then has left the library, or can be found again
        taken.removeIf(c -> fetchList.contains(c) || !me.getCardsIn(ZoneType.Library).contains(c));
        final Card choice = choose(picked, fetchList, sa, me);
        taken.add(choice);
        return choice;
    }

    private Card choose(final Card picked, final CardCollection fetchList, final SpellAbility sa, final Player me) {
        final int from = basicColor(picked, me);
        if (from < 0 || !forMana(sa) || me.isControlled()) {
            return picked;
        }
        final Card[] options = new Card[COLORS];
        final int[] copies = new int[COLORS];
        boolean any = false;
        for (Card c : fetchList) {
            final int i = basicColor(c, me);
            if (i < 0) {
                continue;
            }
            copies[i]++;
            // a deck of snow lands wants its snow lands
            if (i != from && (options[i] == null || options[i].isSnow() != picked.isSnow() && c.isSnow() == picked.isSnow())) {
                options[i] = c;
                any = true;
            }
        }
        // Forge has its own answer for decks that count basic land types, and for Valakut, which wants Mountains
        if (!any || DomainLands.wantsNewBasicLandTypes(me) || RampPlan.isValakutDeck(me)) {
            return picked;
        }
        final Sources sources = new Sources(me, taken);
        final int[] have = sources.with(picked, from);
        List<Need> needs = null;
        double best = 0;
        Card choice = picked;
        for (int i = 0; i < COLORS; i++) {
            if (options[i] == null || have[i] > 0) {
                continue; // only for a colour the bot can't make yet
            }
            // Myriad Landscape: the second land has to share the first one's type, a single Mountain would cost a land
            if (sa.hasParam("ShareLandType") && copies[i] < Math.min(2, copies[from])) {
                continue;
            }
            if (needs == null) {
                needs = needs(me);
                best = value(needs, have) + CLEARLY;
            }
            final double v = value(needs, sources.with(options[i], i));
            if (v > best) {
                best = v;
                choice = options[i];
            }
        }
        return choice;
    }

    /** Which colour (in the order of {@link MagicColor#WUBRG}) a basic land in the player's own library makes; -1 for any other card. */
    private static int basicColor(final Card c, final Player me) {
        if (!c.isBasicLand() || !c.isInZone(ZoneType.Library) || !me.equals(c.getOwner())) {
            return -1;
        }
        int found = -1;
        for (int i = 0; i < COLORS; i++) {
            if (c.getType().hasSubtype(MagicColor.Constant.BASIC_LANDS.get(i))) {
                if (found >= 0) {
                    return -1;
                }
                found = i;
            }
        }
        return found; // Wastes has no basic land type
    }

    /**
     * The land is searched for to be used: it goes to the battlefield, the hand or (first half of Cultivate) the top of the library.
     * Not when somebody else gets it: Verdant Mastery hands one of the lands it found to an opponent.
     */
    private static boolean forMana(final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.ChangeZone || sa.hasParam("GainControl")
                || sa.hasParam("AILogic") && !"ConsiderRamp".equals(sa.getParam("AILogic"))) {
            return false;
        }
        return switch (sa.getParamOrDefault("Destination", "")) {
            case "Battlefield", "Hand" -> true;
            case "Library" -> !sa.getParamOrDefault("LibraryPosition", "0").startsWith("-");
            default -> false;
        };
    }

    /**
     * What makes the player's colours: the lands in play and in hand, the lands this search has already taken, and mana rocks.
     * Creatures don't count (a Birds of Paradise is no reason to go without the colour), nor does what is used up at once
     * (Treasure, Lotus Petal). Mana the land may only spend on some spells does count, so the bot then leaves Forge's choice alone.
     */
    private static final class Sources {
        /** Tainted Wood: black or green, but only with a Swamp. */
        private record Conditional(int permanent, boolean[] colors, String[] present, Card host, SpellAbility ability, boolean met) { }

        private final Player me;
        private final List<boolean[]> permanents = new ArrayList<>();
        private final List<Conditional> conditionals = new ArrayList<>();

        Sources(final Player me, final List<Card> taken) {
            this.me = me;
            final List<Card> mine = new ArrayList<>();
            for (Card c : me.getCardsIn(ZoneType.Battlefield)) {
                mine.add(c);
            }
            for (Card c : me.getCardsIn(ZoneType.Hand)) {
                if (c.isLand()) {
                    mine.add(c);
                }
            }
            mine.addAll(taken);
            for (Card c : mine) {
                if (c.isLand() || !c.isCreature()) {
                    add(c, mine);
                }
            }
        }

        private void add(final Card c, final List<Card> mine) {
            final boolean[] always = new boolean[COLORS];
            permanents.add(always);
            for (SpellAbility ab : c.getManaAbilities()) {
                if (ab.getPayCosts() != null && ab.getPayCosts().hasSpecificCostType(CostSacrifice.class)) {
                    continue;
                }
                if (ab.getActivatingPlayer() != me) {
                    ab.setActivatingPlayer(me); // conditions on the ability ask who uses it (a stolen land still names its old controller)
                }
                final boolean[] colors = colors(ab);
                if (ab.hasParam("IsPresent") && "GE1".equals(ab.getParamOrDefault("PresentCompare", "GE1"))) {
                    final String[] present = ab.getParam("IsPresent").split(",");
                    boolean met = false;
                    for (Card other : mine) {
                        met |= other.isValid(present, me, c, ab);
                    }
                    conditionals.add(new Conditional(permanents.size() - 1, colors, present, c, ab, met));
                } else {
                    merge(always, colors);
                }
            }
        }

        /**
         * The colours an ability makes. Forge's exact answer looks through every card of the game for effects that change the
         * mana, a tenth of a millisecond for each land; only abilities that depend on something (Reflecting Pool, Nykthos) need it.
         */
        private static boolean[] colors(final SpellAbility ab) {
            final boolean[] colors = new boolean[COLORS];
            final String produced = ab.getParamOrDefault("Produced", "Special");
            final boolean plain = ab.getApi() == ApiType.Mana && !ab.hasParam("Amount") && !produced.contains("Chosen")
                    && !produced.contains("Special") && (ab.getSubAbility() == null || ab.getSubAbility().getManaPart() == null);
            final Set<String> names = plain ? Set.of() : CardUtil.canProduce(6, ab, new HashSet<>());
            for (int i = 0; i < COLORS; i++) {
                colors[i] = plain ? ab.canProduce(MagicColor.toShortString(MagicColor.WUBRG[i]))
                        : names.contains(MagicColor.toLongString(MagicColor.WUBRG[i]));
            }
            return colors;
        }

        private static void merge(final boolean[] into, final boolean[] more) {
            for (int i = 0; i < COLORS; i++) {
                into[i] |= more[i];
            }
        }

        /** How many permanents make each colour once this basic land is there too. */
        int[] with(final Card basic, final int color) {
            final List<boolean[]> all = new ArrayList<>();
            for (boolean[] p : permanents) {
                all.add(p.clone());
            }
            for (Conditional c : conditionals) {
                if (c.met || basic.isValid(c.present, me, c.host, c.ability)) {
                    merge(all.get(c.permanent), c.colors);
                }
            }
            final int[] n = new int[COLORS];
            n[color]++;
            for (boolean[] p : all) {
                for (int i = 0; i < COLORS; i++) {
                    if (p[i]) {
                        n[i]++;
                    }
                }
            }
            return n;
        }
    }

    /** The coloured part of a mana cost: symbols of one colour, hybrid symbols (one entry each), and how much the card matters. */
    record Need(int[] symbols, List<Integer> hybrids, double weight) { }

    /** What the player wants to cast: the hand and the commander first, then what is left in the deck. */
    private static List<Need> needs(final Player me) {
        final List<Need> needs = new ArrayList<>();
        final int soon = me.getLandsInPlay().size() + 2;
        for (Card c : me.getCardsIn(ZoneType.Hand)) {
            addNeeds(needs, c, 0, soon, 0);
        }
        for (Card c : me.getCardsIn(ZoneType.Command)) {
            if (c.isCommander()) {
                addNeeds(needs, c, 2 * me.getCommanderCast(c), soon, 0);
            }
        }
        // only which cards are still in there, which the deck list tells any player, never their order
        final CardCollectionView library = me.getCardsIn(ZoneType.Library);
        for (Card c : library) {
            addNeeds(needs, c, 0, soon, DRAWS / library.size());
        }
        return needs;
    }

    /** Adds what a card costs; a weight of 0 means that it is at hand and counts by how soon it can be cast. */
    private static void addNeeds(final List<Need> needs, final Card c, final int tax, final int soon, final double weight) {
        if (c.isLand()) {
            return;
        }
        final List<ManaCost> costs = new ArrayList<>();
        if (c.hasState(CardStateName.LeftSplit) && c.hasState(CardStateName.RightSplit)) {
            costs.add(c.getState(CardStateName.LeftSplit).getManaCost());
            costs.add(c.getState(CardStateName.RightSplit).getManaCost());
        } else {
            costs.add(c.getManaCost());
        }
        for (ManaCost cost : costs) {
            if (cost != null && !cost.isNoCost()) {
                final double w = weight > 0 ? weight : cost.getCMC() + tax <= soon ? SOON : LATER;
                final Need need = need(cost, w / costs.size());
                if (need != null) {
                    needs.add(need);
                }
            }
        }
    }

    /** The colours a mana cost can't do without; null if there are none. Phyrexian mana and {2/W} can be paid without the colour. */
    static Need need(final ManaCost cost, final double weight) {
        final int[] symbols = new int[COLORS];
        final List<Integer> hybrids = new ArrayList<>();
        boolean any = false;
        for (ManaCostShard shard : cost) {
            final int mask = shard.getColorMask();
            if (mask == 0 || shard.isGeneric() || shard.isPhyrexian() || shard.isColorless()) {
                continue;
            }
            any = true;
            if (Integer.bitCount(mask) > 1) {
                hybrids.add(mask);
                continue;
            }
            for (int i = 0; i < COLORS; i++) {
                if (mask == MagicColor.WUBRG[i]) {
                    symbols[i]++;
                }
            }
        }
        return any ? new Need(symbols, hybrids, weight) : null;
    }

    /** How well the sources pay for the cards: 2 for a card whose colours are all there, less for each symbol that is missing. */
    static double value(final List<Need> needs, final int[] sources) {
        double sum = 0;
        for (Need need : needs) {
            int missing = 0;
            for (int i = 0; i < COLORS; i++) {
                missing += Math.max(0, need.symbols[i] - sources[i]);
            }
            for (int mask : need.hybrids) {
                boolean paid = false;
                for (int i = 0; i < COLORS; i++) {
                    paid |= (mask & MagicColor.WUBRG[i]) != 0 && sources[i] > 0;
                }
                missing += paid ? 0 : 1;
            }
            sum += need.weight * (missing == 0 ? 2 : 1 - missing);
        }
        return sum;
    }
}
