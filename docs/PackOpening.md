# Battle for the Planes — Pack opening handoff for Claude

Update the presentation in `client-unity/Assets/Scripts/MainMenuPacks.cs`. Keep the current pack inventory, set selection, rewards and server protocol. Use the selected set's existing wrapper art slot. No new wrapper designs or baked video are required.

## 3D pack and wrap handoff

**Claude owns the Unity prefab and motion.** Build one reusable, shallow 3D foil pouch for every set. Use the existing static thumbnail in the Store and carousel. Match its pose to the live prefab when selected. Render only the active pouch with a transparent camera target inside the opening overlay. Keep the card grid and controls in the current Canvas.

**Prepared front art** is in the local Git-ignored folder `client-unity/Builds/PackReference/Prepared/`. The two variants are alternate fronts. Choose variant 1 or 2 once and keep the same number across both files. Originals remain one folder up. Both photos have already been rectified. No additional cropping or perspective correction is needed.

| File pattern | Use |
| --- | --- |
| `StarTrek-front-<n>-Menu.png` | 300 × 520 RGBA for Store and carousel. Transparent margins included. Display whole with no frame, tint or extra mask. |
| `StarTrek-front-<n>-UV.png` | 320 × 624 opaque sRGB print for the 3D front. Map the whole rectangle once with UV (0,0) lower left and (1,1) upper right. Let the mesh define the outline. |
| `OpeningPreview.png` | Flat size check only, not an input texture. |

Use Clamp, trilinear filtering, mipmaps, no power-of-two rescaling and no texture compression for these small images. Use straight alpha on the menu images. Match the closed mesh to the visible menu silhouette (266 × 518 at the reference size). At 700 high the projected width is about 359. In bottom-origin UVs the bottom crimp is V 0–0.09, the gold band is 0.09–0.145 and the upper crimp is 0.91–1. Keep the split at U 0.5. The printed photos contain lighting already, so test foil highlights at low intensity. Keep local art outside version control and use the existing fallback when unavailable.

- Use one front material with a per-instance texture override. Set the variant once and carry it from selection through the tear. The printed seals already occupy roughly the top and bottom tenth of each photo. Align the mesh ridges there. Use subtle moving highlights over the existing lighting. Use plain dark foil for unseen sides and rear, silver for the interior. Avoid a full rear-facing pose until rear art exists.
- For the opening, the 3D mesh supersedes the flat wrapper mesh below. Duplicate vertices along the tear with matching UVs, separate them progressively from the upper center, and curl the halves around the stack. Keep the flat version as the fallback. Test for white fringes, doubled seams and reversed lettering through the turn.
- Both prepared variants read 8 CARDS. Use the prepared textures, not the original 14-card photos. Preserve the current reward rules and display only the cards returned by the server. These photos are sufficient for a fit test but will soften when enlarged. Request higher-resolution originals for close-ups.

## Reference recording

`E:\Battle-for-the-Planes\Video Recordings of Arena\Packs.mp4` • 1280 × 720 • 30 fps • 71.8 seconds

Review the first opening at 00:28–00:45 and the second at 00:47–01:08. The times below are approximate observations from sampled frames. The long pauses before the last reveal are player-controlled.

| Recording | What to look for |
| --- | --- |
| 00:28.5–29.3 | Brief server wait. The selected pack moves forward. Neighbors turn edge-on and disappear. A hot glint crosses the top seam. |
| 00:29.5–30.2 | The wrapper turns to a narrow profile. Light breaks through from behind and the foil splits near the top. |
| 00:30.2–30.7 | Both corners peel outward and down. The wrapper drops below the stack. The cards stay suspended in front of a receding gold burst. |
| 00:30.8–32.0 | Stack rocks to the right, fans out and settles into four columns. The rightmost cards turn first. Seven results become visible. Top left stays face down with gold light behind it. |
| 00:32–39.3 | Hover enlarges a revealed card above the layout. A dark information panel appears beside it. The grid stays put. |
| 00:39.5–40.2 | Top-left card turns through a short bright flare. Continue appears. At about 00:45 the carousel returns. |
| 00:47.4–51.0 | Second opening repeats the motion with another set. Watch the separate reward animation at the right edge near 00:51. |
| 01:00–01:01, 01:08 | Second final reveal and later return to the pack browser. |

## Unity implementation

Keep `OpenPack`, `pendingPacks`, `OnPackOpened` and `Profile.AddPack` responsible for the transaction. Replace the current growing wrapper, single flash and eight manual flips in `PackOpening` with the sequence below. These are suggested tuning values, measured from a successful reply. Advance with `Time.unscaledDeltaTime`.

