# Wildcards and Deck Builder crafting

Claude, use the recordings in `E:\Battle-for-the-Planes\Video Recordings of Arena`. Reference frames are in `E:\Battle-for-the-Planes\client-unity\Builds\WildcardReview` on this PC.

| Recording | Time | What to look for |
| --- | --- | --- |
| Main Menu.mp4 | 00:09 | **Balance.png** · Hover the gold lotus immediately left of the coins. The tooltip shows 1 Common, 2 Uncommon, 1 Rare, 0 Mythic and separate Vault progress of 0.6%. These are example values. |
| Deck Builder.mp4 | 01:46–01:49 | **CraftMode.png** · The Craft toggle above the grid turns gold. Include unowned cards, dim them and show four ownership diamonds above each card. Hover previews the card. |
| Deck Builder.mp4 | 01:51–01:57 | **Redeem.png** and **Shortfall.png** · Select a card to open Redeem Wildcards over the darkened editor. Center the card with four quantity diamonds above and minus, Craft and plus below. Show available wildcards on the right with the requested cost underneath. |
| Deck Builder.mp4 | 02:09 | Helping Hand costs three Uncommon wildcards for three copies. Only two are available. |

## Unity implementation

Store four balances in `ProfileData` and share them between the header and editor. Charge one matching wildcard per copy. With one Common available, selecting one enables the orange Craft button. Selecting two stacks another card, lights another diamond, disables Craft and shows a shortage message. Keep format legality as a separate warning.

On confirmation, recheck balance and ownership, deduct the cost and add copies to `Collection` under `SET|Card name`. Update `Rarity`, save once and raise `CollectionChanged`. Cancel must leave the profile unchanged. These save steps are implementation guidance. The footage demonstrates selection and affordability without showing a completed redemption.
