package planes.server;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;

import forge.game.Game;
import forge.game.GameEntity;
import forge.game.card.Card;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.player.Player;
import forge.game.zone.ZoneType;

/**
 * Review sandbox only (the engine runs with test hooks): an attack an AI player makes next, laid down by a recording
 * fixture, so a four-player block can be recorded without waiting on the AI's own choice (Step 9.11). The fixture
 * line {@code planesattack=p1:Grizzly Bears>p0;p1:Craw Wurm>p2} sends the creatures named, of seat 1, at seats 0
 * and 2. The AI still declares in the real declare-attackers step: only what it declares is this plan; everything
 * after it (blocks, priority, damage) is the game's own. Never used in a real game.
 */
final class SandboxPlans {
    private SandboxPlans() {
    }

    /** By attacking player id: (card name, defending player id) for each planned attacker. */
    private static final Map<Integer, List<Object[]>> ATTACKS = new ConcurrentHashMap<>();

    /** Players to rename once the fixture is laid out ({@code p2name=Vesna}: Forge's own text has no such line). */
    private static final Map<Player, String> NAMES = new ConcurrentHashMap<>();

    /** Renames the players the last fixture named (on the game thread, after Forge has laid the table out). */
    static void applyNames() {
        for (Map.Entry<Player, String> e : NAMES.entrySet()) {
            e.getKey().setName(e.getValue());
        }
        NAMES.clear();
    }

    /** Reads and removes the plan lines of a fixture's text; what is left is Forge's own game-state text. */
    static String take(String text, Game game) {
        if (!DeckLibrary.testHooks() || text == null || game == null) {
            return text;
        }
        StringBuilder rest = new StringBuilder();
        for (String line : text.split("\\r?\\n")) {
            java.util.regex.Matcher nm = java.util.regex.Pattern.compile("^(p\\d+)name=(.+)$").matcher(line.trim());
            if (nm.matches()) {
                Player who = seat(game, nm.group(1));
                if (who != null) {
                    NAMES.put(who, nm.group(2).trim());
                }
                continue;
            }
            if (!line.startsWith("planesattack=")) {
                rest.append(line).append('\n');
                continue;
            }
            for (String part : line.substring("planesattack=".length()).split(";")) {
                // p1:Grizzly Bears>p0
                int colon = part.indexOf(':'), arrow = part.lastIndexOf('>');
                if (colon < 0 || arrow < colon) {
                    continue;
                }
                Player from = seat(game, part.substring(0, colon).trim());
                Player to = seat(game, part.substring(arrow + 1).trim());
                if (from == null || to == null) {
                    continue;
                }
                ATTACKS.computeIfAbsent(from.getId(), k -> new ArrayList<>())
                       .add(new Object[] { part.substring(colon + 1, arrow).trim(), to.getId() });
            }
        }
        return rest.toString();
    }

    private static Player seat(Game game, String key) {
        if (!key.startsWith("p")) {
            return null;
        }
        try {
            int i = Integer.parseInt(key.substring(1));
            return i >= 0 && i < game.getPlayers().size() ? game.getPlayers().get(i) : null;
        } catch (NumberFormatException ex) {
            return null;
        }
    }

    /**
     * The AI's declaration, when a plan waits for this player: its attack is the plan (each named creature it controls,
     * untapped and able, at the planned player). Returns false, and changes nothing, when there is no plan.
     */
    static boolean declare(Player attacker, Combat combat) {
        List<Object[]> plan = ATTACKS.remove(attacker.getId());
        if (plan == null || plan.isEmpty()) {
            return false;
        }
        for (Card c : new ArrayList<>(combat.getAttackers())) {
            combat.removeFromCombat(c);
        }
        List<Card> used = new ArrayList<>();
        for (Object[] p : plan) {
            String name = (String) p[0];
            int defender = (Integer) p[1];
            GameEntity target = null;
            for (GameEntity ge : combat.getDefenders()) {
                if (ge instanceof Player pl && pl.getId() == defender) {
                    target = ge;
                }
            }
            if (target == null) {
                PlanesServer.log("sandbox attack plan: player " + defender + " can't be attacked");
                continue;
            }
            for (Card c : attacker.getCardsIn(ZoneType.Battlefield)) {
                if (c.isCreature() && !used.contains(c) && name.equalsIgnoreCase(c.getName()) && CombatUtil.canAttack(c, target)) {
                    combat.addAttacker(c, target);
                    used.add(c);
                    break;
                }
            }
        }
        if (!CombatUtil.validateAttackers(combat)) {
            PlanesServer.log("sandbox attack plan: not a legal attack, the AI decides instead");
            for (Card c : new ArrayList<>(combat.getAttackers())) {
                combat.removeFromCombat(c);
            }
            return false;
        }
        PlanesServer.log("sandbox attack plan: " + used.size() + " attacker(s) declared");
        return true;
    }
}
