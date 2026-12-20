package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.card.CardRules;
import forge.card.CardType;
import forge.card.ICardFace;
import forge.deck.CommanderBracketCalculator;
import forge.deck.Deck;
import forge.deck.io.DeckSerializer;
import forge.item.PaperCard;
import forge.localinstance.properties.ForgeConstants;
import forge.util.FileUtil;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.TreeSet;
import java.util.concurrent.ConcurrentHashMap;

/**
 * How strong a deck is, as a score from 0 to 100 and a power tier from 1 (casual) to 5 (elite), so that harder
 * AIs can bring stronger decks.
 *
 * <p>The score is worked out from the cards, with nothing typed in by hand, so new decks get rated too:
 * <ul>
 *   <li><b>Card quality</b> (the biggest part): how many of the well-known cube lists Forge ships (res/cube:
 *       vintage, legacy, modern, Arena cubes...) hold each card. A card in ten of them is a known staple; a card
 *       in none is a role-player. Pauper and peasant cubes are left out (they are lists of commons).</li>
 *   <li><b>Commander bracket</b>: Forge's own bracket check (Game Changers, two-card combos, extra turns, mass
 *       land denial), and the number of Game Changers.</li>
 *   <li><b>Interaction and engine</b>: removal and counterspells, card draw, ramp and tutors, as shares of the deck.</li>
 *   <li><b>Speed</b>: the average mana value of the spells.</li>
 *   <li><b>AI fit</b>: cards Forge marks as ones its AI can't play well (AI:RemoveDeck) take points off, since
 *       an AI pilots the deck.</li>
 * </ul>
 *
 * <p>Tiers are by rank inside a pool, a fifth of the pool each, so each tier always has decks in it: Commander
 * decks against Forge's 184 Commander precons, 60-card decks against Forge's 1,145 quest opponent decks
 * (res/quest/duels). Those quest decks already carry a difficulty from their authors (easy, medium, hard, very
 * hard), which counts for half of their rank. A deck outside the pools (one of the player's own) gets the tier its
 * score would have in the pool.
 */
final class DeckPower {
    static final String DUEL = "duel:";
    static final int TIERS = 5;
    static final String[] TIER_NAMES = {"Casual", "Focused", "Strong", "Tuned", "Elite"};

    private DeckPower() { }

    /** The deck tiers an AI of this skill level brings, lowest first (see AiSkill). */
    static int[] tiersFor(int level) {
        return switch (Math.max(1, Math.min(6, level))) {
            case 1 -> new int[] {1, 2};
            case 2 -> new int[] {1, 2};
            case 3 -> new int[] {2, 3};
            case 4 -> new int[] {3, 4};
            case 5 -> new int[] {3, 4, 5};
            default -> new int[] {4, 5};
        };
    }

    static String tierName(int tier) {
        return TIER_NAMES[Math.max(1, Math.min(TIERS, tier)) - 1];
    }

    // ------------------------------------------------------------------ one deck's rating

    static final class Rating {
        /** 0 to 100. */
        double score;
        /** 1 to 5 (0 until the pool is known). */
        int tier;
        /** Commander bracket 1-5 (Forge's check); 0 for a 60-card deck. */
        int bracket;
        int gameChangers;
        double quality, avgManaValue;
        int cards, spells, creatures, removal, draw, ramp, tutors, aiUnfit;
        /** "aggressive", "balanced" or "defensive": how the deck wants to be played. */
        String style;
        /** The author's difficulty of a quest deck (1 easy .. 4 very hard), 0 for others. */
        int authorDifficulty;
        /** The value the pool ranks by. */
        double rank;

        JsonObject toJson() {
            JsonObject o = new JsonObject();
            o.addProperty("score", Math.round(score));
            o.addProperty("tier", tier);
            o.addProperty("tierName", tierName(tier));
            if (bracket > 0) {
                o.addProperty("bracket", bracket);
                o.addProperty("gameChangers", gameChangers);
            }
            o.addProperty("style", style);
            o.addProperty("quality", Math.round(quality * 100));
            o.addProperty("avgManaValue", Math.round(avgManaValue * 100) / 100.0);
            o.addProperty("removal", removal);
            o.addProperty("draw", draw);
            o.addProperty("ramp", ramp);
            o.addProperty("tutors", tutors);
            o.addProperty("aiUnfit", aiUnfit);
            if (authorDifficulty > 0) {
                o.addProperty("authorDifficulty", authorDifficulty);
            }
            return o;
        }
    }

