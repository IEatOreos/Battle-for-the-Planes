package planes.server.ai;

import java.util.ArrayList;
import java.util.List;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCard;
import forge.ai.ability.SacrificeAi;
import forge.game.ability.AbilityUtils;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;

/**
 * "Each player sacrifices two creatures" (Tergrid's Shadow): only when the opponent gives up more than the bot does.
 * Forge's logic cast it into the bot's own better board. Only for cards Forge flagged.
 */
public class SacrificeLogic extends SacrificeAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    @Override
    protected AiAbilityDecision canPlay(final Player ai, final SpellAbility sa) {
        final Card host = sa.getHostCard();
        if (host != null && FreedCards.forgeFlagged(host) && "Player".equals(sa.getParam("Defined"))
                && !sa.usesTargeting() && "Creature".equals(sa.getParam("SacValid"))) {
            final int n = AbilityUtils.calculateAmount(host, sa.getParamOrDefault("Amount", "1"), sa);
            final int mine = loss(ai, n);
            int theirs = 0;
            for (Player o : ai.getOpponents()) {
                theirs = Math.max(theirs, loss(o, n));
            }
            if (DEBUG) {
                System.out.println("[sac] " + host + ": the bot gives up " + mine + ", the opponent " + theirs);
            }
            if (theirs <= mine + MARGIN) {
                return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
            }
            return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
        }
        return super.canPlay(ai, sa);
    }

    /** About a 2/2's worth more given up by the opponent. */
    private static final int MARGIN = 100;

    /** What the player gives up: their n least valuable creatures. */
    private static int loss(final Player p, final int n) {
        final List<Integer> values = new ArrayList<>();
        for (Card c : p.getCreaturesInPlay()) {
            values.add(ComputerUtilCard.evaluateCreature(c));
        }
        values.sort(null);
        int sum = 0;
        for (int i = 0; i < n && i < values.size(); i++) {
            sum += values.get(i);
        }
        return sum;
    }
}
