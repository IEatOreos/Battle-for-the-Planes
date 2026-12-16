// Battle for the Planes - which menu control plays which sound (Resources/Audio/menu, from Marshall's menu audio
// handoff, MenuAudioHandoff.md; MenuAudio.cs plays them). The number in front of each file is its row in that
// handoff's sound map.
//
// Hover sounds play once when the pointer enters a control or the keyboard focuses it, never again while it rests
// there, and not when the same control is built again under a resting pointer (a page refreshing itself).
//
//   Top bar     a tab under the pointer: Decks 30, Store 54, the others 15 and 19 in turn. Options opens with 23.
//               Options' entries: Settings 26, Battlefield 27, Menu background 28, AI Opponent 26, About 27,
//               Quit 29 (52 when it is hovered again).
//   Page change once, when the page really changes (not when it refreshes or the engine answers): Profile 20,
//               Decks 31, Packs 38, Store 55. Mastery, Achievements and the AI Opponent page have no sound of
//               their own in the handoff and use Profile's 20; Home is quiet.
//   Home        the feature banner: in 02, out 03. The event tiles: 17 when the pointer comes straight from the
//               banner (one pass for the tiles it crosses), else 18A and 18C in turn. Play: 10 the first time
//               after a page change, then 11 and 12 in turn; 13 as the pointer leaves it.
//               The reward tokens: quest 1 ticks (04A) and, if its tooltip is still open 280 ms later, shimmers
//               (04B); quests 2 and 3 shimmer (05, 06); daily wins 07A then 07B at 290 ms; weekly wins 08A then
//               08B at 233 ms; Mastery 09. Leaving a token cancels a shimmer still waiting. A quick sweep across
//               the tokens plays the short crossing 14 once instead.
//   Decks       each deck box (and each starter deck) lifts its lid: 32, 33, 34, 35, 36B, 37 along the row, at
//               most two at a time.
//   Packs       moving the strip to another set 39; Continue under the pointer 49; back at the strip after
//               Continue 50. The opening itself keeps its own timed cues (PackSounds), and the hover on the
//               centre pack keeps pack_hover, so 40 and the two continuous takes (41-45, 47-48) are not used.
//
// Not bound on purpose: 01, 25A, 25B and 51 (the same Options tick as 23, which is used for every opening),
// 36A (36B is the lid accent), 40, 41-45 and 47-48 (see Packs). The Phase and Check clips of the handoff
// were never copied into Resources.
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        // starting levels from the handoff
        const float VolHover = 0.40f, VolReward = 0.55f, VolLid = 0.45f, VolPage = 0.70f, VolTick = 0.55f, VolPack = 0.65f;

        static class Sfx
        {
            public const string FeatureIn = "02_home_feature_enter", FeatureOut = "03_home_feature_leave",
                Quest1Tick = "04A_rewards_quest_1_tick", Quest1Shimmer = "04B_rewards_quest_1_shimmer",
                Quest2 = "05_rewards_quest_2_shimmer", Quest3 = "06_rewards_quest_3_shimmer",
                DailyTick = "07A_rewards_daily_wins_tick", DailyShimmer = "07B_rewards_daily_wins_shimmer",
                WeeklyTick = "08A_rewards_weekly_xp_tick", WeeklySwell = "08B_rewards_weekly_xp_swell",
                Mastery = "09_rewards_mastery_next_pack",
                PlayFirst = "10_home_play_enter", PlayA = "11_home_play_hover_a", PlayB = "12_home_play_hover_b", PlayLeave = "13_home_play_leave",
                FastPass = "14_rewards_fast_pass",
                TabA = "15_nav_profile_hover_a", TabB = "19_nav_profile_hover_b", TabDecks = "30_nav_options_close_decks_hover",
                TabStore = "54_nav_options_close_store_hover",
                FeatureToEvents = "17_home_feature_to_events", EventA = "18A_home_event_tiles_pass_1", EventC = "18C_home_event_tiles_pass_3",
                ProfilePage = "20_nav_profile_select", DecksPage = "31_nav_decks_select", PacksPage = "38_nav_packs_select_arrive",
                StorePage = "55_nav_store_select_featured",
                OptionsOpen = "23_options_open_from_rewards", Quit = "29_options_exit_game_hover", QuitAgain = "52_options_exit_game_repeat",
                PackRow = "39_packs_row_return", Continue = "49_packs_continue_hover", BackToPacks = "50_packs_return_carousel";

            public static readonly string[] Options = { "26_options_gameplay_hover", "27_options_graphics_hover", "28_options_audio_hover" };

            public static readonly string[] Lids =
            {
                "32_decks_aerial_domination", "33_decks_arcane_aerialists", "34_decks_cat_attack",
                "35_decks_cold_blooded_killers", "36B_decks_goblins_everywhere_lift", "37_decks_graveyard_gifts_return",
            };
        }

        int tabHovers, playHovers, eventHovers, quitHovers, rewardTicket;
        bool playHeard;
        float playEnteredAt = -1f, featureLeftAt = -1f, eventPassUntil = -1f;
        float rewardEnteredAt = -1f, rewardLeftAt = -1f, fastPassAt = -1f;

        /// <summary>Calls enter when the pointer enters c or the keyboard focuses it, and exit(true) when it
        /// leaves (exit(false) when c goes away under it). Key names the control across rebuilds.</summary>
        static void HoverSound(Component c, Action enter, Action<bool> exit = null, string key = null)
        {
            if (c == null) return;
            var h = c.gameObject.AddComponent<MenuHover>();
            h.Enter = enter;
            h.Exit = exit;
            h.Key = key ?? (c.transform.parent != null ? c.transform.parent.name + "/" : "") + c.gameObject.name;
        }

        static float Now { get { return Time.unscaledTime; } }

        // ------------------------------------------------------------------ the top bar and pages

        void TabSound(Component tab, Page p)
        {
            HoverSound(tab, () =>
            {
                if (p == Page.Decks) MenuAudio.Play(Sfx.TabDecks, VolHover);
                else if (p == Page.Store) MenuAudio.Play(Sfx.TabStore, VolHover);
                else MenuAudio.Play(tabHovers++ % 2 == 0 ? Sfx.TabA : Sfx.TabB, VolHover);
            }, null, "tab:" + p);
        }

        /// <summary>A page was really changed to (ShowPage calls it only when the page differs).</summary>
        void PageSound(Page p)
        {
            playHeard = false;
            switch (p)
            {
                case Page.Decks: MenuAudio.Play(Sfx.DecksPage, VolPage); break;
                case Page.Packs: MenuAudio.Play(Sfx.PacksPage, VolPage); break;
                case Page.Store: MenuAudio.Play(Sfx.StorePage, VolPage); break;
                case Page.Profile: case Page.Mastery: case Page.Achievements: case Page.Opponent:
                    MenuAudio.Play(Sfx.ProfilePage, VolPage); break;
            }
        }

        void OptionsOpenSound()
        {
            quitHovers = 0;
            MenuAudio.Play(Sfx.OptionsOpen, VolTick);
        }

        void OptionSound(Component entry, int index, bool quit)
        {
            HoverSound(entry, () =>
            {
                if (quit) MenuAudio.Play(quitHovers++ == 0 ? Sfx.Quit : Sfx.QuitAgain, VolHover);
                else MenuAudio.Play(Sfx.Options[index % Sfx.Options.Length], VolHover);
            });
        }

        // ------------------------------------------------------------------ Home

        void FeatureSound(Component banner)
        {
            HoverSound(banner, () => MenuAudio.Play(Sfx.FeatureIn, VolHover), real =>
            {
                if (!real) return;
                featureLeftAt = Now;
                MenuAudio.Play(Sfx.FeatureOut, VolHover);
            });
        }

        void EventTileSound(Component tile)
        {
            HoverSound(tile, () =>
            {
                float now = Now;
                if (now < eventPassUntil) return;                   // still inside the pass from the banner
                if (featureLeftAt >= 0f && now - featureLeftAt < 0.35f)
                {
                    MenuAudio.Play(Sfx.FeatureToEvents, VolHover);
                    eventPassUntil = now + 0.35f;
                    return;
                }
                MenuAudio.Play(eventHovers++ % 2 == 0 ? Sfx.EventA : Sfx.EventC, VolHover);
            });
        }

        void PlayButtonSound(Component play)
        {
            HoverSound(play, () =>
            {
                playEnteredAt = Now;
                if (!playHeard) { playHeard = true; MenuAudio.Play(Sfx.PlayFirst, VolHover); }
                else MenuAudio.Play(playHovers++ % 2 == 0 ? Sfx.PlayA : Sfx.PlayB, VolHover);
            }, real =>
            {
                // a quick pass is covered by the entry sound (10 has its own edge tick)
                if (real && Now - playEnteredAt > 0.25f) MenuAudio.Play(Sfx.PlayLeave, VolHover * 0.8f);
            }, "play");
        }

        /// <summary>A reward token: a tick, then its flourish after a delay if the tooltip is still open (no tick:
        /// the flourish at once). A quick sweep over the tokens plays the short crossing instead.</summary>
        void RewardSound(Component token, string tick, string flourish, float delay)
        {
            HoverSound(token, () =>
            {
                float now = Now;
                bool crossing = rewardLeftAt >= 0f && now - rewardLeftAt < 0.15f && rewardLeftAt - rewardEnteredAt < 0.25f;
                rewardEnteredAt = now;
                MenuAudio.Cancel(rewardTicket);
                rewardTicket = 0;
                if (crossing)
                {
                    if (now - fastPassAt > 0.5f) { MenuAudio.Play(Sfx.FastPass, VolReward); fastPassAt = now; }
                    return;
                }
                if (tick == null) { MenuAudio.Play(flourish, VolReward); return; }
                MenuAudio.Play(tick, VolReward);
                rewardTicket = MenuAudio.Later(flourish, delay, VolReward);
            }, real =>
            {
                MenuAudio.Cancel(rewardTicket);
                rewardTicket = 0;
                if (real) rewardLeftAt = Now;
            });
        }

        void QuestSound(Component token, int slot)
        {
            if (slot == 0) RewardSound(token, Sfx.Quest1Tick, Sfx.Quest1Shimmer, 0.28f);
            else RewardSound(token, null, slot % 2 == 1 ? Sfx.Quest2 : Sfx.Quest3, 0f);
        }

        // ------------------------------------------------------------------ Decks

        static void LidSound(Component box, int index, string key)
        {
            string clip = Sfx.Lids[(index % Sfx.Lids.Length + Sfx.Lids.Length) % Sfx.Lids.Length];
            HoverSound(box, () => MenuAudio.Lid(clip, VolLid), null, key);
        }

        // ------------------------------------------------------------------ Packs

        static void PackRowSound() { MenuAudio.Play(Sfx.PackRow, VolReward); }

        static void ContinueSound(Component button) { HoverSound(button, () => MenuAudio.Play(Sfx.Continue, VolHover), null, "pack-continue"); }

        static void BackToPacksSound() { MenuAudio.Play(Sfx.BackToPacks, VolPack); }
    }

    /// <summary>Pointer entry or keyboard focus, once each: a second entry within 75 ms, a pointer and a focus
    /// arriving together, or the pointer passing between the control's own children plays nothing. A leave
    /// followed by an entry in the same frame (Unity re-sends both when a child under the pointer is rebuilt) is
    /// no leave at all, and a control built again under the pointer with the same Key is no new entry.</summary>
    public class MenuHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public Action Enter;
        public Action<bool> Exit;
        public string Key;

        const float Twice = 0.075f, Rebuilt = 0.25f;
        static string droppedKey;
        static float droppedAt = -1f;
        bool inside, leaving;
        float lastEnter = -1f;

        public void OnPointerEnter(PointerEventData e) { In(); }
        public void OnSelect(BaseEventData e) { In(); }
        public void OnPointerExit(PointerEventData e) { Out(); }
        public void OnDeselect(BaseEventData e) { Out(); }

        void In()
        {
            if (leaving) { leaving = false; inside = true; return; }   // left and came back in one frame
            if (inside) return;
            inside = true;
            float now = Time.unscaledTime;
            if (lastEnter >= 0f && now - lastEnter < Twice) return;
            lastEnter = now;
            if (Key != null && Key == droppedKey && now - droppedAt < Rebuilt) { droppedKey = null; return; }
            if (Enter != null) Enter();
        }

        void Out()
        {
            if (!inside) return;
            inside = false;
            leaving = true;     // confirmed in LateUpdate, after the frame's pointer events
        }

        void LateUpdate()
        {
            if (!leaving) return;
            leaving = false;
            if (Exit != null) Exit(true);
        }

        void OnDisable()
        {
            if (!inside && !leaving) return;
            inside = leaving = false;
            droppedKey = Key;
            droppedAt = Time.unscaledTime;
            if (Exit != null) Exit(false);
        }
    }
}
