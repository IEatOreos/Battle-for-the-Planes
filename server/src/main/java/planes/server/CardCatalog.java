package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import forge.card.CardDb;
import forge.card.CardEdition;
import forge.card.CardRarity;
import forge.card.CardRules;
import forge.card.CardType;
import forge.card.ColorSet;
import forge.card.mana.ManaCost;
import forge.item.IPaperCard;
import forge.item.PaperCard;
import forge.model.FModel;
import forge.util.ImageUtil;

import java.util.ArrayList;
import java.util.Calendar;
import java.util.Comparator;
import java.util.Date;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.function.Predicate;

/**
 * The card collection the deck editor browses: every card Forge knows, one entry per card name, with
 * search, filters and sorting. Built once, the first time it is asked for (about a second).
 *
 * Search text is plain words (all must appear in the name, type line or rules text) plus a few
 * "key:value" terms for people who like them: t:elf  o:flying  set:mh3  r:mythic  mv>=4  pow>=5
 * tou<=2  c:wu  id:wu  is:commander  is:legendary.
 */
final class CardCatalog {
    private CardCatalog() { }

    static final int WHITE = 1, BLUE = 2, BLACK = 4, RED = 8, GREEN = 16;

    /** One card with everything the filters look at, ready-made so a search is a quick pass over a list. */
    static final class Item {
        PaperCard card;
        CardRules rules;
        String name, nameLower, typeLower, textLower;
        String sortName;     // the name without leading punctuation, for alphabetical order
        boolean funny;       // only ever printed as a joke card (silver border or acorn): not for tournament decks
        int mv;
        int colors;      // color of the card; for lands, the colors of mana they are about (their identity)
        int identity;
        int colorCount;
        String group;
        CardRarity rarity;
        long firstPrinted, lastPrinted;
        Set<String> sets;
        int power = Integer.MIN_VALUE, toughness = Integer.MIN_VALUE;
    }

    private static List<Item> items;
    private static Map<String, Item> byName;

    static synchronized List<Item> items() {
        if (items == null) {
            build();
        }
        return items;
    }

    static Item item(String name) {
        items();
        return name == null ? null : byName.get(name);
    }

    private static void build() {
        long t0 = System.currentTimeMillis();
        CardDb db = FModel.getMagicDb().getCommonCards();
        CardEdition.Collection editions = FModel.getMagicDb().getEditions();
        List<Item> list = new ArrayList<>();
        Map<String, Item> map = new HashMap<>();
        for (PaperCard pc : db.getUniqueCards()) {
            CardRules r = pc.getRules();
            if (r == null || r.isUnsupported() || pc.isToken() || pc.isRebalanced()) {
                continue;
            }
            if (pc.getName().startsWith("A-") && db.contains(pc.getName().substring(2))) {
                continue; // a digital-only rebalanced copy of a real card
            }
            CardType type = r.getType();
            if (type.isConspiracy() || type.isVanguard() || type.isScheme() || type.isPlane() || type.isPhenomenon()
                    || type.isDungeon() || type.isStickers() || type.isAttraction() || type.isContraption()) {
                continue; // cards that never go in a normal deck
            }
            Item it = new Item();
            it.card = pc;
            it.rules = r;
            it.name = pc.getName();
            it.nameLower = it.name.toLowerCase(Locale.ROOT);
            it.sortName = it.nameLower.replaceFirst("^[^\\p{L}\\p{N}]+", "");
            it.typeLower = type.toString().toLowerCase(Locale.ROOT);
            String text = r.getOracleText();
            it.textLower = text == null ? "" : text.toLowerCase(Locale.ROOT);
            ManaCost cost = r.getManaCost();
            it.mv = cost == null ? 0 : Math.max(0, cost.getCMC());
            it.identity = mask(r.getColorIdentity());
            it.colors = type.isLand() ? it.identity : mask(r.getColor());
            it.colorCount = Integer.bitCount(it.colors);
            it.group = DeckLibrary.groupOf(r);
            it.rarity = pc.getRarity();
            if (type.isCreature()) {
                it.power = r.getIntPower();
                it.toughness = r.getIntToughness();
            }
            it.sets = new HashSet<>();
            it.firstPrinted = Long.MAX_VALUE;
            it.lastPrinted = Long.MIN_VALUE;
            it.funny = true;
            for (PaperCard print : db.getAllCards(r)) {
                it.sets.add(print.getEdition());
                CardEdition ed = editions.get(print.getEdition());
                if (ed == null || !(ed.getType() == CardEdition.Type.FUNNY
                        || ed.hasTag(CardEdition.FUNNY_TAG, print.getCollectorNumber()))) {
                    it.funny = false;
                }
                Date d = ed == null ? null : ed.getDate();
                if (d != null) {
                    it.firstPrinted = Math.min(it.firstPrinted, d.getTime());
                    it.lastPrinted = Math.max(it.lastPrinted, d.getTime());
                }
            }
            if (it.firstPrinted == Long.MAX_VALUE) {
                it.firstPrinted = it.lastPrinted = 0;
            }
            list.add(it);
            map.put(it.name, it);
        }
        list.sort(Comparator.comparing((Item i) -> i.sortName).thenComparing(i -> i.nameLower));
        items = list;
        byName = map;
        PlanesServer.log("Card collection ready: " + list.size() + " cards in " + (System.currentTimeMillis() - t0) + " ms.");
    }