| Elapsed | Action |
| --- | --- |
| Waiting | Lock repeated input immediately. Keep the selected wrapper in place. Show a spinner after 250 ms if still waiting. On an empty/error reply, use the existing refund and exit path. |
| 0.00–0.35 s | Match the selected pack's screen position before hiding its original. Fade the set logo, count and controls. Rotate neighboring packs outward to ±85° around Y and fade them. Ease the hero pack from 300 × 520 to about 400 × 700. Keep the scenery and top bar visible. Reduce the existing 0.86 black overlay toward 0.35. Keep a transparent input shield. |
| 0.25–0.72 s | Sweep a narrow warm highlight along the upper crimp. Briefly tip the pack toward edge-on. Hold the card stack behind it. |
| 0.72–1.52 s | Split the wrapper, peak the light behind the cards, peel the foil down and let it fall out of view. Decay rays over 0.45 s. Leave a few drifting sparks. |
| 1.52–1.95 s | Show one aligned stack of the player's equipped sleeve. Rock from about −6° to +15° and drift right by roughly one card width. Keep the layers close together until launch. |
| 1.90–3.15 s | Deal from right to left, bottom then top in each column. Start cards 80–95 ms apart. Move on shallow quadratic arcs over 0.40 s with ease-out. Start the automatic turns in the last third of travel. Straighten and settle without bounce. |
| Await input | Keep slot 0 face down. Show Reveal All and let the player inspect other cards indefinitely. Clicking the hidden card or Reveal All starts the same reveal. |
| Final reveal | Give the hidden card a 0.10 s lift, a 0.32 s flip and a local flare at the midpoint. Settle over 0.15 s. Show Continue once all cards finish. Return to the selected set if still owned. |

### Wrapper and layers

- Use `Resources/Art/pack/<SET>.png` or the existing `pack/wrapper` fallback. Keep the original UVs, including any transparent edges. Use the same motion for every set.
- Build a small subdivided UI mesh for the wrapper with left and right halves sharing a center seam. Start the tear at the top center. Animate a V-shaped opening down the mesh. Bend the freed edges outward, reveal a silver underside, then drop the remaining foil below the viewport. A pair of animated diagonal masks and narrow folded-edge strips is a simpler fallback. Avoid stretching a whole wrapper into two halves.
- Draw scenery, dimmer, rays, stack, peeling foil, sparks, inspection overlay and buttons in that order. Put the existing `pack/burst` or glow **behind** the stack. Keep the final flare local to its card. Use a separate non-interactive glow sibling behind the card so it survives the face swap.
- Suggested original sound cues are a foil crinkle, seam snap, soft impact, staggered card flicks and one rarity chime. Respect volume settings and suppress queued cues when skipping.

### Card layout and controls

- At 1920 × 1080, try 264 × 370 cards with centers at x = −450, −150, 150, 450 and y = +198, −234 in centered Unity coordinates. These approximate the recording at 00:38. Keep the right edge free for meters and the lower-right action button. Scale the group together on narrower screens. Use the existing 220 × 308 layout if space is tight.
- `CardCatalog.openPack` already sorts by descending rarity and returns **up to eight** cards. Keep original indexes paired with `first[i]`. Reverse only the launch order. Hold index 0 for the last turn. For partial packs center each occupied row and never create dummy rewards. A single-card pack goes directly from landing to awaiting input.
- Reuse the existing cosine flip and swap face/back at 50%. Give first acquisitions a warm rim and small top-edge First marker after turning. Keep repeats clean. Use gold for rare and orange for mythic. The recording includes wildcard rewards. Our current server returns cards, so animate only rewards actually granted. Refresh the existing collection and opened-pack meters once.
- **Skip to end** should immediately finish the deal, hide foil and effects, show all automatic faces and leave the final card hidden. **Reveal All** finishes remaining turns. **Continue** dismisses the overlay. Make these transitions idempotent. The current `SkipDeal` only changes deal times and can leave the burst running.
- Hover a settled face for about 150 ms to show a larger image and adjacent rules panel. Reuse the existing card image cache. Clamp the preview inside the viewport, switch sides near edges and disable its raycasts. Dismiss on pointer exit, skip or close. Never disclose a hidden face through a tooltip. Show a readable name fallback if a scan is late.

## Acceptance checks

1. Run a normal pack, a one-card pack and a short pack. Confirm the highest-rarity slot stays hidden until input, first-copy badges match the saved cards and inspection never moves the grid.
2. Test skip during the glint, tear and fan. Double-click Reveal All and Continue. Confirm no orphan graphics, pending sounds or duplicate rewards.
3. Simulate a delayed reply, close before it arrives, replay the same tag and test an empty response. A success saves once even when closed. A failure returns one pack. Animation callbacks never mutate inventory.
4. Check 30 and 60 fps, 1080p and 1440p, the last owned pack, missing art, and reduced motion. Reduced motion should use a short crossfade to the settled grid with the same final reveal control.
