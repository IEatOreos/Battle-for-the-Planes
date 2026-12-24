package planes.server.ai;

import java.util.List;

import com.google.common.collect.Lists;

import forge.ai.AiAbilityDecision;
import forge.ai.SpellApiToAi;
import forge.ai.ability.CharmAi;
import forge.game.GameEntity;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.ability.effects.CharmEffect;
import forge.game.card.Card;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.AbilitySub;
import forge.game.spellability.SpellAbility;

/**
 * "Choose one" cards. Forge shuffles the modes and takes the first one whose own logic agrees, so Hull Breach
 * destroyed only the enchantment when it could take the artifact too, Dream's Grip untapped a creature that was
 * already untapped instead of tapping the blocker, and Promise of Power made a 0/0 Demon. Here every mode Forge's
 * logic agrees to is weighed by what it does to the board (what it destroys, counters, kills, draws), and the bot
 * picks the one worth most.
 */
public class CharmLogic extends CharmAi {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    @Override
    protected AiAbilityDecision checkApiLogic(final Player ai, final SpellAbility sa) {
        final AiAbilityDecision d = super.checkApiLogic(ai, sa);
        if (!d.willingToPlay() || sa.isEntwine() || !ai.equals(sa.getActivatingPlayer())) {
            return d;
        }
        final Card source = sa.getHostCard();
        final int num = AbilityUtils.calculateAmount(source, sa.getParamOrDefault("CharmNum", "1"), sa);
        if (num != 1 || sa.hasParam("CanRepeatModes") || sa.hasParam("Pawprint")) {
            return d;
        }
        final List<AbilitySub> choices = CharmEffect.makePossibleOptions(sa);
        if (choices.size() < 2) {
            return d;
        }
        if (source.hasKeyword(forge.game.keyword.Keyword.ENTWINE) && choices.stream().anyMatch(SpellAbility::usesTargeting)) {
            // entwine cards share their modes with the entwined version: weighing them again here would clear the
            // targets that version already picked
            return d;
        }
        final AbilitySub best = best(ai, choices);
        if (best == null) {
            // weighing the modes again re-aimed them: let Forge choose again so its chain and targets agree
            return super.checkApiLogic(ai, sa);
        }
        final List<AbilitySub> chosen = Lists.newArrayList(best);
        sa.setChosenList(chosen);
        if (sa.isSpell()) {
            sa.setSubAbility(null);
            CharmEffect.chainAbilities(sa, chosen);
        }
        return d;
    }

    /** The mode worth most among those Forge's logic (or the checks here) agree to, or null. */
    static AbilitySub best(final Player ai, final List<AbilitySub> choices) {
        AbilitySub best = null;
        int bestValue = Integer.MIN_VALUE;
        for (AbilitySub sub : choices) {
            sub.setActivatingPlayer(ai);
            try {
                if (!SpellApiToAi.Converter.get(sub).canPlayWithSubs(ai, sub).willingToPlay() && !safeDraw(ai, sub)
                        && !(sub.getApi() == ApiType.PumpAll && partValue(ai, sub) >= 100)) {
                    continue;
                }
            } catch (RuntimeException ex) {
                continue;
            }
            final int v = value(ai, sub);
            if (DEBUG) {
                System.out.println("[charm] " + sub.getHostCard() + " mode " + sub.getApi() + " " + sub.getTargets() + " = " + v);
            }
            if (v > bestValue) {
                best = sub;
                bestValue = v;
            }
        }
        return best;
    }

    /** A triggered "choose one" (Orzhov Pontiff): the mode worth most, or null to leave it to Forge. */
    static List<AbilitySub> chooseMode(final Player ai, final SpellAbility sa, final List<AbilitySub> possible, final int min, final int num) {
        if (num != 1 || possible.size() < 2 || sa.hasParam("CanRepeatModes")
                || sa.getActivatingPlayer() != null && !ai.equals(sa.getActivatingPlayer())
                || sa.getHostCard().hasKeyword(forge.game.keyword.Keyword.ENTWINE) && possible.stream().anyMatch(SpellAbility::usesTargeting)) {
            return null;
        }
        final AbilitySub best = best(ai, possible);
        return best == null ? null : Lists.newArrayList(best);
    }

    /**
     * "You draw N cards and lose N life" (Promise of Power): Forge's draw logic refuses the life loss, but with a
     * healthy life total and library it is a good mode.
     */
    private static boolean safeDraw(final Player ai, final SpellAbility sub) {
        if (sub.getApi() != ApiType.Draw || sub.usesTargeting() || !"You".equals(sub.getParamOrDefault("Defined", "You"))) {
            return false;
        }
        final int n = amount(sub, "NumCards");
        int loss = 0;
        for (SpellAbility s = sub.getSubAbility(); s != null; s = s.getSubAbility()) {
            if (s.getApi() == ApiType.LoseLife) {
                loss += amount(s, "LifeAmount");
            }
        }
        final forge.game.phase.PhaseHandler ph = ai.getGame().getPhaseHandler();
        return n >= 2 && ai.getLife() - loss >= 10 && ai.getCardsIn(forge.game.zone.ZoneType.Library).size() > n + 5
                && ai.getCardsIn(forge.game.zone.ZoneType.Hand).size() + n <= ai.getMaxHandSize() + 2
                && (ph.is(PhaseType.MAIN2, ai) || ph.is(PhaseType.MAIN1, ai) || ph.is(PhaseType.END_OF_TURN) && ph.isPlayerNextTurn(ai));
    }

