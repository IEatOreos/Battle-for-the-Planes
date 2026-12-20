package forge.gamemodes.limited;

/**
 * Battle for the Planes: a door into the parts of Forge's limited code that are package-private. The engine
 * server's drafts (planes.server.LimitedEvents) keep their own state so a draft can be saved and picked up again,
 * and they need the same color tracking Forge's AI drafters use.
 */
public final class PlanesLimitedAccess {
    private PlanesLimitedAccess() { }

    /** The colors an AI drafter has settled on, empty at first (two colors at most, as in Forge's drafts). */
    public static DeckColors newDeckColors() {
        DeckColors c = new DeckColors();
        c.getChosenColors();      // addColorsOf reads the chosen set before it is first made
        return c;
    }
}
