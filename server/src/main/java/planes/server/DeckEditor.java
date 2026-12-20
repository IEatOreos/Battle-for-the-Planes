package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.card.CardRules;
import forge.card.mana.ManaCost;
import forge.card.mana.ManaCostShard;
import forge.deck.CardPool;
import forge.deck.Deck;
import forge.deck.DeckFormat;
import forge.deck.DeckSection;
import forge.game.GameFormat;
import forge.item.PaperCard;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.Deque;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;

/**
 * The deck being built in the deck editor. The client sends small edits ("add this card", "make it the
 * commander", "undo") and gets the whole deck back each time, with counts, the mana curve and what still
 * keeps it from being legal, so everything the editor shows comes from Forge's own rules.
 *
 * Nothing is written to disk until {@link #save}.
 */
final class DeckEditor {
    static final String MAIN = "main", SIDE = "sideboard", CMD = "commander";
    private static final int UNDO_LIMIT = 60;

    private Deck deck;
    final String kind;          // DeckLibrary.COMMANDER or DeckLibrary.CONSTRUCTED
    private String format;      // "Commander", or the constructed format ("Freeform", "Modern"...)
    private String savedId;     // where it lives on disk; null until first saved
    /** How many steps of undo history stood behind the deck when it matched what is on disk; -1 when no
     *  amount of undoing or redoing leads back there (a new deck, a copy, or history that was lost). */
    private int cleanDepth;
    private String note;        // something to tell the player once ("Only one copy of ... is allowed")
    private String noteLevel = "info";

    private record Snapshot(Deck deck, String format) { }
    private final Deque<Snapshot> undo = new ArrayDeque<>();
    private final Deque<Snapshot> redo = new ArrayDeque<>();

    private DeckEditor(Deck deck, String kind, String format, String savedId, boolean dirty) {
        this.deck = deck;
        this.kind = kind;
        this.format = format;
        this.savedId = savedId;
        this.cleanDepth = dirty ? -1 : 0;
    }

    /** A new, empty deck. */
    static DeckEditor create(String kind, String format, String name) {
        boolean con = DeckLibrary.CONSTRUCTED.equals(kind);
        String k = con ? DeckLibrary.CONSTRUCTED : DeckLibrary.COMMANDER;
        String f = con ? (DeckLibrary.gameFormat(format) != null ? format : DeckLibrary.FREEFORM) : "Commander";
        String n = DeckLibrary.freeName(name == null || name.isBlank() ? "New deck" : name, null, k);
        return new DeckEditor(new Deck(n), k, f, null, true);
    }

    /** Opens a copy of a saved deck. A ready-made deck opens as a new deck of the player's own. */
    static DeckEditor open(String id) {
        Deck src = DeckLibrary.find(id);
        if (src == null) {
            return null;
        }
        String kind = DeckLibrary.kindOf(id);
        if (DeckLibrary.isMine(id)) {
            return new DeckEditor(new Deck(src, src.getName()), kind, DeckLibrary.formatOf(src, kind), id, false);
        }
        String base = src.getName();
        int tag = base.indexOf(" [");
        if (tag > 0 && base.endsWith("]")) {
            base = base.substring(0, tag); // "Abzan Armor [TDC] [2025]" -> "Abzan Armor"
        }
        String name = DeckLibrary.freeName(base + " (my copy)", null, kind);
        DeckEditor e = new DeckEditor(new Deck(src, name), kind, "Commander", null, true);
        e.note = "This is your own copy of the ready-made deck. Change anything you like.";
        return e;
    }

    boolean isCommander() {
        return !DeckLibrary.CONSTRUCTED.equals(kind);
    }

    Deck deck() {
        return deck;
    }

    String savedId() {
        return savedId;
    }

    // ------------------------------------------------------------------ rules of the deck's format

    private DeckFormat deckFormat() {
        return isCommander() ? DeckFormat.Commander : DeckFormat.Constructed;
    }

    private GameFormat gameFormat() {
        return isCommander() ? null : DeckLibrary.gameFormat(format);
    }

    private List<PaperCard> commanders() {
        return DeckLibrary.commanders(deck);
    }

    private CardPool pool(String section) {
        return switch (section == null ? MAIN : section) {
            case SIDE -> deck.getOrCreate(DeckSection.Sideboard);
            case CMD -> deck.getOrCreate(DeckSection.Commander);
            default -> deck.getMain();
        };
    }

    private int count(CardPool p) {
        return p == null ? 0 : p.countAll();
    }