    /** Ratings already worked out, by deck (decks are kept by Forge's storage, so the same object comes back). */
    private static final Map<Deck, Rating> CACHE = Collections.synchronizedMap(new java.util.WeakHashMap<>());

    /** A deck's rating, with its tier among the decks of its kind (Commander or 60-card). */
    static Rating rate(Deck d) {
        if (d == null) {
            return null;
        }
        Rating r = CACHE.get(d);
        if (r == null) {
            r = score(d, isCommander(d));
            CACHE.put(d, r);
        }
        if (r.tier == 0) {
            Pool p = isCommander(d) ? commanderPool() : duelPool();
            r.tier = p.tierOf(r.rank > 0 ? r.rank : r.score);
        }
        return r;
    }

    static boolean isCommander(Deck d) {
        return !DeckLibrary.commanders(d).isEmpty();
    }

    // ------------------------------------------------------------------ card data

    private static volatile Map<String, Integer> cubeCounts;
    private static volatile int cubeLists;
    private static volatile Set<String> gameChangerNames;

    /** How many of Forge's cube lists hold each card (by lower-case name). */
    private static Map<String, Integer> cubeCounts() {
        if (cubeCounts == null) {
            synchronized (DeckPower.class) {
                if (cubeCounts == null) {
                    Map<String, Integer> m = new HashMap<>();
                    int lists = 0;
                    File[] files = new File(ForgeConstants.DECK_CUBE_DIR).listFiles((dir, n) -> n.endsWith(".dck"));
                    for (File f : files == null ? new File[0] : files) {
                        String n = f.getName().toLowerCase(Locale.ROOT);
                        if (n.contains("pauper") || n.contains("peasant")) {
                            continue; // lists of commons
                        }
                        lists++;
                        Set<String> seen = new TreeSet<>();
                        boolean main = false;
                        for (String line : FileUtil.readFile(f)) {
                            String t = line.trim();
                            if (t.startsWith("[")) {
                                main = t.equalsIgnoreCase("[main]");
                                continue;
                            }
                            if (!main || t.isEmpty() || t.startsWith("#")) {
                                continue;
                            }
                            String name = t.replaceFirst("^\\d+\\s+", "");
                            int bar = name.indexOf('|');
                            if (bar >= 0) {
                                name = name.substring(0, bar);
                            }
                            int slash = name.indexOf(" // ");
                            if (slash >= 0) {
                                name = name.substring(0, slash);
                            }
                            seen.add(name.trim().toLowerCase(Locale.ROOT));
                        }
                        for (String s : seen) {
                            m.merge(s, 1, Integer::sum);
                        }
                    }
                    cubeLists = lists;
                    cubeCounts = m;
                }
            }
        }
        return cubeCounts;
    }

    private static Set<String> gameChangers() {
        if (gameChangerNames == null) {
            Set<String> s = new TreeSet<>();
            for (String line : FileUtil.readFile(ForgeConstants.COMMANDER_BRACKET_GAMECHANGERS_FILE)) {
                int hash = line.indexOf('#');
                String t = (hash < 0 ? line : line.substring(0, hash)).trim();
                if (!t.isEmpty()) {
                    s.add(t.toLowerCase(Locale.ROOT));
                }
            }
            gameChangerNames = s;
        }
        return gameChangerNames;
    }

    /** Cube lists a card is in that make it a known staple. */
    static final int STAPLE_LISTS = 12;

    /** 0 to 1: how well-known a card is as a strong card. */
    static double quality(PaperCard pc) {
        String name = pc.getRules().getMainPart().getName().toLowerCase(Locale.ROOT);
        Integer n = cubeCounts().get(name);
        if (n == null) {
            n = cubeCounts().get(pc.getName().toLowerCase(Locale.ROOT));
        }
        return n == null ? 0 : Math.min(1.0, n / (double) STAPLE_LISTS);
    }

    // ------------------------------------------------------------------ what a card does (from its script)

    private static boolean has(String s, String what) {
        return s.contains(what);
    }

    private static List<String> lines(CardRules r) {
        List<String> l = new ArrayList<>();
        for (ICardFace f : new ICardFace[] {r.getMainPart(), r.getOtherPart()}) {
            if (f == null) {
                continue;
            }
            for (String a : f.getAbilities()) {
                l.add(a);
            }
            for (String t : f.getTriggers()) {
                l.add(t);
            }
            l.addAll(variableLines(f));
        }
        return l;
    }

