package planes.server;

import forge.GuiDesktop;
import forge.gamemodes.match.HostedMatch;
import forge.gui.interfaces.IGuiGame;

/**
 * Forge needs a "GUI platform" object even when nothing is drawn. We reuse Forge's desktop one,
 * which already copes with running headless, and only change where Forge's data files live.
 */
final class PlanesGuiBase extends GuiDesktop {
    private final String assetsDir;

    PlanesGuiBase(String assetsDir) {
        this.assetsDir = assetsDir;
    }

    /** Folder that contains Forge's "res" folder (card scripts, decks, editions...). Must end with "/". */
    @Override
    public String getAssetsDir() {
        return assetsDir;
    }

    /** Forge's desktop version also registers the match with its Swing window, which we don't have. */
    @Override
    public HostedMatch hostMatch() {
        return new HostedMatch();
    }

    /**
     * The window an AI vs AI game is watched through. Forge asks for one when no human plays (both seats
     * are AIs); the server sets it just before such a game starts.
     */
    static volatile IGuiGame spectatorGui;

    @Override
    public IGuiGame getNewGuiGame() {
        IGuiGame g = spectatorGui;
        if (g == null) {
            throw new UnsupportedOperationException("Battle for the Planes creates its own BridgeGuiGame");
        }
        return g;
    }
}
