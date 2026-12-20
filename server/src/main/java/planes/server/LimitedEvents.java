package planes.server;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.card.CardEdition;
import forge.card.ColorSet;
import forge.deck.CardPool;
import forge.deck.Deck;
import forge.deck.DeckSection;
import forge.gamemodes.limited.CardRanker;
import forge.gamemodes.limited.CustomLimited;
import forge.gamemodes.limited.DeckColors;
import forge.gamemodes.limited.IBoosterDraft;
import forge.gamemodes.limited.PlanesLimitedAccess;
import forge.gamemodes.limited.SealedDeckBuilder;
import forge.gamemodes.limited.BoosterDeckBuilder;
import forge.item.PaperCard;
import forge.item.SealedTemplate;
import forge.item.generation.UnOpenedProduct;
import forge.localinstance.properties.ForgeConstants;
import forge.model.FModel;
import forge.util.FileUtil;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.UUID;

/**
 * Quick Draft, Sealed and Cube Draft: the limited events. Each run of an event lives in a file of its own
 * (planes-limited/&lt;id&gt;.json in Forge's user folder), so a draft half done, a pool, a deck and the record
 * all survive a restart.
 *
 * <ul>
 * <li><b>draft</b> (Quick Draft): eight seats, you and seven AI drafters, three packs of one set each. The AI
 * drafters pick the way Forge's own do (CardRanker with the set's draft rankings, settling on two colors), and
 * once the draft is over each builds a 40-card deck from its picks. Those seven decks are your opponents.</li>
 * <li><b>sealed</b>: six packs of one set for you; seven AI players open six packs each and build from them.</li>
 * <li><b>cube</b> (Cube Draft): a draft from one of Forge's cubes (singleton, 15-card packs).</li>
 * </ul>
 *
 * You build your own deck from your pool (any number of basic lands are free) and it must have 40 cards. The
 * record (wins, losses) is kept here too; the client reports each game once by its number (limited_result).
 * What the event costs and pays, and when a run ends, is the client's (catalog events.limited).
 */
final class LimitedEvents {
    private LimitedEvents() { }

    static final int SEATS = 8, ROUNDS = 3, MIN_DECK = 40;
    static final String DRAFT = "draft", SEALED = "sealed", CUBE = "cube";

    /** The cubes Cube Draft rotates through, one a week (the first that Forge has). */
    static final String[] CUBES = {
        "The Arena Cube", "Arena Powered Cube v7.0 2026-10", "MTG Arena Chromatic Cube June 24",
        "MTGO Vintage Cube 2026-10", "The Pauper Cube 2026-02", "Pioneer Cube",
    };

    static final String[] DRAFTER_NAMES = {
        "Ilsa of the Weave", "Brother Corvan", "Tamsin Vey", "Old Hask", "Mirel Duskborn", "Quill",
        "Orsolya Fenn", "Garrick Stoneward", "Yara the Cartographer", "Pell Ashgrove", "Wren Ottomar",
        "Saffi Embersong", "The Lantern Keeper", "Dovan Reik",
    };

    /** One run of an event, as saved. Card keys are "Name|SET|collector number". */
    static final class Run {
        int version = 1;
        String id, kind, source, name, landSet;
        String stage;           // "draft", "build" (pool done, deck being built), "done" (retired or finished)
        int round, pick;        // the draft round (0-2) and the pick within it (0-based)
        long created;
        /** [seat][round] the packs each seat will open (rounds still to come are read from here). */
        List<List<List<String>>> unopened = new ArrayList<>();
        /** [seat] the pack in front of each seat now (draft). */
        List<List<String>> packs = new ArrayList<>();
        /** [seat] what each seat has picked, in order (seat 0 is you). Sealed: the cards each seat opened. */
        List<List<String>> pools = new ArrayList<>();
        /** Your deck: the cards from your pool, and the basic lands by color letter. */
        List<String> main = new ArrayList<>();
        Map<String, Integer> lands = new LinkedHashMap<>();
        boolean deckSaved;
        int wins, losses;
        /** The seven AI players: their names and, once built, their decks (main deck card keys). */
        List<String> aiNames = new ArrayList<>();
        List<List<String>> aiDecks = new ArrayList<>();
    }

