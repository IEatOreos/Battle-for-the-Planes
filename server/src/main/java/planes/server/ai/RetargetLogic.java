package planes.server.ai;

import java.util.ArrayList;
import java.util.List;
import java.util.function.Predicate;

import forge.ai.ComputerUtilCard;
import forge.game.GameEntity;
import forge.game.GameObject;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardCollection;
import forge.game.card.CounterEnumType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.TargetChoices;
import forge.game.spellability.TargetRestrictions;
import forge.game.zone.ZoneType;

/**
 * Choosing new targets for a spell or ability on the stack, for the bot (Misdirection, Deflection, Redirect, Willbender,
 * and "you may choose new targets for it" after Aethersnatch). Forge's AI never chooses: it leaves the targets as they are.
 *
 * An effect is harmful (damage, destroy, exile, bounce, tap, -X/-X...), helpful (a pump, +1/+1 counters, life, a
 * card) or unknown. A harmful one goes to the best thing an opponent of the chooser has, a helpful one to the best
 * thing the chooser has. Only spells and abilities with one target are retargeted; an unknown effect is left alone.
 */
public final class RetargetLogic {
    private RetargetLogic() { }

    /** +1 helpful to its target, -1 harmful, 0 unknown. */
    static int effectSign(final SpellAbility s) {
        if (s == null || s.getApi() == null) {
            return 0;
        }
        if (s.isCurse()) {
            return -1;
        }
        final ApiType api = s.getApi();
        switch (api) {
            case DealDamage: case Destroy: case Sacrifice: case Tap: case LoseLife: case Discard: case Mill:
            case GainControl: case Debuff: case Fight: case Counter: case RemoveCounter:
                return -1;
            case ChangeZone: {
                final String origin = s.getParamOrDefault("Origin", "");
                final String dest = s.getParamOrDefault("Destination", "");
                if (origin.contains("Battlefield") && !dest.equals("Battlefield")) {
                    return -1;
                }
                return 0;
            }
            case Pump: {
                final String att = s.getParamOrDefault("NumAtt", "0");
                final String def = s.getParamOrDefault("NumDef", "0");
                if (att.startsWith("-") || def.startsWith("-")) {
                    return -1;
                }
                return 1;
            }
            case PutCounter: {
                final String type = s.getParamOrDefault("CounterType", "");
                return type.equals(CounterEnumType.M1M1.name()) ? -1 : 1;
            }
            case GainLife: case Draw: case Regenerate: case Protection: case Untap: case Animate:
                return 1;
            case Attach:
                return 1; // curses were caught by isCurse
            default:
                return 0;
        }
    }

    /** How much the chooser likes an effect of this sign hitting this target (higher is better). */
    static int value(final Player chooser, final SpellAbility s, final GameObject target, final int sign) {
        if (target instanceof Player p) {
            int v = 150;
            if (sign < 0 && s.getApi() == ApiType.DealDamage) {
                final int dmg = damage(s);
                v = dmg * 30 + (dmg >= p.getLife() ? 100000 : 0);
            }
            if (sign < 0 && s.getApi() == ApiType.LoseLife) {
                v = 200;
            }
            final boolean enemy = p.isOpponentOf(chooser);
            return sign < 0 ? (enemy ? v : -v) : (enemy ? -v : v);
        }
        if (target instanceof Card c) {
            if (!c.isInZone(ZoneType.Battlefield)) {
                return 0;
            }
            int v = c.isCreature() ? ComputerUtilCard.evaluateCreature(c) : ComputerUtilCard.evaluatePermanentList(new CardCollection(c));
            if (sign < 0 && s.getApi() == ApiType.DealDamage && c.isCreature()) {
                final int dmg = damage(s);
                if (dmg < c.getNetToughness() - c.getDamage()) {
                    v = 10; // survives it: next to nothing
                }
            }
            final boolean enemy = c.getController().isOpponentOf(chooser);
            return sign < 0 ? (enemy ? v : -v) : (enemy ? -v : v);
        }
        return 0;
    }

