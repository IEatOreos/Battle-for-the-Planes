# 5.1 | Store review

**Decision for Marshall** — Should Aetherdrift show Play and Collector together in two rows? I recommend it. Each quantity sits in the same column, so the player can compare prices without paging or losing the product name.

[Try the three views](../to-claude/2026-12-21-step-5-1-store-review/Store-5.1.html) · [1920 × 1080 concept](../to-claude/2026-12-21-step-5-1-store-review/Store-5.1.png) · [Menu roadmap](https://chatgpt.com/library?file_id=libfile_e15f189e752c81919c49d9a02bcb7d05&account_id=personal)

The first two views reconstruct the offer order from code with simplified art. The third is a proposal for the offer area. The top comparison controls and 7,500 balance are for review only. Change views and select a price. No account is connected.

## What the reference shows

Sampled Marshall's December 12 Store recording, 1280 × 720 at 30 fps, under Videos/NVIDIA/Magic  The Gathering Arena, filename ending in 15.09.34.07.mp4. Times are minutes and seconds. Visual review only.

| Time | Reference | What to carry forward |
|---|---|---|
| 00:11, 00:18 | Featured items can be inspected while browsing horizontally. | Keep a stable category and position when dismissing details. |
| 00:20–00:26 | Confirmation keeps the selected offer beside its contents. An item can be inspected in place. | Keep the selected art, full name, contents, total and Cancel together. Use earned coins only. |
| 01:01, 01:11, 01:21 | The set identity changes above the pack choices. Quantities and prices align across the strip. | Retain the set picker and label. Group each variant's quantities. |
| 01:27–01:31, 01:33, 01:35–01:39 | Daily Deals show time remaining, then Bundles and Cosmetics use the same lower navigation. A sleeve enlarges for inspection. | Keep consistent tabs, readable savings and a preview at useful size. |

## Findings from this project

Read the Store source and catalog while the checkout was on claude/project-thread-kc87ji at 7714db9 with 4.6 edits underway. MainMenuStore.cs and catalog.json match dba4a76. No current Unity Store capture was found. The points below are source findings and test targets.

1. **Comparing variants.** [BuildStrip and PackOffers](../../client-unity/Assets/Scripts/MainMenuStore.cs) show five at a time. Eight offers clamp the last offset to three. The first view ends with Play ×10 and Collector ×1. The last view starts with the same two offers. Six and ten packs also use the same three-wrapper illustration. Put the two variants on separate rows and let quantity be explicit. Keep single-product sets simple.
2. **Knowing what the price buys.** The tile emphasizes quantity. The existing Buy prompt includes cost and a description. [Catalog.Describe](../../client-unity/Assets/Scripts/Meta/Catalog.cs) can show only a set code for an ordinary pack, or no set for bundle packs. [Profile.Apply](../../client-unity/Assets/Scripts/Meta/Profile.cs) uses the newest set for an unspecified pack when available. Show the actual set, ownership, contents and resulting balance before acceptance. Explorer costs 9,000 up front and returns 500. Never imply that 8,500 is sufficient. Tides is fully owned only with both cosmetics. No bundle PNGs were present under Art/store/bundle, so verify readable fallbacks.
3. **Daily deal stability.** DailyDeals checks the base ID before prefixing it, while Buy records the prefixed ID. The pool also excludes owned cosmetics before selecting offers again. Test which offers remain after buying one in an isolated fixture. Whether a slot should refill is a separate decision. No duplicate charge was observed or tested.

## What remains to verify

Featured mixes a daily item, bundles, a pack offer when available and unowned sleeves. Categories remember offsets. A set change resets pack position. Owned tiles replace Buy with OWNED where applicable, while owned avatars drop out. Insufficient funds trigger a message before the dialog. The confirmation callback spends, records, grants and rebuilds the page. Check Cancel, Esc, repeated input, exact funds and reload in Claude's isolated sandbox. Check that the selected category, set, position, contents, counts and coins agree. Never use Marshall's profile.

The [catalog](../../client-unity/Assets/Resources/Meta/catalog.json) supplies all eight prices. Savings equal single price times quantity less listed total. Browser checks exercised both offsets and all eight proposed choices, including 500 left for Collector ×3 and 13,500 short for Collector ×10. Reviewed the concept at 1080p and a 720p browser viewport. Native Unity, motion and sound remain open.
