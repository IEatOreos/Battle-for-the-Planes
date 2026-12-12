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
 * The AI opponent the player sets up in the menu: its name, its portrait (one of Forge's avatars) and its
 * difficulty (one of Forge's AI profiles, the "AI personality" in Forge's own preferences).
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

    /** The opponent for one game, from the "opponent" object of "start_game" (missing parts get defaults). */
    static final class Choice {
        final String name;
        final String profile;
        /** The avatar's index in "avatars" (-1: none chosen). */
        final int avatar;

        private Choice(String name, String profile, int avatar) {
            this.name = name;
            this.profile = profile;
            this.avatar = avatar;
        }

        static Choice from(JsonObject o) {
            Random rnd = new Random();
            String name = o != null && o.has("name") && !o.get("name").isJsonNull() ? o.get("name").getAsString().trim() : "";
            if (name.isEmpty()) {
                name = DEFAULT_NAME;
            }
            if (name.length() > 40) {
                name = name.substring(0, 40);
            }
            if ("You".equalsIgnoreCase(name)) {
                name = name + " (AI)"; // the two players must not share a name
            }
            List<String> known = profiles();
            String profile = o != null && o.has("profile") && !o.get("profile").isJsonNull() ? o.get("profile").getAsString() : "Default";
            if (RANDOM.equals(profile) || AiProfileUtil.AI_PROFILE_RANDOM_DUEL.equals(profile)
                    || AiProfileUtil.AI_PROFILE_RANDOM_MATCH.equals(profile)) {
                profile = known.get(rnd.nextInt(known.size()));
            } else if (!known.contains(profile)) {
                profile = "Default";
            }
            int count = cachedCells().size();
            int avatar = o != null && o.has("avatar") && !o.get("avatar").isJsonNull() ? o.get("avatar").getAsInt() : -1;
            if (avatar >= count) {
                avatar = -1;
            }
            return new Choice(name, profile, avatar);
        }
    }
}
