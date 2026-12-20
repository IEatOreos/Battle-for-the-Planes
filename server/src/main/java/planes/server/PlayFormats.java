package planes.server;

import com.google.gson.JsonObject;
import forge.deck.Deck;
import forge.deck.DeckFormat;
import forge.game.GameFormat;
import forge.localinstance.properties.ForgeConstants;
import forge.model.FModel;
import java.io.File;
import java.util.List;

/**
 * The formats of the Play queues (Standard Play, Alchemy Play, Historic Play, Pioneer Play, Timeless Play and
 * Commander Play): games against the AI where both decks follow the format's rules.
 *
 * <p>Standard, Pioneer and Historic are Forge's sanctioned formats. Alchemy and Timeless are only in Forge's
 * archived formats, one file per update ("Timeless (2026-11-30)"): the newest one counts. Archived formats aren't
 * loaded by default, so they are read here once, on first use.
 */
final class PlayFormats {

    /** The 60-card queue formats, in the Play menu's order. */
    static final List<String> CONSTRUCTED = List.of("Standard", "Alchemy", "Historic", "Pioneer", "Timeless");
    static final String COMMANDER = "Commander";

    private static volatile GameFormat.Collection archived;

    private PlayFormats() {
    }

    /** The format a queue plays (null if Forge has no such format). */
    static GameFormat of(String name) {
        if (name == null || !CONSTRUCTED.contains(name)) {
            return null;
        }
        try {
            GameFormat gf = FModel.getFormats().contains(name) ? FModel.getFormats().get(name) : null;
            if (gf != null) {
                return gf;
            }
        } catch (RuntimeException ex) {
            // falls through to the archived formats
        }
        return newestArchived(name);
    }

    /** The newest archived format called "name (...)", by its effective date. */
    private static GameFormat newestArchived(String name) {
        GameFormat.Collection all = archived;
        if (all == null) {
            synchronized (PlayFormats.class) {
                if (archived == null) {
                    archived = new GameFormat.Collection(new GameFormat.Reader(
                            new File(ForgeConstants.FORMATS_DATA_DIR), new File(ForgeConstants.USER_FORMATS_DIR), true));
                }
                all = archived;
            }
        }
        GameFormat best = null;
        for (GameFormat f : all.getArchivedList()) {
            if (!f.getName().equals(name) && !f.getName().startsWith(name + " (")) {
                continue;
            }
            if (best == null || (f.getEffectiveDate() != null && best.getEffectiveDate() != null
                    && f.getEffectiveDate().after(best.getEffectiveDate()))) {
                best = f;
            }
        }
        return best;
    }

    /** Why a 60-card deck can't play in the format, in Forge's words, or null when it can. */
    static String problem(Deck d, String name) {
        if (d == null) {
            return "No deck.";
        }
        try {
            if (COMMANDER.equals(name)) {
                return DeckFormat.Commander.getDeckConformanceProblem(d);
            }
            GameFormat gf = of(name);
            if (gf == null) {
                return name + " isn't a format this engine knows.";
            }
            String p = DeckFormat.Constructed.getDeckConformanceProblem(d);
            return p != null ? p : gf.getDeckConformanceProblem(d);
        } catch (RuntimeException ex) {
            return "The deck couldn't be checked.";
        }
    }

    /** For a 60-card deck's summary: each queue format, with "" when the deck is legal in it, else the reason. */
    static JsonObject legality(Deck d) {
        JsonObject o = new JsonObject();
        for (String f : CONSTRUCTED) {
            String p = problem(d, f);
            o.addProperty(f, p == null ? "" : p);
        }
        return o;
    }
}
