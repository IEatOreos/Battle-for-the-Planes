package planes.server.ai;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;

import forge.ai.simulation.GameCopier;
import forge.game.Game;
import forge.game.GameEntity;
import forge.game.ability.ApiType;
import forge.game.card.Card;
import forge.game.combat.Combat;
import forge.game.combat.CombatUtil;
import forge.game.keyword.Keyword;
import forge.game.keyword.KeywordsChange;
import forge.game.phase.PhaseType;
import forge.game.player.Player;
import forge.game.spellability.SpellAbility;
import forge.game.zone.ZoneType;

/**
 * What a careful play was made for, later in the same turn: the attack Forge's AI doesn't see the point of (a Grizzly
 * Bears under Ward of Piety), the spell to cast next (the one that puts counters on a creature through Ride the
 * Avalanche), the cards it lets the bot cast from a graveyard (Past in Flames). The look ahead asks the first two as
 * questions ({@link Choices}); the real game follows the answers that did best.
 */
final class FollowUp {

    private static final int CASTS = 5;

    /** Cards that care which spell comes after them, and when. */
    private static final Pattern NEXT = Pattern.compile("spells? you cast|next [a-z ]*spell|when you cast|whenever you cast|cast (a|an) [a-z ]*spell"
            + "|spells? this turn|add \\{|add an amount|add x|as though (it|they) had flash");

    private FollowUp() {
    }

    // the attack --------------------------------------------------------------------------------------------------------

    /** Makes the attack the plan asks for; true if there is a plan for it. */
    static boolean attack(final Player p, final Combat combat) {
        final Game game = p.getGame();
        if (!game.getPhaseHandler().isPlayerTurn(p) || !Choices.after(p) || Choices.disturbed(p)) {
            return false;
        }
        final Map<Card, GameEntity> given = new LinkedHashMap<>();
        for (Card c : combat.getAttackers()) {
            given.put(c, combat.getDefenderByAttacker(c));
        }
        final String was = Choices.code(given.keySet());
        final Player foe = p.getWeakestOpponent();
        final String code = Choices.askFocus(p, "attack", was, () -> ways(p, given.keySet(), foe));
        if (code == null || code.equals(was)) {
            return code != null && !Choices.recording(p);
        }
        final List<Card> pick = new ArrayList<>();
        for (String one : code.split(";")) {
            for (Card c : p.getCreaturesInPlay()) {
                if (Choices.code(c).equals(one) && (given.containsKey(c) || BotPlayers.attacksFreely(c, foe))) {
                    pick.add(c);
                }
            }
        }
        combat.clearAttackers();
        for (Card c : pick) {
            combat.addAttacker(c, given.getOrDefault(c, foe));
        }
        if (!CombatUtil.validateAttackers(combat)) {
            combat.clearAttackers();
            given.forEach(combat::addAttacker);
            return false;
        }
        return true;
    }

    /** Other attacks worth a look: with what the play touched as well, and with everything. */
    private static List<String> ways(final Player p, final java.util.Set<Card> given, final Player foe) {
        final List<String> out = new ArrayList<>();
        final List<Card> all = new ArrayList<>(given);
        for (Card c : p.getCreaturesInPlay()) {
            if (given.contains(c) || !BotPlayers.attacksFreely(c, foe) || c.getNetCombatDamage() <= 0 && !Choices.touched(p, c)) {
                continue;
            }
            all.add(c);
            if (Choices.touched(p, c)) {
                final List<Card> one = new ArrayList<>(given);
                one.add(c);
                out.add(Choices.code(one));
            }
        }
        if (all.size() > given.size() && !out.contains(Choices.code(all))) {
            out.add(Choices.code(all));
        }
        if (!given.isEmpty()) {
            // or none, to stand ready for creatures that must attack (Taunt)
            out.add("none");
        }
        return out;
    }