    /** Copies of a card (any printing) across the whole deck. */
    private int copies(String name) {
        int n = 0;
        for (DeckSection s : new DeckSection[] {DeckSection.Main, DeckSection.Sideboard, DeckSection.Commander}) {
            CardPool p = deck.get(s);
            if (p != null) {
                n += p.countByName(name);
            }
        }
        return n;
    }

    /** How many copies of a card the deck may hold: 1 in Commander, 4 otherwise, any number of basic lands. */
    int maxCopies(PaperCard pc) {
        int max = deckFormat().getMaxCardCopies(pc);
        GameFormat gf = gameFormat();
        if (gf != null && gf.getRestrictedCards().contains(pc.getName())) {
            max = Math.min(max, 1);
        }
        return max;
    }

    /** Why this card isn't allowed in the deck (ignoring how many copies there are), or null if it is. */
    String illegalReason(PaperCard pc) {
        if (isCommander()) {
            if (!DeckFormat.Commander.isLegalCard(pc)) {
                return "Banned in Commander";
            }
            CardCatalog.Item it = CardCatalog.item(pc.getName());
            if (it != null && it.funny) {
                return "A joke card, not legal in Commander";
            }
            List<PaperCard> cmd = commanders();
            if (!cmd.isEmpty() && !DeckFormat.Commander.isLegalCardForCommanderPredicate(cmd).test(pc)) {
                return "Outside your commander's colors";
            }
            return null;
        }
        GameFormat gf = gameFormat();
        if (gf != null && !gf.getFilterRules().test(pc)) {
            return gf.getBannedCardNames().contains(pc.getName()) ? "Banned in " + format : "Not legal in " + format;
        }
        return null;
    }

    /** The test the card collection uses for "only cards I can put in this deck". */
    Predicate<CardCatalog.Item> legalFilter() {
        if (isCommander()) {
            List<PaperCard> cmd = commanders();
            Predicate<PaperCard> identity = cmd.isEmpty() ? pc -> true
                    : DeckFormat.Commander.isLegalCardForCommanderPredicate(cmd);
            return it -> !it.funny && DeckFormat.Commander.isLegalCard(it.card) && identity.test(it.card);
        }
        GameFormat gf = gameFormat();
        if (gf == null) {
            return null;
        }
        Predicate<PaperCard> rules = gf.getFilterRules();
        return it -> rules.test(it.card);
    }

    boolean canCommand(CardRules r) {
        return isCommander() && DeckFormat.Commander.isLegalCommander(r);
    }

    // ------------------------------------------------------------------ edits

    private void remember() {
        if (cleanDepth > undo.size()) {
            cleanDepth = -1;        // the saved state was ahead, in the redo history this edit throws away
        }
        undo.push(new Snapshot(new Deck(deck, deck.getName()), format));
        while (undo.size() > UNDO_LIMIT) {
            undo.removeLast();
            if (cleanDepth >= 0) {
                cleanDepth--;       // at 0 the saved state itself drops off the end: -1, out of reach
            }
        }
        redo.clear();
    }

    private void say(String text, String level) {
        note = text;
        noteLevel = level;
    }

    /** The card in the pool by name, preferably in this printing ("SET" or "SET#number"), else any copy. */
    private PaperCard find(CardPool pool, String name, String set) {
        PaperCard any = null, inSet = null;
        String[] p = DeckLibrary.printing(set);
        for (Map.Entry<PaperCard, Integer> e : pool) {
            if (!e.getKey().getName().equals(name)) {
                continue;
            }
            if (p[0] != null && p[0].equalsIgnoreCase(e.getKey().getEdition())) {
                if (p[1] == null || p[1].equalsIgnoreCase(e.getKey().getCollectorNumber())) {
                    return e.getKey();
                }
                if (inSet == null) {
                    inSet = e.getKey();
                }
            }
            if (any == null) {
                any = e.getKey();
            }
        }
        return inSet != null ? inSet : any;
    }

    /** Adds copies of a card to a section. Returns false (with a note) if no copy could be added. */
    boolean add(String name, String set, String section, int count) {
        if (CMD.equals(section)) {
            return setCommander(name, set);
        }
        if (SIDE.equals(section) && sideMax() == 0) {
            say("This kind of deck has no sideboard.", "warning");
            return false;
        }
        CardPool pool = pool(section);
        // keep the printing already in the deck, so a second copy looks like the first
        PaperCard pc = find(pool, name, set);
        if (pc == null) {
            pc = DeckLibrary.lookup(name, set);
        }
        if (pc == null) {
            say("Unknown card: " + name, "warning");
            return false;
        }
        int max = maxCopies(pc);
        int own = PlayerCollection.allowed(pc);
        int limit = Math.min(max, own);
        int room = limit == Integer.MAX_VALUE ? count : Math.min(count, limit - copies(pc.getName()));
        if (room <= 0) {
            if (own < max) {
                say(own == 0 ? "You don't have " + pc.getName() + " yet. Craft it with a wildcard (the Craft switch, over the cards), or open packs."
                        : "You have " + own + (own == 1 ? " copy" : " copies") + " of " + pc.getName() + ".", "warning");
            } else {
                say(max == 1 ? "Only one copy of " + pc.getName() + " is allowed in this deck."
                        : "A deck can have at most " + max + " copies of " + pc.getName() + ".", "warning");
            }
            return false;
        }
        remember();
        pool.add(pc, room);
        return true;
    }

