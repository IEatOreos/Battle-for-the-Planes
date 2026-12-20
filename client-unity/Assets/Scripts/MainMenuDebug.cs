// Battle for the Planes - Settings > Debug: tools for testing the game. "Reset account" puts the player back
// to a brand-new account: the profile (coins, packs, card collection, wildcards and the Wildcard Track and
// Vault, ranks, Mastery, achievements, quests, cosmetics, mail) starts again, the engine deletes every deck
// the player made, and the menu's remembered picks (deck, queue, record against the AI) are forgotten.
// Options such as display settings, the battlefield, the AI opponent's setup and saved card pictures stay.
// Every reset asks first, in a window of its own over the Debug window. "Recorded pack sounds" switches the Packs
// page and pack openings between the recorded sounds and the earlier ones (Settings.RecordedPackAudio), and
// "Damage-based combat hits" switches combat blows between the three impacts and the earlier single heavy hit
// (Settings.CombatHitTiers).
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        /// <summary>Remembered menu picks that belong to the account, cleared by "Reset account".</summary>
        static readonly string[] AccountPrefs =
        {
            PrefPlayDeck, PrefWins, PrefLosses, PrefLast, PrefQueue, PrefRecentPlay,
        };

        void OpenDebug()
        {
            var l = layers.Push("DebugLayer", 0.75f);
            const float W = 1100, H = 780, RowW = 960;
            var win = LayerWindow(l, "Debug", W, H, "Debug");
            var note = UIKit.Label("Note", win, "Tools for testing the game. A reset can't be undone.", 20, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            note.rectTransform.Place(0, H / 2 - 110, RowW, 30);
            MenuKit.Divider(win, 0, H / 2 - 140, RowW);

            float y = 50;
            MenuKit.RowLabel(win, "Reset account",
                "Start over as a brand-new player. Coins, packs, your card collection, every deck you made, wildcards\n" +
                "and the Wildcard Track, ranks, Mastery, achievements, quests, cosmetics and mail all go.", -RowW / 2, y, 700);
            var all = MenuKit.Btn("ResetAccount", win, "Reset account", () => ConfirmReset(true), 20, new Color32(168, 52, 64, 255));
            all.GetComponent<RectTransform>().Place(RowW / 2 - 110, y, 220, 52);

            y -= 120;
            MenuKit.RowLabel(win, "Reset progress, keep decks",
                "The same, except the decks you made stay. Cards they need that you no longer own show as missing.", -RowW / 2, y, 700);
            var keep = MenuKit.Btn("ResetProgress", win, "Reset progress", () => ConfirmReset(false), 20);
            keep.GetComponent<RectTransform>().Place(RowW / 2 - 110, y, 220, 52);

            // the recorded pack sounds, switchable until they have been checked in Unity: off brings back the
            // earlier pack sounds and the earlier opening timing
            y -= 110;
            var rec = MenuKit.Toggle("RecordedPackAudio", win, "Recorded pack sounds\n<size=16><color=#A0A2C0>The Packs page and pack openings use the three " +
                "recorded openings. Off: the earlier pack sounds and timing.</color></size>", Settings.RecordedPackAudio,
                v => Settings.RecordedPackAudio = v, RowW);
            rec.Place(0, y, rec.sizeDelta.x, rec.sizeDelta.y);

            // the damage-based combat impacts, switchable the same way: off brings back the single heavy hit
            y -= 90;
            var hits = MenuKit.Toggle("CombatHitTiers", win, "Damage-based combat hits\n<size=16><color=#A0A2C0>Light and heavy impacts by damage, " +
                "and a finishing hit for the blow that wins. Off: the earlier single heavy hit.</color></size>", Settings.CombatHitTiers,
                v => Settings.CombatHitTiers = v, RowW);
            hits.Place(0, y, hits.sizeDelta.x, hits.sizeDelta.y);

            var stays = UIKit.Label("Stays", win, "Kept either way: your settings, battlefield, menu background, AI opponent setup and saved card pictures.",
                17, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            stays.rectTransform.Place(0, -H / 2 + 60, RowW, 30);
        }

        /// <summary>Asks before a reset, in a layer over the Debug window. Cancel is the button that stands out.</summary>
        void ConfirmReset(bool everything)
        {
            var l = layers.Push("ConfirmResetLayer", 0.7f);
            var win = MenuKit.Window("ConfirmReset", l);
            win.Place(0, 0, 760, 400);
            MenuKit.FadeIn(win, 0.14f, 8f);
            var title = UIKit.Title("Title", win, everything ? "Reset your whole account?" : "Reset your progress?", 30, Theme.Danger, TextAnchor.MiddleCenter);
            title.rectTransform.Place(0, 140, 680, 44);
            string body = everything
                ? "You'll start again like a brand-new player: coins, packs, card collection, all of your decks, wildcards, " +
                  "ranks, Mastery, achievements, cosmetics and mail are wiped. This can't be undone."
                : "Coins, packs, card collection, wildcards, ranks, Mastery, achievements, cosmetics and mail go back to the start. " +
                  "Your decks are kept. This can't be undone.";
            var t = UIKit.Label("Text", win, body, 22, Theme.Text);
            t.rectTransform.Place(0, 30, 660, 150);
            var yes = MenuKit.Btn("ConfirmResetYes", win, everything ? "Reset everything" : "Reset progress", () =>
            {
                if (everything) ResetAccount();
                else ResetProgress();
            }, 22, new Color32(168, 52, 64, 255));
            yes.GetComponent<RectTransform>().Place(-150, -130, 260, 60);
            var no = MenuKit.Btn("ConfirmResetNo", win, "Cancel", () => layers.Pop(), 22, null, true);
            no.GetComponent<RectTransform>().Place(150, -130, 260, 60);
        }

        /// <summary>Wipes the account: the engine deletes the player's decks, the profile starts again.</summary>
        void ResetAccount()
        {
            // the engine first, so the deck list it sends back (after the new, empty collection) has no decks of mine
            send(new { type = "reset_account" });
            foreach (var key in AccountPrefs) PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            ResetProgress("Your account starts again, like new.");
        }

        void ResetProgress(string said = "Your progress starts again. Your decks are kept.")
        {
            pendingStarters.Clear();
            selectedId = null;
            Profile.Reset();
            packSetsAsked = false;          // ask the engine for its sets again, in case they were never known
            RequestPackSets();
            layers.Clear();
            ShowPage(Page.Home);
            toast(said, Theme.TextDim);
        }
    }
}