    /** Whether the land in hand waits until after the attack: it may be worth more as a discard (Oblivion Crown). */
    static boolean keepsLand(final Player p) {
        final Card focus = Choices.after(p) ? Choices.focus(p) : null;
        if (focus == null || !p.getGame().getPhaseHandler().is(PhaseType.MAIN1, p) || p.getCreaturesInPlay().isEmpty()
                || !focus.getOracleText().contains("Discard a card:") || !p.getCardsIn(ZoneType.Hand).anyMatch(Card::isLand)) {
            return false;
        }
        return "yes".equals(Choices.askTurn(p, "keep land", "no", "yes"));
    }

    // the next spell ----------------------------------------------------------------------------------------------------

    /** The spell to cast before anything else now, as planned (or as tried in a copy); null to leave it to the heuristics. */
    static SpellAbility next(final Player p) {
        final Game game = p.getGame();
        if (!game.getStack().isEmpty() || !Choices.after(p)) {
            return null;
        }
        final Card focus = Choices.focus(p);
        if (!(game.getPhaseHandler().isPlayerTurn(p) && game.getPhaseHandler().getPhase().isMain()) && !flash(focus)) {
            return null;
        }
        if (focus == null) {
            return null;
        }
        if (focus.isCreature() && focus.isInPlay() && !FreedCards.careful(focus)) {
            // a creature cast for the haste a careful card gives it
            final Map<String, SpellAbility> gives = hastens(p, focus);
            final String pick = gives.isEmpty() ? null
                    : Choices.askFocus(p, "next " + game.getPhaseHandler().getPhase(), "any", () -> new ArrayList<>(gives.keySet()));
            return pick == null ? null : gives.get(pick);
        }
        final String text = focus.getOracleText().toLowerCase(java.util.Locale.ROOT);
        final boolean thins = text.contains("your library for any number");
        // what comes right after it matters to a card that says so, and to one just handed to the opponent
        if (!thins && !Burdens.is(focus) && !NEXT.matcher(text).find()) {
            return null;
        }
        final Map<String, SpellAbility> casts = thins ? digs(p) : casts(p, Burdens.is(focus));
        final String code = Choices.askFocus(p, "next " + game.getPhaseHandler().getPhase(), "any", () -> new ArrayList<>(casts.keySet()));
        final SpellAbility next = code == null ? null : casts.get(code);
        casts.values().stream().filter(sa -> sa != next).forEach(Aim::clear);
        if (next != null && next.getXManaCostPaid() != null && next.getXManaCostPaid() > 0) {
            SpentLands.burst(next, p);
        } else if (next != null && SpentLands.cover(next, p)) {
            SpentLands.pay(next, p);
        }
        return next;
    }

