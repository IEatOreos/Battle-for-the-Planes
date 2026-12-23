package planes.server.ai;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;

import forge.ai.AiController;
import forge.ai.ComputerUtil;
import forge.ai.ComputerUtilCard;
import forge.ai.ComputerUtilCombat;
import forge.ai.ComputerUtilCost;
import forge.ai.ComputerUtilMana;
import forge.game.GameObject;
import forge.game.ability.AbilityUtils;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.card.CardLists;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.trigger.Trigger;
import forge.game.trigger.TriggerType;
import forge.game.zone.ZoneType;

/**
 * Keeps an instant or sorcery whose whole effect is "X of something" in hand while X would be 0 or 1 (see
 * {@link PlaySense#HOLD_X}): Pull from Tomorrow for one card on the last three mana of the turn, Commune with Lava for
 * one card at the end step. Only cards of which every part is understood are judged; one with anything else to it
 * (a permanent bounced, two cards drawn whatever X is, "destroy X targets") is left alone.
 */
final class XSense {
    private XSense() { }

    /** The effects that are nothing without X, with the parameters that say how much. */
    private static final Map<ApiType, List<String>> SIZE = Map.of(
            ApiType.Draw, List.of("NumCards"),
            ApiType.Dig, List.of("DigNum"),
            ApiType.Reveal, List.of("NumCards"),
            ApiType.Mill, List.of("NumCards"),
            ApiType.Discard, List.of("NumCards"),
            ApiType.LoseLife, List.of("LifeAmount"),
            ApiType.GainLife, List.of("LifeAmount"),
            ApiType.DealDamage, List.of("NumDmg"),
            ApiType.DamageAll, List.of("NumDmg"),
            ApiType.Token, List.of("TokenAmount", "TokenPower"));

    /** True if this X spell should wait until more mana is there. An X that was never chosen, or got lost, is set instead if that helps. */
    static boolean tooSmall(final SpellAbility sa, final Player me, final AiController ai) {
        final Card host = sa.getHostCard();
        // from the hand only: a card exiled for this turn or lent to the graveyard may not be there later
        if (!sa.isSpell() || host == null || !host.isInZone(ZoneType.Hand) || !sa.costHasManaX()
                || !"Count$xPaid".equals(sa.getSVar("X"))) {
            return false;
        }
        final Integer chosen = sa.getXManaCostPaid();
        if (chosen != null && chosen > 1 && sa.getApi() != ApiType.Charm) {
            return false;
        }
        if (sa.isKicked() || sa.getOptionalCosts().iterator().hasNext()) {
            return false; // buyback, kicker: there is more to it than X
        }
        final List<SpellAbility> parts = partsWithX(sa);
        if (parts.isEmpty()) {
            return false;
        }
        try {
            if (sa.getApi() == ApiType.Charm && setAimedX(sa, parts, me) || chosen != null && chosen > 1
                    || chosen == null && setLargestX(sa, parts, me) || castTrigger(host, me)) {
                return false;
            }
            return chosen == null || chosen < 1 || !worthOne(sa, parts, me);
        } catch (RuntimeException ex) {
            sa.setXManaCostPaid(chosen); // the spell goes ahead as it was
            throw ex;
        }
    }

    // ------------------------------------------------------------------ what the spell does

    /** The parts whose size is X; none if some other part could be worth the card alone. */
    private static List<SpellAbility> partsWithX(final SpellAbility sa) {
        final List<SpellAbility> all = new ArrayList<>();
        // the chosen modes of a modal spell are in the chain already
        for (SpellAbility p = sa; p != null; p = p.getSubAbility()) {
            all.add(p);
            if (p.getApi() == ApiType.RollDice) {
                for (SpellAbility result : p.getAdditionalAbilities().values()) {
                    for (SpellAbility r = result; r != null; r = r.getSubAbility()) {
                        all.add(r);
                    }
                }
            }
        }
        final List<SpellAbility> sized = new ArrayList<>();
        boolean cards = false;
        for (SpellAbility p : all) {
            if (sized(p)) {
                sized.add(p);
                cards |= p.getApi() == ApiType.Dig || p.getApi() == ApiType.Reveal;
            }
        }
        for (SpellAbility p : all) {
            if ("X".equals(p.getParam("TargetMax")) || !sized(p) && !minor(p, cards)) {
                return List.of();
            }
        }
        return sized;
    }

    private static boolean sized(final SpellAbility p) {
        final List<String> params = p.getApi() == null ? null : SIZE.get(p.getApi());
        if (params != null) {
            for (String name : params) {
                final String v = p.getParam(name);
                if (v != null && (v.equals("X") || p.getSVar(v).matches("SVar\\$X/(Times|Twice).*"))) {
                    return true;
                }
            }
        }
        return false;
    }