    /** Removes copies of a card from a section (all of them when count is 0 or less). */
    boolean remove(String name, String set, String section, int count) {
        CardPool pool = pool(section);
        PaperCard pc = find(pool, name, set);
        if (pc == null) {
            return false;
        }
        remember();
        int left = count <= 0 ? Integer.MAX_VALUE : count;
        while (left > 0 && pc != null) {
            int have = pool.count(pc);
            int take = Math.min(have, left);
            pool.remove(pc, take);
            left -= take;
            pc = left > 0 ? find(pool, name, null) : null; // other printings of the same card
        }
        return true;
    }

    /** Sets how many copies of a card a section holds. */
    boolean setCount(String name, String set, String section, int count) {
        int have = pool(section).countByName(name);
        if (count == have) {
            return false;
        }
        return count > have ? add(name, set, section, count - have) : remove(name, set, section, have - count);
    }

    /** Moves copies between the deck, the sideboard and the commander's seat. */
    boolean move(String name, String set, String from, String to, int count) {
        if (from == null || to == null || from.equals(to)) {
            return false;
        }
        if (CMD.equals(to)) {
            return setCommander(name, set);
        }
        if (SIDE.equals(to) && sideMax() == 0) {
            say("This kind of deck has no sideboard.", "warning");
            return false;
        }
        CardPool src = pool(from);
        PaperCard pc = find(src, name, set);
        if (pc == null) {
            return false;
        }
        remember();
        int n = Math.min(count <= 0 ? Integer.MAX_VALUE : count, src.count(pc));
        src.remove(pc, n);
        pool(to).add(pc, n);
        return true;
    }

    /** Makes a card the commander. It joins the current commander when the two can lead together
     *  (partners, a Background, a Doctor's companion...); otherwise it takes the seat and the old
     *  commander goes into the deck. */
    boolean setCommander(String name, String set) {
        if (!isCommander()) {
            say("Only Commander decks have a commander.", "warning");
            return false;
        }
        PaperCard pc = find(deck.getMain(), name, set);
        if (pc == null) {
            pc = DeckLibrary.lookup(name, set);
        }
        if (pc == null) {
            say("Unknown card: " + name, "warning");
            return false;
        }
        if (!DeckFormat.Commander.isLegalCommander(pc.getRules())) {
            say(pc.getName() + " can't be a commander.", "warning");
            return false;
        }
        if (deck.getMain().countByName(pc.getName()) == 0 && PlayerCollection.allowed(pc) <= copies(pc.getName())) {
            say("You don't have " + pc.getName() + " yet. Craft it with a wildcard (the Craft switch, over the cards), or open packs.", "warning");
            return false;
        }
        CardPool seat = deck.getOrCreate(DeckSection.Commander);
        if (seat.countByName(pc.getName()) > 0) {
            return false;
        }
        remember();
        PaperCard partner = DeckFormat.Commander.getPartnerableCommander(deck, pc, true);
        if (partner == null) {
            for (PaperCard old : new ArrayList<>(commanders())) {
                seat.removeAll(old);
                if (deck.getMain().countByName(old.getName()) == 0) {
                    deck.getMain().add(old, 1);
                }
            }
        }
        // the commander's seat holds it, so it leaves the 99 and the sideboard
        for (DeckSection s : new DeckSection[] {DeckSection.Main, DeckSection.Sideboard}) {
            CardPool p = deck.get(s);
            if (p != null) {
                final String n = pc.getName();
                p.removeIf(c -> c.getName().equals(n));
            }
        }
        seat.add(pc, 1);
        say(partner != null ? pc.getName() + " joins " + partner.getName() + " as your commanders."
                : pc.getName() + " is now your commander.", "info");
        return true;
    }

    /** Takes a commander out of its seat and puts it into the deck. */
    boolean unsetCommander(String name) {
        CardPool seat = deck.get(DeckSection.Commander);
        PaperCard pc = seat == null ? null : find(seat, name, null);
        if (pc == null) {
            return false;
        }
        remember();
        seat.removeAll(pc);
        if (deck.getMain().countByName(pc.getName()) == 0) {
            deck.getMain().add(pc, 1);
        }
        return true;
    }

