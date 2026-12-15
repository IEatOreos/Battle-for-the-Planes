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
