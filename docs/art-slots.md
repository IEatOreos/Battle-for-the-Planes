# Art slots: where final artwork goes

The menus are built from code, but no picture is baked into that code. Every picture the menus show is an
**art slot**: a named key such as `home/feature/mastery` or `pack/FDN`. When the file for a key is missing, the
game draws a tinted placeholder panel (with the key written on it for the larger slots), so every screen works
before any art exists.

To add artwork, drop a PNG at:

```
client-unity/Assets/Resources/Art/<key>.png
```

For example, `home/feature/mastery` becomes `client-unity/Assets/Resources/Art/home/feature/mastery.png`. Nothing
else changes: no code edit, no scene edit. Remove the file and the placeholder comes back.

## How a slot is layered

Each slot is four layers, bottom to top, so art can be swapped without touching anything above it:

| Layer | What it holds |
|---|---|
| `Art` | The picture (or the placeholder). Only this layer changes when art arrives. |
| `Fx` | Glows, frames, rings, scrims and "new" marks drawn by code. |
| `Text` | Titles, counts and labels. Text is never part of the artwork. |
| Click | An invisible button on top, so hover and click work the same with or without art. |

So artwork should be **text-free**: titles, prices, counts and button labels are drawn by the game on top.

## Sizes

The UI is laid out at **1920 x 1080** and scales to 1440p and 4K. Sizes below are at 1920 x 1080. Supply art at
**2x** (double both numbers) except where a specific export size is given. Home and frame slots use the
entire texture. Other slots using MenuKit.Cover can crop the edges if the aspect ratio differs.
MenuArtImportSettings keeps the original pixel dimensions up to 4096 for the Home screen and shared artwork.

### Frame (every menu page)

| Key | Size | Notes |
|---|---|---|
| `frame/topbar` | 1920 x 72 | The tab bar along the top. Full width; keep the middle quiet behind the tab names. |
| `frame/drawer` | 540 x 1080 | The inbox drawer that slides in from the right. |
| `emblem` | 50 x 50 | The round emblem at the top left. A built-in one is used until this exists. |

### Home

| Key | Size | Notes |
|---|---|---|
| `home/feature/<id>` | 1076 x 616 | One per carousel slide. Ids come from `home.features` in the catalog: `mastery`, `packs`, `decks`, `store`, `achievements`. The bottom 270 px get a dark fade for the title. |
| `home/event/<id>` | 164 x 616 | The three tall tiles beside the carousel: `commander`, `sixty`, `random`. The bottom 260 px get a dark fade. |
| `home/token/quest` | 100 x 100 | Background of the three quest tokens. A ring is drawn over it. |
| `home/token/daily` | 100 x 100 | Daily wins token. |
| `home/token/weekly` | 100 x 100 | Weekly wins token. |
| `home/token/mastery` | 100 x 100 | Mastery level token. |
| `home/feature_rim` | 1088 x 628 | Transparent overlay. Its border sits 6 px in from each edge. |
| `home/event_rim` | 176 x 628 | Transparent overlay with a divider between the live title and description. |
| `home/play` | 360 x 112 | Home only. Keep the central 254 px clear for the deck name. |
| `home/opponent` | 340 x 80 | Home only. Keep the left end clear for the selected portrait. |

Home keeps the player's existing wallpaper selection, rotation and artist credit. The five feature
illustrations rotate independently. Removing either rim or footer PNG restores its built-in appearance.
The new emblem also fills the Home opponent portrait when there is no portrait to show.

### Icons

Icons are drawn on a transparent background and shown from 24 to 56 px. Supply them at **128 x 128**.
Use grayscale highlights and shadows so the runtime color tint can supply the final hue.
Until an icon exists, a coloured disc with the key's first letter stands in.

| Key | Used for |
|---|---|
| `icon/coin` | Coins: the top bar, prices, rewards. |
| `icon/pack` | Packs: the top bar, rewards. |
| `icon/xp` | Mastery XP and level. |
| `icon/inbox` | The inbox button. |
| `icon/quest` | Quests. |
| `icon/gift` | Any other reward. |
| `icon/sleeve`, `icon/title`, `icon/avatar` | Cosmetic rewards. |
| `icon/lock` | Locked rewards and cosmetics. |

