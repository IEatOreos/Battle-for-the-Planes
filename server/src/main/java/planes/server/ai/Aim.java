package planes.server.ai;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

import forge.game.Game;
import forge.game.GameEntity;
import forge.game.GameObject;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.SpellAbilityStackInstance;
import forge.game.zone.ZoneType;

/**
 * The ways to aim a spell, for the bot to try in copies: every part that targets, in order (a later part may ask for
 * cards of the player the first one chose), one target or a few, a spell on the stack, damage split so that it kills.
 */
final class Aim {

    /** The targets of each targeting part, in the order of the parts, with the share of each when they are divided. */
    record Targets(List<Map<GameObject, Integer>> parts) {
        @Override
        public String toString() {
            final StringBuilder sb = new StringBuilder();
            for (Map<GameObject, Integer> p : parts) {
                sb.append(sb.isEmpty() ? "" : " / ");
                sb.append(p.keySet());
                if (p.values().stream().anyMatch(v -> v > 0)) {
                    sb.append(p.values());
                }
            }
            return sb.toString();
        }
    }

    private Aim() {
    }

    static List<SpellAbility> parts(final SpellAbility sa) {
        final List<SpellAbility> out = new ArrayList<>();
        for (SpellAbility s = sa; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting()) {
                out.add(s);
            }
        }
        return out;
    }

    static void clear(final SpellAbility sa) {
        for (SpellAbility s : parts(sa)) {
            s.clearTargets();
        }
    }

    /** Sets the targets; false if they are no longer legal. */
    static boolean set(final SpellAbility sa, final Targets t) {
        final List<SpellAbility> parts = parts(sa);
        if (parts.size() != t.parts.size()) {
            return false;
        }
        for (int i = 0; i < parts.size(); i++) {
            parts.get(i).clearTargets();
        }
        for (int i = 0; i < parts.size(); i++) {
            if (!set(parts.get(i), t.parts.get(i))) {
                return false;
            }
        }
        return true;
    }

    private static boolean set(final SpellAbility part, final Map<GameObject, Integer> group) {
        part.clearTargets();
        for (Map.Entry<GameObject, Integer> e : group.entrySet()) {
            final GameObject o = e.getKey();
            if (o instanceof SpellAbility s ? !part.canTargetSpellAbility(s) : !part.canTarget(o)) {
                return false;
            }
            part.getTargets().add(o);
            if (part.isDividedAsYouChoose()) {
                part.addDividedAllocation(o, e.getValue());
            }
        }
        if (chooser(part) != null) {
            // in the real game it is asked for its choice as the ability is used
            part.setTargetingPlayer(chooser(part));
        }
        return part.isTargetNumberValid();
    }

    /** Up to {@code cap} ways to aim it; one empty way if nothing in it targets; none if it can't be aimed. */
    static List<Targets> all(final SpellAbility sa, final Player ai, final int cap) {
        final List<Targets> out = new ArrayList<>();
        final List<SpellAbility> parts = parts(sa);
        if (parts.isEmpty()) {
            out.add(new Targets(List.of()));
            return out;
        }
        parts.forEach(SpellAbility::clearTargets);
        try {
            walk(parts, 0, new ArrayList<>(), out, ai, cap);
        } finally {
            parts.forEach(SpellAbility::clearTargets);
        }
        return out;
    }

    private static void walk(final List<SpellAbility> parts, final int i, final List<Map<GameObject, Integer>> now,
                             final List<Targets> out, final Player ai, final int cap) {
        if (i == parts.size()) {
            out.add(new Targets(new ArrayList<>(now)));
            return;
        }
        final SpellAbility part = parts.get(i);
        part.clearTargets();
        final List<Map<GameObject, Integer>> groups = groups(part, ai, i == 0 ? 20 : 10);
        // the first part's ways share the room, so that one of them doesn't take it all
        final int room = Math.max(1, i == 0 && parts.size() > 1 ? cap / Math.max(1, groups.size()) : cap);
        for (Map<GameObject, Integer> g : groups) {
            if (out.size() >= cap) {
                break;
            }
            if (!set(part, g)) {
                continue;
            }
            now.add(g);
            walk(parts, i + 1, now, out, ai, Math.min(cap, out.size() + room));
            now.remove(now.size() - 1);
        }
        part.clearTargets();
    }

    /** Everything the part may target, one of each kind (as many as it may take), the opponent's best first. */
    private static List<GameObject> candidates(final SpellAbility part, final Player ai, final int most) {
        final Game game = ai.getGame();
        final List<ZoneType> zones = part.getTargetRestrictions().getZone();
        final List<Card> cards = new ArrayList<>();
        final Map<String, Integer> kinds = new LinkedHashMap<>();
        final Map<String, Card> extra = new LinkedHashMap<>();
        final List<GameObject> out = new ArrayList<>();
        for (Player p : game.getPlayers()) {
            if (part.canTarget(p)) {
                out.add(p);
            }
        }
        for (ZoneType z : zones == null || zones.isEmpty() ? List.of(ZoneType.Battlefield) : zones) {
            if (z == ZoneType.Stack) {
                for (SpellAbilityStackInstance si : game.getStack()) {
                    final SpellAbility s = si.getSpellAbility();
                    if (s != null && part.canTargetSpellAbility(s)) {
                        out.add(s);
                    }
                }
                continue;
            }
            for (Card t : game.getCardsIn(z)) {
                if (!part.canTarget(t) || part.isEquip() && part.getHostCard().getEquipping() == t) {
                    // the equipment is on it already: the mana would be wasted
                    continue;
                }
                final String kind = t.getName() + "/" + z + "/" + (z == ZoneType.Battlefield ? t.getController() : t.getOwner()).getId()
                        + "/" + t.isTapped() + "/" + t.getNetPower() + "/" + t.getNetToughness() + "/" + t.getAttachedCards().size()
                        + "/" + t.getCounters() + "/" + t.isSick() + (game.getCombat() == null ? "" : "/" + game.getCombat().isAttacking(t)
                        + game.getCombat().isBlocking(t) + (game.getCombat().isAttacking(t) && game.getCombat().isBlocked(t)))
                        + aimedAt(t);
                if (kinds.merge(kind, 1, Integer::sum) <= most) {
                    cards.add(t);
                } else if (z == ZoneType.Battlefield && t.isLand() && !t.isTapped() && t.getController() == ai) {
                    // of its own lands the first and the last: the spell's cost may tap either
                    final Card old = extra.put(kind, t);
                    cards.remove(old);
                    cards.add(t);
                }
            }
        }
        cards.sort((a, b) -> Integer.compare(rank(b, ai), rank(a, ai)));
        out.addAll(cards);
        return out;
    }

    /** Whether something on the stack is aimed at it: the one creature worth saving. */
    private static boolean aimedAt(final Card t) {
        for (SpellAbilityStackInstance si : t.getGame().getStack()) {
            for (SpellAbility s = si.getSpellAbility(); s != null; s = s.getSubAbility()) {
                if (s.usesTargeting() && s.getTargets() != null && s.getTargets().contains(t)) {
                    return true;
                }
            }
        }
        return false;
    }

    private static int rank(final Card c, final Player ai) {
        return Choices.worth(c) + (aimedAt(c) ? 500 : 0) + (c.isCreature() ? 60 : 0) + (c.getController() == ai ? 0 : 1);
    }

    private static List<Map<GameObject, Integer>> groups(final SpellAbility part, final Player ai, final int cap) {
        final int min = part.getMinTargets();
        final int max = part.getMaxTargets();
        final List<Map<GameObject, Integer>> out = new ArrayList<>();
        if (max <= 0) {
            out.add(Map.of());
            return out;
        }
        final List<GameObject> all = candidates(part, ai, Math.min(max, 6));
        final Player chooser = chooser(part);
        if (chooser != null && max == 1 && !all.isEmpty()) {
            out.add(one(worst(all, ai)));
            return out;
        }
        if (part.isDividedAsYouChoose()) {
            divide(part, ai, all, max, out);
        } else if (max == 1) {
            // from each side in turn, so that a long list keeps the best of both
            final List<GameObject> mine = new ArrayList<>();
            final List<GameObject> theirs = new ArrayList<>();
            for (GameObject o : all) {
                (o instanceof Card c && (c.isInPlay() ? c.getController() : c.getOwner()) == ai || o == ai ? mine : theirs).add(o);
            }
            for (int i = 0; i < Math.max(mine.size(), theirs.size()); i++) {
                if (i < theirs.size()) {
                    out.add(one(theirs.get(i)));
                }
                if (i < mine.size()) {
                    out.add(one(mine.get(i)));
                }
            }
        } else {
            several(all, min, max, ai, out);
        }
        final List<Map<GameObject, Integer>> cut = out.size() > cap ? new ArrayList<>(out.subList(0, cap)) : out;
        if (min <= 0) {
            cut.add(Map.of());
        }
        return cut;
    }

    /** The opponent who picks the target of this ability, or null if its controller does. */
    private static Player chooser(final SpellAbility part) {
        if (!part.hasParam("TargetingPlayer")) {
            return null;
        }
        final Player me = part.getActivatingPlayer() == null ? part.getHostCard().getController() : part.getActivatingPlayer();
        for (Player p : AbilityUtils.getDefinedPlayers(part.getHostCard(), part.getParam("TargetingPlayer"), part)) {
            if (p.isOpponentOf(me)) {
                return p;
            }
        }
        return null;
    }

    /**
     * What an opponent aims harm at (Nova Pentacle's damage): the bot's best creature, of those that would die of its
     * strongest creature's damage if there are any; without one its own least.
     */
    private static GameObject worst(final List<GameObject> all, final Player ai) {
        int hit = 0;
        for (Player o : ai.getOpponents()) {
            for (Card c : o.getCreaturesInPlay()) {
                hit = Math.max(hit, c.getNetCombatDamage());
            }
        }
        GameObject best = null;
        int most = Integer.MIN_VALUE;
        for (GameObject o : all) {
            final Card c = o instanceof Card k ? k : null;
            final boolean mine = c == null ? o == ai : c.getController() == ai;
            final int v = c == null ? mine ? 0 : -10_000 : mine ? Choices.worth(c) + (c.getLethalDamage() <= hit ? 1000 : 0) : -Choices.worth(c);
            if (v > most) {
                most = v;
                best = o;
            }
        }
        return best;
    }

    private static Map<GameObject, Integer> one(final GameObject o) {
        final Map<GameObject, Integer> m = new LinkedHashMap<>();
        m.put(o, 0);
        return m;
    }

    private static void several(final List<GameObject> all, final int min, final int max, final Player ai,
                                final List<Map<GameObject, Integer>> out) {
        final Set<Set<GameObject>> seen = new HashSet<>();
        final List<GameObject> theirs = new ArrayList<>();
        final List<GameObject> mine = new ArrayList<>();
        for (GameObject o : all) {
            (o instanceof Card c && (c.isInPlay() ? c.getController() : c.getOwner()) == ai || o == ai ? mine : theirs).add(o);
        }
        final List<GameObject> mineWorst = new ArrayList<>(mine);
        java.util.Collections.reverse(mineWorst);
        final List<GameObject> spells = all.stream().filter(o -> o instanceof Card c && !c.isLand()).toList();
        final List<GameObject> lands = all.stream().filter(o -> o instanceof Card c && c.isLand()).toList();
        final List<Integer> counts = new ArrayList<>();
        for (int k = Math.min(max, all.size()); k >= Math.max(1, min); k--) {
            counts.add(k);
        }
        for (int k : counts) {
            for (List<GameObject> side : List.of(theirs, mine, all, mineWorst, spells, lands)) {
                if (side.size() >= k) {
                    add(side.subList(0, k), seen, out);
                }
            }
            if (k == 2 && all.size() <= 7) {
                for (int i = 0; i < all.size(); i++) {
                    for (int j = i + 1; j < all.size(); j++) {
                        add(List.of(all.get(i), all.get(j)), seen, out);
                        if (min == 2 && max == 2) {
                            // the order matters to some ("from the first to the second")
                            final Map<GameObject, Integer> m = new LinkedHashMap<>();
                            m.put(all.get(j), 0);
                            m.put(all.get(i), 0);
                            out.add(m);
                        }
                    }
                }
            }
            if (k == 1) {
                for (GameObject o : all) {
                    add(List.of(o), seen, out);
                }
            }
        }
    }

    private static void add(final List<GameObject> group, final Set<Set<GameObject>> seen, final List<Map<GameObject, Integer>> out) {
        if (seen.add(new HashSet<>(group))) {
            final Map<GameObject, Integer> m = new LinkedHashMap<>();
            group.forEach(o -> m.put(o, 0));
            out.add(m);
        }
    }

    /** Damage or counters divided: all on one, or enough on each creature to kill it, the best or the most of them first. */
    private static void divide(final SpellAbility part, final Player ai, final List<GameObject> all, final int max,
                               final List<Map<GameObject, Integer>> out) {
        final int total = AbilityUtils.calculateAmount(part.getHostCard(), part.getParam("DividedAsYouChoose"), part);
        if (total <= 0) {
            return;
        }
        final boolean damage = part.getApi() == ApiType.DealDamage;
        if (damage) {
            final List<Card> foes = new ArrayList<>();
            for (GameObject o : all) {
                if (o instanceof Card c && c.isCreature() && c.getController() != ai) {
                    foes.add(c);
                }
            }
            for (int way = 0; way < 2; way++) {
                final Map<GameObject, Integer> m = new LinkedHashMap<>();
                int left = total;
                foes.sort(way == 0 ? (a, b) -> Integer.compare(Choices.worth(b), Choices.worth(a))
                        : (a, b) -> Integer.compare(a.getLethalDamage(), b.getLethalDamage()));
                for (Card c : foes) {
                    final int need = Math.max(1, c.getLethalDamage());
                    if (need <= left && m.size() < max) {
                        m.put(c, need);
                        left -= need;
                    }
                }
                if (m.isEmpty()) {
                    break;
                }
                if (left > 0) {
                    final GameObject face = all.stream().filter(o -> o instanceof Player p && p != ai).findFirst().orElse(null);
                    if (face != null && m.size() < max) {
                        m.put(face, left);
                    } else {
                        final GameObject first = m.keySet().iterator().next();
                        m.put(first, m.get(first) + left);
                    }
                }
                if (!out.contains(m)) {
                    out.add(m);
                }
            }
        }
        for (GameObject o : all) {
            final Map<GameObject, Integer> m = new LinkedHashMap<>();
            m.put(o, total);
            if (!out.contains(m)) {
                out.add(m);
            }
        }
    }

    // codes, to carry a choice of targets from a copy to the real game -----------------------------------------------

    static String code(final Targets t) {
        final StringBuilder sb = new StringBuilder();
        for (Map<GameObject, Integer> p : t.parts) {
            sb.append(sb.isEmpty() ? "" : "/");
            final List<String> one = new ArrayList<>();
            for (Map.Entry<GameObject, Integer> e : p.entrySet()) {
                if (e.getKey() instanceof GameEntity ge) {
                    one.add(Choices.code(ge) + (e.getValue() > 0 ? "=" + e.getValue() : ""));
                } else if (e.getKey() instanceof SpellAbility s && s.getHostCard() != null) {
                    one.add("s" + s.getHostCard().getId() + ":" + s.getHostCard().getName()); // which spell a counterspell is for
                }
            }
            sb.append(one.isEmpty() ? "none" : String.join(";", one));
        }
        return sb.toString();
    }

    /** The targets the ability has now. */
    static Targets now(final SpellAbility sa) {
        final List<Map<GameObject, Integer>> out = new ArrayList<>();
        for (SpellAbility s : parts(sa)) {
            final Map<GameObject, Integer> m = new LinkedHashMap<>();
            for (GameObject o : s.getTargets()) {
                final Integer share = s.isDividedAsYouChoose() ? s.getDividedValue(o) : null;
                m.put(o, share == null ? 0 : share);
            }
            out.add(m);
        }
        return new Targets(out);
    }
}
