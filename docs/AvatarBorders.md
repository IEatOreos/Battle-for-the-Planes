# Battle for the Planes — Avatar borders

Claude, integrate these six interchangeable borders in Profile, menus and matches. The art is ready. Unity integration and Play mode testing are pending.

## Files

- Local folder — `E:\Battle-for-the-Planes\client-unity\Builds\AvatarBorders\`
- Source PNGs — `border\*.png` inside that folder. For a separate checkout, send `AvatarBorders_Unity.zip` from the same folder. Git ignores Builds.
- Review — `Preview.png` and `TryOn.html` in that folder. Keep previews outside Assets.
- Copy the six PNGs to `client-unity/Assets/Resources/Art/border/`. Use each filename without its extension as the cosmetic ID.

## Proposed unlocks

| Border file | Tier | Unlock |
| --- | --- | --- |
| copper-oath.png | Common | Free default |
| moonleaf.png | Uncommon | 500 coins |
| sun-laureate.png | Rare | 25 lifetime match wins |
| tideglass.png | Epic | 1,250 coins |
| nightfall.png | Legendary | 2,000 coins |
| phoenix-ascendant.png | Mythic | Mastery level 80 |

Prices and rewards are proposals pending creative director approval. Save owned borders and the equipped ID separately from portraits. Allow preview and equip on any owned avatar. Keep AI and opponent borders independent.

## Unity fit

- Import at 1024 × 1024 with sRGB, alpha transparency, Clamp, mipmaps and trilinear filtering. Keep the full transparent square.
- In `AiSetup.cs` (`AiPortrait`) and `Avatars.cs` (`PlayerAvatar`), replace only the decorative ring. Keep `orb_ring` as fallback.
- For parent size `S`, center the circular mask at diameter `0.8 × S`. Center the border over it at `0.8 × S × 1024 / 620` per side. Allow overhang and scale both together.
- Disable border raycasts. Preserve priority tint and keep life and threat effects above the art. Check sizes 62, 110, 112, 240 and 430, especially the life badge at 112.

## Portrait borders II and the Ravnica guilds (25 more)

Added from `AvatarBorders-15-Unity.zip` and `Ravnica-Guild-Borders-Unity.zip`. The PNGs are in
`client-unity/Assets/Resources/Art/border/`, renamed to this folder's style (`first_light.png` is `first-light.png`,
`ravnica_izzet.png` is `ravnica-izzet.png`); the previews stay out of the build.

These 25 have a 640-pixel opening instead of 620, so the art is drawn at 1.60 x the portrait's round window, as
the handoffs ask. Each has `"opening": 640` in the catalog, and `Borders.Show` scales the layer to it, so the first
six keep their fit.

They are all unlockables (none free). The handoffs left prices and unlocks open, so these are proposals; change
them in `catalog.json`:

| Border | Tier | Unlock |
| --- | --- | --- |
| Ironbound | Common | Win 5 matches |
| Briarwood | Uncommon | 500 coins |
| Sporelight | Uncommon | Win 10 matches |
| Clockwork Vault | Rare | 800 coins |
| Blood Rose | Rare | Win 50 matches |
| First Light, Riptide, Grave Pact, Furnace Heart, Wildheart | Epic | Win 25 matches casting white / blue / black / red / green spells |
| Hedron Lock | Legendary | 2,000 coins |
| Porcelain Host | Legendary | Win 150 matches |
| Dragonstorm | Legendary | Mastery level 60 |
| Blind Eternities | Mythic | Mastery level 70 |
| Lotus of Five | Mythic | Win 5 matches casting spells of all five colors |
| The ten guilds (Azorius Senate ... Simic Combine) | Epic | Win 10 matches casting spells of both guild colors |

The new `colors` unlock counts wins by the colors of the spells you cast that game (the same thing the per-color
stats already use). `Profile.RecordGame` now also counts each win for the full color set and every pair in it
(`winsWith:UR`, `winsWith:WUBRG`). The single-color stats already existed, so a player's earlier wins count toward
the five basic-land borders; pair and five-color wins count from this update on. The picker's lock line shows
progress, such as "Win 10 matches casting blue and red spells (3 / 10)".