    /** SVars hold the effects of triggers ("TrigDraw:DB$ Draw | ..."). */
    private static List<String> variableLines(ICardFace f) {
        List<String> l = new ArrayList<>();
        if (f.getVariables() != null) {
            for (Map.Entry<String, String> e : f.getVariables()) {
                l.add(e.getValue());
            }
        }
        return l;
    }

    static boolean isRemoval(String a) {
        if (has(a, "$ Destroy") || has(a, "$ Counter ") || has(a, "$ Counter|") || a.matches(".*\\$ Counter\\s*$")
                || has(a, "$ DamageAll") || has(a, "$ Fight")) {
            return true;
        }
        if ((has(a, "$ ChangeZone") || has(a, "$ ChangeZoneAll")) && has(a, "Origin$ Battlefield")
                && (has(a, "Destination$ Exile") || has(a, "Destination$ Hand") || has(a, "Destination$ Library"))
                && (has(a, "ValidTgts$") || has(a, "ChangeType$"))) {
            return true;
        }
        if (has(a, "$ DealDamage") && has(a, "ValidTgts$") && (has(a, "Creature") || has(a, "Any"))) {
            return true;
        }
        return has(a, "$ Sacrifice") && (has(a, "Defined$ Opponent") || has(a, "ValidTgts$ Player") || has(a, "Defined$ Player.Opponent"));
    }

    static boolean isDraw(String a) {
        return has(a, "$ Draw") || has(a, "$ Dig ") || has(a, "$ Dig|") || has(a, "$ Connive");
    }

    static boolean isTutor(String a) {
        return has(a, "$ ChangeZone") && has(a, "Origin$ Library") && has(a, "Destination$ Hand")
                && !has(a, "ChangeType$ Land") && !has(a, "ChangeType$ Basic") && !has(a, "ChangeType$ Plains")
                && !has(a, "ChangeType$ Island") && !has(a, "ChangeType$ Swamp") && !has(a, "ChangeType$ Mountain")
                && !has(a, "ChangeType$ Forest");
    }

    static boolean isRamp(String a, CardType type) {
        if (has(a, "$ ChangeZone") && has(a, "Origin$ Library") && has(a, "Destination$ Battlefield")
                && (has(a, "Land") || has(a, "Basic"))) {
            return true;
        }
        return !type.isLand() && has(a, "AB$ Mana");
    }

    // ------------------------------------------------------------------ the score

    static Rating score(Deck d, boolean commander) {
        Rating r = new Rating();
        double qSum = 0, cmcSum = 0;
        int qCount = 0;
        Set<String> gc = gameChangers();
        for (Map.Entry<PaperCard, Integer> e : d.getAllCardsInASinglePool(true, false)) {
            PaperCard pc = e.getKey();
            int n = e.getValue();
            CardRules rules = pc.getRules();
            CardType type = rules.getType();
            r.cards += n;
            if (type.isBasicLand()) {
                continue;
            }
            qSum += quality(pc) * n;
            qCount += n;
            if (gc.contains(rules.getMainPart().getName().toLowerCase(Locale.ROOT)) || gc.contains(pc.getName().toLowerCase(Locale.ROOT))) {
                r.gameChangers += n;
            }
            if (type.isLand()) {
                continue;
            }
            r.spells += n;
            cmcSum += rules.getManaCost().getCMC() * (double) n;
            if (type.isCreature()) {
                r.creatures += n;
            }
            if (rules.getAiHints() != null && rules.getAiHints().getRemAIDecks()) {
                r.aiUnfit += n;
            }
            boolean rem = false, drw = false, tut = false, rmp = false;
            for (String a : lines(rules)) {
                rem |= isRemoval(a);
                drw |= isDraw(a);
                tut |= isTutor(a);
                rmp |= isRamp(a, type);
            }
            if (rem) {
                r.removal += n;
            }
            if (drw) {
                r.draw += n;
            }
            if (tut) {
                r.tutors += n;
            }
            if (rmp) {
                r.ramp += n;
            }
        }
        r.quality = qCount == 0 ? 0 : qSum / qCount;
        r.avgManaValue = r.spells == 0 ? 0 : cmcSum / r.spells;
        double per = 100.0 / Math.max(1, r.cards);

        double s = 0;
        // card quality: up to 45 (an average card in 6 of the 12 staple lists is a very strong deck)
        s += 45 * Math.min(1.0, r.quality / 0.5);
        // interaction: removal and counterspells, up to 14 (about 12 in a 100-card deck, 8 in a 60-card one)
        s += 14 * Math.min(1.0, r.removal * per / (commander ? 12.0 : 14.0));
        // card draw, up to 9
        s += 9 * Math.min(1.0, r.draw * per / 10.0);
        // ramp (Commander: up to 7) and tutors (up to 5)
        if (commander) {
            s += 7 * Math.min(1.0, r.ramp * per / 12.0);
        }
        s += 5 * Math.min(1.0, r.tutors * per / 4.0);
        // speed: up to 10, from a low average mana value of the spells
        double fast = commander ? 4.2 : 3.6;
        s += 10 * clamp((fast - r.avgManaValue) / 1.6);
        if (commander) {
            r.bracket = Math.max(1, CommanderBracketCalculator.getBracket(d));
            // Game Changers (up to 10) and the bracket's combos and extra turns
            s += Math.min(10, 2.5 * r.gameChangers);
            if (r.bracket >= 4) {
                s += 6;
            } else if (r.bracket >= 3) {
                s += 3;
            }
        } else {
            s += 10 * Math.min(1.0, r.quality / 0.5); // 60-card decks: no bracket, quality counts a little more
        }
        // AI fit: cards Forge's AI can't play well
        s -= 30 * (r.spells == 0 ? 0 : r.aiUnfit / (double) r.spells);
        r.score = Math.max(0, Math.min(100, s));
        r.style = styleOf(r, commander);
        return r;
    }

