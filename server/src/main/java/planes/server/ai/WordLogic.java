package planes.server.ai;

import java.util.List;
import java.util.Locale;

import forge.game.GameObject;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.spellability.SpellAbility;

/**
 * Cards that replace one word with another (Trait Doctoring, Whim of Volrath): only a word the target has is worth
 * replacing, and only a target that has one is worth aiming at. Forge replaces any word of any permanent.
 */
final class WordLogic {

    private static final List<String> COLORS = List.of("white", "blue", "black", "red", "green");
    private static final List<String> LANDS = List.of("plains", "island", "swamp", "mountain", "forest");

    private WordLogic() {
    }

    /** Whether the spell changes the text of what it targets, right away or by a choice of what kind of word. */
    static boolean changes(final SpellAbility sa) {
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.ChangeText || kinds(s)) {
                return true;
            }
        }
        return false;
    }

    /** A choice between kinds of word: a colour or a basic land type. */
    static boolean kinds(final SpellAbility sa) {
        return sa.getApi() == ApiType.GenericChoice && !sa.getAdditionalAbilityList("Choices").isEmpty()
                && sa.getAdditionalAbilityList("Choices").stream().allMatch(c -> c.getApi() == ApiType.ChangeText);
    }

    /** Whether the way to aim it gives it a word to replace. */
    static boolean sensible(final SpellAbility sa, final Aim.Targets aim) {
        boolean card = false;
        for (java.util.Map<GameObject, Integer> part : aim.parts()) {
            for (GameObject o : part.keySet()) {
                final Card c = o instanceof Card t ? t : o instanceof SpellAbility s ? s.getHostCard() : null;
                card |= c != null;
                if (c != null && (has(text(c), COLORS) || has(text(c), LANDS))) {
                    return true;
                }
            }
        }
        return !card;
    }

    /** Whether the target has a word of the kind this part of the choice replaces. */
    static boolean fits(final SpellAbility change) {
        final String text = text(change);
        return change.hasParam("ChangeColorWord") && has(text, COLORS) || change.hasParam("ChangeTypeWord") && has(text, LANDS);
    }

    private static boolean has(final String text, final List<String> words) {
        final String low = text.toLowerCase(Locale.ROOT);
        // "red" isn't in "triggered", but "island" is in "islandwalk"
        return words.stream().anyMatch(w -> words == COLORS ? TypeLogic.hasColor(low, w) : low.contains(w));
    }

    /** The words of the cards the ability aims at, by itself or through the part it belongs to. */
    static String text(final SpellAbility sa) {
        final StringBuilder sb = new StringBuilder();
        final List<GameObject> objects = new java.util.ArrayList<>();
        for (SpellAbility part = sa; part != null; part = part.getParent()) {
            part.getTargets().forEach(objects::add);
        }
        if (objects.isEmpty() && sa.hasParam("Defined")) {
            AbilityUtils.getDefinedObjects(sa.getHostCard(), sa.getParam("Defined"), sa).forEach(objects::add);
        }
        for (GameObject o : objects) {
            final Card c = o instanceof Card t ? t : o instanceof SpellAbility s ? s.getHostCard() : null;
            if (c != null) {
                sb.append(text(c));
            }
        }
        return sb.toString();
    }

    private static String text(final Card c) {
        final StringBuilder sb = new StringBuilder();
        sb.append(c.getType()).append(' ').append(c.getOracleText()).append(' ');
        // a word in a cost or a keyword's own name ("Forestwalk")
        c.getKeywords().forEach(k -> sb.append(k.getOriginal()).append(' '));
        return sb.toString();
    }
}