    /** A part that does nothing much without the part that has the X. {@code cards}: that part turns up cards. */
    private static boolean minor(final SpellAbility p, final boolean cards) {
        if (p.getApi() == null) {
            return false;
        }
        if ("X".equals(p.getParam("ConditionCheckSVar"))) {
            return true; // "if X is 5 or more"
        }
        return switch (p.getApi()) {
            case Charm, RollDice, Cleanup, DamageResolve, GainLife, Scry, Surveil -> true;
            case Discard -> !p.usesTargeting() && "You".equals(p.getParamOrDefault("Defined", "You")); // "draw X, then discard a card"
            case Effect, Play -> cards; // "you may play those cards"
            case ChangeZone -> "Stack".equals(p.getParam("Origin")); // Blue Sun's Zenith goes back into the library
            case Token -> p.getSVar(p.getParamOrDefault("TokenAmount", "")).startsWith("Remembered"); // one for each milled
            default -> false;
        };
    }

    // ------------------------------------------------------------------ an X nobody chose

    /**
     * Forge's logic for some effects (a reveal, a die roll) never chooses X, and it is paid as 0: Extract Brain looked at
     * no cards for two mana with six more to spend. Then X is the most that can be paid and used.
     */
    private static boolean setLargestX(final SpellAbility sa, final List<SpellAbility> parts, final Player me) {
        int most = Integer.MAX_VALUE;
        boolean lastCard = false;
        for (SpellAbility p : parts) {
            switch (p.getApi()) {
                case Reveal -> {
                    for (Player who : p.getTargets().getTargetPlayers()) {
                        most = Math.min(most, who.getCardsIn(ZoneType.Hand).size());
                    }
                    lastCard = most == 1; // the whole hand, for an X of 1
                }
                case Draw, Dig -> {
                    if (p.usesTargeting() && !p.getTargets().contains(me)) {
                        return false; // someone else's cards
                    }
                    most = Math.min(most, me.getCardsIn(ZoneType.Library).size() - 3);
                    if (p.getApi() == ApiType.Draw && me.getGame().getPhaseHandler().isPlayerTurn(me) && !me.isUnlimitedHandSize()) {
                        // what is over the limit is discarded this turn; the spell itself leaves the hand
                        most = Math.min(most, me.getMaxHandSize() - me.getCardsIn(ZoneType.Hand).size() + 1);
                    }
                }
                case Token, GainLife -> { }
                default -> {
                    return false; // damage and life loss could hit the bot: not without a plan
                }
            }
        }
        final int x = Math.min(most, ComputerUtilCost.setMaxXValue(sa, me, false));
        return setX(sa, x > 1 || x == 1 && lastCard ? x : 0, null, me);
    }

    /**
     * The modes of a "choose one" spell are weighed one after the other and share one X. A mode that finishes a player
     * notes the X for it where it isn't read, and weighing a draw with a full hand leaves an X of 1 or 0 for all of them:
     * Invoke the Firemind hit an opponent at 3 life for 0 with twelve lands in play. So the damage gets its X here: what
     * finishes the player, what kills the creature, or all there is when the X that was left is too small to be meant.
     */
    private static boolean setAimedX(final SpellAbility sa, final List<SpellAbility> parts, final Player me) {
        final SpellAbility p = parts.get(0);
        if (parts.size() > 1 || p.getApi() != ApiType.DealDamage || !"X".equals(p.getParam("NumDmg")) || p.getTargets().size() != 1) {
            return false;
        }
        final Integer chosen = sa.getXManaCostPaid();
        sa.setXManaCostPaid(null); // else the answer is the X it has
        final int payable = ComputerUtilCost.setMaxXValue(sa, me, false);
        final GameObject target = p.getTargets().get(0);
        final Card host = sa.getHostCard();
        int x = 0;
        if (target instanceof Player who && who.isOpponentOf(me)) {
            if (who.canLoseLife() && !who.cantLoseForZeroOrLessLife()) {
                for (int i = 1; i <= payable && x == 0; i++) {
                    x = ComputerUtilCombat.predictDamageTo(who, i, host, false) >= who.getLife() ? i : 0;
                }
            }
            if (x == 0 && payable > 1 && (chosen == null || chosen < 2)) {
                x = payable;
            }
        } else if (target instanceof Card c && c.getController().isOpponentOf(me)) {
            final int need = ComputerUtilCombat.getEnoughDamageToKill(c, payable, host, false, p.hasParam("NoPrevention"));
            x = need <= payable ? need : 0;
        }
        return setX(sa, chosen == null || x > chosen ? x : 0, chosen, me);
    }

