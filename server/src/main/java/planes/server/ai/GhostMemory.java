package planes.server.ai;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

import forge.game.Game;
import forge.game.card.Card;
import forge.game.zone.ZoneType;

/**
 * Permanents that remember a token which no longer exists: one that exiled it "until this leaves the battlefield"
 * (Gelatinous Cube, Admonition Angel), or fought it. Forge can't copy the game with such a memory, so every lookahead
 * failed until the permanent left. The memory is put aside while the bot thinks and given back before anything happens.
 */
final class GhostMemory implements AutoCloseable {
    /** The zones Forge's copy of a game has. */
    private static final ZoneType[] ZONES = {
        ZoneType.Battlefield, ZoneType.Library, ZoneType.Graveyard, ZoneType.Hand, ZoneType.Exile, ZoneType.Command, ZoneType.Stack
    };

    private record Memory(Card card, List<Object> all) { }

    private final List<Memory> aside = new ArrayList<>();

    static GhostMemory putAside(final Game game) {
        final GhostMemory g = new GhostMemory();
        try {
            Set<Integer> here = null;
            for (Card c : game.getCardsInGame()) {
                if (!c.hasRemembered()) {
                    continue;
                }
                if (here == null) {
                    here = new HashSet<>();
                    for (ZoneType z : ZONES) {
                        for (Card known : game.getCardsIn(z)) {
                            here.add(known.getId());
                        }
                    }
                }
                final List<Object> all = new ArrayList<>(), kept = new ArrayList<>();
                for (Object o : c.getRemembered()) {
                    all.add(o);
                    if (!(o instanceof Card r) || r.getZone() == null || here.contains(r.getId())) {
                        kept.add(o);
                    }
                }
                if (kept.size() < all.size()) {
                    g.aside.add(new Memory(c, all));
                    c.clearRemembered();
                    c.addRemembered(kept);
                    PlaySense.count("ghost-memory");
                }
            }
        } catch (RuntimeException ex) {
            System.err.println("[planes] Could not put old memories aside: " + ex);
        }
        return g;
    }

    @Override
    public void close() {
        for (Memory m : aside) {
            m.card.clearRemembered();
            m.card.addRemembered(m.all);
        }
    }
}
