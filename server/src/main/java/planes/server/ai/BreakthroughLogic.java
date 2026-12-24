package planes.server.ai;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.function.BiPredicate;

import forge.ai.AiAbilityDecision;
import forge.ai.AiPlayDecision;
import forge.ai.ComputerUtilCombat;
import forge.game.Game;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.combat.CombatUtil;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.util.FileSection;

/**
 * Spells that get the bot's attack past the opponent's blockers for one turn: "creatures without flying can't block"
 * (Falter, Magmatic Chasm, Awe for the Guilds), "up to two target creatures can't block" (Nightbird's Clutches), lures
 * ("all creatures able to block target creature do so": Alluring Scent; "must be blocked": Irresistible Prey) and
 * "other creatures that player controls can't block" (Mark for Death, Goblin War Cry). Forge cast the evasion ones
 * whenever it had two attackers and the opponent a blocker, and the others never. The bot now casts one in its first
 * main phase only when its attack is lethal with the spell and not without it, and aims it at the blockers (or the
 * attacker) that make the difference.
 */
public final class BreakthroughLogic {

    private static final boolean DEBUG = Boolean.getBoolean("planes.ai.debug");

    private BreakthroughLogic() {
    }

    private enum Kind { NO_BLOCK_ALL, NO_BLOCK_TARGETS, LURE, MUST_BE_BLOCKED, ALL_BUT_ONE }

    /** The decision for a spell of this family, or null when the spell isn't one (Forge's logic decides). */
    static AiAbilityDecision decide(final Player ai, final SpellAbility sa) {
        final Card host = sa.getHostCard();
        if (host == null || !FreedCards.forgeFlagged(host) || !sa.isSpell()) {
            return null;
        }
        final Kind kind = kind(sa);
        if (kind == null) {
            return null;
        }
        final Game game = ai.getGame();
        if (!game.getPhaseHandler().isPlayerTurn(ai) || !game.getPhaseHandler().is(PhaseType.MAIN1)
                || !game.getStack().isEmpty() || game.getCombat() != null) {
            return no();
        }
        for (Player opp : ai.getOpponents()) {
            if (!opp.canLoseLife() || opp.cantLoseForZeroOrLessLife() || opp.cantLose()) {
                continue;
            }
            final List<Card> attackers = new ArrayList<>();
            for (Card c : ai.getCreaturesInPlay()) {
                if (CombatUtil.canAttack(c, opp)) {
                    attackers.add(c);
                }
            }
            final List<Card> blockers = new ArrayList<>();
            for (Card b : opp.getCreaturesInPlay()) {
                if (CombatUtil.canBlock(b) && CombatUtil.canBlockAtLeastOne(b, attackers)) {
                    blockers.add(b);
                }
            }
            if (attackers.isEmpty() || blockers.isEmpty()) {
                continue;
            }
            final int life = opp.getLife();
            if (damage(attackers, blockers, opp, CombatUtil::canBlock, null) >= life) {
                continue; // lethal already: the card isn't needed
            }
            if (aim(ai, sa, kind, opp, attackers, blockers, life)) {
                if (DEBUG) {
                    System.out.println("[breakthrough] " + host + " makes the attack lethal: " + sa.getTargets());
                }
                return new AiAbilityDecision(100, AiPlayDecision.WillPlay);
            }
        }
        return no();
    }

    private static AiAbilityDecision no() {
        return new AiAbilityDecision(0, AiPlayDecision.CantPlayAi);
    }