    private static double clamp(double x) {
        return Math.max(0, Math.min(1, x));
    }

    /** How the deck wants to be played: fast and full of creatures is aggressive, slow and reactive is defensive. */
    static String styleOf(Rating r, boolean commander) {
        double creatures = r.spells == 0 ? 0 : r.creatures / (double) r.spells;
        double answers = r.spells == 0 ? 0 : (r.removal + r.draw) / (double) r.spells;
        double fast = commander ? 3.3 : 2.6;
        if (r.avgManaValue <= fast && creatures >= 0.42) {
            return AiSkill.AGGRESSIVE;
        }
        if (creatures < 0.3 && answers >= 0.3) {
            return AiSkill.DEFENSIVE;
        }
        return AiSkill.BALANCED;
    }

    // ------------------------------------------------------------------ pools

    /** The decks one kind of game picks from, ranked, with the score lines between tiers. */
    static final class Pool {
        final List<String> ids = new ArrayList<>();
        final List<Deck> decks = new ArrayList<>();
        final List<Rating> ratings = new ArrayList<>();
        /** cut[i]: the lowest rank of tier i + 2. */
        final double[] cut = new double[TIERS - 1];

        int tierOf(double rank) {
            int t = 1;
            for (double c : cut) {
                if (rank >= c) {
                    t++;
                }
            }
            return t;
        }

        void rankAll() {
            List<Double> ranks = new ArrayList<>();
            for (Rating r : ratings) {
                ranks.add(r.rank > 0 ? r.rank : r.score);
            }
            Collections.sort(ranks);
            for (int i = 0; i < cut.length && !ranks.isEmpty(); i++) {
                cut[i] = ranks.get(Math.min(ranks.size() - 1, (int) Math.round(ranks.size() * (i + 1) / (double) TIERS)));
            }
            for (Rating r : ratings) {
                r.tier = tierOf(r.rank > 0 ? r.rank : r.score);
            }
        }
    }

    private static volatile Pool commanders, duels;

    /** Forge's Commander precons, rated. */
    static Pool commanderPool() {
        if (commanders == null) {
            synchronized (DeckPower.class) {
                if (commanders == null) {
                    Pool p = new Pool();
                    List<String> names = new ArrayList<>(DeckLibrary.precons().getItemNames());
                    Collections.sort(names, String.CASE_INSENSITIVE_ORDER);
                    for (String n : names) {
                        Deck d = DeckLibrary.precons().get(n);
                        if (d == null || !isCommander(d)) {
                            continue;
                        }
                        Rating r = score(d, true);
                        CACHE.put(d, r);
                        p.ids.add(DeckLibrary.PRECON + n);
                        p.decks.add(d);
                        p.ratings.add(r);
                    }
                    p.rankAll();
                    commanders = p;
                }
            }
        }
        return commanders;
    }