    boolean rename(String name) {
        String clean = DeckLibrary.cleanName(name);
        if (clean.equals(deck.getName())) {
            return false;
        }
        remember();
        Deck renamed = new Deck(deck, clean);
        deck = renamed;
        return true;
    }

    boolean setFormat(String name) {
        if (isCommander()) {
            return false;
        }
        String f = DeckLibrary.gameFormat(name) != null ? name : DeckLibrary.FREEFORM;
        if (f.equals(format)) {
            return false;
        }
        remember();
        format = f;
        return true;
    }

    /** Swaps the printing (set) of a card already in the deck. */
    boolean setPrinting(String name, String section, String oldSet, String newSet) {
        CardPool pool = pool(section);
        PaperCard old = find(pool, name, oldSet);
        PaperCard pc = DeckLibrary.lookup(name, newSet);
        if (old == null || pc == null || pc.equals(old)) {
            return false;
        }
        remember();
        int n = pool.count(old);
        pool.removeAll(old);
        pool.add(pc, n);
        return true;
    }

    boolean clear(String section) {
        boolean all = section == null || section.isEmpty() || "all".equals(section);
        remember();
        if (all || MAIN.equals(section)) deck.getMain().clear();
        if (all || SIDE.equals(section)) deck.getOrCreate(DeckSection.Sideboard).clear();
        if (all || CMD.equals(section)) deck.getOrCreate(DeckSection.Commander).clear();
        return true;
    }

    /** Replaces the cards with a pasted list. The deck keeps its name. */
    List<String> importText(String text) {
        DeckLibrary.ParseResult r = DeckLibrary.parse(deck.getName(), text, kind);
        if (r.deck == null) {
            say(r.error, "error");
            return r.warnings;
        }
        remember();
        Deck fresh = new Deck(r.deck, deck.getName());
        fresh.getTags().addAll(deck.getTags());
        deck = fresh;
        int n = count(deck.getMain()) + count(deck.get(DeckSection.Sideboard)) + commanders().size();
        say("Read " + n + " cards from the list" + (r.warnings.isEmpty() ? "." : ", with " + r.warnings.size()
                + (r.warnings.size() == 1 ? " note." : " notes.")), r.warnings.isEmpty() ? "info" : "warning");
        return r.warnings;
    }

    /** Adds basic lands, split by the colors of the spells in the deck: first up to a sensible number of
     *  lands (about 4 cards in 10), and once the deck has that many, up to the deck's full size. */
    boolean addBasicLands() {
        int room = mainTarget() - count(deck.getMain());
        if (room <= 0) {
            say("The deck is already full. Remove some cards first.", "warning");
            return false;
        }
        int landsNow = 0;
        for (Map.Entry<PaperCard, Integer> e : deck.getMain()) {
            if (e.getKey().getRules().getType().isLand()) {
                landsNow += e.getValue();
            }
        }
        int sensible = isCommander() ? 37 : Math.round(mainTarget() * 0.4f);
        int missing = landsNow < sensible ? Math.min(room, sensible - landsNow) : room;
        String more = missing < room ? " Press again to fill the rest of the deck with lands." : "";
        int allowed = 0;
        for (PaperCard c : commanders()) {
            allowed |= CardCatalog.mask(c.getRules().getColorIdentity());
        }
        boolean limit = isCommander() && !commanders().isEmpty();
        ManaCostShard[] shards = {ManaCostShard.WHITE, ManaCostShard.BLUE, ManaCostShard.BLACK, ManaCostShard.RED, ManaCostShard.GREEN};
        int[] bits = {CardCatalog.WHITE, CardCatalog.BLUE, CardCatalog.BLACK, CardCatalog.RED, CardCatalog.GREEN};
        String[] lands = {"Plains", "Island", "Swamp", "Mountain", "Forest"};
        double[] weight = new double[5];
        double total = 0;
        for (Map.Entry<PaperCard, Integer> e : withCommanders()) {
            ManaCost m = e.getKey().getRules().getManaCost();
            if (m == null) continue;
            for (int i = 0; i < 5; i++) {
                if (limit && (allowed & bits[i]) == 0) continue;
                double w = m.getShardCount(shards[i]) * e.getValue();
                weight[i] += w;
                total += w;
            }
        }
        if (total == 0 && limit) {
            // no colored costs yet: split evenly among the commander's colors
            for (int i = 0; i < 5; i++) {
                if ((allowed & bits[i]) != 0) {
                    weight[i] = 1;
                    total += 1;
                }
            }
        }
        if (total == 0) {
            PaperCard wastes = DeckLibrary.lookup("Wastes", null);
            if (wastes == null) {
                say("Add some spells first, so the lands can match their colors.", "warning");
                return false;
            }
            remember();
            deck.getMain().add(wastes, missing);
            say("Added " + missing + " Wastes." + more, "info");
            return true;
        }
        remember();
        int[] give = new int[5];
        int given = 0;
        for (int i = 0; i < 5; i++) {
            give[i] = (int) Math.floor(missing * weight[i] / total);
            given += give[i];
        }
        // hand out what rounding left over, biggest share first
        while (given < missing) {
            int best = -1;
            double bestGap = -1;
            for (int i = 0; i < 5; i++) {
                if (weight[i] <= 0) continue;
                double gap = missing * weight[i] / total - give[i];
                if (gap > bestGap) {
                    bestGap = gap;
                    best = i;
                }
            }
            give[best]++;
            given++;
        }
        StringBuilder sb = new StringBuilder("Added ");
        boolean first = true;
        for (int i = 0; i < 5; i++) {
            if (give[i] <= 0) continue;
            PaperCard existing = find(deck.getMain(), lands[i], null);
            PaperCard land = existing != null ? existing : DeckLibrary.lookup(lands[i], null);
            if (land == null) continue;
            deck.getMain().add(land, give[i]);
            sb.append(first ? "" : ", ").append(give[i]).append(' ').append(lands[i]);
            first = false;
        }
        say(sb.append('.').append(more).toString(), "info");
        return true;
    }

