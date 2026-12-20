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
// Round two (ClaudeMenuAndPacks.md, from the second recording; these keep its dynamics, so they all play at one level):
//   Start-up    while the engine starts: 56 with the busy ring, 57 if it is still turning 1.3 s later (PlanesApp.cs).
//   Play menu   opening it 58. Its tabs under the pointer: Find Match 59 the first time, then 62 and 64 in turn;
//               Events 65; Recently Played 63. Changing tab: to Events 61, to the others 60. An open event picked
//               66. The close arrow: under the pointer 67, pressed 68. Its deck boxes and recent rows lift their lids.
//   Season Rank the ladder tabs: Constructed under the pointer 69, Commander 70; switching to Commander 71, back to
//               Constructed 72 (one sound a gesture: the hover is quiet right after a switch).
//   Starters    Choose 73; See the cards 74, then 75 if the list is still loading 0.8 s later; the list appearing 76;
//               a card line under the pointer 77 (takes 01, 07 and 14 in turn, at most one every 80 ms).
//   Elsewhere   the deck editor's statistics 78; the wildcards window 80; the top bar's wildcards (lotus) held under
//               the pointer 0.3 s 79; the quit question 81.
//   Packs page  with recorded pack sounds on (Settings > Debug), arriving B01 instead of 38; moving the strip one
//               step B06, B08 or B10 in turn, quick steps B16, B17, B18 on one voice instead of 39; a pack held under
//               the pointer 0.12 s: the centre one B03 instead of pack_hover (B07, B11 or B19 just after a move), a
//               side one B02 or B04; the track wheels B12 (rare) and B14 (uncommon), B13 when crossing from one to
//               the other; Continue P02 or P03 instead of 49; leaving with Continue P01 or P03 instead of 50.
//               The opening's own recorded deal and reveals are in MainMenuPacks.cs (PackOpening).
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

        const float VolRec = 0.85f;     // round two's clips keep the recording's own levels

        static class Rec
        {
            public const string LoadA = "56_LoadWaitA", LoadB = "57_LoadWaitB", BladeOpen = "58_PlayBladeOpen",
                FindFirst = "59_PlayTabFocus", FindMatch = "60_FindMatch", Events = "61_Events", FindAgain = "62_PlayTabFocusB",
                RecentFocus = "63_RecentFocus", FindFocus = "64_FindFocus", EventsFocus = "65_EventsFocus", EventDetail = "66_EventDetail",
                BackFocus = "67_BackFocus", BackGo = "68_EventReturn", ConstructedFocus = "69_ConstructedFocus", RankCross = "70_RankCross",
                OtherSwitch = "71_LimitedSwitch", ConstructedBack = "72_ConstructedReturn", StarterChosen = "73_StarterSelected",
                StarterOpen = "74_StarterActivate", StarterWait = "75_StarterTransition", ContentsDeal = "76_ContentsDeal",
                DeckDetails = "78_DeckDetails", HeaderGlint = "79_HeaderGlint", WildcardsOpen = "80_WildcardsOpen", ExitDialog = "81_ExitDialog";
            public static readonly string[] CardFocus = { "77_CardFocus_01", "77_CardFocus_07", "77_CardFocus_14" };

            const string B = "pack_obs/Browser/";
            public const string PacksEnter = B + "B01_PacksEnter", CentreHover = B + "B03_CenterHover", RareWheel = B + "B12_RareWheel",
                WheelCross = B + "B13_WheelTick", UncommonWheel = B + "B14_UncommonWheel";
            public static readonly string[] SideHover = { B + "B02_SideHover", B + "B04_SidePass" };
            public static readonly string[] Step = { B + "B06_RealityMove", B + "B08_HobbitMove", B + "B10_SpiderMove" };
            public static readonly string[] Scroll = { B + "B16_ScrollA", B + "B17_ScrollB", B + "B18_ScrollC" };
            public static readonly string[] Rest = { B + "B07_RealityRest", B + "B11_SpiderRest", B + "B19_TrekRest" };
            public static readonly string[] ContinueHover = { "pack_obs/Hobbit/P02_ContinueHover", "pack_obs/SpiderMan/P03_ContinueHover" };
            public static readonly string[] Return = { "pack_obs/StarTrek/P01_Return", "pack_obs/SpiderMan/P03_Return" };
        }

        int tabHovers, playHovers, eventHovers, quitHovers, rewardTicket;
        int bladeFindHovers, packStepTurn, packScrollStep, packRestTurn, packSideTurn, packHoverTicket, starterWaitTicket;
        float packStepAt = -10f, wheelLeftAt = -1f, rankSwitchAt = -1f;
        string wheelLeft;
        static int cardFocusTurn, continueTurn, returnTurn;
        static float cardFocusAt = -1f;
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
                case Page.Packs:
                    if (Settings.RecordedPackAudio) MenuAudio.Play(Rec.PacksEnter, VolRec);
                    else MenuAudio.Play(Sfx.PacksPage, VolPage);
                    break;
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
            HoverSound(box, () => MenuAudio.Lid(clip, VolLid), left =>
            {
                if (!left || box == null) return;
                var lid = box.GetComponent<DeckBoxView>();
                if (lid != null && lid.CanClose) MenuAudio.Lid("37_decks_graveyard_gifts_return", VolLid * .55f);
            }, key);
        }

        // ------------------------------------------------------------------ Packs

        /// <summary>The strip moved one set (an arrow or a side pack). Recorded: one movement sound a step, the
        /// quick-run takes on a single voice when steps come fast, and any hover still waiting is dropped.</summary>
        void PackRowSound()
        {
            if (!Settings.RecordedPackAudio) { MenuAudio.Play(Sfx.PackRow, VolReward); return; }
            MenuAudio.Cancel(packHoverTicket);
            packHoverTicket = 0;
            float now = Now;
            bool quick = now - packStepAt < 0.6f;
            packStepAt = now;
            if (quick) MenuAudio.Channel("packstrip", Rec.Scroll[Mathf.Min(packScrollStep++, Rec.Scroll.Length - 1)], VolRec);
            else
            {
                packScrollStep = 0;
                MenuAudio.Channel("packstrip", Rec.Step[packStepTurn++ % Rec.Step.Length], VolRec);
            }
        }

        /// <summary>A pack in the strip held under the pointer (recorded sounds only; the classic centre hover is
        /// PackIdle's pack_hover). It waits 0.12 s so a pointer passing over plays nothing.</summary>
        void PackHoverSound(Component pack, bool centre, string set)
        {
            if (!Settings.RecordedPackAudio) return;
            HoverSound(pack, () =>
            {
                MenuAudio.Cancel(packHoverTicket);
                string clip = !centre ? Rec.SideHover[packSideTurn++ % Rec.SideHover.Length]
                    : Now - packStepAt < 1.5f ? Rec.Rest[packRestTurn++ % Rec.Rest.Length] : Rec.CentreHover;
                packHoverTicket = MenuAudio.Later(clip, 0.12f, VolRec);
            }, real => { MenuAudio.Cancel(packHoverTicket); packHoverTicket = 0; }, "pack:" + set);
        }

        /// <summary>A Wildcard Track wheel's tooltip: its own sound, or the short crossing tick when the pointer comes
        /// straight from the other wheel.</summary>
        void WheelSound(Component wheel, string r)
        {
            if (!Settings.RecordedPackAudio) return;
            HoverSound(wheel, () =>
            {
                bool cross = wheelLeft != null && wheelLeft != r && Now - wheelLeftAt < 0.2f;
                MenuAudio.Play(cross ? Rec.WheelCross : r == "U" ? Rec.UncommonWheel : Rec.RareWheel, VolRec);
            }, real => { if (real) { wheelLeft = r; wheelLeftAt = Now; } }, "wheel:" + r);
        }

        static void ContinueSound(Component button, bool recorded)
        {
            HoverSound(button, () =>
            {
                if (recorded) MenuAudio.Play(Rec.ContinueHover[continueTurn++ % Rec.ContinueHover.Length], VolRec);
                else MenuAudio.Play(Sfx.Continue, VolHover);
            }, null, "pack-continue");
        }

        static void BackToPacksSound() { MenuAudio.Play(Sfx.BackToPacks, VolPack); }

        /// <summary>Continue pressed after a recorded opening: the recorded return to the strip, sweep and all.</summary>
        static void ReturnSound() { MenuAudio.Play(Rec.Return[returnTurn++ % Rec.Return.Length], VolRec); }

        // ------------------------------------------------------------------ the Play menu

        void BladeOpenSound()
        {
            bladeFindHovers = 0;
            MenuAudio.Play(Rec.BladeOpen, VolRec);
        }

        void BladeTabSound(Component tab, string id)
        {
            HoverSound(tab, () =>
            {
                if (id == "events") MenuAudio.Play(Rec.EventsFocus, VolRec);
                else if (id == "recent") MenuAudio.Play(Rec.RecentFocus, VolRec);
                else MenuAudio.Play(bladeFindHovers++ == 0 ? Rec.FindFirst : bladeFindHovers % 2 == 0 ? Rec.FindAgain : Rec.FindFocus, VolRec);
            }, null, "bladetab:" + id);
        }

        static void BladeTabChangeSound(string id) { MenuAudio.Play(id == "events" ? Rec.Events : Rec.FindMatch, VolRec); }

        static void EventDetailSound() { MenuAudio.Play(Rec.EventDetail, VolRec); }

        static void BladeBackSound(Component back)
        {
            HoverSound(back, () => MenuAudio.Play(Rec.BackFocus, VolRec), null, "blade-back");
        }

        static void BladeBackGoSound() { MenuAudio.Play(Rec.BackGo, VolRec); }

        /// <summary>A deck box in the Play menu, its lid by its name (the same box keeps the same lid).</summary>
        static void BoxLidSound(Component box, string name)
        {
            int h = 0;
            foreach (char ch in name ?? "") h = h * 31 + ch;
            LidSound(box, h & 0x7fffffff, "box:" + name);
        }

        // ------------------------------------------------------------------ Step 2.7: Play panel, decks and battle setup
        // Motion-Cues.csv of the Step 2.7 handoff: existing Audio/menu clips at their own gains. Each one belongs to one
        // control and plays once per gesture; a screen closing drops the delayed ones (CancelPending), and the sound
        // setting turning to Off stops them all (Settings.SoundVolume). Reduced motion never changes them.

        static class Cue
        {
            public const string Lid = "36B_decks_goblins_everywhere_lift", DeckChosen = "73_StarterSelected",
                SetupIn = "75_StarterTransition", SeatDifficulty = "26_options_gameplay_hover", Field = "79_HeaderGlint",
                Cancel = "68_EventReturn", RankedMode = "70_RankCross", FourLadder = "60_FindMatch",
                StartAccepted = "56_LoadWaitA", StartRefused = "57_LoadWaitB", Retry = "74_StarterActivate",
                Inspect = "78_DeckDetails", PickerBack = "67_BackFocus";
            public const float LidGain = 0.68f, DeckChosenGain = 0.84f, SetupInGain = 0.76f, SeatGain = 0.75f, FieldGain = 0.76f,
                CancelGain = 0.70f, RankedModeGain = 1.0f, FourLadderGain = 0.72f, StartGain = 0.90f, RefusedGain = 0.69f,
                RetryGain = 0.78f, InspectGain = 0.62f, PickerBackGain = 0.80f;
        }

        /// <summary>A Play panel deck tile's lid rising under the pointer or keyboard focus (once per entry; a tile
        /// built again under a resting pointer stays quiet).</summary>
        static void PanelLidSound(Component box, string key)
        {
            HoverSound(box, () => MenuAudio.Lid(Cue.Lid, Cue.LidGain), null, "panel-lid:" + key);
        }

        static void DeckChosenSound() { MenuAudio.Play(Cue.DeckChosen, Cue.DeckChosenGain); }
        static void SetupInSound() { MenuAudio.Play(Cue.SetupIn, Cue.SetupInGain); }
        static void SeatDifficultySound() { MenuAudio.Play(Cue.SeatDifficulty, Cue.SeatGain); }
        static void FieldChosenSound() { MenuAudio.Play(Cue.Field, Cue.FieldGain); }
        static void SetupCancelSound() { MenuAudio.CancelPending(); MenuAudio.Play(Cue.Cancel, Cue.CancelGain); }
        static void RankedModeSound() { MenuAudio.Play(Cue.RankedMode, Cue.RankedModeGain); }
        static void FourLadderSound() { MenuAudio.Play(Cue.FourLadder, Cue.FourLadderGain); }
        static void StartAcceptedSound() { MenuAudio.Play(Cue.StartAccepted, Cue.StartGain); }
        static void StartRefusedSound() { MenuAudio.CancelPending(); MenuAudio.Play(Cue.StartRefused, Cue.RefusedGain); }
        static void RetrySound() { MenuAudio.Play(Cue.Retry, Cue.RetryGain); }
        static void InspectSound() { MenuAudio.Play(Cue.Inspect, Cue.InspectGain); }
        static void PickerBackSound() { MenuAudio.Play(Cue.PickerBack, Cue.PickerBackGain); }

        // ------------------------------------------------------------------ Season Rank

        void LadderTabSound(Component tab, string ladder)
        {
            HoverSound(tab, () =>
            {
                if (Now - rankSwitchAt < 0.3f) return;      // one sound a gesture
                MenuAudio.Play(ladder == Ranked.Constructed ? Rec.ConstructedFocus : Rec.RankCross, VolRec);
            }, null, "ladder:" + ladder);
        }

        void LadderSwitchSound(string ladder)
        {
            rankSwitchAt = Now;
            MenuAudio.Play(ladder == Ranked.Constructed ? Rec.ConstructedBack : Rec.OtherSwitch, VolRec);
        }

        // ------------------------------------------------------------------ starters, deck details, wildcards, quit

        static void StarterChosenSound() { MenuAudio.Play(Rec.StarterChosen, VolRec); }

        void StarterOpenSound(bool waiting)
        {
            MenuAudio.Play(Rec.StarterOpen, VolRec);
            MenuAudio.Cancel(starterWaitTicket);
            starterWaitTicket = waiting ? MenuAudio.Later(Rec.StarterWait, 0.8f, VolRec) : 0;
        }

        void StarterListArrivedSound()
        {
            MenuAudio.Cancel(starterWaitTicket);
            starterWaitTicket = 0;
        }

        static void ContentsDealSound() { MenuAudio.Play(Rec.ContentsDeal, VolRec); }

        /// <summary>A card line in a starter's list under the pointer: one of three takes in turn, 80 ms apart at least.</summary>
        static void CardFocusSound(Component line)
        {
            HoverSound(line, () =>
            {
                float now = Now;
                if (cardFocusAt >= 0f && now - cardFocusAt < 0.08f) return;
                cardFocusAt = now;
                MenuAudio.Play(Rec.CardFocus[cardFocusTurn++ % Rec.CardFocus.Length], VolRec);
            });
        }

        /// <summary>The top bar's wildcards held under the pointer: a glint after 0.3 s, dropped if it moves off.</summary>
        static void HeaderGlintSound(Component lotus)
        {
            int ticket = 0;
            HoverSound(lotus, () => { MenuAudio.Cancel(ticket); ticket = MenuAudio.Later(Rec.HeaderGlint, 0.3f, VolRec); },
                real => { MenuAudio.Cancel(ticket); ticket = 0; }, "lotus");
        }

        public static void DeckDetailsSound() { MenuAudio.Play(Rec.DeckDetails, VolRec); }

        public static void WildcardsOpenSound() { MenuAudio.Play(Rec.WildcardsOpen, VolRec); }

        static void ExitDialogSound() { MenuAudio.Play(Rec.ExitDialog, VolRec); }

        /// <summary>The engine is starting (PlanesApp's busy ring, first start only): a pulse, and a second one if
        /// it is still starting 1.3 s later.</summary>
        public static void LoadWaitSound(float waited, ref int pulses)
        {
            if (pulses == 0) { pulses = 1; MenuAudio.Play(Rec.LoadA, VolRec); }
            else if (pulses == 1 && waited >= 1.3f) { pulses = 2; MenuAudio.Play(Rec.LoadB, VolRec); }
        }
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