The older menu icons (`icon/home`, `icon/decks`, `icon/settings`, `icon/back`, `icon/next`, `icon/check`,
`icon/close`, `icon/search` and so on) already have pictures in `Resources/UI`; a file under `Art/icon/` replaces
them.

### Packs

| Key | Size | Notes |
|---|---|---|
| `pack/<SET>` | 300 x 520 | A booster wrapper for one set, by set code: `pack/FDN`, `pack/DSK`. |
| `pack/<PRODUCT>` | 300 x 520 | A second booster of a set, by its product key (see `Meta/PackProducts.cs`): `pack/DFT_COLLECTOR` is Aetherdrift's Collector Booster, next to `pack/DFT`, its Play Booster. It has its own `/print` and `/back` too, and opens as a pack of the set. |
| `pack/wrapper` | 300 x 520 | The wrapper used for any set that has no `pack/<SET>` yet. |
| `pack/burst` | 1400 x 1100 | The flash when a pack opens. Light on transparent; drawn additively over the table. |
| `pack/<SET>/print` | 320 x 624 | Front print mapped on the 3D wrapper (top crimp 0-9% of the height, gold band 9-14.5%, bottom crimp 91-100%; the tear runs down the centre). Opaque. |
| `pack/<SET>/back` | 320 x 624 | The wrapper's back print, same layout. Opaque. |
| `pack/back` | 320 x 624 | The back print for any set without its own. |
| `pack/inside` | 320 x 624 | The inside of the foil, seen where the halves peel back. Crinkled silver; optional. |
| `pack/foil_crinkle` | 256 x 256 | Greyscale, tileable: fine crinkles that break up the foil's reflections. |
| `pack/foil_sheen` | 512 x 64 | A soft highlight band that passes over a floating pack. White on transparent. |
| `pack/seam_light` | 512 x 48 | The line of light along the top seam before it tears. White on transparent. |
| `pack/chamber` | 1920 x 1080 | Optional painted room behind an opening. |
| `card/edge` | 16 x 512 | The thin side of a card, seen edge-on mid-turn. |
| `card/flip_sheen` | 256 x 256 | The highlight that crosses a card while it turns. White on transparent. |
| `card/shadow` | 128 x 128 | Soft contact shadow under a card (9-slice, black on transparent). |
| `fx/dust`, `fx/mote` | 64 x 64 | A soft dot; a small four-point sparkle. White; the game tints them by rarity. |
| `fx/ember` | 64 x 128 | An elongated glowing ember (mythics, rising embers). |
| `fx/spark` | 128 x 32 | A fast streak (the tear, a rare's turn). |
| `fx/fog` | 1024 x 512 | Tileable soft wisps drifting behind the cards. |
| `fx/flare`, `fx/ring` | 512 x 512 | A radial flare with a cross; a thin soft ring of light. |
| `fx/vignette` | 1920 x 1080 | Black edges to a clear centre, darkening the screen edges during an opening. |
| `track/ring`, `track/ring_fill` | 256 x 256 | The Wildcard Track wheel: its empty ring and the part that fills. White on transparent. |
| `track/orb` | 64 x 64 | The light that flies from an opened pack to a wheel. |
| `wildcard/<rarity>_glow` | as the wildcard face | Only the lotus, white on transparent: it lights up as a wildcard turns (`wildcard/rare_glow`). |
| `set/<SET>/logo` | 640 x 110 | The set's logo above the pack strip (also shown at 480 x 130 in Set Collection). Transparent background. |
| `packs/meter` | 300 x 120 | Background of the collection meters on the Packs page. |

Every slot above but the set's own pack has a stand-in drawn in code, so the opening plays fully without them.
Sounds for the opening go in `Resources/Audio/pack/<cue>.wav` (optionally `<cue>_01` to `_03` takes): `pack_hover`,
`pack_select`, `foil_crinkle`, `energy_charge`, `foil_tear`, `pack_release`, `card_whoosh`, `card_land`, `card_flip`,
`uncommon_reveal`, `rare_reveal`, `mythic_reveal`, `wildcard_reveal`, `wildcard_progress`, `card_collect` and the
`ambient_chamber` loop. All sixteen are in place (48 kHz, 16-bit; `card_land` and `card_flip` have three takes
each); `Editor/PackAudioImportSettings.cs` imports them as PCM, with the bed as Vorbis.

The menu's own sounds (hovers, tabs, page changes, Options, the Home reward tokens, deck boxes, the pack strip and
Continue) are the 52 clips in `Resources/Audio/menu/`, named by their row in the menu audio handoff's sound map
(`23_options_open_from_rewards.wav`...). `MainMenuSounds.cs` says which control plays which, `MenuAudio.cs` plays
them, and they are imported as PCM too. Replacing a file under the same name changes the sound with no code change.

