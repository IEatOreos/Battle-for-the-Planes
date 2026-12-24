package planes.server.ai;

import java.lang.reflect.Field;

import forge.game.Game;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.zone.ZoneType;

/**
 * The Monarch and The Initiative are marker cards in the command zone. A player who loses one keeps a reference to a card
 * that is in no zone any more but still says it is, and Forge's game copy fails on it, so the lookahead never works again
 * in that game. Dropping the reference is safe: Forge makes a new marker when the player gets it back.
 */
final class MarkerRepair {
    private static final String[] MARKERS = { "monarchEffect", "initiativeEffect" };
    private static Field[] fields;
    private static boolean broken;

    private MarkerRepair() { }

    static void repair(final Game game) {
        if (broken) {
            return;
        }
        try {
            if (fields == null) {
                final Field[] f = new Field[MARKERS.length];
                for (int i = 0; i < f.length; i++) {
                    f[i] = Player.class.getDeclaredField(MARKERS[i]);
                    f[i].setAccessible(true);
                }
                fields = f;
            }
            for (Player p : game.getRegisteredPlayers()) {
                for (Field f : fields) {
                    final Card marker = (Card) f.get(p);
                    if (marker != null && !p.getZone(ZoneType.Command).contains(marker)) {
                        f.set(p, null);
                        PlaySense.count("marker-repair");
                    }
                }
            }
        } catch (ReflectiveOperationException | RuntimeException ex) {
            broken = true; // Forge changed: the lookahead stays as Forge has it
            System.err.println("[planes] Could not repair the monarch marker: " + ex);
        }
    }
}
