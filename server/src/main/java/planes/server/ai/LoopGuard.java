package planes.server.ai;

import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.ArrayList;
import java.util.List;

import forge.ai.AiController;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCost;
import forge.game.Game;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * Notices a chosen play that can't be cast (see {@link PlaySense#LOOP_GUARD}). Forge's shortcut for Paradoxical Outcome
 * takes every "return a card you control to your hand" spell for that card and aims it at all of the bot's permanents:
 * Life from the Loam came back with six creatures as its targets, the cast was refused, and since the shortcut doesn't
 * look at what failed before, it was chosen again until Forge ended the phase after 999 tries. The bot played nothing
 * else as long as it held the card.
 *
 * Such a play gets the targets Forge's normal logic finds for it, if there are any. Otherwise it is put out of the way
 * with Forge's skip flag, the one thing that is looked at before the shortcut. Only the bots' AI reads that flag.
 */
final class LoopGuard {
    LoopGuard() { }

    /** What has the skip flag for the current decision. */
    private final List<SpellAbility> aside = new ArrayList<>();
    private int turn = -1;

    /** The decision is made: whatever was put aside for it is offered again the next time. Safe to call at any time. */
    void release() {
        for (SpellAbility sa : aside) {
            sa.setSkip(false);
        }
        aside.clear();
    }

    /** True if the chosen play can't happen and was put out of the way, so the bot has to choose again. */
    boolean refuses(final SpellAbility sa, final Player me, final AiController ai) {
        final Game game = me.getGame();
        final int now = game.getPhaseHandler().getTurn();
        if (now != turn) {
            release();
            turn = now;
        }
        if (canBeCast(sa, game, ai) || leftToSimulation(sa, ai)) {
            return false;
        }
        if (!failed(ai, sa)) {
            // Chosen in spite of the flag: by a part of Forge that doesn't look at it. And a card only the lookahead may
            // choose is never cast because the normal logic likes it.
            boolean lost = sa.isSkip() || ai.isFlatMcOnlyPlay(sa);
            if (!lost) {
                final Integer x = sa.getXManaCostPaid();
                resetTargets(sa);
                lost = approved(sa, me, ai);
                if (lost && canBeCast(sa, game, ai)) {
                    PlaySense.count("new-targets", me, String.valueOf(sa.getHostCard()));
                    return false;
                }
                sa.setXManaCostPaid(x);
            }
            // The logic says yes and still leaves a target out (Torrent of Souls), or it was no pick of the shortcut: the
            // failed cast would bar it for this turn, so it is barred now. Asked again it would only cost another
            // lookahead. A pick of the shortcut may be a fine play later in the turn: the Loam waits for the second main phase.
            if (lost || !fromShortcut(sa)) {
                ai.noteFailedCast(AiController.castKey(sa));
            }
        }
        resetTargets(sa);
        setAside(sa, ai);
        return true;
    }

    /** The checks Forge makes before it pays for anything (ComputerUtil.handlePlayingSpellAbility), in the same words. */
    private static boolean canBeCast(final SpellAbility sa, final Game game, final AiController ai) {
        if (sa.isLandAbility() || sa.isCopied() || sa.isTrigger()) {
            return true;
        }
        if (failed(ai, sa)) {
            return false;
        }
        for (SpellAbility part = sa; part != null; part = part.getSubAbility()) {
            if (part.hasParam("TargetingPlayer") && part.getTargetingPlayer() != null) {
                return true; // another player chooses the targets, while the spell is being cast
            }
        }
        return game.getStack().hasLegalTargeting(sa);
    }

    /** A flagged card without its target goes to the simulation first (BotPlayers.untargeted), until it has failed. */
    private static boolean leftToSimulation(final SpellAbility sa, final AiController ai) {
        return sa.getHostCard() != null && sa.usesTargeting() && !sa.isTargetNumberValid() && !failed(ai, sa)
                && FreedCards.forgeFlagged(sa.getHostCard());
    }

    /** What Forge's shortcut takes for a Paradoxical Outcome (ParadoxOutcome.sureCast, the same test). */
    private static boolean fromShortcut(final SpellAbility sa) {
        return sa.isSpell() && sa.getHostCard() != null && sa.getHostCard().isInZone(ZoneType.Hand) && sa.getApi() == ApiType.ChangeZone
                && "Hand".equals(sa.getParam("Destination")) && sa.usesTargeting()
                && sa.getParamOrDefault("ValidTgts", "").contains("YouCtrl");
    }

    /** Forge's normal logic would cast it now, with everything Forge asks of its own picks. This also chooses the targets and X. */
    static boolean approved(final SpellAbility sa, final Player me, final AiController ai) {
        try {
            final Method ask = AiController.class.getDeclaredMethod("playDecision", SpellAbility.class);
            ask.setAccessible(true);
            return ask.invoke(ai, sa) == AiPlayDecision.WillPlay;
        } catch (NoSuchMethodException ex) {
            // Forge changed: the part of that question that is public
            sa.setActivatingPlayer(me);
            return ai.canPlaySa(sa) == AiPlayDecision.WillPlay && ComputerUtilCost.canPayCost(sa, me, false);
        } catch (ReflectiveOperationException | RuntimeException ex) {
            return false;
        }
    }

    /** Whether the cast failed before this turn; just the fact, without what {@link Brains} does when Forge asks. */
    private static boolean failed(final AiController ai, final SpellAbility sa) {
        return ai instanceof Brains b ? b.failed(sa) : ai.hasFailedToCast(sa);
    }

    private static void resetTargets(final SpellAbility sa) {
        for (SpellAbility part = sa; part != null; part = part.getSubAbility()) {
            part.resetTargets();
        }
    }

    private void setAside(final SpellAbility sa, final AiController ai) {
        keepSkipped(ai);
        skip(sa);
        final Card host = sa.getHostCard();
        if (sa.isSpell() && host != null && !host.getSpellAbilities().contains(sa)) {
            // cast for another cost: Forge makes a new copy of the card's own spell each time, the flag included
            for (SpellAbility own : host.getSpellAbilities()) {
                if (own.isSpell() && own.getApi() == sa.getApi()) {
                    skip(own);
                }
            }
        }
    }

    private void skip(final SpellAbility sa) {
        sa.setSkip(true);
        aside.add(sa);
    }

    /**
     * Forge takes the flag off everything it skipped as soon as it is asked again. With two such cards in hand each new
     * choice would bring the other one back, so its list is taken over here: all of them stay aside until the decision
     * is made.
     */
    private void keepSkipped(final AiController ai) {
        try {
            final Field f = AiController.class.getDeclaredField("skipped");
            f.setAccessible(true);
            if (f.get(ai) instanceof List<?> list) {
                for (Object o : list) {
                    aside.add((SpellAbility) o);
                }
                f.set(ai, null);
            }
        } catch (ReflectiveOperationException | RuntimeException ex) {
            // Forge changed: one card at a time is still put aside
        }
    }
}