    boolean undo() {
        if (undo.isEmpty()) {
            return false;
        }
        redo.push(new Snapshot(deck, format));
        Snapshot s = undo.pop();
        deck = s.deck();
        format = s.format();
        return true;
    }

    boolean redo() {
        if (redo.isEmpty()) {
            return false;
        }
        undo.push(new Snapshot(deck, format));
        Snapshot s = redo.pop();
        deck = s.deck();
        format = s.format();
        return true;
    }

    /**
     * The id the deck had before its last save renamed it ("my:Old name"), or null when the last save kept its
     * id (or wrote a new copy). The client moves the deck Play uses along with it.
     */
    String renamedFrom;

    /**
     * Writes the deck to the player's decks. Returns its id. A rename writes the new file and checks it is on
     * disk before the old one is removed; if anything fails, the exception leaves the old deck, this editor's
     * id, its draft and its undo history exactly as they were, so saving again is a clean retry.
     */
    String save() {
        String oldId = savedId;
        String oldName = oldId == null ? null : DeckLibrary.nameOf(oldId);
        String name = DeckLibrary.freeName(deck.getName(), oldName, kind);
        Deck out = write(name);
        renamedFrom = null;
        if (oldName != null && !oldName.equals(name)) {
            try {
                DeckLibrary.deleteById(oldId);
            } catch (RuntimeException ex) {
                say("Saved as \"" + name + "\". The old copy, \"" + oldName + "\", could not be removed.", "warning");
            }
            renamedFrom = oldId;
        }
        commit(out, name);
        return savedId;
    }

    /** Saves under another name and keeps editing that copy; the original stays as it was on disk. */
    String saveAs(String name) {
        String free = DeckLibrary.freeName(name == null || name.isBlank() ? deck.getName() + " (copy)" : name, null, kind);
        Deck out = write(free);                 // nothing here changes until the copy is safely written
        renamedFrom = null;
        commit(out, free);
        return savedId;
    }

    /** Writes the draft under a name and checks the file is there. Changes nothing in the editor. */
    private Deck write(String name) {
        Deck out = new Deck(deck, name);
        DeckLibrary.setFormat(out, isCommander() ? null : format);
        DeckLibrary.save(out, kind);
        if (!DeckLibrary.onDisk(name, kind)) {
            throw new IllegalStateException("\"" + name + "\" could not be written to disk");
        }
        return out;
    }

    /** After a write that worked: the editor now edits that deck, and it is clean. */
    private void commit(Deck out, String name) {
        deck = new Deck(out, name);
        savedId = DeckLibrary.prefix(kind) + name;
        cleanDepth = undo.size();
    }

    String text() {
        return DeckLibrary.toText(deck, kind);
    }

    // ------------------------------------------------------------------ what the client shows

    private int sideMax() {
        Integer max = deckFormat().getSideRange() == null ? null : deckFormat().getSideRange().getMaximum();
        return max == null ? 15 : max;
    }

    /** Cards the main deck should hold: 99 beside one commander, 98 beside two, 60 or more otherwise. */
    private int mainTarget() {
        if (!isCommander()) {
            return 60;
        }
        return commanders().size() >= 2 ? 98 : 99;
    }

