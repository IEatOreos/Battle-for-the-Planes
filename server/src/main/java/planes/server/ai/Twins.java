package planes.server.ai;

import forge.game.GameObject;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

/** Plays that come to the same: four Memnites that could each shoot the Angel are one play to try out, not four. */
final class Twins {
    private Twins() { }

    /**
     * The same for two cards only if nothing that matters tells them apart. Its own Islands do differ: the first ones pay
     * for the spell (Convincing Mirage on the one that stays untapped).
     */
    private static String of(final Card c) {
        if (!c.isInZone(ZoneType.Battlefield) && !c.isInZone(ZoneType.Hand) || c.isFaceDown() || !c.getManaAbilities().isEmpty() || !c.getAttachedCards().isEmpty()
                || c.isAttachment() || c.hasRemembered() || !c.getImprintedCards().isEmpty()
                || c.getGame().getCombat() != null && c.isCreature() && !c.getGame().getCombat().getAttackers().isEmpty()) {
            return "#" + c.getId();
        }
        final StringBuilder sb = new StringBuilder(c.getName()).append(' ').append(c.getController().getId()).append(' ').append(c.getOwner().getId())
                .append(c.isTapped() ? " tapped" : "").append(c.isSick() ? " sick" : "").append(c.isToken() ? " token" : "")
                .append(c.isInZone(ZoneType.Hand) ? " hand" : "");
        if (c.isCreature()) {
            sb.append(' ').append(c.getNetPower()).append('/').append(c.getNetToughness()).append(' ').append(c.getDamage())
                    .append(' ').append(c.getKeywords().size());
        }
        if (!c.getCounters().isEmpty()) {
            sb.append(' ').append(c.getCounters());
        }
        return sb.append(' ').append(c.getNonManaAbilities().size()).toString();
    }

    /**
     * The play with this X and these targets, in words that two like ones share. With buyback or without is not the same,
     * nor are counters moved from A to B and from B to A.
     */
    static String play(final SpellAbility sa, final Integer x, final Aim.Targets t) {
        final Card from = sa.getHostCard();
        final StringBuilder sb = new StringBuilder(of(from)).append('|').append(sa.getDescription()).append('|').append(sa.isSpell()).append('|').append(sa.getOptionalCosts())
                .append('|').append(x);
        for (Map<GameObject, Integer> part : t.parts()) {
            final List<String> one = new ArrayList<>();
            for (Map.Entry<GameObject, Integer> e : part.entrySet()) {
                one.add((e.getKey() == from ? "itself" : e.getKey() instanceof Card c ? of(c) : e.getKey() instanceof Player p ? "player " + p.getId()
                        : e.getKey().getClass().getSimpleName() + System.identityHashCode(e.getKey())) + "=" + e.getValue());
            }
            sb.append('|').append(one);
        }
        return sb.toString();
    }
}