    private static final Map<String, Integer> DIFFICULTY = Map.of("easy", 1, "medium", 2, "hard", 3, "very hard", 4);

    /** Forge's quest opponent decks (60-card), rated: half by the cards, half by their authors' difficulty. */
    static Pool duelPool() {
        if (duels == null) {
            synchronized (DeckPower.class) {
                if (duels == null) {
                    Pool p = new Pool();
                    File[] files = new File(ForgeConstants.DEFAULT_DUELS_DIR).listFiles((dir, n) -> n.endsWith(".dck"));
                    if (files != null) {
                        Arrays.sort(files);
                    }
                    for (File f : files == null ? new File[0] : files) {
                        try {
                            Deck d = DeckSerializer.fromFile(f);
                            if (d == null || d.getMain().countAll() < 40 || isCommander(d)) {
                                continue;
                            }
                            Rating r = score(d, false);
                            for (String line : FileUtil.readFile(f)) {
                                if (line.startsWith("Difficulty=")) {
                                    r.authorDifficulty = DIFFICULTY.getOrDefault(line.substring(11).trim().toLowerCase(Locale.ROOT), 0);
                                    break;
                                }
                            }
                            CACHE.put(d, r);
                            p.ids.add(DUEL + d.getName());
                            p.decks.add(d);
                            p.ratings.add(r);
                        } catch (RuntimeException ex) {
                            // a deck with a card this Forge doesn't know: leave it out
                        }
                    }
                    // the authors' difficulty, as a score: easy 20, medium 40, hard 60, very hard 80
                    for (Rating r : p.ratings) {
                        r.rank = r.authorDifficulty > 0 ? 0.5 * r.score + 0.5 * (20 * r.authorDifficulty) : r.score;
                    }
                    p.rankAll();
                    duels = p;
                }
            }
        }
        return duels;
    }

    /** A quest deck by name ("duel:Name" ids), or null. */
    static Deck duel(String name) {
        Pool p = duelPool();
        int i = p.ids.indexOf(DUEL + name);
        return i < 0 ? null : p.decks.get(i);
    }