    private static final Gson GSON = new GsonBuilder().setPrettyPrinting().create();

    static File folder() {
        File f = new File(ForgeConstants.USER_DIR, "planes-limited");
        if (!f.isDirectory()) {
            f.mkdirs();
        }
        return f;
    }

    private static File fileOf(String id) {
        if (id == null || !id.matches("[A-Za-z0-9-]{4,64}")) {
            return null;
        }
        return new File(folder(), id + ".json");
    }

    static synchronized Run load(String id) {
        File f = fileOf(id);
        if (f == null || !f.isFile()) {
            return null;
        }
        try {
            return GSON.fromJson(Files.readString(f.toPath(), StandardCharsets.UTF_8), Run.class);
        } catch (IOException | RuntimeException ex) {
            ex.printStackTrace();
            return null;
        }
    }

    static synchronized void save(Run r) {
        File f = fileOf(r.id);
        if (f == null) {
            throw new IllegalStateException("Bad event id " + r.id);
        }
        File tmp = new File(f.getParentFile(), r.id + ".tmp");
        try {
            Files.writeString(tmp.toPath(), GSON.toJson(r), StandardCharsets.UTF_8);
            Files.move(tmp.toPath(), f.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException ex) {
            try {
                Files.move(tmp.toPath(), f.toPath(), StandardCopyOption.REPLACE_EXISTING);
            } catch (IOException ex2) {
                throw new IllegalStateException("Couldn't save the event: " + ex2.getMessage(), ex2);
            }
        }
    }

    static synchronized boolean drop(String id) {
        File f = fileOf(id);
        return f != null && f.isFile() && f.delete();
    }

    /** Reset account: every run goes. */
    static synchronized int dropAll() {
        int n = 0;
        File[] files = folder().listFiles((d, name) -> name.endsWith(".json") || name.endsWith(".tmp"));
        if (files != null) {
            for (File f : files) {
                if (f.delete()) n++;
            }
        }
        return n;
    }

    static synchronized List<Run> all() {
        List<Run> l = new ArrayList<>();
        File[] files = folder().listFiles((d, name) -> name.endsWith(".json"));
        if (files != null) {
            for (File f : files) {
                Run r = load(f.getName().substring(0, f.getName().length() - 5));
                if (r != null) l.add(r);
            }
        }
        l.sort((a, b) -> Long.compare(b.created, a.created));
        return l;
    }

    // ------------------------------------------------------------------ what can be played

    /** The sets Quick Draft and Sealed can use (newest first), and this week's cube. */
    static JsonObject options() {
        JsonObject o = Messages.of("limited_options");
        JsonArray sets = new JsonArray();
        for (JsonElement e : CardCatalog.packSets(40)) {
            String code = e.getAsJsonObject().get("code").getAsString();
            if (boosterOf(code) != null) {
                sets.add(e);
            }
            if (sets.size() >= 16) break;
        }
        o.add("sets", sets);
        JsonArray cubes = new JsonArray();
        for (String c : availableCubes()) cubes.add(c);
        o.add("cubes", cubes);
        String week = weeklyCube();
        if (week != null) o.addProperty("weeklyCube", week);
        return o;
    }

    static List<String> availableCubes() {
        List<String> l = new ArrayList<>();
        for (String c : CUBES) {
            if (new File(ForgeConstants.DRAFT_DIR, c + ".draft").isFile()) l.add(c);
        }
        return l;
    }

    /** This week's cube: the list in turn, a new one each Monday. */
    static String weeklyCube() {
        List<String> l = availableCubes();
        if (l.isEmpty()) return null;
        long days = java.time.LocalDate.now().toEpochDay() + 3;     // 1970-01-01 was a Thursday: weeks start Monday
        return l.get((int) Math.floorMod(days / 7, (long) l.size()));
    }

    private static SealedTemplate boosterOf(String code) {
        try {
            CardEdition ed = FModel.getMagicDb().getEditions().get(code);
            if (ed == null || !ed.hasBoosterTemplate()) return null;
            return FModel.getMagicDb().getBoosters().get(ed.getCode());
        } catch (RuntimeException ex) {
            return null;
        }
    }

    private static CustomLimited cube(String name) {
        File f = new File(ForgeConstants.DRAFT_DIR, name + ".draft");
        if (!f.isFile()) return null;
        try {
            return CustomLimited.parse(FileUtil.readFile(f), FModel.getDecks().getCubes());
        } catch (RuntimeException ex) {
            ex.printStackTrace();
            return null;
        }
    }

    // ------------------------------------------------------------------ starting a run

    /** A new run: kind "draft", "sealed" or "cube"; "set" (a set code) for the first two, "cube" (optional) for a cube. */
    static Run create(String kind, String set, String cubeName) {
        return create(kind, set, cubeName, null);
    }

    /** The same, with the other seven seats' names given by the client (the players it shows them as); names
     *  missing or repeated are filled from the engine's own list. */
    static Run create(String kind, String set, String cubeName, List<String> players) {
        Random rnd = new Random();
        Run r = new Run();
        r.id = UUID.randomUUID().toString();
        r.kind = kind;
        r.created = System.currentTimeMillis();
        if (players != null) {
            for (String p : players) {
                if (p != null && !p.isBlank() && !r.aiNames.contains(p.trim()) && r.aiNames.size() < SEATS - 1) {
                    r.aiNames.add(p.trim());
                }
            }
        }
        List<String> names = new ArrayList<>(List.of(DRAFTER_NAMES));
        Collections.shuffle(names, rnd);
        for (String n : names) {
            if (r.aiNames.size() >= SEATS - 1) break;
            if (!r.aiNames.contains(n)) r.aiNames.add(n);
        }

        UnOpenedProduct product;
        int rounds;
        if (CUBE.equals(kind)) {
            String name = cubeName != null && availableCubes().contains(cubeName) ? cubeName : weeklyCube();
            CustomLimited cl = name == null ? null : cube(name);
            if (cl == null || cl.getCardPool() == null) {
                throw new IllegalArgumentException("That cube isn't available.");
            }
            r.source = name;
            r.name = "Cube Draft: " + name;
            CardEdition land = FModel.getMagicDb().getEditions().get(cl.getLandSetCode());
            r.landSet = land != null ? land.getCode() : basicLandSet(null);
            product = new UnOpenedProduct(cl.getSealedProductTemplate(), cl.getCardPool());
            product.setLimitedPool(cl.isSingleton());
            rounds = Math.max(1, cl.getNumPacks() > 0 ? cl.getNumPacks() : ROUNDS);
        } else {
            if (!DRAFT.equals(kind) && !SEALED.equals(kind)) {
                throw new IllegalArgumentException("Unknown event kind: " + kind);
            }
            SealedTemplate tpl = set == null ? null : boosterOf(set);
            if (tpl == null) {
                throw new IllegalArgumentException("There are no packs for set " + set + ".");
            }
            CardEdition ed = FModel.getMagicDb().getEditions().get(set);
            r.source = ed.getCode();
            r.name = (DRAFT.equals(kind) ? "Quick Draft: " : "Sealed: ") + ed.getName();
            r.landSet = basicLandSet(ed.getCode());
            product = new UnOpenedProduct(tpl);
            rounds = DRAFT.equals(kind) ? ROUNDS : 6;
        }

        for (int s = 0; s < SEATS; s++) {
            List<List<String>> mine = new ArrayList<>();
            for (int k = 0; k < rounds; k++) {
                mine.add(keys(product.get()));
            }
            r.unopened.add(mine);
            r.pools.add(new ArrayList<>());
            r.packs.add(new ArrayList<>());
        }

        if (SEALED.equals(kind)) {
            // everyone opens all six at once: the pools are made, the AI players build
            for (int s = 0; s < SEATS; s++) {
                for (List<String> pack : r.unopened.get(s)) r.pools.get(s).addAll(pack);
                r.unopened.get(s).clear();
            }
            r.stage = "build";
            buildAiDecks(r);
        } else {
            r.stage = "draft";
            openRound(r);
        }
        save(r);
        return r;
    }

    /** The set to take basic lands from: the event's own when it has all five, else one that does. */
    private static String basicLandSet(String code) {
        try {
            if (code != null) {
                boolean all = true;
                for (String n : new String[] {"Plains", "Island", "Swamp", "Mountain", "Forest"}) {
                    if (FModel.getMagicDb().getCommonCards().getCard(n, code) == null) {
                        all = false;
                        break;
                    }
                }
                if (all) return code;
            }
            CardEdition e = CardEdition.Predicates.getRandomSetWithAllBasicLands(FModel.getMagicDb().getEditions());
            return e != null ? e.getCode() : null;
        } catch (RuntimeException ex) {
            return null;
        }
    }

    private static void openRound(Run r) {
        for (int s = 0; s < SEATS; s++) {
            List<List<String>> left = r.unopened.get(s);
            r.packs.set(s, left.isEmpty() ? new ArrayList<>() : new ArrayList<>(left.get(0)));
            if (!left.isEmpty()) left.remove(0);
        }
        r.pick = 0;
    }

    // ------------------------------------------------------------------ drafting

    /** You take card <code>index</code> of your pack; the AI drafters pick; the packs move on. */
    static synchronized Run pick(String id, int index) {
        Run r = load(id);
        if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
        if (!"draft".equals(r.stage)) throw new IllegalArgumentException("The draft is over.");
        List<String> mine = r.packs.get(0);
        if (index < 0 || index >= mine.size()) throw new IllegalArgumentException("That card isn't in your pack.");
        useRankings(r);
        r.pools.get(0).add(mine.remove(index));
        for (int s = 1; s < SEATS; s++) {
            List<String> pack = r.packs.get(s);
            if (pack.isEmpty()) continue;
            int p = aiPick(cards(pack), cards(r.pools.get(s)));
            r.pools.get(s).add(pack.remove(p));
        }
        // pass: left (to the next seat) in the first and third rounds, right in the second
        List<List<String>> moved = new ArrayList<>();
        for (int s = 0; s < SEATS; s++) moved.add(null);
        boolean left = r.round % 2 == 0;
        for (int s = 0; s < SEATS; s++) {
            int to = left ? (s + 1) % SEATS : (s - 1 + SEATS) % SEATS;
            moved.set(to, r.packs.get(s));
        }
        r.packs = moved;
        r.pick++;
        if (r.packs.get(0).isEmpty()) {
            r.round++;
            if (r.round < ROUNDS && !r.unopened.get(0).isEmpty()) {
                openRound(r);
            } else {
                r.stage = "build";
                for (int s = 0; s < SEATS; s++) r.packs.set(s, new ArrayList<>());
                buildAiDecks(r);
            }
        }
        save(r);
        return r;
    }

    /** The index of the card an AI drafter takes: Forge's own drafter's choice. */
    static int aiPick(List<PaperCard> pack, List<PaperCard> pool) {
        if (pack.isEmpty()) return -1;
        try {
            DeckColors dc = colorsOf(pool);
            List<PaperCard> ranked = CardRanker.rankCardsInPack(pack, pool, dc.getChosenColors(), dc.canChoseMoreColors());
            if (!ranked.isEmpty()) {
                int i = pack.indexOf(ranked.get(0));
                if (i >= 0) return i;
            }
        } catch (RuntimeException ex) {
            ex.printStackTrace();
        }
        return 0;
    }

    /** The colors an AI drafter has settled on after these picks (as Forge's drafter settles them). */
    static DeckColors colorsOf(List<PaperCard> picks) {
        DeckColors dc = PlanesLimitedAccess.newDeckColors();
        for (PaperCard pc : picks) {
            if (!dc.canChoseMoreColors()) break;
            dc.addColorsOf(pc);
            dc.getChosenColors();
        }
        return dc;
    }

    /** Cubes rank their cards by their own file; sets by Forge's draft rankings. */
    private static void useRankings(Run r) {
        String file = null;
        if (CUBE.equals(r.kind)) {
            CustomLimited cl = cube(r.source);
            if (cl != null) file = cl.getCustomRankingsFileName();
        }
        IBoosterDraft.CUSTOM_RANKINGS_FILE[0] = file;
        IBoosterDraft.LAND_SET_CODE[0] = r.landSet == null ? null : FModel.getMagicDb().getEditions().get(r.landSet);
    }

    private static void buildAiDecks(Run r) {
        useRankings(r);
        r.aiDecks.clear();
        for (int s = 1; s < SEATS; s++) {
            List<PaperCard> pool = cards(r.pools.get(s));
            Deck d = null;
            try {
                d = SEALED.equals(r.kind) ? new SealedDeckBuilder(pool).buildDeck(r.landSet)
                        : new BoosterDeckBuilder(pool, colorsOf(pool)).buildDeck(r.landSet);
            } catch (RuntimeException ex) {
                ex.printStackTrace();
            }
            List<String> main = new ArrayList<>();
            if (d != null) {
                for (Map.Entry<PaperCard, Integer> e : d.getMain()) {
                    for (int i = 0; i < e.getValue(); i++) main.add(key(e.getKey()));
                }
            }
            if (main.size() < MIN_DECK) {
                // the builder gave up: the first 23 cards and lands of their colors
                main.clear();
                for (int i = 0; i < Math.min(23, pool.size()); i++) main.add(key(pool.get(i)));
                String[] basics = {"Plains", "Island", "Swamp", "Mountain", "Forest"};
                for (int i = 0; main.size() < MIN_DECK; i++) {
                    PaperCard b = basic(letterOf(basics[i % 5]), r.landSet);
                    if (b == null) break;
                    main.add(key(b));
                }
            }
            r.aiDecks.add(main);
        }
    }

    private static String letterOf(String basic) {
        return switch (basic) {
            case "Island" -> "U";
            case "Swamp" -> "B";
            case "Mountain" -> "R";
            case "Forest" -> "G";
            default -> "W";
        };
    }

    // ------------------------------------------------------------------ your deck

    static final String[] LAND_LETTERS = {"W", "U", "B", "R", "G"};

    static PaperCard basic(String letter, String landSet) {
        String name = switch (letter) {
            case "W" -> "Plains";
            case "U" -> "Island";
            case "B" -> "Swamp";
            case "R" -> "Mountain";
            case "G" -> "Forest";
            default -> null;
        };
        if (name == null) return null;
        PaperCard pc = landSet == null ? null : FModel.getMagicDb().getCommonCards().getCard(name, landSet);
        return pc != null ? pc : FModel.getMagicDb().getCommonCards().getCard(name);
    }

    /** Sets your deck: <code>main</code> (card keys from your pool) and <code>lands</code> (color letter to count). */
    static synchronized Run setDeck(String id, JsonArray main, JsonObject lands) {
        Run r = load(id);
        if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
        if ("draft".equals(r.stage)) throw new IllegalArgumentException("Finish the draft first.");
        Map<String, Integer> left = counts(r.pools.get(0));
        List<String> picked = new ArrayList<>();
        if (main != null) {
            for (JsonElement e : main) {
                String k = e.isJsonNull() ? null : e.getAsString();
                if (k == null) continue;
                int n = left.getOrDefault(k, 0);
                if (n <= 0) continue;           // not in the pool (or every copy is in already): left out
                left.put(k, n - 1);
                picked.add(k);
            }
        }
        Map<String, Integer> l = new LinkedHashMap<>();
        for (String c : LAND_LETTERS) {
            int n = lands != null && lands.has(c) ? lands.get(c).getAsInt() : 0;
            if (n > 0) l.put(c, Math.min(n, 60));
        }
        r.main = picked;
        r.lands = l;
        r.deckSaved = true;
        save(r);
        return r;
    }

    /** Forge builds your deck from your pool (the way it builds a sealed deck): your deck is replaced by it. */
    static synchronized Run autoBuild(String id) {
        Run r = load(id);
        if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
        if ("draft".equals(r.stage)) throw new IllegalArgumentException("Finish the draft first.");
        useRankings(r);
        List<PaperCard> pool = cards(r.pools.get(0));
        Deck d = new SealedDeckBuilder(pool).buildDeck(r.landSet);
        Map<String, Integer> left = counts(r.pools.get(0));
        List<String> picked = new ArrayList<>();
        Map<String, Integer> lands = new LinkedHashMap<>();
        for (Map.Entry<PaperCard, Integer> e : d.getMain()) {
            PaperCard pc = e.getKey();
            for (int i = 0; i < e.getValue(); i++) {
                String k = key(pc);
                if (left.getOrDefault(k, 0) > 0) {
                    left.merge(k, -1, Integer::sum);
                    picked.add(k);
                    continue;
                }
                String byName = left.entrySet().stream().filter(x -> x.getValue() > 0 && x.getKey().startsWith(pc.getName() + "|"))
                        .map(Map.Entry::getKey).findFirst().orElse(null);
                if (byName != null) {
                    left.merge(byName, -1, Integer::sum);
                    picked.add(byName);
                } else if (pc.getRules().getType().isBasicLand()) {
                    lands.merge(letterOf(pc.getName()), 1, Integer::sum);
                }
            }
        }
        r.main = picked;
        r.lands = lands;
        r.deckSaved = true;
        save(r);
        return r;
    }

    /** What keeps your deck from being played, or null. */
    static String deckProblem(Run r) {
        if ("draft".equals(r.stage)) return "Finish the draft first.";
        if ("done".equals(r.stage)) return "This event is over.";
        int n = deckSize(r);
        if (n < MIN_DECK) return "Your deck needs at least " + MIN_DECK + " cards. It has " + n + ".";
        return null;
    }

    static int deckSize(Run r) {
        int n = r.main.size();
        for (int v : r.lands.values()) n += v;
        return n;
    }

    /** Your deck for a game. */
    static Deck yourDeck(Run r) {
        Deck d = new Deck(shortName(r));
        for (String k : r.main) {
            PaperCard pc = card(k);
            if (pc != null) d.getMain().add(pc);
        }
        for (Map.Entry<String, Integer> e : r.lands.entrySet()) {
            PaperCard b = basic(e.getKey(), r.landSet);
            if (b != null) d.getMain().add(b, e.getValue());
        }
        Map<String, Integer> left = counts(r.pools.get(0));
        for (String k : r.main) left.merge(k, -1, Integer::sum);
        CardPool side = d.getOrCreate(DeckSection.Sideboard);
        for (Map.Entry<String, Integer> e : left.entrySet()) {
            PaperCard pc = e.getValue() > 0 ? card(e.getKey()) : null;
            if (pc != null) side.add(pc, e.getValue());
        }
        return d;
    }

    static String shortName(Run r) {
        return r.name == null ? "Event deck" : r.name;
    }

    /** The AI player you meet in game <code>game</code> (0-based): the seven take turns. */
    static int opponentIndex(Run r, int game) {
        return Math.floorMod(game, Math.max(1, r.aiDecks.size()));
    }

    static Deck aiDeck(Run r, int index) {
        if (r.aiDecks.isEmpty()) buildAiDecks(r);
        Deck d = new Deck(r.aiNames.get(index) + "'s deck");
        for (String k : r.aiDecks.get(index)) {
            PaperCard pc = card(k);
            if (pc != null) d.getMain().add(pc);
        }
        return d;
    }

    /** A game of the run ended: counted once, by its number (wins + losses when it started). */
    static synchronized Run result(String id, int game, boolean won) {
        Run r = load(id);
        if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
        if (game == r.wins + r.losses && !"done".equals(r.stage)) {
            if (won) r.wins++;
            else r.losses++;
            save(r);
        }
        return r;
    }

    /** The run is over (all wins or losses reached, or retired): its record stays, nothing more is played. */
    static synchronized Run finish(String id) {
        Run r = load(id);
        if (r == null) throw new IllegalArgumentException("That event couldn't be found.");
        r.stage = "done";
        save(r);
        return r;
    }

    // ------------------------------------------------------------------ cards and json

    static String key(PaperCard pc) {
        return pc.getName() + "|" + pc.getEdition() + "|" + pc.getCollectorNumber();
    }

    static List<String> keys(List<PaperCard> cards) {
        List<String> l = new ArrayList<>();
        for (PaperCard pc : cards) l.add(key(pc));
        return l;
    }

    private static final Map<String, PaperCard> CARD_CACHE = new HashMap<>();

    static synchronized PaperCard card(String key) {
        if (key == null) return null;
        PaperCard cached = CARD_CACHE.get(key);
        if (cached != null) return cached;
        String[] p = key.split("\\|", -1);
        PaperCard pc = null;
        try {
            if (p.length >= 3 && !p[2].isEmpty()) pc = FModel.getMagicDb().getCommonCards().getCard(p[0], p[1], p[2]);
            if (pc == null && p.length >= 2) pc = DeckLibrary.lookup(p[0], p[1]);
            if (pc == null) pc = FModel.getMagicDb().getCommonCards().getCard(p[0]);
        } catch (RuntimeException ex) {
            pc = null;
        }
        if (pc != null) CARD_CACHE.put(key, pc);
        return pc;
    }

    static List<PaperCard> cards(List<String> keys) {
        List<PaperCard> l = new ArrayList<>();
        for (String k : keys) {
            PaperCard pc = card(k);
            if (pc != null) l.add(pc);
        }
        return l;
    }

    static Map<String, Integer> counts(List<String> keys) {
        Map<String, Integer> m = new LinkedHashMap<>();
        for (String k : keys) m.merge(k, 1, Integer::sum);
        return m;
    }

    private static JsonArray cardsJson(List<String> keys) {
        JsonArray a = new JsonArray();
        for (String k : keys) {
            PaperCard pc = card(k);
            if (pc == null) continue;
            JsonObject o = CardCatalog.json(pc);
            o.addProperty("key", k);
            a.add(o);
        }
        return a;
    }

    static String colorLetters(List<PaperCard> cards) {
        int mask = 0;
        for (PaperCard pc : cards) {
            if (pc.getRules().getType().isLand()) continue;
            mask |= pc.getRules().getColor().getColor();
        }
        StringBuilder sb = new StringBuilder();
        ColorSet cs = ColorSet.fromMask(mask);
        if (cs.hasWhite()) sb.append('W');
        if (cs.hasBlue()) sb.append('U');
        if (cs.hasBlack()) sb.append('B');
        if (cs.hasRed()) sb.append('R');
        if (cs.hasGreen()) sb.append('G');
        return sb.toString();
    }

    /** A run as the client sees it ("limited"): <code>full</code> adds the pack, the pool and the deck. */
    static JsonObject json(Run r, boolean full) {
        JsonObject o = new JsonObject();
        o.addProperty("id", r.id);
        o.addProperty("kind", r.kind);
        o.addProperty("name", r.name);
        o.addProperty("source", r.source);
        o.addProperty("stage", r.stage);
        o.addProperty("wins", r.wins);
        o.addProperty("losses", r.losses);
        o.addProperty("created", r.created);
        o.addProperty("deckSize", deckSize(r));
        o.addProperty("deckSaved", r.deckSaved);
        String problem = deckProblem(r);
        if (problem != null) o.addProperty("deckProblem", problem);
        if ("draft".equals(r.stage)) {
            o.addProperty("round", r.round + 1);
            o.addProperty("rounds", ROUNDS);
            o.addProperty("pick", r.pick + 1);
            int size = r.packs.get(0).size() + r.pick;
            o.addProperty("picksPerRound", size);
        }
        if (!r.aiDecks.isEmpty()) {
            int i = opponentIndex(r, r.wins + r.losses);
            JsonObject next = new JsonObject();
            next.addProperty("name", r.aiNames.get(i));
            next.addProperty("colors", colorLetters(cards(r.aiDecks.get(i))));
            o.add("nextOpponent", next);
        }
        if (full) {
            if ("draft".equals(r.stage)) o.add("pack", cardsJson(r.packs.get(0)));
            o.add("pool", cardsJson(r.pools.get(0)));
            JsonArray main = new JsonArray();
            r.main.forEach(main::add);
            o.add("main", main);
            JsonObject lands = new JsonObject();
            for (String c : LAND_LETTERS) lands.addProperty(c, r.lands.getOrDefault(c, 0));
            o.add("lands", lands);
            o.addProperty("landSet", r.landSet);
        }
        return o;
    }

    static JsonObject message(Run r) {
        JsonObject o = Messages.of("limited");
        o.add("event", json(r, true));
        return o;
    }

    static JsonObject list() {
        JsonObject o = Messages.of("limited_list");
        JsonArray a = new JsonArray();
        for (Run r : all()) a.add(json(r, false));
        o.add("events", a);
        return o;
    }

    static String lower(String s) {
        return s == null ? null : s.toLowerCase(Locale.ROOT);
    }
}
