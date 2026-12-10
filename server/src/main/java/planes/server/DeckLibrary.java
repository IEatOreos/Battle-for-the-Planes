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
import forge.model.FModel;
import forge.util.storage.IStorage;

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
 * Deck ids: "precon:Name" or "my:Name". A bare name is looked up in the precons, then in my decks.
 */
final class DeckLibrary {
    static final String PRECON = "precon:";
    static final String MINE = "my:";

    private DeckLibrary() { }

    static IStorage<Deck> precons() {
        return FModel.getDecks().getCommanderPrecons();
    }

    static IStorage<Deck> mine() {
        return FModel.getDecks().getCommander();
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
        JsonObject e = new JsonObject();
        e.addProperty("id", id);
        e.addProperty("name", d.getName());
        e.addProperty("source", source);
        JsonArray cmd = new JsonArray();
        int colors = 0;
        PaperCard face = null;
        for (PaperCard pc : commanders(d)) {
            cmd.add(pc.getName());
            colors |= pc.getRules().getColorIdentity().getColor();
            if (face == null) {
                face = pc;
            }
        }
        if (face == null) {
            // No commander: show the deck's priciest-looking card, the first legendary one, or any card.
            for (Map.Entry<PaperCard, Integer> c : d.getMain()) {
                if (face == null || (!face.getRules().getType().isLegendary() && c.getKey().getRules().getType().isLegendary())) {
                    face = c.getKey();
                }
            }
        }
        e.add("commanders", cmd);
        e.addProperty("colors", colorLetters(colors));
        if (face != null) {
            e.addProperty("artCard", face.getName());
            e.addProperty("artSet", face.getEdition());
        }
        e.addProperty("cards", d.getMain().countAll() + commanders(d).size());
        String problem = problem(d);
        if (problem != null) {
            e.addProperty("problem", problem);
        }
        return e;
    }

    /** Full deck: summary plus the decklist as text and counts per card type. */
    static JsonObject details(String id, Deck d, String source) {
        JsonObject e = summary(id, d, source);
        e.addProperty("text", toText(d));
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

    static String problem(Deck d) {
        try {
            return DeckFormat.Commander.getDeckConformanceProblem(d);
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

    /** Plain decklist text that the importer reads back: "Commander" and "Deck" sections, "1 Name (SET)" lines. */
    static String toText(Deck d) {
        StringBuilder sb = new StringBuilder();
        sb.append("Commander\n");
        for (PaperCard pc : commanders(d)) {
            sb.append("1 ").append(pc.getName()).append(" (").append(pc.getEdition()).append(")\n");
        }
        sb.append("\nDeck\n");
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

    static ParseResult parse(String name, String text) {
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
            case "sideboard", "side", "maybeboard", "maybe", "considering", "tokens", "companion", "attractions",
                 "stickers" -> { return Section.SKIP; }
            default -> { return null; }
        }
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

    private static PaperCard safeGet(CardDb db, String name, String set) {
        try {
            return set == null ? db.getCard(name) : db.getCard(name, set);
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

    /** A name not yet used by one of my decks: "Name", "Name (2)", ... */
    static String freeName(String wanted, String except) {
        String base = cleanName(wanted);
        String n = base;
        for (int i = 2; mine().contains(n) && !n.equals(except); i++) {
            n = base + " (" + i + ")";
        }
        return n;
    }

    static void save(Deck d) {
        mine().add(d);
    }

    static void delete(String name) {
        if (mine().contains(name)) {
            mine().delete(name);
        }
    }
}
