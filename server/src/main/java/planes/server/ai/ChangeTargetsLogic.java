package planes.server.ai;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ability.ChangeTargetsAi;
import forge.ai.ability.MayDecisions;
import forge.game.Game;
import forge.game.ability.AbilityUtils;
import forge.game.player.Player;
import forge.game.player.PlayerActionConfirmMode;
import forge.game.spellability.SpellAbility;
import forge.game.spellability.SpellAbilityStackInstance;

/**
 * Bot logic for "change the target of target spell" (Misdirection, Deflection, Shunt, Swerve, Redirect, Willbender...).
 *
 * Forge's AI never casts these (except Spellskite-like "redirect it to me"). This casts one in response to a spell or
 * ability on the stack when choosing a new target for it gains the bot something: a removal spell aimed at its
 * creature goes to the opponent's best creature, a burn spell aimed at it goes to the opponent, a pump on the
 * opponent's creature goes to one of its own. The choice of new target is made by {@link RetargetLogic}, through
 * the bot's controller ({@link BotPlayers}) when the redirect resolves.
 */
public class ChangeTargetsLogic extends ChangeTargetsAi {

    /** Below this a redirect isn't worth a card (about a 2/2 creature's worth). */
    static final int WORTH_A_CARD = 120;

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        if ("Self".equals(sa.getParam("DefinedMagnet"))) {
            return super.checkApiLogic(ai, sa); // Spellskite: Forge's logic
        }
        if (!sa.usesTargeting()) {
            return worthIt(ai, sa, definedSpells(sa)) ? new AiAbilityDecision(100, AiPlayDecision.WillPlay)
                    : super.checkApiLogic(ai, sa);
        }
        final SpellAbility best = bestStackTarget(ai, sa);
        if (best == null) {
            return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        sa.resetTargets();
        sa.getTargets().add(best);
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    /** Goblin Flectomancer's sacrifice is worth it when the redirect saves the bot or something worth much more. */
    @Override
    protected boolean willPayCosts(final Player payer, final SpellAbility sa, final forge.game.cost.Cost cost,
                                   final forge.game.card.Card source) {
        if (super.willPayCosts(payer, sa, cost, source)) {
            return true;
        }
        final SpellAbility best = bestStackTarget(payer, sa);
        return best != null && RetargetLogic.gain(payer, best, restriction(payer, sa, best)) >= 3 * WORTH_A_CARD
                && forge.ai.ComputerUtilCost.checkLifeCost(payer, cost, source, 4, sa);
    }

    @Override
    protected AiAbilityDecision doTriggerNoCost(final Player ai, final SpellAbility sa, final boolean mandatory) {
        if (sa.usesTargeting()) {
            final SpellAbility best = bestStackTarget(ai, sa);
            if (best != null) {
                sa.resetTargets();
                sa.getTargets().add(best);
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
            return mandatory ? super.doTriggerNoCost(ai, sa, true) : new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
        }
        // Boltbender: "any number of other spells and abilities"; the controller keeps those it can't improve
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    public AiAbilityDecision chkDrawback(final Player ai, final SpellAbility sa) {
        // "You may choose new targets for it" after Aethersnatch or Commandeer: decided when it resolves
        return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
    }

    @Override
    public boolean confirmAction(final Player player, final SpellAbility sa, final PlayerActionConfirmMode mode,
                                 final String message, final Map<String, Object> params) {
        final List<SpellAbility> subjects = new ArrayList<>();
        if (sa.usesTargeting() && sa.getTargets() != null) {
            sa.getTargets().getTargetSpells().forEach(subjects::add);
        } else if (sa.hasParam("Defined")) {
            try {
                subjects.addAll(AbilityUtils.getDefinedSpellAbilities(sa.getHostCard(), sa.getParam("Defined"), sa));
            } catch (RuntimeException ex) {
                return MayDecisions.changeTargets(player, sa);
            }
        }
        for (SpellAbility s : subjects) {
            if (RetargetLogic.gain(player, s, null) > 0) {
                return true;
            }
        }
        return MayDecisions.changeTargets(player, sa);
    }

    private static List<SpellAbility> definedSpells(final SpellAbility sa) {
        final List<SpellAbility> list = new ArrayList<>();
        if (sa.hasParam("Defined")) {
            try {
                list.addAll(AbilityUtils.getDefinedSpellAbilities(sa.getHostCard(), sa.getParam("Defined"), sa));
            } catch (RuntimeException ignored) {
                // nothing defined yet
            }
        }
        return list;
    }

    private static boolean worthIt(final Player ai, final SpellAbility sa, final List<SpellAbility> spells) {
        for (SpellAbility s : spells) {
            if (RetargetLogic.gain(ai, s, null) >= WORTH_A_CARD) {
                return true;
            }
        }
        return false;
    }

    /** The spell or ability on the stack this redirect can target whose retargeting gains the most, or null. */
    static SpellAbility bestStackTarget(final Player ai, final SpellAbility sa) {
        final Game game = ai.getGame();
        SpellAbility best = null;
        int bestGain = sa.isSpell() || !isFree(sa) ? WORTH_A_CARD - 1 : 0;
        for (SpellAbilityStackInstance si : game.getStack()) {
            final SpellAbility s = si.getSpellAbility();
            if (s == null || s.getHostCard() == sa.getHostCard() || !sa.canTargetSpellAbility(s)) {
                continue;
            }
            final int g = RetargetLogic.gain(ai, s, restriction(ai, sa, s));
            if (g > bestGain) {
                best = s;
                bestGain = g;
            }
        }
        return best;
    }

    /** The redirect's own limit on new targets (Meddle: another creature; Rebound: a player), as the effect applies it. */
    static java.util.function.Predicate<forge.game.GameObject> restriction(final Player ai, final SpellAbility sa, final SpellAbility target) {
        if (!sa.hasParam("TargetRestriction")) {
            return null;
        }
        final SpellAbility t = RetargetLogic.singleTargeting(target);
        final forge.game.card.Card source = t != null && t.getTargetCard() != null ? t.getTargetCard() : sa.getHostCard();
        return forge.game.GameObjectPredicates.restriction(sa.getParam("TargetRestriction").split(","), ai, source, sa);
    }

    /** An ability that costs no card (Quicksilver Dragon's {U}, Torchling's {R}). */
    private static boolean isFree(final SpellAbility sa) {
        return sa.isActivatedAbility() && sa.getPayCosts() != null && sa.getPayCosts().isReusuableResource();
    }
}
