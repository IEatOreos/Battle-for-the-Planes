package planes.server.ai;

import java.lang.reflect.Field;
import java.util.LinkedHashMap;
import java.util.Map;

import forge.ai.SpellAbilityAi;
import forge.ai.SpellApiToAi;
import forge.game.ability.ApiType;

/**
 * Our own bot logic for effect types that Forge's AI plays badly or not at all, and the list of cards it frees.
 *
 * Forge keeps one AI class per effect type (ApiType) in SpellApiToAi. {@link #install()} swaps in the classes
 * below for the effect types we have taught, without changing the Forge submodule, and then clears the
 * "AI:RemoveDeck:All" flag of the cards listed in freed-cards.txt (see {@link FreedCards}).
 *
 * To teach a new effect type: write its class here (extend Forge's class for it, so the rest of Forge still
 * recognises it), add it to {@link #LOGIC}, add scenarios for its cards to resources/planes/ai/bench/, run the
 * bench (planes.server.BotBench) and list the cards that pass in freed-cards.txt.
 */
public final class BotLogic {
    private BotLogic() { }

    /** Effect type -> the bot logic that replaces Forge's. */
    static final Map<ApiType, SpellAbilityAi> LOGIC = new LinkedHashMap<>();
    static {
        LOGIC.put(ApiType.TapOrUntap, new TapOrUntapLogic());
        LOGIC.put(ApiType.ChangeTargets, new ChangeTargetsLogic());
        LOGIC.put(ApiType.ChooseSource, new ChooseSourceLogic());
        LOGIC.put(ApiType.Effect, new EffectLogic());
        LOGIC.put(ApiType.NameCard, new NameCardLogic());
        LOGIC.put(ApiType.ExchangeControl, new ExchangeLogic());
        LOGIC.put(ApiType.TargetOnly, new TargetOnlyLogic());
        LOGIC.put(ApiType.PreventDamage, new PreventLogic());
        LOGIC.put(ApiType.Regenerate, new RegenLogic());
        LOGIC.put(ApiType.ChooseColor, new ColorLogic());
        LOGIC.put(ApiType.Protection, new ProtectLogic());
        LOGIC.put(ApiType.GainControl, new StealLogic());
        LOGIC.put(ApiType.ChooseType, new TypeLogic());
        LOGIC.put(ApiType.Charm, new CharmLogic());
        LOGIC.put(ApiType.ChangeZone, new ZoneLogic());
        LOGIC.put(ApiType.DealDamage, new DamageLogic());
        LOGIC.put(ApiType.Pump, new PumpLogic());
        LOGIC.put(ApiType.Tap, new TapLogic());
        LOGIC.put(ApiType.ChooseCard, new ChooseCardLogic());
        LOGIC.put(ApiType.SkipPhase, new SkipPhaseLogic());
        LOGIC.put(ApiType.Sacrifice, new SacrificeLogic());
        LOGIC.put(ApiType.RollDice, new RollLogic());
        LOGIC.put(ApiType.PutCounter, new RollLogic.AsCost());
    }

    private static boolean installed;

    /** Puts our logic in place and frees the listed cards. Call once, after the card database has loaded. */
    public static synchronized void install() {
        if (installed) {
            return;
        }
        installed = true;
        for (Map.Entry<ApiType, SpellAbilityAi> e : LOGIC.entrySet()) {
            replace(e.getKey(), e.getValue());
        }
        FreedCards.apply();
    }

    @SuppressWarnings("unchecked")
    private static void replace(final ApiType api, final SpellAbilityAi logic) {
        try {
            final Field instances = SpellApiToAi.class.getDeclaredField("apiToInstance");
            instances.setAccessible(true);
            ((Map<ApiType, SpellAbilityAi>) instances.get(SpellApiToAi.Converter)).put(api, logic);
            final Field classes = SpellApiToAi.class.getDeclaredField("apiToClass");
            classes.setAccessible(true);
            ((Map<ApiType, Class<? extends SpellAbilityAi>>) classes.get(SpellApiToAi.Converter)).put(api, logic.getClass());
        } catch (ReflectiveOperationException | RuntimeException ex) {
            // Forge changed the shape of SpellApiToAi: the bots keep Forge's own logic, the game still works.
            System.err.println("[planes] Could not install the bot logic for " + api + ": " + ex);
        }
    }
}
