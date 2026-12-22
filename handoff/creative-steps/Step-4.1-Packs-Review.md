# Battle for the Planes | 4.1 Packs review

Start once Marshall approves the Step 3.8 Deck Builder visuals. Use Astra Medium. Marshall directs, ChatGPT reviews art and motion, Claude owns the code and Unity testing.

## First pass

Read `E:\Battle-for-the-Planes\handoff\STATUS.md` and all incoming notes in `handoff\to-creative-director\`. Confirm the current build. The 3.8 review baseline was `local/combined-2026-12-21` at `dba4a76`. Phase 4 begins by checking what already works in Packs.

1. Trace selection, opening, rarity reveals, inspection and return to the same product. Check the empty state and last pack. Compare Play and Collector with the same set.
2. Check `docs/PackOpening.md` and the Unity scripts `MainMenuPacks.cs`, `PackPouch3D.cs`, `PackWrap.cs`, `PackFx.cs` and `Meta/PackProducts.cs`. Preserve existing wrapper art, game data, inventory and audio. Aetherdrift Play uses DFT and Collector uses DFT_COLLECTOR. Both have eight cards. Store prices are 1,000 and 2,500 coins respectively. Keep Collector identifiable throughout.
3. Use current Unity footage when available. Check that the thumbnail matches the pouch as it lifts, foil separates cleanly, sound lands with the reveal, and card details remain readable. Check skip, reduced motion and mute. Mark evidence from code separately from anything seen or heard.
4. For earlier timing notes see `E:\workspace\OBS1951\ClaudeMenuAndPacks.md` and `CueSheet.csv`. The old Arena video folder was missing during the 3.8 review. Check current locations before requesting footage. For missing evidence, ask Claude for a 1080p sandbox capture of both products with UI sound and no music. Protect real saves and coins.

## Deliver

Return one short comparison with timestamps or stills, ranked issues and one recommended next change. Keep the game's own visual identity. Leave a dated note for Claude using the shared handoff template and archive handled incoming notes. Give Marshall a 4.2 Markdown brief for a fresh chat, recommended effort and any decision needed. No game edits, purchases or merges during this review.
