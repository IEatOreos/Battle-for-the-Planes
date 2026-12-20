package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.card.CardDb;
import forge.card.CardRules;
import forge.card.CardType;
import forge.card.ColorSet;
import forge.deck.CardPool;
import forge.deck.Deck;
import forge.deck.DeckFormat;
import forge.deck.DeckSection;
import forge.item.PaperCard;
import forge.localinstance.properties.ForgeConstants;
import forge.model.FModel;
import forge.util.storage.IStorage;
import java.io.File;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * The player's deck library: Forge's Commander precons (read-only) plus the player's own decks
 * ("my decks"), which Forge saves as .dck files in its user folder. Also turns pasted decklist
 * text into a deck and a deck back into text.
 *
 * There are two kinds of deck: "commander" (a commander and 99 cards, one copy of each) and
 * "constructed" (60 cards or more, up to four copies, an optional sideboard of up to 15).
 *
 * Deck ids: "precon:Name" (a ready-made Commander deck), "my:Name" (one of the player's Commander
 * decks) or "con:Name" (one of the player's constructed decks). A bare name is looked up in the
 * precons, then in the player's Commander decks.
 */
final class DeckLibrary {
    static final String PRECON = "precon:";
    static final String MINE = "my:";
    static final String CON = "con:";
    static final String COMMANDER = "commander";
    static final String CONSTRUCTED = "constructed";
    /** Constructed with no list of allowed cards: anything goes, four copies each. */
    static final String FREEFORM = "Freeform";
    private static final String FORMAT_TAG = "format:";

    private DeckLibrary() { }

    static IStorage<Deck> precons() {
        return FModel.getDecks().getCommanderPrecons();
    }

    static IStorage<Deck> mine() {
        return FModel.getDecks().getCommander();
    }

    static IStorage<Deck> constructed() {
        return FModel.getDecks().getConstructed();
    }

    static IStorage<Deck> storage(String kind) {
        return CONSTRUCTED.equals(kind) ? constructed() : mine();
    }

    static String prefix(String kind) {
        return CONSTRUCTED.equals(kind) ? CON : MINE;
    }

    /** "commander" or "constructed", from a deck id. */
    static String kindOf(String id) {
        return id != null && (id.startsWith(CON) || id.startsWith(DeckPower.DUEL)) ? CONSTRUCTED : COMMANDER;
    }

    static boolean isMine(String id) {
        return id != null && (id.startsWith(MINE) || id.startsWith(CON));
    }

    /** The deck's name without the id prefix. */
    static String nameOf(String id) {
        int i = id == null ? -1 : id.indexOf(':');
        return i < 0 ? id : id.substring(i + 1);
    }

    /** The constructed formats a deck can be built for: Freeform plus the ones Forge has lists for. */
    static List<String> constructedFormats() {
        List<String> l = new ArrayList<>();
        l.add(FREEFORM);
        for (String n : new String[] {"Standard", "Pioneer", "Modern", "Legacy", "Vintage", "Pauper", "Premodern"}) {
            if (gameFormat(n) != null) {
                l.add(n);
            }
        }
        return l;
    }

    static forge.game.GameFormat gameFormat(String name) {
        if (name == null || name.isEmpty() || FREEFORM.equals(name)) {
            return null;
        }
        try {
            return FModel.getFormats().contains(name) ? FModel.getFormats().get(name) : null;
        } catch (RuntimeException ex) {
            return null;
        }
    }

    /** The format a constructed deck was built for (kept in the deck file as a tag). */
    static String formatOf(Deck d, String kind) {
        if (!CONSTRUCTED.equals(kind)) {
            return "Commander";
        }
        for (String t : d.getTags()) {
            if (t.startsWith(FORMAT_TAG) && gameFormat(t.substring(FORMAT_TAG.length())) != null) {
                return t.substring(FORMAT_TAG.length());
            }
        }
        return FREEFORM;
    }

    static void setFormat(Deck d, String format) {
        d.getTags().removeIf(t -> t.startsWith(FORMAT_TAG));
        if (gameFormat(format) != null) {
            d.getTags().add(FORMAT_TAG + format);
        }
    }

    /** Finds a deck by id (or bare name). Null if there is no such deck. */
    static Deck find(String id) {
        if (id == null || id.isEmpty()) {
            return null;
        }
        if (id.startsWith(MINE)) {
            String n = id.substring(MINE.length());
            return mine().contains(n) ? mine().get(n) : null;
        }
        if (id.startsWith(DeckPower.DUEL)) {
            // one of Forge's quest opponent decks (60-card), as the AI's deck (see DeckPower)
            return DeckPower.duel(id.substring(DeckPower.DUEL.length()));
        }
        if (id.startsWith(CON)) {
            String n = id.substring(CON.length());
            return constructed().contains(n) ? constructed().get(n) : null;
        }
        if (id.startsWith(PRECON)) {
            String n = id.substring(PRECON.length());
            return precons().contains(n) ? precons().get(n) : null;
        }
        if (precons().contains(id)) {
            return precons().get(id);
        }
        return mine().contains(id) ? mine().get(id) : null;
    }

    // ------------------------------------------------------------------ JSON views

    static JsonArray listAll() {
        JsonArray arr = new JsonArray();
        for (String name : sorted(mine().getItemNames())) {
            Deck d = mine().get(name);
            if (d != null) {
                arr.add(summary(MINE + name, d, "custom"));
            }
        }
        for (String name : sorted(constructed().getItemNames())) {
            Deck d = constructed().get(name);
            if (d != null) {
                arr.add(summary(CON + name, d, "custom"));
            }
        }
        for (String name : sorted(precons().getItemNames())) {
            Deck d = precons().get(name);
            if (d != null) {
                arr.add(summary(PRECON + name, d, "precon"));
            }
        }
        return arr;
    }

    private static List<String> sorted(java.util.Collection<String> names) {
        List<String> l = new ArrayList<>(names);
        l.sort(String.CASE_INSENSITIVE_ORDER);
        return l;
    }

    /** Short description for the deck grid: name, commanders, colors and the art to show. */
    static JsonObject summary(String id, Deck d, String source) {
        String kind = kindOf(id);
        JsonObject e = new JsonObject();
        e.addProperty("id", id);
        e.addProperty("name", d.getName());
        e.addProperty("source", source);
        e.addProperty("kind", kind);
        e.addProperty("format", formatOf(d, kind));
        JsonArray cmd = new JsonArray();
        int colors = 0;
        for (PaperCard pc : commanders(d)) {
            cmd.add(pc.getName());
            colors |= pc.getRules().getColorIdentity().getColor();
        }
        if (CONSTRUCTED.equals(kind)) {
            // no commander to go by: the colors of the spells in the deck
            for (Map.Entry<PaperCard, Integer> c : d.getMain()) {
                colors |= c.getKey().getRules().getColor().getColor();
            }
        }
        PaperCard face = face(d);
        e.add("commanders", cmd);
        e.addProperty("colors", colorLetters(colors));
        if (face != null) {
            e.addProperty("artCard", face.getName());
            e.addProperty("artSet", face.getEdition());
        }
        e.addProperty("cards", d.getMain().countAll() + commanders(d).size());
        String problem = problem(d, kind);
        if (problem != null) {
            e.addProperty("problem", problem);
        }
        if ("custom".equals(source) && PlayerCollection.active()) {
            e.addProperty("missing", PlayerCollection.missing(d));
        }
        if ("custom".equals(source) && CONSTRUCTED.equals(kind)) {
            // the Play queues' formats this deck can play (Standard Play and the rest)
            e.add("legality", PlayFormats.legality(d));
        }
        return e;
    }

    /** The card whose art stands for the deck: its commander, else its most striking card. */
    static PaperCard face(Deck d) {
        List<PaperCard> cmd = commanders(d);
        if (!cmd.isEmpty()) {
            return cmd.get(0);
        }
        PaperCard face = null;
        int best = -1;
        for (Map.Entry<PaperCard, Integer> c : d.getMain()) {
            forge.card.CardRules r = c.getKey().getRules();
            if (r.getType().isLand()) {
                continue;
            }
            // legendary cards first, then the rarest, then the most expensive
            int score = (r.getType().isLegendary() ? 1000 : 0)
                    + 100 * Math.max(0, c.getKey().getRarity().ordinal())
                    + Math.min(20, r.getManaCost().getCMC());
            if (score > best) {
                best = score;
                face = c.getKey();
            }
        }
        if (face == null) {
            for (Map.Entry<PaperCard, Integer> c : d.getMain()) {
                return c.getKey();
            }
        }
        return face;
    }

    /** Full deck: summary plus the decklist as text and counts per card type. */
    static JsonObject details(String id, Deck d, String source) {
        JsonObject e = summary(id, d, source);
        e.addProperty("text", toText(d, kindOf(id)));
        JsonObject counts = new JsonObject();
        for (Map.Entry<String, List<Map.Entry<PaperCard, Integer>>> g : groups(d).entrySet()) {
            int n = 0;
            for (Map.Entry<PaperCard, Integer> c : g.getValue()) {
                n += c.getValue();
            }
            counts.addProperty(g.getKey(), n);
        }
        e.add("counts", counts);
        return e;
    }

    static List<PaperCard> commanders(Deck d) {
        List<PaperCard> l = d.getCommanders();
        return l == null ? List.of() : l;
    }

    /** Why the deck can't be played as it is, in Forge's words ("should have at least 99 cards"), or null. */
    static String problem(Deck d, String kind) {
        try {
            if (!CONSTRUCTED.equals(kind)) {
                return DeckFormat.Commander.getDeckConformanceProblem(d);
            }
            String p = DeckFormat.Constructed.getDeckConformanceProblem(d);
            if (p == null) {
                forge.game.GameFormat gf = gameFormat(formatOf(d, kind));
                if (gf != null) {
                    p = gf.getDeckConformanceProblem(d);
                }
            }
            return p;
        } catch (RuntimeException ex) {
            return null;
        }
    }

    static String colorLetters(int mask) {
        ColorSet cs = ColorSet.fromMask(mask);
        StringBuilder sb = new StringBuilder();
        if (cs.hasWhite()) sb.append('W');
        if (cs.hasBlue()) sb.append('U');
        if (cs.hasBlack()) sb.append('B');
        if (cs.hasRed()) sb.append('R');
        if (cs.hasGreen()) sb.append('G');
        return sb.toString();
    }

    // ------------------------------------------------------------------ deck -> text

    private static final String[] GROUP_ORDER = {
        "Creatures", "Planeswalkers", "Battles", "Instants", "Sorceries", "Artifacts", "Enchantments", "Lands", "Other"
    };

    static String groupOf(CardRules r) {
        CardType t = r.getType();
        if (t.isLand()) return "Lands";
        if (t.isCreature()) return "Creatures";
        if (t.isPlaneswalker()) return "Planeswalkers";
        if (t.isBattle()) return "Battles";
        if (t.isInstant()) return "Instants";
        if (t.isSorcery()) return "Sorceries";
        if (t.isArtifact()) return "Artifacts";
        if (t.isEnchantment()) return "Enchantments";
        return "Other";
    }

    static Map<String, List<Map.Entry<PaperCard, Integer>>> groups(Deck d) {
        Map<String, List<Map.Entry<PaperCard, Integer>>> m = new LinkedHashMap<>();
        for (String g : GROUP_ORDER) {
            m.put(g, new ArrayList<>());
        }
        for (Map.Entry<PaperCard, Integer> c : d.getMain()) {
            m.get(groupOf(c.getKey().getRules())).add(c);
        }
        m.values().removeIf(List::isEmpty);
        for (List<Map.Entry<PaperCard, Integer>> l : m.values()) {
            l.sort(Comparator.comparing(c -> c.getKey().getName(), String.CASE_INSENSITIVE_ORDER));
        }
        return m;
    }

    /** Plain decklist text that the importer reads back: "Commander", "Deck" and "Sideboard" sections,
     *  "1 Name (SET)" lines. */
    static String toText(Deck d, String kind) {
        StringBuilder sb = new StringBuilder();
        if (!CONSTRUCTED.equals(kind) || !commanders(d).isEmpty()) {
            sb.append("Commander\n");
            for (PaperCard pc : commanders(d)) {
                sb.append("1 ").append(pc.getName()).append(" (").append(pc.getEdition()).append(")\n");
            }
            sb.append("\n");
        }
        sb.append("Deck\n");
        for (Map.Entry<String, List<Map.Entry<PaperCard, Integer>>> g : groups(d).entrySet()) {
            int n = 0;
            for (Map.Entry<PaperCard, Integer> c : g.getValue()) {
                n += c.getValue();
            }
            sb.append("// ").append(g.getKey()).append(" (").append(n).append(")\n");
            for (Map.Entry<PaperCard, Integer> c : g.getValue()) {
                sb.append(c.getValue()).append(' ').append(c.getKey().getName())
                  .append(" (").append(c.getKey().getEdition()).append(")\n");
            }
        }
        CardPool side = d.get(DeckSection.Sideboard);
        if (side != null && !side.isEmpty()) {
            sb.append("\nSideboard\n");
            List<Map.Entry<PaperCard, Integer>> l = new ArrayList<>();
            for (Map.Entry<PaperCard, Integer> c : side) {
                l.add(c);
            }
            l.sort(Comparator.comparing(c -> c.getKey().getName(), String.CASE_INSENSITIVE_ORDER));
            for (Map.Entry<PaperCard, Integer> c : l) {
                sb.append(c.getValue()).append(' ').append(c.getKey().getName())
                  .append(" (").append(c.getKey().getEdition()).append(")\n");
            }
        }
        return sb.toString();
    }

    // ------------------------------------------------------------------ text -> deck

    /** Result of reading a pasted decklist. */
    static final class ParseResult {
        Deck deck;
        final List<String> warnings = new ArrayList<>();
        String error;
    }

    private enum Section { NONE, COMMANDER, MAIN, SIDE, SKIP }

    static ParseResult parse(String name, String text) {
        return parse(name, text, COMMANDER);
    }

    private static final class Entry {
        final int count;
        final PaperCard card;
        final Section section;
        final int block;

        Entry(int count, PaperCard card, Section section, int block) {
            this.count = count;
            this.card = card;
            this.section = section;
            this.block = block;
        }
    }

    // "1 Sol Ring", "1x Sol Ring (C21) 263", "SB: 1 Sol Ring", "Sol Ring", with optional *F* and [Category] tags.
    private static final Pattern COUNT = Pattern.compile("^(\\d+)\\s*[xX]?\\s+(.+)$");
    private static final Pattern SET_AND_NUMBER = Pattern.compile("^(.+?)\\s+[\\(\\[]([A-Za-z0-9_]{2,8})[\\)\\]](?:\\s+[A-Za-z0-9\\-\\u2605]+)?$");
    private static final Pattern TAGS = Pattern.compile("(\\s+\\*[A-Za-z]+\\*|\\s+\\^[^\\^]*\\^|\\s+\\[[^\\]]*\\]\\s*$|\\s+#\\S.*$)+");

    /** Reads a pasted list as a deck of the given kind. A constructed deck keeps its sideboard and needs
     *  no commander; a Commander deck needs one and drops any sideboard. */
    static ParseResult parse(String name, String text, String kind) {
        ParseResult r = new ParseResult();
        CardDb db = FModel.getMagicDb().getCommonCards();
        List<Entry> entries = new ArrayList<>();
        Section section = Section.NONE;
        int block = 0;
        boolean blockHasCards = false;
        for (String raw : (text == null ? "" : text).split("\\r?\\n")) {
            String line = raw.trim();
            if (line.isEmpty()) {
                if (blockHasCards) {
                    block++;
                    blockHasCards = false;
                }
                continue;
            }
            Section header = sectionHeader(line);
            if (header != null) {
                section = header;
                if (blockHasCards) {
                    block++;
                    blockHasCards = false;
                }
                continue;
            }
            if (line.startsWith("//") || line.startsWith("#")) {
                continue; // comment
            }
            Section lineSection = section;
            if (line.regionMatches(true, 0, "SB:", 0, 3)) {
                lineSection = Section.SIDE;
                line = line.substring(3).trim();
            }
            if (lineSection == Section.SKIP) {
                continue;
            }
            int count = 1;
            Matcher m = COUNT.matcher(line);
            if (m.matches()) {
                count = Integer.parseInt(m.group(1));
                line = m.group(2).trim();
            }
            line = TAGS.matcher(line).replaceAll("").trim();
            String set = null;
            Matcher sm = SET_AND_NUMBER.matcher(line);
            if (sm.matches()) {
                line = sm.group(1).trim();
                set = sm.group(2);
            }
            PaperCard pc = lookup(db, line, set);
            if (pc == null) {
                r.warnings.add("Unknown card skipped: " + line);
                continue;
            }
            if (count <= 0) {
                continue;
            }
            entries.add(new Entry(count, pc, lineSection, block));
            blockHasCards = true;
        }
        if (entries.isEmpty()) {
            r.error = "No cards found. Paste one card per line, like \"1 Sol Ring\".";
            return r;
        }

        if (CONSTRUCTED.equals(kind)) {
            Deck deck = new Deck(cleanName(name));
            for (Entry e : entries) {
                if (e.section == Section.SIDE) {
                    deck.getOrCreate(DeckSection.Sideboard).add(e.card, e.count);
                } else {
                    deck.getMain().add(e.card, e.count);
                }
            }
            r.deck = deck;
            return r;
        }
        List<Entry> cmd = pickCommanders(entries, r.warnings);
        if (cmd.isEmpty()) {
            r.error = "Couldn't find a commander. Put your commander under a line that says \"Commander\".";
            return r;
        }
        Deck deck = new Deck(cleanName(name));
        CardPool cmdPool = deck.getOrCreate(DeckSection.Commander);
        for (Entry e : cmd) {
            cmdPool.add(e.card, 1);
        }
        for (Entry e : entries) {
            if (cmd.contains(e)) {
                if (e.count > 1) {
                    deck.getMain().add(e.card, e.count - 1);
                }
                continue;
            }
            if (e.section == Section.SIDE) {
                continue; // sideboard / maybeboard cards that aren't the commander
            }
            deck.getMain().add(e.card, e.count);
        }
        // Lists that include the commander in the main section as well: drop the duplicate.
        for (Entry e : cmd) {
            String cmdName = e.card.getName();
            deck.getMain().removeIf(pc -> pc.getName().equals(cmdName));
        }
        r.deck = deck;
        return r;
    }

    private static Section sectionHeader(String line) {
        String s = line.toLowerCase(Locale.ROOT);
        s = s.replaceAll("^(//|#)+", "").replaceAll("\\(\\d+\\)\\s*$", "").replaceAll(":\\s*$", "").trim();
        switch (s) {
            case "commander", "commanders", "command zone", "commander zone" -> { return Section.COMMANDER; }
            case "deck", "main", "maindeck", "main deck", "mainboard", "library" -> { return Section.MAIN; }
            case "sideboard", "side" -> { return Section.SIDE; }
            case "maybeboard", "maybe", "considering", "tokens", "companion", "attractions",
                 "stickers" -> { return Section.SKIP; }
            default -> { return null; }
        }
    }

    /** Finds a card by name, in the given set if it was printed there, else in any set. Null if unknown. */
    static PaperCard lookup(String name, String set) {
        return lookup(FModel.getMagicDb().getCommonCards(), name, set);
    }

    private static PaperCard lookup(CardDb db, String name, String set) {
        List<String> names = new ArrayList<>();
        names.add(name);
        int split = name.indexOf(" // ");
        if (split > 0) {
            names.add(name.substring(0, split).trim()); // double-faced cards: front face name
        }
        if (name.contains("/") && !name.contains(" // ")) {
            names.add(name.replace("/", " // ")); // "Fire/Ice"
        }
        for (String n : names) {
            PaperCard pc = null;
            if (set != null) {
                pc = safeGet(db, n, set.toUpperCase(Locale.ROOT));
            }
            if (pc == null) {
                pc = safeGet(db, n, null);
            }
            if (pc != null) {
                return pc;
            }
        }
        return null;
    }

    /** A printing as the client names it: "SET" or "SET#number" (one version within a set). [set, number or null]. */
    static String[] printing(String set) {
        if (set == null) return new String[] {null, null};
        int hash = set.indexOf('#');
        if (hash < 0) return new String[] {set, null};
        String num = set.substring(hash + 1).trim();
        return new String[] {set.substring(0, hash), num.isEmpty() ? null : num};
    }

    private static PaperCard safeGet(CardDb db, String name, String set) {
        try {
            String[] p = printing(set);
            if (p[1] != null) {
                PaperCard exact = db.getCard(name, p[0], p[1]);
                if (exact != null) return exact;
            }
            return p[0] == null ? db.getCard(name) : db.getCard(name, p[0]);
        } catch (RuntimeException ex) {
            return null;
        }
    }

    private static boolean canLead(PaperCard pc) {
        return pc.getRules().canBeCommander();
    }

    /** The commander: a "Commander" section, else a 1-2 card sideboard, else a 1-2 card block at the end or start. */
    private static List<Entry> pickCommanders(List<Entry> entries, List<String> warnings) {
        List<Entry> explicit = new ArrayList<>();
        for (Entry e : entries) {
            if (e.section == Section.COMMANDER) {
                explicit.add(e);
            }
        }
        if (!explicit.isEmpty()) {
            return explicit;
        }
        List<Entry> side = new ArrayList<>();
        for (Entry e : entries) {
            if (e.section == Section.SIDE) {
                side.add(e);
            }
        }
        if (!side.isEmpty() && side.size() <= 2 && side.stream().allMatch(e -> canLead(e.card))) {
            return side;
        }
        int lastBlock = entries.get(entries.size() - 1).block;
        for (int b : new int[] {lastBlock, 0}) {
            List<Entry> inBlock = new ArrayList<>();
            for (Entry e : entries) {
                if (e.block == b) {
                    inBlock.add(e);
                }
            }
            if (lastBlock > 0 && inBlock.size() <= 2 && inBlock.stream().allMatch(e -> canLead(e.card))) {
                return inBlock;
            }
        }
        for (Entry e : entries) {
            if (canLead(e.card)) {
                warnings.add("No \"Commander\" line, so " + e.card.getName() + " was picked as the commander.");
                return List.of(e);
            }
        }
        return List.of();
    }

    // ------------------------------------------------------------------ saving

    /** Removes characters Windows doesn't allow in file names. */
    static String cleanName(String name) {
        String n = name == null ? "" : name.replaceAll("[\\\\/:*?\"<>|]", " ").replaceAll("\\s+", " ").trim();
        if (n.length() > 60) {
            n = n.substring(0, 60).trim();
        }
        return n.isEmpty() ? "New deck" : n;
    }

    /** A name not yet used by one of my Commander decks: "Name", "Name (2)", ... */
    static String freeName(String wanted, String except) {
        return freeName(wanted, except, COMMANDER);
    }

    /** A name not yet used by one of my decks of that kind. */
    static String freeName(String wanted, String except, String kind) {
        IStorage<Deck> store = storage(kind);
        String base = cleanName(wanted);
        String n = base;
        for (int i = 2; store.contains(n) && !n.equals(except); i++) {
            n = base + " (" + i + ")";
        }
        return n;
    }

    static void save(Deck d) {
        mine().add(d);
    }

    static void save(Deck d, String kind) {
        if (failWrites > 0) {
            failWrites--;
            throw new IllegalStateException("Simulated write failure (test hook)");
        }
        storage(kind).add(d);
    }

    /**
     * Test hook: the next n deck writes fail, as a full or locked disk would. Only the "debug_fail_writes"
     * message sets it, and only when the engine runs with -Dplanes.testHooks=true.
     */
    static int failWrites;

    static boolean testHooks() {
        return Boolean.getBoolean("planes.testHooks");
    }

    /** The folder one kind of the player's decks is kept in. */
    static File folder(String kind) {
        return new File(CONSTRUCTED.equals(kind) ? ForgeConstants.DECK_CONSTRUCTED_DIR : ForgeConstants.DECK_COMMANDER_DIR);
    }

    /** Whether a deck of this name is on disk now (read from the folder itself, not the storage's memory). */
    static boolean onDisk(String name, String kind) {
        File f = new File(folder(kind), new Deck(name).getBestFileName() + ".dck");
        return f.isFile() && f.length() > 0;
    }

    /** The deck files of one kind on disk, by file name (tests check them apart from the storage's memory). */
    static List<String> filesOnDisk(String kind) {
        List<String> l = new ArrayList<>();
        String[] names = folder(kind).list((dir, n) -> n.toLowerCase(Locale.ROOT).endsWith(".dck"));
        if (names != null) {
            for (String n : names) {
                l.add(n.substring(0, n.length() - 4));
            }
        }
        l.sort(String.CASE_INSENSITIVE_ORDER);
        return l;
    }

    /** Deletes one of my Commander decks by name. */
    static void delete(String name) {
        if (mine().contains(name)) {
            mine().delete(name);
        }
    }

    /**
     * Deletes every one of the player's own decks, Commander and constructed (the Settings page's debug
     * "Reset account"). The ready-made precons are not touched. Returns how many decks were deleted.
     */
    static int deleteAllMine() {
        int n = 0;
        for (IStorage<Deck> store : List.of(mine(), constructed())) {
            for (String name : new ArrayList<>(store.getItemNames())) {
                if (store.contains(name)) {
                    store.delete(name);
                    n++;
                }
            }
        }
        return n;
    }

    /** Deletes one of my decks by id ("my:Name" or "con:Name"). */
    static void deleteById(String id) {
        if (!isMine(id)) {
            return;
        }
        IStorage<Deck> store = storage(kindOf(id));
        String name = nameOf(id);
        if (store.contains(name)) {
            store.delete(name);
        }
    }
}