    private Iterable<Map.Entry<PaperCard, Integer>> withCommanders() {
        List<Map.Entry<PaperCard, Integer>> l = new ArrayList<>();
        for (Map.Entry<PaperCard, Integer> e : deck.getMain()) {
            l.add(e);
        }
        for (PaperCard c : commanders()) {
            l.add(Map.entry(c, 1));
        }
        return l;
    }

    private JsonObject entry(PaperCard pc, int count, String section, List<String> issues) {
        JsonObject o = CardCatalog.json(pc);
        o.addProperty("count", count);
        o.addProperty("section", section);
        int max = maxCopies(pc);
        o.addProperty("max", max == Integer.MAX_VALUE ? 99 : max);
        // the rules and the collection are separate questions: a card can break a rule and be unowned at once,
        // and crafting it must clear the one without hiding or touching the other
        String rule = null;
        if (CMD.equals(section)) {
            if (!DeckFormat.Commander.isLegalCommander(pc.getRules())) {
                rule = "Can't be a commander";
            }
        } else {
            rule = illegalReason(pc);
            if (rule == null && max != Integer.MAX_VALUE && copies(pc.getName()) > max) {
                rule = max == 1 ? "Only one copy allowed" : "At most " + max + " copies allowed";
            }
            if (canCommand(pc.getRules())) {
                o.addProperty("canCommand", true);
                crownPreview(o, pc);
            }
        }
        String own = ownershipIssue(pc);
        if (rule != null) {
            o.addProperty("ruleIssue", rule);
            issues.add(rule);
        }
        if (own != null) {
            o.addProperty("ownership", own);
        }
        String issue = rule != null ? rule : own;       // the one line a row has room for: the rule first
        if (issue != null) {
            o.addProperty("issue", issue);
        }
        return o;
    }

    private JsonArray section(CardPool pool, String section, List<String> issues) {
        List<Map.Entry<PaperCard, Integer>> l = new ArrayList<>();
        if (pool != null) {
            for (Map.Entry<PaperCard, Integer> e : pool) {
                l.add(e);
            }
        }
        l.sort(Comparator.<Map.Entry<PaperCard, Integer>>comparingInt(e -> CardCatalog.groupRank(DeckLibrary.groupOf(e.getKey().getRules())))
                .thenComparingInt(e -> e.getKey().getRules().getManaCost().getCMC())
                .thenComparing(e -> e.getKey().getName(), String.CASE_INSENSITIVE_ORDER));
        JsonArray a = new JsonArray();
        for (Map.Entry<PaperCard, Integer> e : l) {
            a.add(entry(e.getKey(), e.getValue(), section, issues));
        }
        return a;
    }

    private static String plural(int n, String one, String many) {
        return n + " " + (n == 1 ? one : many);
    }