The second round (Marshall's `ClaudeMenuAndPacks.md` and `CueSheet.csv`) adds menu clips 56 to 81 to the same folder
and the recorded pack takes to `Resources/Audio/pack_obs/` (`Browser/B01`...`B19` for the Packs page; `StarTrek/P01_*`,
`Hobbit/P02_*` and `SpiderMan/P03_*` for the openings: a continuous `Deal`, a final reveal, inspection ticks, Continue
and the return to the strip). With "Recorded pack sounds" on (Settings > Debug, on by default) an opening follows one
take's clock from the engine's answer: its seam, release, fan and three flip groups, the other cards turning with
those flips and the rarest card waiting for its click, which plays the take's final reveal (a mythic wildcard, a
mythic, or a rare). Outcomes that weren't recorded, Quick openings and reduced motion keep the `Audio/pack` cues and
the earlier timing, and switching the setting off brings all of the earlier sounds back. The cue sheet's Slices,
Reference and Context files are not in the project.

Combat blows play `Resources/Audio/Combat/` impacts by damage (`DirectHit_446` for 1 to 4, `HeavyBlock6` for 5 or
more, `WinningHit7` for the blow that wins the match; `HeavyHit` is the fallback, and all of it with "Damage-based combat
hits" off in Settings > Debug). The battle's other sounds are the 46 clips of `BattleAudioForClaude.md` in
`Resources/Audio/Battle/<Group>/<ID>.wav` (Entry, Hand, Land, Turns, Casting, Attack, Result). `BattleCues.cs` says
which moment plays which, `BattleAudio.cs` plays them on voices of their own, and they are imported as PCM. The
handoff's Option and Review files are not in the project. Settings > Display and sound > Sound effects turns every
sound of the game down or off.

### Store

| Key | Size | Notes |
|---|---|---|
| `store/tile` | 300 x 600 | The frame of every offer tile. Prices and the Buy button sit in the bottom 120 px. |
| `store/bundle/<id>` | 280 x 300 | One per bundle: `starter`, `explorer`, `tides`. |

Packs in the Store reuse `pack/<SET>`. Sleeves reuse `sleeve/<id>`. Titles reuse `profile/title_plaque`.

### Profile

| Key | Size | Notes |
|---|---|---|
| `profile/crest` | 160 x 160 | Behind the Mastery level number in the overview's Progression tile. |
| `profile/collection` | 160 x 160 | Behind the cards-collected number in the Set Collection tile (Arena draws a ring here). |
| `profile/title_plaque` | 320 x 80 | Behind the player's title. The title text is drawn on top. |
| `set/<SET>` | 120 x 120 | The set symbol in the Set Collection grid. Transparent background. |

### Ranked

Constructed and Commander ranks (`Meta/Ranked.cs`, `Meta/RankArt.cs`, `MainMenuRanked.cs`). Until a picture exists,
each emblem is drawn from shapes in the rank's color: the tier is the number of pips under the diamond (one for
Tier 4 up to four for Tier 1). Emblems should be square PNGs with a transparent background; they are shown at
50 to 270 px. The 21 tier and Mythic emblems are in (320 x 320, cut from the artist's sheet with every emblem
centred on the same canvas, so Tier 1 stays bigger than Tier 4); `rank/unranked` still uses the drawn stand-in.

