package planes.server.ai;

import java.util.List;

import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Choices that wait until their cards are seen. A number fixed before (take three cards with Ad Nauseam, draw with Petals
 * of Insight) is only right for the cards the copy happened to deal; here the copies and the real game follow a rule that
 * looks at what is there, and the plan is the rule.
 */
final class AsItGoes {

    /** The life to keep after the dearest card there is, the usual one first. */
    private static final List<Integer> KEEP = List.of(3, 6, 10);
    /** More cards than this beyond a full hand are discarded before they are cast. */
    private static final int OVER = 3;
    private static final int LIBRARY = 5;

    private AsItGoes() {
    }

    /**
     * Whether to go on with "lose life equal to the card's mana value, and again" (Ad Nauseam): as long as even the
     * dearest card left in the library leaves the bot life enough. Null for anything else.
     */
    static Boolean goOn(final Player p, final SpellAbility sa) {
        if (sa == null || sa.getApi() != ApiType.Repeat || !sa.hasParam("RepeatOptional") || !Choices.on(p, sa)) {
            return null;
        }
        boolean life = false;
        for (SpellAbility s = sa.getAdditionalAbility("RepeatSubAbility"); s != null; s = s.getSubAbility()) {
            life |= s.getApi() == ApiType.LoseLife && s.getSVar("X").contains("CardManaCost");
        }
        if (!life) {
            return null;
        }
        int dearest = 0;
        for (Card c : p.getCardsIn(ZoneType.Library)) {
            dearest = Math.max(dearest, c.getCMC());
        }
        final String keep = Choices.ask(p, "keep", sa, KEEP.get(0).toString(), false, () -> KEEP.stream().map(String::valueOf).toList());
        return p.getLife() - dearest >= Integer.parseInt(keep) && p.getCardsIn(ZoneType.Library).size() > LIBRARY
                && p.getCardsIn(ZoneType.Hand).size() < p.getMaxHandSize() + (p.getGame().getPhaseHandler().isPlayerTurn(p) ? 1 : OVER);
    }

    /**
     * The cards on top drawn, or put on the bottom and the spell back in hand (Petals of Insight), once they have been
     * looked at: which of the choices, or -1 for anything else.
     */
    static int top(final Player p, final SpellAbility sa, final List<SpellAbility> choices) {
        int back = -1;
        int draw = -1;
        for (int i = 0; i < choices.size(); i++) {
            final SpellAbility s = choices.get(i);
            final SpellAbility then = s.getSubAbility();
            if (s.getApi() == ApiType.Dig && "-1".equals(s.getParam("LibraryPosition")) && then != null
                    && then.getApi() == ApiType.ChangeZone && "Hand".equals(then.getParam("Destination")) && "Parent".equals(then.getParam("Defined"))) {
                back = i;
            } else if (s.getApi() == ApiType.Draw) {
                draw = i;
            }
        }
        final int all = p.getCardsIn(ZoneType.Library).size();
        if (back < 0 || draw < 0 || choices.size() != 2 || !Choices.on(p, sa) || all == 0) {
            return -1;
        }
        final int n = Math.min(3, all);
        int seen = 0;
        int rest = 0;
        int i = 0;
        for (Card c : p.getCardsIn(ZoneType.Library)) {
            if (i++ < n) {
                seen += LongLook.drawn(p, c);
            } else {
                rest += LongLook.drawn(p, c);
            }
        }
        if (all <= n) {
            return back; // drawing would leave nothing to draw next turn
        }
        int mana = 0;
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            mana += !c.isTapped() && !c.getManaAbilities().isEmpty() ? 1 : 0;
        }
        // cast again at once it costs only mana that is left over, else the better part of a turn
        final int price = mana >= sa.getHostCard().getCMC() ? 10 : 45;
        return seen + price < rest * n / (all - n) ? back : draw;
    }
}