    static int mask(ColorSet cs) {
        int m = 0;
        if (cs == null) return 0;
        if (cs.hasWhite()) m |= WHITE;
        if (cs.hasBlue()) m |= BLUE;
        if (cs.hasBlack()) m |= BLACK;
        if (cs.hasRed()) m |= RED;
        if (cs.hasGreen()) m |= GREEN;
        return m;
    }

    static int mask(String letters) {
        int m = 0;
        if (letters == null) return 0;
        for (char c : letters.toUpperCase(Locale.ROOT).toCharArray()) {
            switch (c) {
                case 'W' -> m |= WHITE;
                case 'U' -> m |= BLUE;
                case 'B' -> m |= BLACK;
                case 'R' -> m |= RED;
                case 'G' -> m |= GREEN;
                default -> { }
            }
        }
        return m;
    }

    static String letters(int mask) {
        StringBuilder sb = new StringBuilder();
        if ((mask & WHITE) != 0) sb.append('W');
        if ((mask & BLUE) != 0) sb.append('U');
        if ((mask & BLACK) != 0) sb.append('B');
        if ((mask & RED) != 0) sb.append('R');
        if ((mask & GREEN) != 0) sb.append('G');
        return sb.toString();
    }

    static String rarityLetter(CardRarity r) {
        if (r == null) return "C";
        return switch (r) {
            case BasicLand -> "L";
            case Uncommon -> "U";
            case Rare -> "R";
            case MythicRare -> "M";
            case Special -> "S";
            default -> "C";
        };
    }

    private static int rarityRank(CardRarity r) {
        if (r == null) return 0;
        return switch (r) {
            case BasicLand -> 0;
            case Common -> 1;
            case Uncommon -> 2;
            case Rare -> 3;
            case MythicRare -> 4;
            case Special -> 5;
            default -> 0;
        };
    }

    private static final String[] GROUP_ORDER = {
        "Creatures", "Planeswalkers", "Battles", "Instants", "Sorceries", "Artifacts", "Enchantments", "Lands", "Other"
    };

    static int groupRank(String group) {
        for (int i = 0; i < GROUP_ORDER.length; i++) {
            if (GROUP_ORDER[i].equals(group)) return i;
        }
        return GROUP_ORDER.length;
    }

    // ------------------------------------------------------------------ JSON

    /** A card as the client shows it: enough to draw it without its picture and to fetch the picture. */
    static JsonObject json(PaperCard pc) {
        CardRules r = pc.getRules();
        JsonObject o = new JsonObject();
        o.addProperty("name", pc.getName());
        o.addProperty("set", pc.getEdition());
        addPrinting(o, pc);
        ManaCost cost = r.getManaCost();
        o.addProperty("manaCost", cost == null || cost.isNoCost() ? "" : cost.getSimpleString());
        o.addProperty("mv", cost == null ? 0 : Math.max(0, cost.getCMC()));
        o.addProperty("typeLine", r.getType().toString());
        o.addProperty("group", DeckLibrary.groupOf(r));
        o.addProperty("colors", letters(mask(r.getColor())));
        o.addProperty("identity", letters(mask(r.getColorIdentity())));
        o.addProperty("rarity", rarityLetter(pc.getRarity()));
        String text = r.getOracleText();
        o.addProperty("text", text == null ? "" : text.replace("\\n", "\n"));
        if (r.getType().isCreature()) {
            o.addProperty("power", r.getPower());
            o.addProperty("toughness", r.getToughness());
        }
        if (r.getType().isPlaneswalker() && r.getInitialLoyalty() != null) {
            o.addProperty("loyalty", r.getInitialLoyalty());
        }
        if (r.getType().isBasicLand()) {
            o.addProperty("basic", true);
        }
        return o;
    }

    /**
     * Where Scryfall keeps this exact printing's picture, after "https://api.scryfall.com/cards/":
     * "set/number/lang?format=image&version=normal", built the way Forge builds its own download links
     * (Forge's set codes and Scryfall's differ, and some cards need a face). Fetched by set and number,
     * a picture costs one call at Scryfall's 10-a-second rate instead of a name lookup at 2 a second.
     * Null when the printing has no collector number.
     */
    /**
     * Adds which exact printing this is: "img" (its picture's path on Scryfall), "num" (its collector number
     * in its set) and, for a special version, "style" ("full art", "borderless", "showcase"...). The client keys
     * pictures by name, set and number, so a full-art card never borrows the regular one's picture.
     * Nothing is added for a printing Scryfall can't be asked for by number.
     */
    static void addPrinting(JsonObject o, PaperCard pc) {
        String img = imagePath(pc);
        if (img == null) return;
        o.addProperty("img", img);
        o.addProperty("num", pc.getCollectorNumber());
        String style = style(pc);
        if (style != null) o.addProperty("style", style);
    }

    private static final Map<String, String> STYLES = new java.util.concurrent.ConcurrentHashMap<>();

    /** The kind of special version this printing is ("full art", "borderless"...), or null for a regular card. */
    static String style(PaperCard pc) {
        String number = pc.getCollectorNumber();
        if (number == null || number.isEmpty() || IPaperCard.NO_COLLECTOR_NUMBER.equals(number)) return null;
        String key = pc.getEdition() + "#" + number;
        String s = STYLES.computeIfAbsent(key, k -> {
            CardEdition ed = FModel.getMagicDb().getEditions().get(pc.getEdition());
            String section = ed == null ? null : ed.getSectionForCollectorNumber(number);
            return section == null || !SPECIAL_STYLES.contains(section) ? "" : section;
        });
        return s.isEmpty() ? null : s;
    }