| Key | Size | Notes |
|---|---|---|
| `rank/unranked` | 320 x 320 | Before your first ranked game of the season (Arena's dark crest with an orange "!"). |
| `rank/bronze_4` ... `rank/bronze_1` | 320 x 320 | Bronze, Tier 4 (lowest) to Tier 1. |
| `rank/silver_4` ... `rank/silver_1` | 320 x 320 | Silver tiers. |
| `rank/gold_4` ... `rank/gold_1` | 320 x 320 | Gold tiers. |
| `rank/platinum_4` ... `rank/platinum_1` | 320 x 320 | Platinum tiers. |
| `rank/diamond_4` ... `rank/diamond_1` | 320 x 320 | Diamond tiers. |
| `rank/mythic` | 320 x 320 | Mythic (no tiers). |
| `rank/tile` | 210 x 210 | The square behind each rank emblem, Mastery crest and collection ring on the Profile overview. |
| `rank/reward_banner` | 800 x 96 | One row of the Season Rewards list: a dark chevron banner pointing right. |
| `rank/reward_pack` | 48 x 66 | A pack in the Season Rewards list. |
| `rank/reward_coins` | 60 x 66 | The stack of coins in the Season Rewards list. |
| `rank/reward_style` | 48 x 66 | A card style in the Season Rewards list. |

### Mastery

| Key | Size | Notes |
|---|---|---|
| `mastery/crest` | 150 x 150 | Behind the current level number. |
| `mastery/companion` | 110 x 110 | A companion character beside the XP bar. |
| `mastery/cell` | 134 x 150 | A reward cell on the track. Icons and the reward name are drawn on top. |
| `mastery/cell_empty` | 134 x 150 | A cell with no reward. Keep it faint. |
| `mastery/infinity` | 134 x 380 | The tall "beyond level 80" tile at the end of the track. |

### Achievements

| Key | Size | Notes |
|---|---|---|
| `achievements/column` | 400 x 1008 | The category column on the left. |
| `achievements/milestone` | 56 x 56 | A milestone marker on a group's progress bar. |
| `achievements/card` | 430 x 156 | One goal card. The goal text, progress bar and prize icon are drawn on top. |

### Starter decks

| Key | Size | Notes |
|---|---|---|
| `starter/<id>` | 284 x 284 | The picture on each starter choice the first time the Decks page opens: `first-flight`, `grave-danger`, `chaos-incarnate`, `draconic-destruction`, `token-triumph`. Until it exists, the commander's card art is shown. |
| `starter/standard` | 160 x 90 | Beside the 60-card Standard starter (Sunfire Charge) on the same screen. |

### Play menu

What opens when Play is pressed: decks on the left, Events / Find Match / Recently Played on the right.

| Key | Size | Notes |
|---|---|---|
| `play/deckbox` | 250 x 250 | The deck box behind every deck's art. Keep the middle 226 x 196 (6 px below center) clear: the deck's card art shows there. |
| `play/deckbox_logo` | 150 x 20 | The logo strip on top of each deck box. |
| `icon/events`, `icon/findmatch`, `icon/recent` | 128 x 128 | The three tabs, shown at 58 px. |
| `icon/ranked`, `icon/play`, `icon/commander` | 128 x 128 | The mode emblems under Find Match, shown at 88 px. |
| `icon/<id>-event` | 128 x 128 | Event emblems, shown at 66 px: `commander`, `sixty`, `random`, `quick-draft`, `sealed`, `cube`, `gauntlet`. |

The Play button reuses `home/play`.

### Portraits (avatars)

| Key | Size | Notes |
|---|---|---|
| `avatar/<NNN>` | 1024 x 1024 | A portrait by Forge avatar number, three digits from 000: `avatar/000` is the first portrait in Forge's sheet. Shown round everywhere a portrait appears (Profile, AI opponent, battle setup, the table). Without a file the portrait is cut from Forge's own sheet. All 125 are done: 000 to 007 are the free starters, 008 to 016 come from Mastery (levels 1, 10, 20 ... 80) and 017 to 124 are sold in the Store. |
| `avatar/small/<NNN>` | 512 x 512 | Made from `avatar/<NNN>` by `python3 tools/art/portrait_thumbs.py`; run it again after adding or changing a portrait. Rings up to 256 px (the Store, the pickers, the top bar, battle setup) use this copy, bigger ones the full portrait. |
| `border/<id>` | 1024 x 1024 | An avatar border, one per entry under `borders` in `catalog.json` (6 so far: `copper-oath`, `moonleaf`, `sun-laureate`, `tideglass`, `nightfall`, `phoenix-ascendant`); the file name is the cosmetic's id. The frame sits on a transparent square around a 620-pixel round opening; keep the whole square, untrimmed. For a portrait of size S the opening lines up with the 0.8 S window, so the square is drawn at 0.8 S x 1024 / 620 (about 1.32 S) and may spill past the portrait, most at the top. Replaces the brass ring (`UI/orb_ring`) on your portrait (Profile, the Store, Mastery, the table) and on the AI's (its page, battle setup, the menu chip, the table). Without a file the brass ring stays. Imported by `BorderImportSettings.cs`. |

Unity imports both with `Assets/Editor/PortraitImportSettings.cs`: high-quality compression (BC7 on PC) with mipmaps, at most
1024 px (512 for the small copies). A full portrait takes about 1.4 MB of memory and a small one about 0.35 MB. Portraits
aren't cached by the game, and after a page that showed many of them Unity frees the ones nothing shows any more.

### Card sleeves

| Key | Size | Notes |
|---|---|---|
| `sleeve/<id>` | 300 x 420 | A card back, one per sleeve in `catalog.json` (19 so far: `default`, `dusk`, `ember`, `tide`, `grove`, `bone`, `void`, `gilded`, `starfall`, `cinder`, `verdant`, `frost`, `eclipse`, `aether`, `sunforge`, `nightfall`, `moonlit`, `prism`, `conqueror`). Card-shaped with rounded corners. Used in the Store, the Profile picker, Mastery and on the libraries in a game (yours, and a random one on a computer opponent's). Until a sleeve has art, the default card back is tinted with the sleeve's colour. |

### Crafting and wildcards

Unlike the other icons, this art is shown **as it is, never tinted**, so make it in full colour. (Until a file
exists the game draws white stand-ins from `tools/ui/make_crafting.py` and tints them by rarity.) Sizes are the
largest the game shows them at 1920 x 1080; the PNG sizes are already 2x or more.

| Key | Make the PNG | Shown at | Where it shows | Notes |
|---|---|---|---|---|
| `wildcard/common`, `wildcard/uncommon`, `wildcard/rare`, `wildcard/mythic` | 800 x 1120 | up to 340 x 476 | A pack card that turned into a wildcard (264 x 370), its large view, the cards stacked behind the card in Redeem Wildcards | Card-shaped (5:7), rounded corners (about 32 px at 800 wide) with transparent corners. Text-free: the game writes "RARE WILDCARD" over the band 7.5% to 23% from the bottom, so keep that band calm. |
| `icon/wildcard/common`, `icon/wildcard/uncommon`, `icon/wildcard/rare`, `icon/wildcard/mythic` | 256 x 256 | 18 to 84 px | The wildcard counts over the deck editor's cards, the Wildcards window, Redeem Wildcards (84 px), Craft the missing cards, reward chips | Square, transparent background, readable at 18 px. |
| `icon/lotus` | 128 x 128 | 24 to 32 px | Beside the coins in the top bar (hover: the four balances and the Vault), and on the deck editor's Craft toggle | Square, transparent. It sits on the dark top bar and on the toggle, which turns gold when on. |
| `craft/diamond_owned` | 64 x 64 | 15 and 28 px | One of the four ownership diamonds: a copy you own | Transparent. Over every card in Craft mode (15 px) and over the card in Redeem Wildcards (28 px). |
| `craft/diamond_making` | 64 x 64 | 15 and 28 px | A copy about to be crafted (Redeem Wildcards) | Lit. The game adds an orange glow behind it. |
| `craft/diamond_empty` | 64 x 64 | 15 and 28 px | A copy you don't have | Unlit, an outline or a dark gem. |

## Where the rest of the content lives

Names, prices, rewards, quests, achievements, Mastery levels, carousel slides and event tiles come from one
data file, `client-unity/Assets/Resources/Meta/catalog.json`. A new sleeve, bundle or slide added there gets its
art slot automatically, under the keys above.