    /** Sets X if it is above 0 and can be paid, and puts the old one back if not. */
    private static boolean setX(final SpellAbility sa, final int x, final Integer old, final Player me) {
        if (x > 0) {
            sa.setXManaCostPaid(x);
            if (ComputerUtilCost.canPayCost(sa, me, false)) {
                PlaySense.count("set-x", me, sa.getHostCard() + " X " + old + " to " + x);
                return true;
            }
        }
        sa.setXManaCostPaid(old);
        return false;
    }

    // ------------------------------------------------------------------ when one is enough

    private static boolean worthOne(final SpellAbility sa, final List<SpellAbility> parts, final Player me) {
        if (sa.getPayCosts().getTotalMana().countX() > 1 || sa.getPayCosts().getTotalMana().getCMC() > 4) {
            return true; // Decree of Justice: X = 1 is an Angel for six mana; Then, Dreadmaws Ate Everyone: a 6/6 for seven
        }
        if (sa.isAdventure()) {
            return true; // the card isn't used up
        }
        for (Player opp : me.getOpponents()) {
            if (opp.getLife() <= 1) {
                return true;
            }
        }
        for (SpellAbility p : parts) {
            final boolean enough = switch (p.getApi()) {
                case DealDamage -> kills(p, me);
                case DamageAll -> killsMoreOfTheirs(p, me);
                case Discard -> anyTarget(p, who -> who.getCardsIn(ZoneType.Hand).size() <= 1);
                case Mill -> anyTarget(p, who -> who.getCardsIn(ZoneType.Library).size() <= 1);
                case Draw -> anyTarget(p, who -> who.isOpponentOf(me)); // aimed there only to finish them
                default -> false;
            };
            if (enough) {
                return true;
            }
        }
        if (me.getGame().getPhaseHandler().isPlayerTurn(me) && !me.isUnlimitedHandSize()
                && me.getCardsIn(ZoneType.Hand).size() > me.getMaxHandSize()) {
            return true; // it or another card would be discarded
        }
        // Forge's logic wanted no more, or there is no time to wait
        return ComputerUtilMana.canPayManaCost(sa, me, 2, false) || ComputerUtil.aiLifeInDanger(me, true, 0);
    }

    private static boolean anyTarget(final SpellAbility p, final Predicate<Player> test) {
        for (Player who : p.getTargets().getTargetPlayers()) {
            if (test.test(who)) {
                return true;
            }
        }
        return false;
    }

    private static boolean kills(final SpellAbility p, final Player me) {
        for (Card c : p.getTargets().getTargetCards()) {
            if (c.getController().isOpponentOf(me) && dies(c, p)) {
                return true;
            }
        }
        return false;
    }

    private static boolean dies(final Card c, final SpellAbility p) {
        // not always 1 for an X of 1: Nylea's Intervention deals twice X
        final int damage = Math.max(1, AbilityUtils.calculateAmount(p.getHostCard(), p.getParam("NumDmg"), p));
        return ComputerUtilCombat.getEnoughDamageToKill(c, damage, p.getHostCard(), false, p.hasParam("NoPrevention")) <= damage;
    }

    /** By what the creatures are worth: five tokens for the bot's own mana creature is a good Earthquake for 1. */
    private static boolean killsMoreOfTheirs(final SpellAbility p, final Player me) {
        if (!p.hasParam("ValidCards")) {
            return false;
        }
        int more = 0;
        for (Card c : CardLists.getValidCards(me.getGame().getCardsIn(ZoneType.Battlefield), p.getParam("ValidCards"), me,
                p.getHostCard(), p)) {
            if (dies(c, p)) {
                final int worth = c.isCreature() ? ComputerUtilCard.evaluateCreature(c) : 200;
                more += c.getController().isOpponentOf(me) ? worth : -worth;
            }
        }
        return more > 0;
    }

    /**
     * Something of the bot's is waiting for a spell to be cast (Y'shtola, prowess): X hardly matters then. What a trigger
     * asks of the mana value can't be checked before X is paid, so it counts as met.
     */
    private static boolean castTrigger(final Card spell, final Player me) {
        for (Card c : me.getCardsIn(ZoneType.Battlefield)) {
            for (Trigger t : c.getTriggers()) {
                if ((t.getMode() == TriggerType.SpellCast || t.getMode() == TriggerType.SpellCastOrCopy)
                        && t.matchesValidParam("ValidActivatingPlayer", me)
                        && (t.getParamOrDefault("ValidCard", "").contains("cmc") || t.matchesValidParam("ValidCard", spell))) {
                    return true;
                }
            }
        }
        return false;
    }
}