    /** Edition sections that are a different look of a card, shown as such in the printings list. */
    private static final Set<String> SPECIAL_STYLES = Set.of("borderless", "showcase", "full art", "extended art",
            "alternate art", "retro frame", "etched", "promo", "prerelease promo", "buy a box", "bundle", "box topper");

    static String imagePath(PaperCard pc) {
        try {
            String number = pc.getCollectorNumber();
            if (number == null || number.isEmpty() || IPaperCard.NO_COLLECTOR_NUMBER.equals(number)) return null;
            CardEdition ed = FModel.getMagicDb().getEditions().get(pc.getEdition());
            if (ed == null) return null;
            String set = ed.getScryfallCode();
            if (set == null || set.isEmpty()) return null;
            String lang = ed.getCardsLangCode();
            if (lang == null || lang.isEmpty()) lang = "en";
            return ImageUtil.getScryfallDownloadUrl(pc, "", set, lang, false);
        } catch (RuntimeException e) {
            return null;
        }
    }

    /** Every card the editor shows, in its default printing: [name, set, picture path or null]. */
    static JsonArray pictures() {
        JsonArray a = new JsonArray();
        for (Item it : items()) {
            JsonArray c = new JsonArray();
            c.add(it.card.getName());
            c.add(it.card.getEdition());
            c.add(imagePath(it.card));
            a.add(c);
        }
        return a;
    }

    // ------------------------------------------------------------------ search

    /** What a search asks for. Everything is optional. */
    static final class Query {
        String text = "";
        boolean inName = true, inType = true, inRules = true;
        int colors;                 // cards of these colors only
        boolean colorless;          // ... and colorless cards
        boolean multicolor;         // only cards with two or more colors
        boolean anyColorFilter;
        Set<String> groups = new HashSet<>();
        Set<Integer> mvs = new HashSet<>();
        Set<String> rarities = new HashSet<>();
        String set;
        boolean commandersOnly;
        String sort = "name";
        boolean descending;
        /** Extra test from the deck being edited ("legal in this deck"), or null. */
        Predicate<Item> deckFilter;
        /** Which cards can be a commander in the deck's format. */
        Predicate<Item> commanderTest = it -> it.rules.canBeCommander();

        static Query from(JsonObject msg) {
            Query q = new Query();
            q.text = str(msg, "q", "");
            q.inName = bool(msg, "inName", true);
            q.inType = bool(msg, "inType", true);
            q.inRules = bool(msg, "inText", true);
            String colors = str(msg, "colors", "").toUpperCase(Locale.ROOT);
            q.colors = mask(colors);
            q.colorless = colors.indexOf('C') >= 0;
            q.multicolor = colors.indexOf('M') >= 0;
            q.anyColorFilter = q.colors != 0 || q.colorless;
            for (JsonElement e : arr(msg, "types")) q.groups.add(e.getAsString());
            for (JsonElement e : arr(msg, "mv")) q.mvs.add(e.getAsInt());
            for (JsonElement e : arr(msg, "rarities")) q.rarities.add(e.getAsString().toUpperCase(Locale.ROOT));
            String set = str(msg, "set", "");
            q.set = set.isEmpty() ? null : set.toUpperCase(Locale.ROOT);
            q.commandersOnly = bool(msg, "commandersOnly", false);
            q.sort = str(msg, "sort", "name");
            q.descending = bool(msg, "desc", false);
            return q;
        }
    }

