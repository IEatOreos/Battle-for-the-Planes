package planes.server.ai;

import java.util.List;

import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/**
 * "At the beginning of your upkeep, sacrifice this unless you sacrifice N lands" (Cosmic Larva, Bog Elemental): only
 * with lands enough to cast it and feed it for three turns. Forge's logic, and the simulation, which ends before the
 * first upkeep, cast it on three lands. Only for cards Forge flagged.
 */
final class UpkeepGate {

    private static final boolean ON = !Boolean.getBoolean("planes.ai.noupkeepgate");
    private static final java.util.regex.Pattern SAC_LANDS = java.util.regex.Pattern.compile("Sac<(\\d+)/Land>");

    private UpkeepGate() {
    }

    static boolean blocks(final List<SpellAbility> chosen) {
        for (SpellAbility sa : chosen) {
            if (blocks(sa)) {
                return true;
            }
        }
        return false;
    }

    static boolean blocks(final SpellAbility sa) {
        final Card c = sa.getHostCard();
        final Player ai = sa.getActivatingPlayer();
        if (!ON || c == null || ai == null || !sa.isSpell() || !c.isPermanent() || !FreedCards.forgeFlagged(c)) {
            return false;
        }
        final int n = landsPerUpkeep(c);
        if (n == 0) {
            return false;
        }
        final int lands = ai.getLandsInPlay().size();
        return lands < c.getCMC() + 3 * n;
    }

    private static int landsPerUpkeep(final Card c) {
        for (Trigger t : c.getTriggers()) {
            if (t.getMode() != TriggerType.Phase || !"Upkeep".equals(t.getParam("Phase")) || !t.hasParam("Execute")) {
                continue;
            }
            final String exec = c.getSVar(t.getParam("Execute"));
            final java.util.regex.Matcher m = SAC_LANDS.matcher(exec == null ? "" : exec);
            if (exec != null && exec.contains("UnlessCost$") && m.find()) {
                return Integer.parseInt(m.group(1));
            }
        }
        return 0;
    }
}
