package planes.server;

import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import forge.ai.AiProfileUtil;
import forge.localinstance.properties.ForgeConstants;

import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import java.io.File;
import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * The AI opponent the player sets up in the menu: its name, its portrait (one of Forge's avatars), how well it
 * plays (a hidden skill level, see AiSkill) and how it likes to play (its style).
 *
 * "ai_options" tells the client what it can choose from; "start_game" carries the choice as "opponent".
 */
final class AiOpponent {
    static final String DEFAULT_NAME = "Forge AI";
    /** A different Forge AI profile each game. */
    static final String RANDOM = "Random";

    private AiOpponent() { }

    /** The AI profiles Forge has (Default, Cautious, Reckless, Hard...). */
    static List<String> profiles() {
        List<String> list = new ArrayList<>();
        try {
            list.addAll(AiProfileUtil.getAvailableProfiles());
        } catch (RuntimeException ex) {
            ex.printStackTrace();
        }
        if (!list.contains("Default")) {
            list.add(0, "Default");
        }
        return list;
    }

    static File avatarSprite() {
        return new File(ForgeConstants.DEFAULT_SKINS_DIR + ForgeConstants.SPRITE_AVATARS_FILE);
    }

    /**
     * The avatars in Forge's sprite sheet, in Forge's own order: 100 x 100 squares read row by row, skipping
     * the first (it holds instructions) and any empty one, like Forge's desktop skin does. The last square
     * is Forge's "unknown player" question mark, so it is left out. Each entry is [x, y] in pixels from the
     * top-left corner.
     */
    static List<int[]> avatarCells() {
        List<int[]> cells = new ArrayList<>();
        File f = avatarSprite();
        if (!f.isFile()) {
            return cells;
        }
        try {
            BufferedImage img = ImageIO.read(f);
            if (img == null) {
                return cells;
            }
            for (int y = 0; y + 100 <= img.getHeight(); y += 100) {
                for (int x = 0; x + 100 <= img.getWidth(); x += 100) {
                    if (x == 0 && y == 0) {
                        continue;
                    }
                    int alpha = (img.getRGB(x + 50, y + 50) >>> 24) & 0xff;
                    if (alpha == 0) {
                        continue;
                    }
                    cells.add(new int[] {x, y});
                }
            }
        } catch (Exception ex) {
            ex.printStackTrace();
        }
        if (cells.size() > 1) {
            cells.remove(cells.size() - 1); // the question mark
        }
        return cells;
    }

    private static List<int[]> cells;

    static synchronized List<int[]> cachedCells() {
        if (cells == null) {
            cells = avatarCells();
        }
        return cells;
    }

    /** What the client can choose from: the AI profiles and the avatar picture with its squares. */
    static JsonObject options() {
        JsonObject o = Messages.of("ai_options");
        JsonArray p = new JsonArray();
        profiles().forEach(p::add);
        o.add("profiles", p);
        // skill levels (easiest first) and play styles: what the AI Opponent page offers (see AiSkill)
        o.add("levels", AiSkill.levelsJson());
        o.add("styles", AiSkill.stylesJson());
        File sprite = avatarSprite();
        if (sprite.isFile()) {
            o.addProperty("avatarSprite", sprite.getAbsolutePath());
        }
        JsonArray a = new JsonArray();
        for (int[] c : cachedCells()) {
            JsonArray xy = new JsonArray();
            xy.add(c[0]);
            xy.add(c[1]);
            a.add(xy);
        }
        o.add("avatars", a);
        o.addProperty("avatarSize", 100);
        return o;
    }

    /**
     * The opponent for one game, from the "opponent" object of "start_game" (missing parts get defaults):
     * { name, avatar, skill, style, deckTier, seed }. A ranked bot sends deckTier and seed for a deck of its own. "skill" is a level (1-6, or its id: "novice" ... "master", or "random");
     * "style" is "auto", "aggressive", "balanced" or "defensive". An older client's "profile" (one of Forge's AI
     * profiles: Default, Hard, Reckless...) still works and means the same as before (see AiSkill.fromForgeProfile).
     */
    static final class Choice {
        final String name;
        /** The skill level (hidden; see AiSkill). */
        final AiSkill.Level level;
        /** The style asked for: "auto" until the deck is known (see player). */
        String style;
        /** The Forge AI profile the AI plays with (set by player). */
        String profile;
        /** The avatar's index in "avatars" (-1: none chosen). */
        final int avatar;
        /** A ranked bot's deck tier (1-5), or 0: the AI brings a deck its level suits (DeckPower.pick). */
        int deckTier;
        /** A ranked bot's seed: with deckTier it picks the same deck every game (DeckPower.pickFor). Null: none. */
        Long seed;

        private Choice(String name, AiSkill.Level level, String style, int avatar) {
            this.name = name;
            this.level = level;
            this.style = style;
            this.avatar = avatar;
            this.profile = AiSkill.profileName(level, style);
        }

        /** A ranked bot: it has a deck of its own (a tier and a seed). */
        boolean hasOwnDeck() {
            return deckTier >= 1 && seed != null;
        }

        static Choice from(JsonObject o) {
            Random rnd = new Random();
            String name = str(o, "name");
            name = name == null ? "" : name.trim();
            if (name.isEmpty()) {
                name = DEFAULT_NAME;
            }
            if (name.length() > 40) {
                name = name.substring(0, 40);
            }
            if ("You".equalsIgnoreCase(name)) {
                name = name + " (AI)"; // the two players must not share a name
            }
            String skill = str(o, "skill");
            String style = str(o, "style");
            String profile = str(o, "profile");
            if (skill == null && profile != null) {
                // an older client: a Forge AI profile, or a skill level sent as the profile
                String[] old = AiSkill.fromForgeProfile(profile);
                if (old != null) {
                    skill = old[0];
                    if (style == null) {
                        style = old[1];
                    }
                } else {
                    skill = profile;
                }
            }
            AiSkill.Level level;
            if (skill != null && (RANDOM.equalsIgnoreCase(skill) || AiProfileUtil.AI_PROFILE_RANDOM_DUEL.equals(skill)
                    || AiProfileUtil.AI_PROFILE_RANDOM_MATCH.equals(skill))) {
                level = AiSkill.LEVELS[rnd.nextInt(AiSkill.LEVELS.length)];
            } else {
                level = AiSkill.find(skill);
                if (level == null) {
                    level = AiSkill.level(AiSkill.DEFAULT_LEVEL);
                }
            }
            String st = AiSkill.normalizeStyle(style);
            if (style != null && RANDOM.equalsIgnoreCase(style)) {
                st = AiSkill.STYLES[1 + rnd.nextInt(AiSkill.STYLES.length - 1)];
            }
            int count = cachedCells().size();
            int avatar = o != null && o.has("avatar") && !o.get("avatar").isJsonNull() ? o.get("avatar").getAsInt() : -1;
            if (avatar >= count) {
                avatar = -1;
            }
            Choice c = new Choice(name, level, st, avatar);
            // a ranked bot's own deck: its tier and seed (see DeckPower.pickFor)
            if (o != null && o.has("deckTier") && !o.get("deckTier").isJsonNull()) {
                try {
                    c.deckTier = Math.max(0, Math.min(DeckPower.TIERS, o.get("deckTier").getAsInt()));
                } catch (RuntimeException ignored) {
                    c.deckTier = 0;
                }
            }
            if (o != null && o.has("seed") && !o.get("seed").isJsonNull()) {
                try {
                    c.seed = o.get("seed").getAsLong();
                } catch (RuntimeException ignored) {
                    c.seed = null;
                }
            }
            return c;
        }

        private static String str(JsonObject o, String key) {
            return o != null && o.has(key) && !o.get(key).isJsonNull() ? o.get(key).getAsString() : null;
        }

        /** The Forge player for this AI, playing <code>deck</code> (an "auto" style follows the deck). */
        forge.LobbyPlayer player(String seatName, forge.deck.Deck deck) {
            if (AiSkill.AUTO.equals(style)) {
                DeckPower.Rating r = deck == null ? null : DeckPower.rate(deck);
                style = r != null && r.style != null ? r.style : AiSkill.BALANCED;
            }
            profile = AiSkill.ensureProfile(level, style);
            return AiSkill.player(seatName, avatar, profile, level);
        }

        /** Adds what the client shows about this AI to a "game_starting" entry. */
        void describe(JsonObject o, String prefix, forge.deck.Deck deck) {
            o.addProperty(prefix + "Profile", profile);
            o.addProperty(prefix + "Skill", level.id);
            o.addProperty(prefix + "SkillLabel", level.label);
            o.addProperty(prefix + "Style", style);
            DeckPower.Rating r = deck == null ? null : DeckPower.rate(deck);
            if (r != null) {
                o.addProperty(prefix + "DeckTier", r.tier);
                o.addProperty(prefix + "DeckTierName", DeckPower.tierName(r.tier));
            }
        }

        /** "Expert, Aggressive". */
        String summary() {
            return level.label + ", " + AiSkill.styleLabel(style);
        }
    }
}