    private static Kind kind(final SpellAbility sa) {
        final String kw = sa.hasParam("KW") ? sa.getParam("KW") : "";
        if (sa.getApi() == ApiType.Pump && sa.usesTargeting()) {
            if (kw.contains("All creatures able to block CARDNAME do so")) {
                return Kind.LURE;
            }
            if (kw.contains("CARDNAME must be blocked if able")) {
                return Kind.MUST_BE_BLOCKED;
            }
            if (kw.contains("CARDNAME can't block") && maxTargets(sa) > 0) {
                return Kind.NO_BLOCK_TARGETS;
            }
            return null;
        }
        if (sa.getApi() == ApiType.ChooseCard && "BestBlocker".equals(sa.getParam("AILogic")) && sa.getSubAbility() != null
                && sa.getSubAbility().getApi() == ApiType.PumpAll
                && String.valueOf(sa.getSubAbility().getParam("KW")).contains("can't block")) {
            return Kind.ALL_BUT_ONE;
        }
        if (sa.getApi() == ApiType.Effect && sa.hasParam("StaticAbilities")) {
            boolean mustBlock = false;
            String affected = null;
            for (String st : sa.getParam("StaticAbilities").split(",")) {
                final Map<String, String> p = FileSection.parseToMap(sa.getSVar(st.trim()),
                        FileSection.DOLLAR_SIGN_KV_SEPARATOR);
                if ("MustBlock".equals(p.get("Mode"))) {
                    mustBlock = true;
                } else if ("Continuous".equals(p.get("Mode")) && String.valueOf(p.get("AddHiddenKeyword")).contains("can't block")) {
                    affected = p.get("Affected");
                }
            }
            if (affected == null) {
                return null;
            }
            if (mustBlock && sa.usesTargeting()) {
                return Kind.ALL_BUT_ONE; // Mark for Death: the target must block, the others can't
            }
            return sa.usesTargeting() || affected.contains("Remembered") || affected.contains("Targeted") ? null : Kind.NO_BLOCK_ALL;
        }
        return null;
    }

    private static int maxTargets(final SpellAbility sa) {
        final String max = sa.hasParam("TargetMax") ? sa.getParam("TargetMax") : "1";
        try {
            return Integer.parseInt(max);
        } catch (NumberFormatException ex) {
            return 0; // X targets: not handled
        }
    }