    private static int damage(final SpellAbility s) {
        try {
            return AbilityUtils.calculateAmount(s.getHostCard(), s.getParamOrDefault("NumDmg", "0"), s);
        } catch (RuntimeException ex) {
            return 0;
        }
    }

    /** The one targeting part of a spell (itself or a sub-ability), or null if none or several. */
    static SpellAbility singleTargeting(final SpellAbility root) {
        SpellAbility found = null;
        for (SpellAbility s = root; s != null; s = s.getSubAbility()) {
            if (s.usesTargeting() && s.getTargets() != null && !s.getTargets().isEmpty()) {
                if (found != null || s.getTargets().size() != 1) {
                    return null;
                }
                found = s;
            }
        }
        return found;
    }

    /** A better legal target for this targeting part, from the chooser's view, or null if there is none. */
    static GameObject bestNewTarget(final Player chooser, final SpellAbility s, final Predicate<GameObject> filter) {
        final int sign = effectSign(s);
        if (sign == 0 || s.getTargets() == null || s.getTargets().size() != 1) {
            return null;
        }
        final GameObject old = s.getTargets().getFirstTargetedCard() != null ? s.getTargets().getFirstTargetedCard()
                : s.getTargets().getFirstTargetedPlayer();
        if (old == null) {
            return null;
        }
        final int oldValue = value(chooser, s, old, sign);
        final TargetRestrictions tr = s.getTargetRestrictions();
        if (tr == null) {
            return null;
        }
        final TargetChoices saved = s.getTargets();
        final List<GameEntity> candidates = new ArrayList<>();
        try {
            s.setTargets(new TargetChoices());
            candidates.addAll(tr.getAllCandidates(s));
        } catch (RuntimeException ex) {
            return null;
        } finally {
            s.setTargets(saved);
        }
        GameObject best = null;
        int bestValue = oldValue;
        for (GameEntity e : candidates) {
            if (e == old || (filter != null && !filter.test(e))) {
                continue;
            }
            final int v = value(chooser, s, e, sign);
            if (v > bestValue) {
                best = e;
                bestValue = v;
            }
        }
        return best;
    }

    /** How much retargeting this spell would gain the chooser (0 if nothing better). */
    static int gain(final Player chooser, final SpellAbility spell, final Predicate<GameObject> filter) {
        final SpellAbility s = singleTargeting(spell);
        if (s == null) {
            return 0;
        }
        final GameObject best = bestNewTarget(chooser, s, filter);
        if (best == null) {
            return 0;
        }
        final int sign = effectSign(s);
        final GameObject old = s.getTargets().getFirstTargetedCard() != null ? s.getTargets().getFirstTargetedCard()
                : s.getTargets().getFirstTargetedPlayer();
        return value(chooser, s, best, sign) - value(chooser, s, old, sign);
    }

    /**
     * For PlayerController.chooseNewTargetsFor: sets the better target on this targeting part and returns the new
     * choices, or returns null and leaves the targets as they were.
     */
    public static TargetChoices chooseNewTargets(final Player chooser, final SpellAbility ability, final Predicate<GameObject> filter) {
        if (ability == null || !ability.usesTargeting() || ability.getTargets() == null || ability.getTargets().size() != 1) {
            return null;
        }
        final GameObject best = bestNewTarget(chooser, ability, filter);
        if (best == null) {
            return null;
        }
        final TargetChoices old = ability.getTargets();
        final Integer div = old.getDividedValue(old.getFirstTargetedCard() != null ? old.getFirstTargetedCard() : old.getFirstTargetedPlayer());
        final TargetChoices fresh = new TargetChoices();
        fresh.add(best);
        if (div != null) {
            fresh.addDividedAllocation(best, div);
        }
        ability.setTargets(fresh);
        return fresh;
    }
}