    /** The careful cards in hand that give this creature haste (Prophetic Ravings), aimed at it. */
    private static Map<String, SpellAbility> hastens(final Player p, final Card creature) {
        final Map<String, SpellAbility> out = new LinkedHashMap<>();
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            for (SpellAbility sa : gives(c) ? c.getSpells() : List.<SpellAbility>of()) {
                sa.setActivatingPlayer(p);
                if (sa.isCastFaceDown() || !sa.canPlay() || !SimFallback.payable(sa, p)) {
                    continue;
                }
                for (Aim.Targets t : Aim.all(sa, p, 40)) {
                    if (t.parts().size() == 1 && t.parts().get(0).keySet().equals(java.util.Set.of(creature)) && Aim.set(sa, t)) {
                        out.put(Choices.code(c), sa);
                        break;
                    }
                }
            }
        }
        return out;
    }

    private static boolean gives(final Card c) {
        return FreedCards.careful(c) && HASTE.matcher(c.getOracleText()).find() && c.getSpells().stream().anyMatch(SpellAbility::usesTargeting);
    }

    private static final Pattern HASTE = Pattern.compile("(gains?|has|have) [a-z, ]*haste");

    /**
     * The creatures the bot could cast now with mana left for a careful card that gives them haste, each with that plan: by
     * itself neither card does much, together they are an attack this turn.
     */
    static Map<SpellAbility, Map<String, String>> withHaste(final Player p) {
        final Map<SpellAbility, Map<String, String>> out = new LinkedHashMap<>();
        for (Card c : p.getCardsIn(ZoneType.Hand)) {
            if (!gives(c)) {
                continue;
            }
            final int mana = forge.ai.ComputerUtilMana.getAvailableManaEstimate(p) - c.getCMC();
            for (Card o : p.getCardsIn(ZoneType.Hand)) {
                if (!o.isCreature() || FreedCards.careful(o) || o.getCMC() > mana || o.getNetPower() <= 0 || o.hasKeyword(Keyword.HASTE)
                        || o.hasKeyword(Keyword.DEFENDER)) {
                    continue;
                }
                for (SpellAbility sa : o.getSpells()) {
                    sa.setActivatingPlayer(p);
                    if (!sa.isCastFaceDown() && !sa.usesTargeting() && sa.getPayCosts().getTotalMana().countX() == 0 && sa.canPlay()
                            && SimFallback.payable(sa, p)) {
                        out.putIfAbsent(sa, Map.of(o.getId() + "|next MAIN1|0", Choices.code(c)));
                        break;
                    }
                }
            }
        }
        return out;
    }

    /** Aims a spell that may hit a player at the opponent (Lava Axe, Soul Feast); false if it needs any other target. */
    private static boolean face(final SpellAbility sa, final Player p) {
        for (Aim.Targets t : Aim.all(sa, p, 6)) {
            if (t.parts().size() == 1 && t.parts().get(0).keySet().equals(java.util.Set.of(p.getWeakestOpponent()))) {
                return Aim.set(sa, t);
            }
        }
        return false;
    }

    /** Whether the card lets the bot cast its next spell at any time: right after it, or the moment is gone (Savage Summoning). */
    private static boolean flash(final Card focus) {
        return focus != null && (focus.isInstant() || focus.isSorcery()) && focus.getOracleText().contains("as though it had flash");
    }

    /**
     * The abilities that dig in the library, aimed at the opponent where they are aimed: what a card that takes cards out
     * of it is played for (Mana Severance), and Forge's logic uses none in a library without lands (Goblin Charbelcher).
     */
    private static Map<String, SpellAbility> digs(final Player p) {
        final Map<String, SpellAbility> out = new LinkedHashMap<>();
        for (Card c : p.getCardsIn(ZoneType.Battlefield)) {
            for (SpellAbility sa : c.getNonManaAbilities()) {
                sa.setActivatingPlayer(p);
                if (sa.getApi() != ApiType.DigUntil || !sa.isActivatedAbility() || !sa.canPlay() || !SimFallback.payable(sa, p)) {
                    continue;
                }
                final List<Aim.Targets> aims = Aim.all(sa, p, 16);
                final Aim.Targets aim = aims.stream().filter(t -> t.parts().stream().anyMatch(m -> m.containsKey(p.getWeakestOpponent())))
                        .findFirst().orElse(aims.isEmpty() ? null : aims.get(0));
                if (aim != null && Aim.set(sa, aim)) {
                    out.putIfAbsent(Choices.code(c), sa);
                }
            }
        }
        return out;
    }

    /** What the bot could cast from its hand now without having to aim it but at the opponent, the dearest first. */
    private static Map<String, SpellAbility> casts(final Player p, final boolean aimed) {
        final List<Card> hand = new ArrayList<>();
        p.getCardsIn(ZoneType.Hand).forEach(hand::add);
        hand.sort((a, b) -> Integer.compare(b.getCMC(), a.getCMC()));
        final Map<String, SpellAbility> out = new LinkedHashMap<>();
        for (Card c : hand) {
            if (c.isLand() || out.size() >= CASTS) {
                continue;
            }
            for (SpellAbility sa : c.getSpells()) {
                sa.setActivatingPlayer(p);
                if (!sa.isCastFaceDown() && sa.getApi() != null && sa.canPlay() && (SimFallback.payable(sa, p) || SpentLands.cover(sa, p))
                        && (!sa.usesTargeting() || sa.getPayCosts().getTotalMana().countX() == 0 && face(sa, p))) {
                    out.putIfAbsent(Choices.code(c), sa);
                    break;
                }
                if (SpentLands.kills(sa, p) && face(sa, p)) {
                    // an X as big as all the mana makes it, where that wins (Consume Spirit off a Lake of the Dead)
                    sa.setXManaCostPaid(SpentLands.most(sa, p));
                    out.put(Choices.code(c), sa);
                    break;
                }
                if (aimed && !sa.isCastFaceDown() && sa.getApi() != null && sa.canPlay() && SimFallback.payable(sa, p)
                        && Aim.parts(sa).size() == 1 && !out.containsKey(Choices.code(c))) {
                    // at the opponent's best; and that is where it goes if it is chosen
                    final List<Aim.Targets> best = Aim.all(sa, p, 1);
                    if (!best.isEmpty() && Aim.set(sa, best.get(0))) {
                        out.put(Choices.code(c), sa);
                        break;
                    }
                }
            }
        }
        return out;
    }

    // cards in other zones ------------------------------------------------------------------------------------------------

    /** The spells the player may cast now from a graveyard or from exile (anyone's). */
    static List<SpellAbility> elsewhere(final Player p) {
        final List<SpellAbility> out = new ArrayList<>();
        for (Player q : p.getGame().getPlayers()) {
            for (ZoneType z : List.of(ZoneType.Graveyard, ZoneType.Exile)) {
                for (Card c : q.getCardsIn(z)) {
                    out.addAll(elsewhere(c, p));
                }
            }
        }
        return out;
    }

    /** Whether it is a spell cast from a graveyard or from exile. */
    static boolean given(final SpellAbility sa) {
        return sa.isSpell() && (sa.getHostCard().isInZone(ZoneType.Graveyard) || sa.getHostCard().isInZone(ZoneType.Exile));
    }

    static List<SpellAbility> elsewhere(final Card c, final Player p) {
        // a face-down card in exile the player may play is one it may look at (Three Wishes)
        if (c.isLand() || c.isFaceDown() && (!c.isInZone(ZoneType.Exile) || c.getState(forge.card.CardStateName.Original).getType().isLand())) {
            return List.of();
        }
        final List<SpellAbility> out = new ArrayList<>();
        for (SpellAbility sa : c.getAllPossibleAbilities(p, true)) {
            if (sa.isSpell() && !sa.isCastFaceDown() && sa.getApi() != null) {
                out.add(sa);
            }
        }
        return out;
    }

    /**
     * The keywords cards outside the battlefield were given (flashback, by Past in Flames), which the copy leaves out:
     * it could not cast them.
     */
    static void carryGrants(final Game game, final GameCopier copier) {
        carryEffects(game, copier);
        for (Card c : granted(game)) {
            final Card there = copier.find(c);
            if (there == null || !there.getChangedCardKeywords().column(0L).isEmpty()) {
                continue;
            }
            for (Map.Entry<Long, KeywordsChange> e : c.getChangedCardKeywords().column(0L).entrySet()) {
                there.getChangedCardKeywords().put(e.getKey(), 0L, e.getValue().copy(there, true));
            }
            there.updateKeywordsCache();
        }
    }

    /**
     * What a careful card's effect waits for this turn ("whenever a creature is dealt damage", Shriveling Rot; "the next
     * time you would draw"): a copy of the game has the effect, but not its triggers and replacements.
     */
    private static void carryEffects(final Game game, final GameCopier copier) {
        for (Card c : game.getCardsIn(ZoneType.Command)) {
            if (!c.isImmutable() || c.getEffectSource() == null || !FreedCards.careful(c.getEffectSource())
                    || c.getTriggers().isEmpty() && c.getReplacementEffects().isEmpty()) {
                continue;
            }
            final Card there = copier.find(c);
            if (there == null || !there.getTriggers().isEmpty() || !there.getReplacementEffects().isEmpty()) {
                continue;
            }
            there.setSVars(c.getSVars());
            if (!there.hasRemembered()) {
                for (Object o : c.getRemembered()) {
                    final Object same = o instanceof forge.game.GameObject g ? copier.find(g) : o;
                    if (same != null) {
                        there.addRemembered(same);
                    }
                }
            }
            for (forge.game.trigger.Trigger t : c.getTriggers()) {
                there.addTrigger(t.copy(there, false));
            }
            for (forge.game.replacement.ReplacementEffect r : c.getReplacementEffects()) {
                there.addReplacementEffect(r.copy(there, false));
            }
            there.getGame().getTriggerHandler().registerActiveTrigger(there, false);
        }
    }

    private static List<Card> granted(final Game game) {
        final List<Card> out = new ArrayList<>();
        for (Player q : game.getPlayers()) {
            for (ZoneType z : List.of(ZoneType.Graveyard, ZoneType.Exile)) {
                for (Card c : q.getCardsIn(z)) {
                    if (!c.getChangedCardKeywords().column(0L).isEmpty()) {
                        out.add(c);
                    }
                }
            }
        }
        return out;
    }

    /**
     * Ends in a copy what the real game's end of turn would: a copy knows nothing of "until end of turn" for what was there
     * when it was made, and what lasts for ever can always wait.
     */
    static void endTurn(final Game game, final GameCopier copier) {
        for (Card c : granted(game)) {
            final Card there = copier.find(c);
            if (there != null) {
                for (Long stamp : new ArrayList<>(c.getChangedCardKeywords().column(0L).keySet())) {
                    there.removeChangedCardKeywords(stamp, 0L);
                }
            }
        }
        for (Card c : game.getCardsIn(ZoneType.Battlefield)) {
            // the shots a spell gave the creatures for the turn (Brawl): the copy put them off to its next turn, every time
            for (com.google.common.collect.Table.Cell<Long, Long, forge.game.card.ICardTraitChanges> e : c.getChangedCardTraits().cellSet()) {
                if (e.getColumnKey() == 0L && e.getValue() instanceof forge.game.card.CardTraitChanges given
                        && given.getAbilities().stream().anyMatch(FollowUp::forTheTurn)) {
                    final Card there = copier.find(c);
                    if (there != null) {
                        there.removeChangedCardTraits(e.getRowKey(), 0L);
                    }
                }
            }
        }
        for (Player q : game.getPlayers()) {
            for (Card c : new ArrayList<>(q.getCardsIn(ZoneType.Command))) {
                final SpellAbility from = c.isImmutable() ? c.getEffectSourceAbility() : null;
                final Card there = from == null || from.getApi() != ApiType.Effect || from.hasParam("Duration") ? null : copier.find(c);
                if (there != null && there.isInZone(ZoneType.Command)) {
                    there.getGame().getAction().exileEffect(there);
                }
            }
        }
    }

    /** Whether an instant or sorcery gave a permanent this ability until the end of the turn. */
    static boolean forTheTurn(final SpellAbility sa) {
        final Card from = sa.getOriginalHost();
        return from != null && (from.isInstant() || from.isSorcery()) && from.getSpellAbilities().stream()
                .anyMatch(s -> (s.getApi() == ApiType.AnimateAll || s.getApi() == ApiType.Animate) && !s.hasParam("Duration"));
    }

    /**
     * The abilities of this permanent that deal damage, while an effect of a careful card lasts that makes something of any
     * damage (Shriveling Rot: one point from a Prodigal Sorcerer destroys an Angel).
     */
    static List<SpellAbility> shots(final Player p, final Card c) {
        List<SpellAbility> out = List.of();
        if (p.getCardsIn(ZoneType.Command).isEmpty()) {
            return out;
        }
        boolean lasts = false;
        for (Card e : p.getCardsIn(ZoneType.Command)) {
            lasts |= e.isImmutable() && e.getEffectSource() != null && FreedCards.careful(e.getEffectSource())
                    && e.getTriggers().stream().anyMatch(t -> t.getMode().name().startsWith("DamageDone"));
        }
        for (SpellAbility sa : lasts ? c.getNonManaAbilities() : List.<SpellAbility>of()) {
            if (sa.isActivatedAbility() && sa.getApi() == ApiType.DealDamage) {
                out = out.isEmpty() ? new ArrayList<>() : out;
                out.add(sa);
            }
        }
        return out;
    }

    /** The phase of the look ahead in which such cards are cast. */
    static boolean when(final Player p) {
        final PhaseType phase = p.getGame().getPhaseHandler().getPhase();
        return p.getGame().getPhaseHandler().isPlayerTurn(p) && phase.isMain();
    }
}