    /** Rates the pools in the background, so the first game doesn't wait for it. */
    static void warmUp() {
        Thread t = new Thread(() -> {
            long t0 = System.currentTimeMillis();
            try {
                commanderPool();
                duelPool();
                PlanesServer.log("Rated " + commanders.ratings.size() + " Commander decks and " + duels.ratings.size()
                        + " 60-card decks by power (" + (System.currentTimeMillis() - t0) + " ms).");
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
        }, "planes-deck-power");
        t.setDaemon(true);
        t.start();
    }

    // ------------------------------------------------------------------ picking a deck for an AI

    /**
     * A deck for an AI of this skill level: a random one from the tiers the level brings (see tiersFor), and
     * none of the decks in <code>avoid</code> when there is a choice. 60-card decks also have to be legal in
     * <code>format</code> (null: any). Null when the pool has nothing that fits.
     */
    static Deck pick(boolean commander, int level, forge.game.GameFormat format, Set<String> avoid, Random rnd) {
        Pool p = commander ? commanderPool() : duelPool();
        int[] want = tiersFor(level);
        List<Integer> fits = new ArrayList<>(), fresh = new ArrayList<>();
        for (int i = 0; i < p.decks.size(); i++) {
            int t = p.ratings.get(i).tier;
            if (t < want[0] || t > want[want.length - 1]) {
                continue;
            }
            Deck d = p.decks.get(i);
            if (format != null && !format.isDeckLegal(d)) {
                continue;
            }
            fits.add(i);
            if (avoid == null || !avoid.contains(d.getName())) {
                fresh.add(i);
            }
        }
        List<Integer> from = fresh.isEmpty() ? fits : fresh;
        if (from.isEmpty()) {
            return null;
        }
        return p.decks.get(from.get(rnd.nextInt(from.size())));
    }

    /**
     * A ranked bot's deck: the same one every game. Its deck tier (1-5) and seed pick one deck from the pool's
     * decks of that tier (legal in <code>format</code> for 60-card games), so the bot keeps bringing it; when that
     * deck is in <code>avoid</code> (already at the table) the next one of the tier stands in. When the tier has
     * nothing legal, the nearest tiers are tried, then null (the caller falls back to the level's own pick).
     */
    static Deck pickFor(boolean commander, int tier, long seed, forge.game.GameFormat format, Set<String> avoid) {
        Pool p = commander ? commanderPool() : duelPool();
        tier = Math.max(1, Math.min(TIERS, tier));
        for (int gap = 0; gap < TIERS; gap++) {
            for (int t : gap == 0 ? new int[] {tier} : new int[] {tier - gap, tier + gap}) {
                if (t < 1 || t > TIERS) {
                    continue;
                }
                List<Integer> fits = new ArrayList<>();
                for (int i = 0; i < p.decks.size(); i++) {
                    if (p.ratings.get(i).tier == t && (format == null || format.isDeckLegal(p.decks.get(i)))) {
                        fits.add(i);
                    }
                }
                if (fits.isEmpty()) {
                    continue;
                }
                int first = (int) Math.floorMod(seed * 31 + t, (long) fits.size());
                for (int k = 0; k < fits.size(); k++) {
                    Deck d = p.decks.get(fits.get((first + k) % fits.size()));
                    if (avoid == null || !avoid.contains(d.getName())) {
                        return d;
                    }
                }
                return p.decks.get(fits.get(first));
            }
        }
        return null;
    }

    /**
     * Of a few decks, the one that suits this level best (its tier closest to the middle of the level's tiers).
     * For 60-card games in a format the quest decks don't fit: Forge builds a few random decks and this keeps one.
     */
    static Deck closest(List<Deck> candidates, int level) {
        int[] want = tiersFor(level);
        double mid = (want[0] + want[want.length - 1]) / 2.0;
        Deck best = null;
        double bestGap = Double.MAX_VALUE;
        for (Deck d : candidates) {
            if (d == null) {
                continue;
            }
            Rating r = rate(d);
            double gap = Math.abs(r.tier - mid) + r.score / 1000.0 * (level <= 3 ? 1 : -1);
            if (gap < bestGap) {
                bestGap = gap;
                best = d;
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ for the client

    /** "deck_power": every deck in the library with its rating, plus the tiers and what each skill level brings. */
    static JsonObject listJson() {
        JsonObject o = Messages.of("deck_power");
        JsonArray tiers = new JsonArray();
        for (int t = 1; t <= TIERS; t++) {
            tiers.add(tierName(t));
        }
        o.add("tiers", tiers);
        o.add("levels", AiSkill.levelsJson());
        JsonObject decks = new JsonObject();
        for (com.google.gson.JsonElement el : DeckLibrary.listAll()) {
            String id = el.getAsJsonObject().get("id").getAsString();
            Rating r = rate(DeckLibrary.find(id));
            if (r != null) {
                decks.add(id, r.toJson());
            }
        }
        o.add("decks", decks);
        return o;
    }

    /** A table of every pool deck's rating, for tuning (planes-server.jar --rate-decks file.tsv). */
    static void writeTable(File out) throws java.io.IOException {
        Map<String, Pool> pools = new LinkedHashMap<>();
        pools.put("commander", commanderPool());
        pools.put("constructed", duelPool());
        StringBuilder sb = new StringBuilder("kind\tid\ttier\tscore\trank\tauthor\tbracket\tgameChangers\tquality\tavgMV\tcards\tspells\tcreatures\tremoval\tdraw\tramp\ttutors\taiUnfit\tstyle\n");
        for (Map.Entry<String, Pool> e : pools.entrySet()) {
            Pool p = e.getValue();
            for (int i = 0; i < p.ids.size(); i++) {
                Rating r = p.ratings.get(i);
                sb.append(e.getKey()).append('\t').append(p.ids.get(i)).append('\t').append(r.tier).append('\t')
                        .append(String.format(Locale.ROOT, "%.1f\t%.1f\t", r.score, r.rank)).append(r.authorDifficulty).append('\t')
                        .append(r.bracket).append('\t').append(r.gameChangers).append('\t')
                        .append(String.format(Locale.ROOT, "%.3f\t%.2f\t", r.quality, r.avgManaValue))
                        .append(r.cards).append('\t').append(r.spells).append('\t').append(r.creatures).append('\t')
                        .append(r.removal).append('\t').append(r.draw).append('\t').append(r.ramp).append('\t')
                        .append(r.tutors).append('\t').append(r.aiUnfit).append('\t').append(r.style).append('\n');
            }
        }
        java.nio.file.Files.writeString(out.toPath(), sb.toString());
    }
}