    /** Works out the spell's effect on this board, aims it, and says whether the attack is then lethal. */
    private static boolean aim(final Player ai, final SpellAbility sa, final Kind kind, final Player opp,
            final List<Card> attackers, final List<Card> blockers, final int life) {
        final Card host = sa.getHostCard();
        switch (kind) {
            case NO_BLOCK_ALL: {
                String affected = null;
                for (String st : sa.getParam("StaticAbilities").split(",")) {
                    final Map<String, String> p = FileSection.parseToMap(sa.getSVar(st.trim()),
                            FileSection.DOLLAR_SIGN_KV_SEPARATOR);
                    if ("Continuous".equals(p.get("Mode"))) {
                        affected = p.get("Affected");
                    }
                }
                final String valid = affected;
                final Set<Card> out = new HashSet<>();
                for (Card b : blockers) {
                    if (b.isValid(valid.split(","), ai, host, sa)) {
                        out.add(b);
                    }
                }
                return damage(attackers, blockers, opp, (a, b) -> !out.contains(b) && CombatUtil.canBlock(a, b), null) >= life;
            }
            case NO_BLOCK_TARGETS: {
                final int max = maxTargets(sa);
                final List<Card> picks = new ArrayList<>();
                final List<Card> sorted = new ArrayList<>(blockers);
                sorted.sort(Comparator.comparingInt((Card b) -> -blockable(b, attackers)));
                for (Card b : sorted) {
                    if (picks.size() < max && sa.canTarget(b)) {
                        picks.add(b);
                    }
                }
                if (picks.isEmpty()) {
                    return false;
                }
                final Set<Card> out = new HashSet<>(picks);
                if (sa.hasParam("Radiance")) {
                    // the first target's colors spread to every creature that shares one; with one target that's all
                    for (Card b : blockers) {
                        if (b.getColor().sharesColorWith(picks.get(0).getColor())) {
                            out.add(b);
                        }
                    }
                    picks.subList(1, picks.size()).clear();
                    for (Card a : attackers) {
                        if (a.getColor().sharesColorWith(picks.get(0).getColor())) {
                            return false; // its own attackers would lose nothing, but keep it simple: no shared colors
                        }
                    }
                }
                if (damage(attackers, blockers, opp, (a, b) -> !out.contains(b) && CombatUtil.canBlock(a, b), null) < life) {
                    return false;
                }
                sa.resetTargets();
                for (Card b : picks) {
                    sa.getTargets().add(b);
                }
                return sa.isTargetNumberValid();
            }
            case LURE:
            case MUST_BE_BLOCKED: {
                // the bait: the weakest attacker the spell can target
                final List<Card> baits = new ArrayList<>(attackers);
                baits.sort(Comparator.comparingInt(a -> ComputerUtilCombat.damageIfUnblocked(a, opp, null, false)));
                for (Card bait : baits) {
                    if (!sa.canTarget(bait)) {
                        continue;
                    }
                    final int dmg;
                    if (kind == Kind.LURE) {
                        // every creature able to block the bait blocks it
                        final List<Card> rest = new ArrayList<>(attackers);
                        rest.remove(bait);
                        final List<Card> free = new ArrayList<>();
                        for (Card b : blockers) {
                            if (!CombatUtil.canBlock(bait, b)) {
                                free.add(b);
                            }
                        }
                        dmg = damage(rest, free, opp, CombatUtil::canBlock, null);
                    } else {
                        dmg = damage(attackers, blockers, opp, CombatUtil::canBlock, bait);
                    }
                    if (dmg >= life) {
                        sa.resetTargets();
                        sa.getTargets().add(bait);
                        return true;
                    }
                }
                return false;
            }
            case ALL_BUT_ONE: {
                // one blocker stays: the opponent's choice (Goblin War Cry), so the worst case for the bot, or the one
                // Mark for Death makes block, which the bot picks
                final boolean theirChoice = sa.getApi() == ApiType.ChooseCard;
                Card keep = null;
                int pick = theirChoice ? Integer.MAX_VALUE : Integer.MIN_VALUE;
                for (Card b : blockers) {
                    if (!theirChoice && !sa.canTarget(b)) {
                        continue;
                    }
                    final int d = damage(attackers, List.of(b), opp, CombatUtil::canBlock, null);
                    if (theirChoice ? d < pick : d > pick) {
                        pick = d;
                        keep = b;
                    }
                }
                if (keep == null || pick < life) {
                    return false;
                }
                sa.resetTargets();
                if (sa.usesTargeting()) {
                    if (sa.getApi() == ApiType.ChooseCard) {
                        if (!sa.canTarget(opp)) {
                            return false;
                        }
                        sa.getTargets().add(opp);
                    } else {
                        sa.getTargets().add(keep);
                    }
                }
                return sa.isTargetNumberValid();
            }
            default:
                return false;
        }
    }

    private static int blockable(final Card b, final List<Card> attackers) {
        int n = 0;
        for (Card a : attackers) {
            if (CombatUtil.canBlock(a, b)) {
                n++;
            }
        }
        return n;
    }

    /**
     * The damage the attack deals when the defender blocks as well as it can, one blocker per attacker, the biggest
     * attackers first. A "must be blocked" attacker takes the first blocker that can block it.
     */
    static int damage(final List<Card> attackers, final List<Card> blockers, final Player opp,
            final BiPredicate<Card, Card> canBlock, final Card mustBeBlocked) {
        final List<Card> sorted = new ArrayList<>(attackers);
        sorted.sort(Comparator.comparingInt(a -> -ComputerUtilCombat.damageIfUnblocked(a, opp, null, false)));
        if (mustBeBlocked != null) {
            sorted.remove(mustBeBlocked);
            sorted.add(0, mustBeBlocked);
        }
        final Set<Card> used = new HashSet<>();
        int total = 0;
        for (Card a : sorted) {
            Card best = null;
            int bestOptions = Integer.MAX_VALUE;
            for (Card b : blockers) {
                if (used.contains(b) || !canBlock.test(a, b)) {
                    continue;
                }
                int options = 0;
                for (Card other : sorted) {
                    if (canBlock.test(other, b)) {
                        options++;
                    }
                }
                if (options < bestOptions) {
                    bestOptions = options;
                    best = b;
                }
            }
            if (best != null) {
                used.add(best);
            } else {
                total += ComputerUtilCombat.damageIfUnblocked(a, opp, null, false);
            }
        }
        return total;
    }
}