    /** The whole deck as the editor shows it. */
    JsonObject state() {
        JsonObject d = new JsonObject();
        d.addProperty("id", savedId);
        d.addProperty("name", deck.getName());
        d.addProperty("kind", kind);
        d.addProperty("format", format);
        d.addProperty("dirty", cleanDepth != undo.size());
        d.addProperty("canUndo", !undo.isEmpty());
        d.addProperty("canRedo", !redo.isEmpty());

        List<String> issues = new ArrayList<>();
        List<String> cmdIssues = new ArrayList<>();
        JsonObject sections = new JsonObject();
        sections.add(CMD, section(deck.get(DeckSection.Commander), CMD, cmdIssues));
        sections.add(MAIN, section(deck.getMain(), MAIN, issues));
        sections.add(SIDE, section(deck.get(DeckSection.Sideboard), SIDE, issues));
        d.add("sections", sections);

        int main = count(deck.getMain()), side = count(deck.get(DeckSection.Sideboard)), cmd = commanders().size();
        int target = mainTarget();
        JsonObject counts = new JsonObject();
        counts.addProperty("main", main);
        counts.addProperty("sideboard", side);
        counts.addProperty("commander", cmd);
        counts.addProperty("total", main + (isCommander() ? cmd : 0));
        counts.addProperty("target", isCommander() ? 100 : 60);
        counts.addProperty("mainTarget", target);
        counts.addProperty("exact", isCommander());
        counts.addProperty("sideMax", sideMax());
        d.add("counts", counts);

        int identity = 0;
        JsonArray cmdNames = new JsonArray();
        for (PaperCard c : commanders()) {
            identity |= CardCatalog.mask(c.getRules().getColorIdentity());
            cmdNames.add(c.getName());
        }
        d.add("commanders", cmdNames);
        int deckColors = 0;
        for (Map.Entry<PaperCard, Integer> e : deck.getMain()) {
            deckColors |= CardCatalog.mask(e.getKey().getRules().getColor());
        }
        d.addProperty("identity", CardCatalog.letters(isCommander() ? identity : deckColors));
        PaperCard face = DeckLibrary.face(deck);
        if (face != null) {
            d.addProperty("artCard", face.getName());
            d.addProperty("artSet", face.getEdition());
        }
        d.add("stats", stats());

        // ---- what still keeps the deck from being played, in plain words
        JsonArray problems = new JsonArray();
        if (isCommander() && cmd == 0) {
            problems.add("Choose a commander.");
        }
        for (String s : cmdIssues) {
            problems.add("Your commander: " + s.toLowerCase() + ".");
        }
        if (main < target) {
            problems.add("Add " + plural(target - main, "more card", "more cards") + ".");
        } else if (isCommander() && main > target) {
            problems.add("Remove " + plural(main - target, "card", "cards") + ".");
        }
        Map<String, Integer> byIssue = new LinkedHashMap<>();
        for (String s : issues) {
            byIssue.merge(s, 1, Integer::sum);
        }
        for (Map.Entry<String, Integer> e : byIssue.entrySet()) {
            problems.add(plural(e.getValue(), "card", "cards") + ": " + e.getKey().toLowerCase() + ".");
        }
        if (side > sideMax()) {
            problems.add("The sideboard can hold at most " + sideMax() + " cards.");
        }
        String forge = DeckLibrary.problem(withFormat(), kind);
        if (forge != null && problems.size() == 0) {
            // something only Forge's own check caught: say it in its words
            String first = forge.replace("\n\n", ": ").replace("\n", ", ");
            problems.add("This deck " + first + (first.endsWith(".") ? "" : "."));
        }
        d.add("rules", problems.deepCopy());            // the rules alone
        JsonObject owned = ownership();                  // the collection alone, copies counted once per card name
        d.add("ownership", owned);
        int short_ = owned.get("missing").getAsInt();
        if (short_ > 0) {
            problems.add(plural(short_, "copy", "copies") + " you don't own yet.");
        }
        d.add("problems", problems);
        d.addProperty("legal", forge == null);

        JsonObject o = Messages.of("editor");
        o.add("deck", d);
        if (note != null) {
            o.addProperty("note", note);
            o.addProperty("noteLevel", noteLevel);
            note = null;
            noteLevel = "info";
        }
        return o;
    }

    /** The deck with its format written into it, as it would be saved (the legality check reads it). */
    private Deck withFormat() {
        Deck copy = new Deck(deck, deck.getName());
        DeckLibrary.setFormat(copy, isCommander() ? null : format);
        return copy;
    }

    /** Mana curve, card types and colored mana symbols of the main deck (with the commander). */
    private JsonObject stats() {
        int[] curve = new int[8], creatureCurve = new int[8];
        Map<String, Integer> types = new LinkedHashMap<>();
        Map<Character, Integer> pips = new HashMap<>();
        ManaCostShard[] shards = {ManaCostShard.WHITE, ManaCostShard.BLUE, ManaCostShard.BLACK, ManaCostShard.RED, ManaCostShard.GREEN};
        char[] letters = {'W', 'U', 'B', 'R', 'G'};
        int lands = 0, creatures = 0, spells = 0, mvTotal = 0, nonLand = 0;
        for (Map.Entry<PaperCard, Integer> e : withCommanders()) {
            CardRules r = e.getKey().getRules();
            int n = e.getValue();
            types.merge(DeckLibrary.groupOf(r), n, Integer::sum);
            if (r.getType().isLand()) {
                lands += n;
                continue;
            }
            ManaCost m = r.getManaCost();
            int mv = m == null ? 0 : Math.max(0, m.getCMC());
            int slot = Math.min(7, mv);
            curve[slot] += n;
            if (r.getType().isCreature()) {
                creatureCurve[slot] += n;
                creatures += n;
            } else {
                spells += n;
            }
            mvTotal += mv * n;
            nonLand += n;
            if (m != null) {
                for (int i = 0; i < 5; i++) {
                    int c = m.getShardCount(shards[i]) * n;
                    if (c > 0) {
                        pips.merge(letters[i], c, Integer::sum);
                    }
                }
            }
        }
        JsonObject s = new JsonObject();
        JsonArray c1 = new JsonArray(), c2 = new JsonArray();
        for (int i = 0; i < 8; i++) {
            c1.add(curve[i]);
            c2.add(creatureCurve[i]);
        }
        s.add("curve", c1);
        s.add("creatureCurve", c2);
        JsonObject t = new JsonObject();
        types.forEach(t::addProperty);
        s.add("types", t);
        JsonObject p = new JsonObject();
        for (char c : letters) {
            p.addProperty(String.valueOf(c), pips.getOrDefault(c, 0));
        }
        s.add("pips", p);
        s.addProperty("lands", lands);
        s.addProperty("creatures", creatures);
        s.addProperty("otherSpells", spells);
        s.addProperty("avgMv", nonLand == 0 ? 0 : Math.round(100.0 * mvTotal / nonLand) / 100.0);
        return s;
    }

