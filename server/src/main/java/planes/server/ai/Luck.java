package planes.server.ai;

import forge.game.ability.ApiType;
import forge.game.spellability.SpellAbility;

/**
 * Cards that flip coins: one deal of the look ahead says little about them, and the number of flips that did best in it
 * was only lucky there.
 */
final class Luck {

    private Luck() {
    }

    /** Whether the play flips a coin or rolls a die as it resolves. */
    static boolean flips(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.FlipCoin || s.getApi() == ApiType.RollDice
                    || s.getAdditionalAbility("RepeatSubAbility") != null && flips(s.getAdditionalAbility("RepeatSubAbility"))) {
                return true;
            }
        }
        return false;
    }

    /** Whether it does the same over and over with a card from a library or the like (Kaboom!). */
    static boolean repeats(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            final SpellAbility each = s.getAdditionalAbility("RepeatSubAbility");
            if (each != null && LongLook.unseen(each)) {
                return true;
            }
        }
        return false;
    }

    /** Whether chance picks what is lost (Whims of the Fates). */
    static boolean picks(final SpellAbility sa) {
        return sa.getApi() == ApiType.MultiplePiles && sa.hasParam("RandomChosen");
    }

    /**
     * The number to choose, or -1 for a card without a rule. Squee's Revenge draws two cards a flip, but only if all are
     * won: one flip and two are worth a card each on average, more flips less, and one wins more often.
     */
    static int number(final SpellAbility sa) {
        return sa != null && sa.getHostCard() != null && "Squee's Revenge".equals(sa.getHostCard().getName()) ? 1 : -1;
    }
}