    /** What a mode does to the board, roughly in the units of a creature's evaluation. */
    static int value(final Player ai, final SpellAbility mode) {
        int v = 0;
        for (SpellAbility s = mode; s != null; s = s.getSubAbility()) {
            v += partValue(ai, s);
        }
        return v;
    }

    private static int partValue(final Player ai, final SpellAbility s) {
        final ApiType api = s.getApi();
        if (api == null) {
            return 0;
        }
        final List<GameEntity> targets = s.usesTargeting() && s.getTargets() != null
                ? Lists.newArrayList(s.getTargets().getTargetEntities()) : List.of();
        switch (api) {
            case Destroy:
            case Sacrifice:
            case ChangeZone: {
                int v = 0;
                for (GameEntity t : targets) {
                    if (t instanceof Card c) {
                        v += (c.getController().isOpponentOf(ai) ? 1 : -1) * ExchangeLogic.value(c);
                    }
                }
                return targets.isEmpty() ? 60 : v;
            }
            case Counter: {
                int v = 0;
                for (SpellAbility t : s.getTargets().getTargetSpells()) {
                    final Card c = t.getHostCard();
                    v += (t.getActivatingPlayer() != null && t.getActivatingPlayer().isOpponentOf(ai) ? 1 : -1) * (120 + 40 * c.getCMC());
                }
                return v;
            }
            case DealDamage: {
                final int dmg = amount(s, "NumDmg");
                int v = 0;
                for (GameEntity t : targets) {
                    if (t instanceof Card c && c.isCreature()) {
                        final int sign = c.getController().isOpponentOf(ai) ? 1 : -1;
                        v += sign * (dmg >= c.getNetToughness() - c.getDamage() ? forge.ai.ComputerUtilCard.evaluateCreature(c) : 10);
                    } else if (t instanceof Player p) {
                        v += (p.isOpponentOf(ai) ? 1 : -1) * (dmg >= p.getLife() ? ChooseSourceLogic.LETHAL : dmg * 30);
                    }
                }
                return v;
            }
            case Draw: {
                final int n = amount(s, "NumCards");
                final boolean mine = targets.isEmpty() ? !"Opponent".equals(s.getParam("Defined")) : targets.contains(ai);
                return (mine ? 1 : -1) * n * 90;
            }
            case LoseLife: {
                final int n = amount(s, "LifeAmount");
                final boolean mine = targets.isEmpty() ? s.getParamOrDefault("Defined", "You").equals("You") : targets.contains(ai);
                return mine ? (n >= ai.getLife() ? -ChooseSourceLogic.LETHAL : -n * 15) : n * 30;
            }
            case GainLife:
                return amount(s, "LifeAmount") * 10;
            case Token: {
                final String script = s.getParamOrDefault("TokenScript", "");
                if (script.contains("x_x")) {
                    // an X/X counted at resolution (Promise of Power's Demon): worth what X is now
                    return 40 * amount(s, "TokenPower");
                }
                return 60 * Math.max(1, amount(s, "TokenAmount"));
            }
            case Tap: {
                int v = 0;
                final boolean beforeMyCombat = ai.getGame().getPhaseHandler().isPlayerTurn(ai)
                        && ai.getGame().getPhaseHandler().getPhase().isBefore(PhaseType.COMBAT_DECLARE_BLOCKERS);
                for (GameEntity t : targets) {
                    if (t instanceof Card c && !c.isTapped() && c.getController().isOpponentOf(ai)) {
                        v += c.isCreature() ? (beforeMyCombat ? 120 : 60) : 40;
                    }
                }
                return v;
            }
            case Untap: {
                int v = 0;
                for (GameEntity t : targets) {
                    if (t instanceof Card c && c.isTapped() && c.getController() == ai) {
                        v += c.isLand() ? 40 : 60;
                    }
                }
                return v;
            }
            case PreventDamage:
            case Protection:
            case Regenerate:
                return 80;
            case PumpAll:
                return pumpAllValue(ai, s);
            case Pump:
                return 60;
            default:
                return 70;
        }
    }

    /** "All creatures get -0/-2": the opponents' creatures it kills less the bot's; a boost: the bot's attackers. */
    private static int pumpAllValue(final Player ai, final SpellAbility s) {
        final int def = amount(s, "NumDef");
        final int att = amount(s, "NumAtt");
        final String valid = s.getParamOrDefault("ValidCards", "Creature");
        int v = 0;
        for (Card c : ai.getGame().getCardsIn(forge.game.zone.ZoneType.Battlefield)) {
            if (!c.isCreature() || !c.isValid(valid, ai, s.getHostCard(), s)) {
                continue;
            }
            final int sign = c.getController() == ai ? 1 : c.getController().isOpponentOf(ai) ? -1 : 0;
            if (def < 0 && c.getNetToughness() - c.getDamage() + def <= 0 && !c.hasKeyword("Indestructible")) {
                v -= sign * forge.ai.ComputerUtilCard.evaluateCreature(c);
            } else if (def > 0 || att > 0) {
                v += sign * 15 * (Math.max(0, att) + Math.max(0, def));
            }
        }
        return v;
    }

    private static int amount(final SpellAbility s, final String param) {
        if (!s.hasParam(param)) {
            return param.equals("TokenAmount") || param.equals("NumCards") ? 1 : 0;
        }
        try {
            return AbilityUtils.calculateAmount(s.getHostCard(), s.getParam(param), s);
        } catch (RuntimeException ex) {
            return 0;
        }
    }
}