    /**
     * What the deck holds beyond the player's collection, by card name across the commander's seat, the deck
     * and the sideboard: {"missing": copies in all, "cards": [{"name", "missing", "owned", "inDeck"}]}.
     */
    private JsonObject ownership() {
        Map<String, PaperCard> byName = new LinkedHashMap<>();
        for (DeckSection s : new DeckSection[] {DeckSection.Commander, DeckSection.Main, DeckSection.Sideboard}) {
            CardPool p = deck.get(s);
            if (p != null) {
                for (Map.Entry<PaperCard, Integer> e : p) {
                    byName.putIfAbsent(e.getKey().getName(), e.getKey());
                }
            }
        }
        JsonArray cards = new JsonArray();
        int missing = 0;
        for (Map.Entry<String, PaperCard> e : byName.entrySet()) {
            int own = PlayerCollection.allowed(e.getValue());
            int have = copies(e.getKey());
            if (own == Integer.MAX_VALUE || have <= own) {
                continue;
            }
            JsonObject c = new JsonObject();
            c.addProperty("name", e.getKey());
            c.addProperty("missing", have - own);
            c.addProperty("owned", own);
            c.addProperty("inDeck", have);
            cards.add(c);
            missing += have - own;
        }
        JsonObject o = new JsonObject();
        o.addProperty("missing", missing);
        o.add("cards", cards);
        return o;
    }

    /** "You have 2" when the deck holds more copies of a card than the player has earned, else null. */
    private String ownershipIssue(PaperCard pc) {
        int own = PlayerCollection.allowed(pc);
        if (own == Integer.MAX_VALUE || copies(pc.getName()) <= own) {
            return null;
        }
        return own == 0 ? "Not in your collection yet" : "You have " + own;
    }

    /** Adds what the editor needs to a card from the collection: how many are in the deck, whether it fits. */
    void annotate(JsonObject card, PaperCard pc) {
        int inMain = deck.getMain().countByName(pc.getName());
        CardPool side = deck.get(DeckSection.Sideboard);
        int inSide = side == null ? 0 : side.countByName(pc.getName());
        CardPool seat = deck.get(DeckSection.Commander);
        boolean isCmd = seat != null && seat.countByName(pc.getName()) > 0;
        if (inMain > 0) card.addProperty("inMain", inMain);
        if (inSide > 0) card.addProperty("inSide", inSide);
        if (isCmd) card.addProperty("isCommander", true);
        int max = Math.min(maxCopies(pc), PlayerCollection.allowed(pc));
        card.addProperty("max", max == Integer.MAX_VALUE ? 99 : max);
        int limit = maxCopies(pc);   // the deck's rule alone, so a card just crafted knows its new max
        card.addProperty("limit", limit == Integer.MAX_VALUE ? 99 : limit);
        int own = PlayerCollection.allowed(pc);
        if (own != Integer.MAX_VALUE) card.addProperty("owned", own);
        String why = illegalReason(pc);
        if (why != null) {
            card.addProperty("issue", why);
        }
        if (canCommand(pc.getRules())) {
            card.addProperty("canCommand", true);
            if (!isCmd) {
                crownPreview(card, pc);
            }
        }
    }

    /**
     * What making this card the commander would do, worked out the same way as {@link #setCommander} so the
     * editor can say it before the crown is pressed: "crown" is "lead" (the seat is empty), "partner" (it joins
     * the one commander already seated) or "replace" (every seated commander moves into the deck), and
     * "leaders" names the commanders it pairs with or replaces.
     */
    void crownPreview(JsonObject card, PaperCard pc) {
        List<PaperCard> seated = commanders();
        if (seated.isEmpty()) {
            card.addProperty("crown", "lead");
            return;
        }
        PaperCard partner = DeckFormat.Commander.getPartnerableCommander(deck, pc, true);
        card.addProperty("crown", partner != null ? "partner" : "replace");
        JsonArray leaders = new JsonArray();
        if (partner != null) {
            leaders.add(partner.getName());
        } else {
            seated.forEach(c -> leaders.add(c.getName()));
        }
        card.add("leaders", leaders);
    }
}