    static String str(JsonObject o, String key, String def) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsString() : def;
    }

    static boolean bool(JsonObject o, String key, boolean def) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsBoolean() : def;
    }

    static int integer(JsonObject o, String key, int def) {
        return o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsInt() : def;
    }

    static JsonArray arr(JsonObject o, String key) {
        return o.has(key) && o.get(key).isJsonArray() ? o.getAsJsonArray(key) : new JsonArray();
    }

    /** One parsed word of the search box. */
    private interface Term {
        boolean test(Item it);
    }

    private static int compare(String op, long a, long b) {
        return switch (op) {
            case ">=" -> a >= b ? 1 : 0;
            case "<=" -> a <= b ? 1 : 0;
            case ">" -> a > b ? 1 : 0;
            case "<" -> a < b ? 1 : 0;
            default -> a == b ? 1 : 0;
        };
    }

    private static final java.util.regex.Pattern NUMERIC =
            java.util.regex.Pattern.compile("^(mv|cmc|pow|power|tou|toughness|year)(>=|<=|=|:|>|<)(\\d+)$");

    private static List<String> split(String text) {
        // words, with "quoted phrases" kept whole (also after a key, as in o:"draw a card")
        List<String> out = new ArrayList<>();
        StringBuilder cur = new StringBuilder();
        boolean quoted = false;
        for (char c : text.toCharArray()) {
            if (c == '"') {
                quoted = !quoted;
            } else if (Character.isWhitespace(c) && !quoted) {
                if (cur.length() > 0) {
                    out.add(cur.toString());
                    cur.setLength(0);
                }
            } else {
                cur.append(c);
            }
        }
        if (cur.length() > 0) {
            out.add(cur.toString());
        }
        return out;
    }

    private static Term term(String raw, Query q) {
        final String w = raw.toLowerCase(Locale.ROOT);
        java.util.regex.Matcher m = NUMERIC.matcher(w);
        if (m.matches()) {
            final String field = m.group(1), op = m.group(2).equals(":") ? "=" : m.group(2);
            final long n = Long.parseLong(m.group(3));
            return it -> {
                switch (field) {
                    case "mv", "cmc": return compare(op, it.mv, n) == 1;
                    case "pow", "power": return it.power != Integer.MIN_VALUE && compare(op, it.power, n) == 1;
                    case "tou", "toughness": return it.toughness != Integer.MIN_VALUE && compare(op, it.toughness, n) == 1;
                    default: {
                        Calendar c = Calendar.getInstance();
                        c.setTimeInMillis(it.firstPrinted);
                        return compare(op, c.get(Calendar.YEAR), n) == 1;
                    }
                }
            };
        }
        int colon = w.indexOf(':');
        if (colon > 0 && colon < w.length() - 1) {
            final String key = w.substring(0, colon), val = w.substring(colon + 1);
            switch (key) {
                case "t", "type": return it -> it.typeLower.contains(val);
                case "o", "text", "oracle": return it -> it.textLower.contains(val);
                case "n", "name": return it -> it.nameLower.contains(val);
                case "s", "set", "e": {
                    final String code = val.toUpperCase(Locale.ROOT);
                    return it -> it.sets.contains(code);
                }
                case "r", "rarity": {
                    final String letter = val.startsWith("m") ? "M" : val.startsWith("r") ? "R" : val.startsWith("u") ? "U"
                            : val.startsWith("s") ? "S" : val.startsWith("l") || val.startsWith("b") ? "L" : "C";
                    return it -> rarityLetter(it.rarity).equals(letter);
                }
                case "c", "color": {
                    final int want = mask(val);
                    final boolean colorless = val.contains("c");
                    return it -> it.colors == 0 ? colorless : want != 0 && (it.colors & ~want) == 0;
                }
                case "id", "identity", "ci": {
                    final int want = mask(val);
                    return it -> (it.identity & ~want) == 0;
                }
                case "is": {
                    switch (val) {
                        case "commander": return it -> q.commanderTest.test(it);
                        case "legendary": return it -> it.rules.getType().isLegendary();
                        case "basic": return it -> it.rules.getType().isBasicLand();
                        case "multicolor", "gold": return it -> it.colorCount > 1;
                        case "colorless": return it -> it.colors == 0;
                        case "permanent": return it -> it.rules.getType().isPermanent();
                        default: break;
                    }
                    break;
                }
                default: break;
            }
        }
        return it -> (q.inName && it.nameLower.contains(w))
                || (q.inType && it.typeLower.contains(w))
                || (q.inRules && it.textLower.contains(w));
    }

    /** Runs a search and returns the matching cards in order. */
    static List<Item> search(Query q) {
        List<Term> terms = new ArrayList<>();
        List<String> plainWords = new ArrayList<>();
        for (String w : split(q.text == null ? "" : q.text.trim())) {
            if (w.length() > 1 && w.startsWith("-")) {
                final Term without = term(w.substring(1), q);       // -t:human, -flying: leave these out
                terms.add(it -> !without.test(it));
                continue;
            }
            terms.add(term(w, q));
            if (!w.contains(":") && !NUMERIC.matcher(w.toLowerCase(Locale.ROOT)).matches()) {
                plainWords.add(w.toLowerCase(Locale.ROOT));
            }
        }
        final String phrase = String.join(" ", plainWords);
        List<Item> out = new ArrayList<>();
        next:
        for (Item it : items()) {
            if (q.anyColorFilter) {
                if (it.colors == 0) {
                    if (!q.colorless) continue;
                } else if (q.colors == 0 || (it.colors & ~q.colors) != 0) {
                    continue;
                }
            }
            if (q.multicolor && it.colorCount < 2) continue;
            if (!q.groups.isEmpty() && !matchesGroup(it, q.groups)) continue;
            if (!q.mvs.isEmpty() && !q.mvs.contains(Math.min(7, it.mv))) continue;
            if (!q.rarities.isEmpty() && !q.rarities.contains(rarityLetter(it.rarity))) continue;
            if (q.set != null && !it.sets.contains(q.set)) continue;
            if (q.commandersOnly && !q.commanderTest.test(it)) continue;
            if (q.deckFilter != null && !q.deckFilter.test(it)) continue;
            for (Term t : terms) {
                if (!t.test(it)) continue next;
            }
            out.add(it);
        }
        Comparator<Item> order = switch (q.sort == null ? "name" : q.sort) {
            case "mv" -> Comparator.<Item>comparingInt(i -> i.rules.getType().isLand() ? 99 : i.mv);
            case "color" -> Comparator.<Item>comparingInt(CardCatalog::colorRank);
            case "type" -> Comparator.<Item>comparingInt(i -> groupRank(i.group));
            case "rarity" -> Comparator.<Item>comparingInt(i -> -rarityRank(i.rarity));
            case "newest" -> Comparator.<Item>comparingLong(i -> -i.firstPrinted);
            default -> null;
        };
        Comparator<Item> byName = Comparator.comparing((Item i) -> i.sortName).thenComparing(i -> i.nameLower);
        if (order == null) {
            order = byName;
        } else {
            order = order.thenComparing(byName);
        }
        if (q.descending) {
            order = order.reversed();
        }
        if (!phrase.isEmpty()) {
            // best matches first: the name is the search, starts with it, contains it, then everything else
            Comparator<Item> relevance = Comparator.comparingInt(i ->
                    i.nameLower.equals(phrase) ? 0 : i.nameLower.startsWith(phrase) ? 1 : i.nameLower.contains(phrase) ? 2 : 3);
            order = relevance.thenComparing(order);
        }
        out.sort(order);
        return out;
    }

    private static boolean matchesGroup(Item it, Set<String> groups) {
        CardType t = it.rules.getType();
        for (String g : groups) {
            boolean ok = switch (g) {
                case "Creatures" -> t.isCreature();
                case "Planeswalkers" -> t.isPlaneswalker();
                case "Battles" -> t.isBattle();
                case "Instants" -> t.isInstant();
                case "Sorceries" -> t.isSorcery();
                case "Artifacts" -> t.isArtifact();
                case "Enchantments" -> t.isEnchantment();
                case "Lands" -> t.isLand();
                default -> it.group.equals(g);
            };
            if (ok) return true;
        }
        return false;
    }

    /** White, blue, black, red, green, then multicolor, colorless, lands. */
    private static int colorRank(Item it) {
        if (it.rules.getType().isLand()) return 9;
        if (it.colorCount == 0) return 8;
        if (it.colorCount > 1) return 7;
        return switch (it.colors) {
            case WHITE -> 0;
            case BLUE -> 1;
            case BLACK -> 2;
            case RED -> 3;
            default -> 4;
        };
    }

    // ------------------------------------------------------------------ printings and sets

    /** Every printing of a card, newest set first, each version within a set on its own (the regular card,
     *  then its full-art, borderless or showcase versions): which set, its number there, its style and rarity. */
    static JsonArray printings(String name) {
        JsonArray a = new JsonArray();
        Item it = item(name);
        if (it == null) return a;
        CardDb db = FModel.getMagicDb().getCommonCards();
        CardEdition.Collection editions = FModel.getMagicDb().getEditions();
        List<PaperCard> prints = new ArrayList<>(db.getAllCards(it.rules));
        prints.removeIf(p -> p.isFoil());
        prints.sort(Comparator.comparingLong((PaperCard p) -> {
            CardEdition ed = editions.get(p.getEdition());
            return ed == null || ed.getDate() == null ? 0 : -ed.getDate().getTime();
        }).thenComparing((PaperCard p) -> style(p) == null ? 0 : 1)
          .thenComparing(PaperCard::getCollectorNumber, Comparator.nullsLast(CardCatalog::compareNumbers)));
        Set<String> seen = new HashSet<>();
        for (PaperCard p : prints) {
            if (!seen.add(p.getEdition() + "#" + p.getCollectorNumber())) continue; // one entry per version
            CardEdition ed = editions.get(p.getEdition());
            JsonObject o = new JsonObject();
            o.addProperty("set", p.getEdition());
            o.addProperty("setName", ed == null ? p.getEdition() : ed.getName());
            o.addProperty("number", p.getCollectorNumber());
            addPrinting(o, p);
            o.addProperty("rarity", rarityLetter(p.getRarity()));
            if (ed != null && ed.getDate() != null) {
                Calendar c = Calendar.getInstance();
                c.setTime(ed.getDate());
                o.addProperty("year", c.get(Calendar.YEAR));
            }
            a.add(o);
        }
        return a;
    }

    /** Collector numbers in the order they are printed: "9" before "10", "12a" after "12". */
    static int compareNumbers(String a, String b) {
        int na = leadingNumber(a), nb = leadingNumber(b);
        if (na != nb) return Integer.compare(na, nb);
        return a.compareTo(b);
    }

    private static int leadingNumber(String s) {
        int i = 0, n = 0;
        while (i < s.length() && i < 9 && Character.isDigit(s.charAt(i))) n = n * 10 + (s.charAt(i++) - '0');
        return i == 0 ? Integer.MAX_VALUE : n;
    }

    // ------------------------------------------------------------------ packs (the free collection)

    /**
     * Sets that make booster packs (core sets and expansions with a booster template), newest first, at most
     * {@code limit}. The client's Packs and Store pages offer these; packs cost only coins earned in play.
     */
    static JsonArray packSets(int limit) {
        CardEdition.Collection editions = FModel.getMagicDb().getEditions();
        List<CardEdition> list = new ArrayList<>();
        for (CardEdition ed : editions) {
            if (ed.getDate() == null || !ed.hasBoosterTemplate()) continue;
            if (ed.getType() != CardEdition.Type.CORE && ed.getType() != CardEdition.Type.EXPANSION) continue;
            list.add(ed);
        }
        list.sort(Comparator.comparing(CardEdition::getDate).reversed());
        JsonArray a = new JsonArray();
        for (CardEdition ed : list) {
            if (a.size() >= limit) break;
            JsonObject o = new JsonObject();
            o.addProperty("code", ed.getCode());
            o.addProperty("name", ed.getName());
            Calendar c = Calendar.getInstance();
            c.setTime(ed.getDate());
            o.addProperty("year", c.get(Calendar.YEAR));
            a.add(o);
        }
        return a;
    }

    /**
     * One pack of a set, the way the big online client's store packs are made: 5 commons, 2 uncommons and a rare
     * that becomes a mythic at that client's rate for the set (about 1 in 7 for recent sets), no basic lands.
     * The cards come from Forge's own boosters for the set, so only cards that are really in its packs show up.
     * Sets with a bonus sheet put one bonus card in place of a common (Mystical Archive, Retro artifacts,
     * Enchanting Tales, Breaking News: an uncommon, a rare 1 in 3, a mythic 1 in 15); some sets' commons turn into a Special Guest about 1 in 64; in Outlaws a
     * mythic is from The Big Score about 1 in 5. A rare or mythic the player already has four of is swapped for
     * one of the same rarity from the set that they have fewer of, while there is one (duplicate protection).
     * Null when the set makes no boosters.
     */
    static JsonArray openPack(String code) {
        CardEdition ed = FModel.getMagicDb().getEditions().get(code);
        if (ed == null || !ed.hasBoosterTemplate()) return null;
        java.util.Random rnd = java.util.concurrent.ThreadLocalRandom.current();
        PackSource src = new PackSource(ed);
        Set<String> names = new HashSet<>();
        List<PaperCard> commons = new ArrayList<>();

        // the rare slot first: a mythic at the set's rate (The Big Score in Outlaws, now and then)
        boolean mythic = src.has(CardRarity.MythicRare) && rnd.nextDouble() < 1.0 / mythicRate(ed);
        PaperCard top = null;
        String big = BIG_MYTHIC.get(ed.getCode());
        if (mythic && big != null && rnd.nextInt(5) == 0) top = src.take(big, CardRarity.MythicRare, names);
        if (top == null) top = src.take(ed.getCode(), mythic ? CardRarity.MythicRare : CardRarity.Rare, names);
        if (top == null) top = src.take(ed.getCode(), mythic ? CardRarity.Rare : CardRarity.MythicRare, names);
        List<PaperCard> uncommons = new ArrayList<>();
        for (int i = 0; i < 2; i++) {
            PaperCard u = src.take(ed.getCode(), CardRarity.Uncommon, names);
            if (u != null) uncommons.add(u);
        }
        // the commons; one may be a bonus-sheet card or a Special Guest instead
        int common = 5;
        PaperCard extra = null;
        String bonus = BONUS_SHEET.get(ed.getCode());
        if (bonus != null) {
            // the bonus slot is an uncommon that upgrades to a rare about 1 in 3, and a rare to a mythic about 1 in 5
            CardRarity br = rnd.nextInt(3) != 0 ? CardRarity.Uncommon : rnd.nextInt(5) != 0 ? CardRarity.Rare : CardRarity.MythicRare;
            extra = src.take(bonus, br, names);
            if (extra == null) extra = src.take(bonus, null, names);
        }
        if (extra == null && SPECIAL_GUESTS.contains(ed.getCode()) && rnd.nextInt(64) == 0) extra = src.take("SPG", null, names);
        if (extra != null) common--;
        for (int i = 0; i < common; i++) {
            PaperCard c = src.take(ed.getCode(), CardRarity.Common, names);
            if (c != null) commons.add(c);
        }

        JsonArray a = new JsonArray();
        if (top != null) a.add(json(protect(ed, top, names)));
        if (extra != null) a.add(json(extra));
        for (PaperCard u : uncommons) a.add(json(u));
        for (PaperCard c : commons) a.add(json(c));
        return a;
    }

    /** Sets with a Collector Booster here (the client's DFT_COLLECTOR product), and its special-version sections. */
    static final Set<String> COLLECTOR_SETS = Set.of("DFT");
    private static final Set<String> COLLECTOR_SECTIONS = Set.of("borderless", "showcase", "extended art", "etched", "full art");
    private static final Set<String> HEADLINER_SECTIONS = Set.of("borderless", "showcase", "extended art");

    /**
     * One Collector Booster of a set, at this game's eight cards: mostly special versions (borderless, showcase,
     * extended art and foil-etched printings) and two rares where a Play Booster has one.
     * <ol>
     * <li>a borderless, showcase or extended-art rare, a mythic about 1 in 4 (the headliner);</li>
     * <li>a second rare in any special version (etched too), a mythic about 1 in 6;</li>
     * <li>two uncommons in a special version, and one regular uncommon;</li>
     * <li>a common in a special version, and two regular commons.</li>
     * </ol>
     * Where a set has no special version of a rarity, that slot takes a regular card of it from the set's packs.
     * Duplicate protection: a rare or mythic the player has a playset of is swapped for another of the same
     * rarity and kind that they have fewer of. Rarest first. Null when the set has no Collector Booster here.
     */
    static JsonArray openCollectorPack(String code) {
        if (code == null || !COLLECTOR_SETS.contains(code)) return null;
        CardEdition ed = FModel.getMagicDb().getEditions().get(code);
        if (ed == null || !ed.hasBoosterTemplate()) return null;
        java.util.Random rnd = java.util.concurrent.ThreadLocalRandom.current();
        PackSource src = new PackSource(ed);
        Set<String> names = new HashSet<>();
        JsonArray a = new JsonArray();

        CardRarity first = rnd.nextInt(4) == 0 ? CardRarity.MythicRare : CardRarity.Rare;
        PaperCard top = special(ed, HEADLINER_SECTIONS, first, names, rnd, true);
        if (top == null) top = special(ed, HEADLINER_SECTIONS, other(first), names, rnd, true);
        if (top == null) top = src.take(code, first, names);
        CardRarity second = rnd.nextInt(6) == 0 ? CardRarity.MythicRare : CardRarity.Rare;
        PaperCard next = special(ed, COLLECTOR_SECTIONS, second, names, rnd, true);
        if (next == null) next = src.take(code, second, names);
        if (next == null) next = src.take(code, other(second), names);
        // mythics before rares
        if (top != null && next != null && next.getRarity() == CardRarity.MythicRare && top.getRarity() != CardRarity.MythicRare) {
            PaperCard t = top; top = next; next = t;
        }
        if (top != null) a.add(json(top));
        if (next != null) a.add(json(next));
        for (int i = 0; i < 3; i++) {
            PaperCard u = i < 2 ? special(ed, COLLECTOR_SECTIONS, CardRarity.Uncommon, names, rnd, false) : null;
            if (u == null) u = src.take(code, CardRarity.Uncommon, names);
            if (u != null) a.add(json(u));
        }
        for (int i = 0; i < 3; i++) {
            PaperCard c = i == 0 ? special(ed, COLLECTOR_SECTIONS, CardRarity.Common, names, rnd, false) : null;
            if (c == null) c = src.take(code, CardRarity.Common, names);
            if (c != null) a.add(json(c));
        }
        return a;
    }

    private static CardRarity other(CardRarity r) {
        return r == CardRarity.MythicRare ? CardRarity.Rare : CardRarity.MythicRare;
    }

    /**
     * A special version of a card of the set: a printing in one of these sections, of this rarity, whose card
     * isn't in the pack yet and is one the game has. With protect, one the player has fewer than four of when
     * there is any. Null when the set has none.
     */
    private static PaperCard special(CardEdition ed, Set<String> sections, CardRarity r, Set<String> inPack,
                                     java.util.Random rnd, boolean protect) {
        List<CardEdition.EditionEntry> all = ed.getAllCardsInSet();
        if (all == null) return null;
        CardDb db = FModel.getMagicDb().getCommonCards();
        List<PaperCard> pool = new ArrayList<>();
        for (CardEdition.EditionEntry e : all) {
            if (e.rarity() != r || e.collectorNumber() == null || inPack.contains(e.name()) || item(e.name()) == null) continue;
            String section = ed.getSectionForCollectorNumber(e.collectorNumber());
            if (section == null || !sections.contains(section)) continue;
            PaperCard pc = db.getCard(e.name(), ed.getCode(), e.collectorNumber());
            if (pc == null || pc.isFoil() || !e.collectorNumber().equals(pc.getCollectorNumber())) continue;
            pool.add(pc);
        }
        if (protect && PlayerCollection.active()) {
            List<PaperCard> fewer = new ArrayList<>();
            for (PaperCard pc : pool) if (PlayerCollection.allowed(pc) < PLAYSET) fewer.add(pc);
            if (!fewer.isEmpty()) pool = fewer;
        }
        if (pool.isEmpty()) return null;
        PaperCard pick = pool.get(rnd.nextInt(pool.size()));
        inPack.add(pick.getName());
        return pick;
    }

    /** The bonus sheet whose one card stands in for a common in a set's packs (by set code). */
    static final Map<String, String> BONUS_SHEET = Map.of("STX", "STA", "BRO", "BRR", "WOE", "WOT", "OTJ", "OTP");
    /** Sets where a common turns into a Special Guest about 1 in 64. */
    static final Set<String> SPECIAL_GUESTS = Set.of("BLB", "DSK", "FDN", "DFT", "TDM", "MH3");
    /** The set whose mythics may take the mythic's place (about 1 in 5). */
    static final Map<String, String> BIG_MYTHIC = Map.of("OTJ", "BIG");

    /**
     * How many packs, on average, hold a mythic: the big online client's published rates by set, about 1 in 8
     * for sets from 2017 to 2021 and 1 in 7 for later ones (older sets than its own use 1 in 8, the paper rate).
     */
    static double mythicRate(CardEdition ed) {
        switch (ed.getCode()) {
            case "XLN": case "RIX": case "DOM": case "M19": case "GRN": case "RNA": case "WAR": case "M20": case "ELD":
            case "THB": case "IKO": case "M21": case "STX": case "NEO": case "KTK": case "MKM":
                return 8;
            case "FIN": return 8.4;
            case "SPM": case "TMT": case "HOB": return 8.1;
            case "ZNR": case "KHM": case "MID": case "VOW": return 7.4;
            case "SIR": return 6.5;
            case "AKR": case "MAT": return 6;
            case "LCI": return 6.8;
            case "BRO": case "MSH": return 5.8;
            default:
                break;
        }
        Calendar c = Calendar.getInstance();
        c.set(2021, Calendar.JULY, 1);
        return ed.getDate() != null && ed.getDate().after(c.getTime()) ? 7 : 8;
    }

    /**
     * Cards for one pack, drawn from as many of Forge's boosters for the set as it takes: each asks for a set
     * code and a rarity (any rarity when null) and gets a card from Forge's packs it hasn't given yet, so every
     * card is one that really comes in the set's packs, at Forge's own odds within its sheet.
     */
    static final class PackSource {
        private static final int MOST = 300;          // boosters at most, for a card that is rare in them (Special Guests)
        private final CardEdition ed;
        private final List<PaperCard> seen = new ArrayList<>();
        private int made;

        PackSource(CardEdition ed) { this.ed = ed; }

        boolean has(CardRarity r) {
            List<CardEdition.EditionEntry> entries = ed.getCards();
            return entries != null && entries.stream().anyMatch(e -> e.rarity() == r && item(e.name()) != null);
        }

        PaperCard take(String set, CardRarity r, Set<String> names) {
            int i = 0;
            while (true) {
                while (i >= seen.size()) {
                    if (made >= MOST) return null;
                    made++;
                    for (PaperCard pc : forge.item.generation.BoosterGenerator.getBoosterPack(ed.getBoosterTemplate())) {
                        if (pc.isToken() || pc.getRules() == null || pc.getRules().getType().isBasicLand()) continue;
                        if (item(pc.getName()) == null) continue;
                        seen.add(pc);
                    }
                }
                PaperCard pc = seen.get(i);
                if (set.equals(pc.getEdition()) && (r == null || pc.getRarity() == r) && !names.contains(pc.getName())) {
                    seen.remove(i);
                    names.add(pc.getName());
                    return pc;
                }
                i++;
            }
        }
    }

    /** The copies of a card that make a playset: a fifth rare or mythic from a pack is swapped. */
    static final int PLAYSET = 4;

    /**
     * Duplicate protection: a rare or mythic the player has a playset of becomes another card of the same
     * rarity from the set, picked at random among those they have fewer than four of and that aren't in the
     * pack already. The card itself when nothing is limited, it isn't rare, or the set has nothing left to give.
     */
    static PaperCard protect(CardEdition ed, PaperCard pc, Set<String> inPack) {
        CardRarity r = pc.getRarity();
        if (!PlayerCollection.active() || (r != CardRarity.Rare && r != CardRarity.MythicRare)) return pc;
        if (PlayerCollection.allowed(pc) < PLAYSET) return pc;
        List<PaperCard> pool = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        List<CardEdition.EditionEntry> entries = ed.getCards();
        if (entries == null) return pc;
        for (CardEdition.EditionEntry e : entries) {
            if (e.rarity() != r || inPack.contains(e.name()) || !seen.add(e.name()) || item(e.name()) == null) continue;
            PaperCard other = DeckLibrary.lookup(e.name(), ed.getCode());
            if (other != null && PlayerCollection.allowed(other) < PLAYSET) pool.add(other);
        }
        if (pool.isEmpty()) return pc;
        PaperCard swap = pool.get(java.util.concurrent.ThreadLocalRandom.current().nextInt(pool.size()));
        inPack.add(swap.getName());
        return swap;
    }

    /**
     * A set's size for the collection book: how many different cards of each rarity (C, U, R, M) its main
     * card list has, leaving out basic lands and tokens. Null for an unknown set.
     */
    static JsonObject setInfo(String code) {
        CardEdition ed = code == null ? null : FModel.getMagicDb().getEditions().get(code);
        if (ed == null) return null;
        Map<String, Set<String>> by = new HashMap<>();
        for (String r : new String[] {"C", "U", "R", "M"}) by.put(r, new HashSet<>());
        List<CardEdition.EditionEntry> entries = ed.getCards();
        if (entries != null) {
            for (CardEdition.EditionEntry e : entries) {
                if (e.rarity() == null || e.rarity() == CardRarity.BasicLand || e.rarity() == CardRarity.Token) continue;
                if (item(e.name()) == null) continue;
                String r = rarityLetter(e.rarity());
                if (r.equals("S")) r = "R";
                Set<String> names = by.get(r);
                if (names != null) names.add(e.name());
            }
        }
        JsonObject o = new JsonObject();
        o.addProperty("code", ed.getCode());
        o.addProperty("name", ed.getName());
        if (ed.getDate() != null) {
            Calendar c = Calendar.getInstance();
            c.setTime(ed.getDate());
            o.addProperty("year", c.get(Calendar.YEAR));
        }
        JsonObject counts = new JsonObject();
        for (String r : new String[] {"C", "U", "R", "M"}) counts.addProperty(r, by.get(r).size());
        o.add("counts", counts);
        return o;
    }

    /** Sets that have cards, newest first, for the set filter. */
    static JsonArray sets() {
        Map<String, Integer> counts = new HashMap<>();
        for (Item it : items()) {
            for (String s : it.sets) counts.merge(s, 1, Integer::sum);
        }
        CardEdition.Collection editions = FModel.getMagicDb().getEditions();
        List<CardEdition> list = new ArrayList<>();
        for (String code : counts.keySet()) {
            CardEdition ed = editions.get(code);
            if (ed != null && ed.getDate() != null) list.add(ed);
        }
        list.sort(Comparator.comparing(CardEdition::getDate).reversed());
        JsonArray a = new JsonArray();
        for (CardEdition ed : list) {
            JsonObject o = new JsonObject();
            o.addProperty("code", ed.getCode());
            o.addProperty("name", ed.getName());
            Calendar c = Calendar.getInstance();
            c.setTime(ed.getDate());
            o.addProperty("year", c.get(Calendar.YEAR));
            o.addProperty("cards", counts.get(ed.getCode()));
            a.add(o);
        }
        return a;
    }
}
