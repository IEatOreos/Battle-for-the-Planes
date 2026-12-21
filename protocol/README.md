# Battle for the Planes engine protocol — version 0.4

This is the contract between the **engine server** (Java, `server/`, wraps the Forge rules engine) and the
**client** (Unity, `client-unity/`). Both sides depend on it, so any change goes here first and bumps the
version.

## Transport

- TCP on `127.0.0.1:7777`. The server only listens on the local machine.
- Each message is one JSON object on a single line (newline-delimited JSON, UTF-8), in both directions.
- Every message has a `"type"` field.
- One client at a time. When the client disconnects, the current game is conceded and the server waits
  for the next connection.
- When the server is ready it prints `PLANES_SERVER_READY <port>` on standard output (the client uses this
  only for logging; it simply retries the connection until it succeeds).

Run `python tools/smoke_test_client.py` against a running server to see the whole exchange: a simple bot
plays a complete Commander game.

## Ids

Cards, players and stack items are identified by integer ids that Forge assigns. A card keeps its id when
it moves between zones in most cases (the client uses this to animate moves). Ids are only meaningful in
the current game.

---

## Client → server

| type | fields | meaning |
|------|--------|---------|
| `hello` | `protocol`, `client` | First message. Server answers `welcome`. |
| `list_decks` | — | Server answers `decks`. |
| `get_deck` | `id` | Server answers `deck` with the full list. |
| `save_deck` | `name`, `text` (a pasted decklist), `id` (optional: the `my:` deck being edited, which is renamed if the name changed) | Reads the list and saves it as one of the player's decks. Answers `deck_saved` then `decks`, or `deck_error`. |
| `clone_deck` | `id`, `name` (optional) | Copies any deck (precons too) into the player's decks. Answers `deck_saved` then `decks`. |
| `delete_deck` | `id` (must be a `my:` deck) | Deletes one of the player's decks. Answers `deck_deleted` then `decks`. |
| `reset_account` | | Debug (Settings): deletes every one of the player's own decks, Commander and constructed; precons stay. Answers `account_reset` then `decks`. |
| `card_search` | see [Deck editor](#deck-editor-03) | Searches the card collection. Answers `cards`. (0.3) |
| `card_printings` | `name` | Answers `printings`: every printing of one card. (0.3) |
| `card_sets` | — | Answers `sets`: every set, for the set filter. (0.3) |
| `card_pictures` | — | Answers `card_pictures`: every card in the collection with its picture path, for "download all card pictures". (0.3) |
| `pack_sets` | `limit` (optional, default 24, at most 200) | Answers `pack_sets`: the sets that make booster packs, newest first, for the Packs and Store pages. (0.3) |
| `open_pack` | `set` (a set code), `tag` (optional, echoed), `kind` (optional: `collector` for a Collector Booster, Aetherdrift only) | Opens one pack the way the big online client's store packs are made: 5 commons, 2 uncommons and a rare that is a mythic at that client's published rate for the set (about 1 in 7 for recent sets, 1 in 8 for 2017–2021 sets), drawn from Forge's own boosters for the set. Strixhaven, The Brothers' War, Wilds of Eldraine and Outlaws put one bonus-sheet card in place of a common (an uncommon, a rare 1 in 3, a mythic 1 in 15); Bloomburrow, Duskmourn, Foundations, Aetherdrift, Tarkir: Dragonstorm and Modern Horizons 3 turn a common into a Special Guest about 1 in 64; an Outlaws mythic is from The Big Score about 1 in 5. The rare or mythic comes first. Answers `pack`. Packs are bought with coins earned in play; the client keeps the collection. After a `collection` message, a rare or mythic the player has four copies of is swapped for another of the same rarity from the set that they have fewer of (duplicate protection). Wildcards, the Wildcard Track and the Vault are the client's own (it turns some pack cards into wildcards itself). (0.3) **Collector Boosters (0.4):** with `kind: collector` (Aetherdrift, `DFT`), the eight cards are a borderless, showcase or extended-art rare (a mythic about 1 in 4), a second rare in any special version including foil-etched (a mythic about 1 in 6), two special-version uncommons and a regular one, a special-version common and two regular commons; a slot whose rarity has no special version takes a regular card. Both rares get duplicate protection among the special versions. The answer echoes `kind`; a set with no Collector Booster answers no cards and an `error`. |
| `set_info` | `set` | Answers `set_info`: how many different cards of each rarity the set has, for Set Collection. (0.3) |
| `collection` | `cards`: `{ "Card name": copies, ... }`, or null; `printings` (optional): `{ "Card name": "SET#number" or "SET" }`, the version the collection shows each card in | The cards the player has earned (the client keeps the collection). From then on the deck editor offers only these cards (plus basic lands, always free) and won't add more copies than the player has; `card_search` takes `unowned: true` to search everything anyway (the deck editor's craft mode); each card then still carries `owned`, the copies the player has. Deck summaries of the player's decks gain `missing`. Null lifts the limit. Answers `decks`. The AI's decks are never limited. (0.3) |
| `editor_open` | `id` (a deck to edit), or `kind` (`commander` / `constructed`), `format`, `name`, `text` (optional pasted list) for a new one | Opens a deck in the editor. Answers `editor`. A `precon:` deck opens as an unsaved copy. (0.3) |
| `editor_op` | `op`, plus the fields that op needs | Changes the open deck. Answers `editor` with the whole new state. (0.3) |
| `editor_save` | `as` (optional: save a copy under this name and keep editing the copy) | Writes the deck to the player's decks. Answers `editor` with `saved` (the id), then `decks`. (0.3) |
| `editor_text` | — | Answers `editor_text` with the list in the import format, for the clipboard. (0.3) |
| `editor_close` | — | Forgets the open deck. Nothing is saved. (0.3) |
| `ai_options` | — | Answers `ai_options`: what the AI opponent can be set up with (AI Opponent page). |
| `deck_power` | — | Answers `deck_power`: every deck in the library rated by power. See [AI skill and deck power](#ai-skill-and-deck-power). |
| `start_game` | `deck` (deck id or null = random precon), `opponentDeck` (deck id or null = a deck that suits the AI's skill), `opponent` (optional: `{ name, skill, style, avatar, deckTier?, seed? }`, see `ai_options` and [AI skill and deck power](#ai-skill-and-deck-power); missing parts get "Forge AI", `veteran`, `auto` and no avatar; an older `profile` such as `Default` or `Hard` still works; a ranked bot also sends `deckTier` and `seed`, see [Ranked bots](#ranked-bots)) | Starts a 1-vs-1 game, you vs the Forge AI. With a `con:` deck it is a 60-card duel (20 life, no commanders) and the AI plays a 60-card deck too: the one named, else one of Forge's quest opponent decks that suits the AI's skill and is legal in your deck's format (when none is, Forge builds a few for the format and the one whose power suits the skill best is kept). Otherwise a Commander game. A bare precon name also works as an id. **Four-player Commander (0.4):** send `opponents` instead of `opponentDeck`/`opponent`: two or three `{ name, skill, style, avatar, deck, deckTier?, seed? }` (deck id, or null for a precon that suits that AI's skill, never the same one twice; a ranked bot's `deckTier` and `seed` pick its own deck), seated in turn order after you (on your left, across, on your right). A Commander free-for-all: 40 life, 21 combat damage from one commander knocks a player out, last one standing wins. Names are made unique. Commander decks only. **Play queues (0.4):** `format` (`Standard`, `Alchemy`, `Historic`, `Pioneer`, `Timeless` or `Commander`) plays the queue of that format against the AI: your deck must be legal in it (else `error` says why, and nothing starts); the AI's deck is matched in that format, and a deck picked for the AI that isn't legal there is swapped for one that is. Alchemy and Timeless use the newest of Forge's archived formats of that name. `game_starting` echoes `format`. |
| `action` | `action`, plus fields below | Something the player clicked. |
| `answer` | `requestId`, then `choices` (array of option indices) **or** `value` (bool / string) | Answers a `request`. |
| `watch_game` | `kind` (`commander` or `constructed`), `deck` and `opponentDeck` (deck ids, or null for a deck that suits that seat's skill), `player` and `opponent` (`{ name, skill, style, avatar }` as in `start_game`), `speed` (`1`, `2` or `4`; `0` starts paused) | AI vs AI: two Forge AIs play each other and the client only watches. See [AI vs AI](#ai-vs-ai). |
| `watch_speed` | `speed` (`0` pauses, `1`, `2`, `4`) | Changes the pace of the game being watched. Answers `watch_speed`. |
| `watch_stop` | — | Ends the game being watched where it stands (its log is written, marked stopped). Answers `watch_stopped`. |
| `ping` | — | Server answers `pong`. |

### Actions

| `action` | extra fields | what it does in Forge |
|----------|--------------|-----------------------|
| `ok` | — | Presses the prompt's first button (pass priority, confirm attackers, "Keep" hand, "Auto" pay mana...). Its label is in `state.prompt.ok.label`. |
| `cancel` | — | Presses the prompt's second button ("Mulligan", cancel a spell...). |
| `select_card` | `cardId` | Clicks a card: play/cast/activate it when you have priority, or pick it when the prompt is asking for cards (targets, attackers, blockers, discards, mana sources). |
| `select_player` | `playerId` | Clicks a player (targets, which player to attack...). |
| `select_stack_item` | `stackId` | Picks a stack entry when a prompt targets spells. |
| `use_mana` | `color` (`W` `U` `B` `R` `G` `C`) | Spends floating mana from the pool while paying. |
| `pass_until_end_of_turn` | — | Keeps passing priority until the turn ends (or something needs you). |
| `alpha_strike` | — | Declares all possible attackers. |
| `undo` | — | Undoes the last undoable action (e.g. tapping a land for mana). |
| `concede` | — | Concedes the game. |
| `set_stops` | `myTurn`, `theirTurn` (arrays of phase names) | Which steps stop to give you priority. Default: `MAIN1`, `MAIN2` on your turn; `COMBAT_DECLARE_BLOCKERS`, `END_OF_TURN` on the AI's turn. Steps not listed are passed automatically unless something is on the stack. |

### Decklist text format

`save_deck` reads the formats most deck websites export:

```
Commander
1 Niv-Mizzet, Parun (GRN)

Deck
1 Sol Ring
1x Arcane Signet (ELD) 331
34 Island
```

- One card per line: optional count (`1`, `1x`), the card name, optional `(SET)` and collector number.
  Tags such as `*F*`, `[Removal]` and `#tag` are ignored. Lines starting with `//` are comments.
- Section headers (`Commander`, `Deck`, `Sideboard`, `Maybeboard`, also written as `// Commander` or
  `Commander:`). Sideboard and maybeboard cards are left out.
- Without a `Commander` section the commander is: a 1–2 card sideboard (MTGO style, also `SB:` lines),
  else a 1–2 card group at the end or start of the list separated by a blank line, else the first card
  that can be a commander (a warning says so).
- Unknown cards are skipped and reported in `warnings`. Decks are saved even if they aren't legal yet
  (the summary's `problem` says why).

Player decks are stored as Forge `.dck` files in the engine's settings folder
(`%APPDATA%\BattleForThePlanes\engine\Forge\decks\commander` on Windows).

---

## Server → client

| type | fields |
|------|--------|
| `welcome` | `protocol`, `server`, `disclaimer` (the Wizards Fan Content Policy notice), `constructedFormats` (the formats a 60-card deck can be built for, `Freeform` first) (0.3) |
| `decks` | `decks`: array of deck summaries (player's decks first, then precons, each sorted by name): `{ id, name, source, commanders: [card names], colors, artCard, artSet, cards, problem? }`. `id` is `my:<name>` (the player's Commander decks), `con:<name>` (the player's 60-card decks) or `precon:<name>`; `source` is `custom` or `precon`; `kind` is `commander` or `constructed` and `format` names the format (0.3); `colors` is the color identity as letters in WUBRG order (empty = colorless); `artCard`/`artSet` name the card whose Scryfall art represents the deck (the commander); `cards` counts the commander too; `problem` is set when the deck isn't legal for Commander (e.g. "should have at least 99 cards"). After a `collection` message, the player's own decks also carry `missing`: copies in the deck beyond what the player has earned (0 = ready to play). The player's 60-card decks also carry `legality` (0.4): `{ "Standard": "", "Pioneer": "contains the following illegal cards: ...", ... }` for each Play queue format, empty when the deck is legal there. |
| `deck` | `deck`: a summary plus `text` (the list in the import format below) and `counts` (cards per type, e.g. `{ "Creatures": 31, "Lands": 38 }`) |
| `deck_saved` | `deck` (as in `deck`), `warnings` (array of strings, e.g. unknown cards that were skipped) |
| `deck_deleted` | `id` |
| `account_reset` | `decksDeleted` (how many of the player's decks were deleted) |
| `deck_error` | `message`, `warnings` |
| `cards` | `tag` (echoed from the search), `total`, `offset`, `limit`, `cards` (0.3) |
| `printings` | `name`, `printings`: `[{ set, setName, number, rarity, year, img? }]`, newest first (0.3) |
| `card_pictures` | `cards`: `[[name, set, img or null], ...]`, one entry per card in its default printing (0.3) |
| `sets` | `sets`: `[{ code, name, year, cards }]` (0.3) |
| `pack_sets` | `sets`: `[{ code, name, year }]`, newest first (0.3) |
| `pack` | `set`, `tag` (if one was sent), `cards`: eight cards as in `cards` (each with `rarity`: `C` `U` `R` `M`), rarest first. On failure `cards` is empty and `error` says why (0.3) |
| `set_info` | `set`, `info`: `{ code, name, year, counts: { C, U, R, M } }` (distinct names, basic lands and tokens left out; special rarity counts as `R`). `info` is missing for an unknown set (0.3) |
| `editor` | `deck` (the open deck, see [Deck editor](#deck-editor-03)), and when there is something to say: `note` + `noteLevel` (`info` / `warning` / `error`), `warnings` (from a pasted list), `saved` (the id it was just saved under) (0.3) |
| `editor_text` | `text` (0.3) |
| `ai_options` | `levels`: the skill levels, easiest first: `[{ level, id, label, blurb, rating, deckTiers }]` (`novice`, `apprentice`, `adept`, `veteran`, `expert`, `master`; `deckTiers` are the deck power tiers that level brings; `start_game` also takes `Random` for a different level each game); `styles`: `[{ id, label, blurb }]` (`auto`, `aggressive`, `balanced`, `defensive`); `profiles`: Forge's own AI profiles (older clients); `avatarSprite`: the full path of Forge's avatar picture on this PC; `avatars`: `[[x, y], ...]`, the top-left corner in pixels of each avatar's square in it, in Forge's own order (an avatar's number is its index here); `avatarSize`: the squares' size (100) |
| `game_starting` | `opponentName`, `opponentSkill` and `opponentSkillLabel` (its skill level, `Random` already resolved), `opponentStyle` (its style, `auto` already resolved by its deck), `opponentDeckTier` and `opponentDeckTierName` (its deck's power tier), `opponentProfile` (the Forge AI profile made for that skill and style), `opponentAvatar` (index into `avatars`, or -1), `yourDeck`, `opponentDeck`, `yourCards` and `opponentCards`: every distinct card in each deck (commanders first) as `{ name, set, img? }`, so the client can fetch card art before the game is shown. In four-player Commander (0.4) also `players` (how many), `gameType`, and `opponents`: `[{ name, skill, skillLabel, style, profile, avatar, deck, deckTier, deckTierName, cards }]` in seating order; `opponentName`, `opponentProfile`, `opponentAvatar` and `opponentDeck` then describe the first of them and `opponentCards` holds every opponent's cards |
| `game_started` | `youId`; in AI vs AI also `watching: true` and `watchSpeed` (`youId` is then the first AI, drawn at the bottom) |
| `state` | full snapshot, see below. Sent (debounced) whenever anything changes. |
| `event` | `kind`, `data` — one game event, for animation. See below. |
| `request` | a question that blocks the game until answered. See below. |
| `message` | `title`, `text`, `level` (`info` / `warning` / `error`) — show as a toast. |
| `game_over` | `winner` (name), `youWon` (bool), `players` (how many sat at the table, 0.4); when you are knocked out of a game of more than two (0.4) it comes right away with `eliminated: true` and `place` (2nd, 3rd... of `players`), `winner` null, and the engine ends the rest of the game a moment later; in AI vs AI also `watching: true`, `turns`, `log` (the game's log file) and `logFolder` |
| `watch_speed` | `speed`: the pace the watched game plays at now |
| `watch_stopped` | `logFolder`: the watched game was ended by `watch_stop` |
| `error` | `message` — a protocol problem (unknown id, bad JSON...). |

### `state`

```jsonc
{
  "type": "state",
  "seq": 42,                       // increases with every snapshot
  "game": {
    "turn": 5, "phase": "MAIN1",   // Forge PhaseType names: UNTAP UPKEEP DRAW MAIN1 COMBAT_BEGIN
                                   // COMBAT_DECLARE_ATTACKERS COMBAT_DECLARE_BLOCKERS COMBAT_FIRST_STRIKE_DAMAGE
                                   // COMBAT_DAMAGE COMBAT_END MAIN2 END_OF_TURN CLEANUP
    "activePlayerId": 0, "youId": 0,
    "gameType": "Commander", "mulligan": false, "gameOver": false,
    "players": [ Player, ... ],    // every seat in turn order, players who lost included (hasLost: true, 0.4)
    "stack": [ StackItem, ... ],   // top of the stack first
    "combat": null | [ { "attackerId": 12, "defender": Ref, "blockerIds": [30] } ]
  },
  "prompt": {
    "message": "Declare attackers: select creatures to attack",
    "cardId": null,                // card the prompt is about, if any
    "ok":     { "label": "OK",     "enabled": true },
    "cancel": { "label": "Cancel", "enabled": false },
    "selectMin": 0, "selectMax": 0, // how many cards the prompt wants picked, when it is a card selection
    "pickable": [ Card, ... ]       // (0.2) selectable cards with no widget on the table: graveyards, exile,
                                    // a library, the opponent's hand. Show them in a tray; clicking one
                                    // sends select_card as usual (reanimation targets, Escape/Delve costs...).
  }
}
```

**Player**

```jsonc
{
  "id": 0, "name": "You", "isYou": true, "isAI": false,
  "life": 40, "hasPriority": true, "hasLost": false, "landsPlayedThisTurn": 0,
  "selectable": false,             // can be clicked now (as a target, for example)
  "chosen": false,
  "zoneSizes": { "library": 92, "hand": 7, "graveyard": 0, "exile": 0 },
  "manaPool": { "W": 0, "U": 0, "B": 0, "R": 0, "G": 0, "C": 0 },
  "counters": { "POISON": 1 },
  "commanderIds": [ 3 ],
  "commanderDamage": [             // (0.4) combat damage this player took from each commander; 21 from one knocks out
    { "commanderId": 3, "name": "Atraxa, Praetors' Voice", "fromPlayerId": 1, "amount": 6 } ],
  "zones": { "Battlefield": [Card], "Hand": [Card], "Graveyard": [Card], "Exile": [Card], "Command": [Card] }
}
```

The library is never sent, only its size.

**Card**

```jsonc
{
  "id": 17, "zone": "Battlefield", "ownerId": 0, "controllerId": 0,
  "selectable": false,   // the current prompt accepts this card (target, attacker, discard...)
  "chosen": false,       // already picked in the current prompt
  "actionable": true,    // you could play / activate it right now (glow it)
  "hidden": false,       // true = you may not see it (AI's hand, face-down): only id/zone/tapped are sent
  "name": "Llanowar Elves", "manaCost": "{G}", "typeLine": "Creature - Elf Druid",
  "oracleText": "{T}: Add {G}.", "isCreature": true, "isLand": false,
  "power": 1, "toughness": 1,      // creatures only
  "basePower": 1, "baseToughness": 1,   // creatures on the battlefield, when the card has fixed printed numbers:
                                   // power/toughness above these show in blue, below in red (optional, additive)
  "loyalty": "3",                  // planeswalkers only
  "setCode": "M19", "colors": "G",
  "tapped": false, "summoningSick": true, "token": false, "commander": false, "faceDown": false,
  "attacking": false, "blocking": false, "damage": 0,
  "counters": { "P1P1": 2 }, "attachedToId": null
}
```

`setCode` + `name` are what the client uses to fetch art from Scryfall. A card that is a printed card (not a
token) also carries `num`, `img` and, for a special version, `style`, as in `card_search`, so a full-art land on the
table shows its full art.

**StackItem**: `{ id, text, sourceCardId, sourceCard: Card, controllerId, selectable, targets: [Ref] }`

**Ref** (a short reference used in events, targets and request options):
`{ "kind": "card" | "player" | "stack" | "ability" | "object" | "value", "id": 17, "name": "Llanowar Elves" }`

### `event`

Every Forge `GameEvent` is forwarded. `kind` is the Forge class name without the `GameEvent` prefix, and
`data` holds its fields, with cards and players turned into Refs. Useful ones for animation:

| kind | data |
|------|------|
| `TurnBegan` | `turnOwner`, `turnNumber` |
| `TurnPhase` | `playerTurn`, `phase`, `phaseDesc` |
| `LandPlayed` | `player`, `land` |
| `SpellAbilityCast` | `sa`, `si`, `stackIndex`, ... |
| `SpellResolved` | `spell`, `hasFizzled`, `stackDescription` |
| `CardChangeZone` | `card`, `from`, `to` (zones as text, e.g. `"Hand"`-like descriptions) |
| `CardDamaged` | `card`, `source`, `amount`, `type` |
| `CardDestroyed` | — (follow with `CardChangeZone`) |
| `CardSacrificed` | `card` |
| `CardTapped` | `card`, `tapped` |
| `AttackersDeclared` | `player`, `attackersMap` |
| `BlockersDeclared` | `defendingPlayer`, `blockers` |
| `PlayerLivesChanged` | `player`, `oldLives`, `newLives` |
| `PlayerDamaged` | `target`, `source`, `amount`, `combat`, `infect` |
| `TokenCreated` | — |
| `GameOutcome` | `lastTurnNumber`, `outcomeStrings`, `winningPlayerName` |

A card's Ref also has `controllerId`: who controls it (so a `PlayerDamaged` event says who dealt the damage).

Field names come straight from Forge and may change when Forge is updated; the client should treat unknown
kinds and missing fields as harmless.

### `request`

The game thread waits until the client sends an `answer` with the same `requestId`. If the client
disconnects, the server answers with safe defaults so the engine never hangs.

Every request may carry `sourceCard` (a Card): the card the question is about, when Forge says which.
Any request can be answered with `{ "auto": true }` ("let the game decide"): the server then uses the same
safe default it uses on disconnect. Clients must show *something* for every kind, including kinds they
don't know, and offer that answer, so a game can never get stuck.

| kind | fields | answer |
|------|--------|--------|
| `choose` | `title`, `min`, `max`, `revealOnly`, `style`, `options` | `{ "choices": [indices] }` — between `min` and `max` items (`max` < 0 = no limit). When `revealOnly` is true it is just a list to show; answer `choices: []`. |
| `order` | `title`, `caption`, `min`, `max`, `style`, `options`, `preselected` | `{ "choices": [indices in order] }` — pick between `min` and `max` of the options and put them in order (first = the end named by `caption`, e.g. "Closest to top"). `min` = number of options means "put all of them in order". `preselected` lists options already picked, in order. |
| `number` | `title`, `min`, `max` (absent = no upper limit), `initial` | `{ "value": n }`, or `{ "value": null }` to cancel. (0.2) |
| `assign` | `title`, `amount`, `label`, `combat`, `atLeastOne`, `maySkip`, `lethalFirst`, `targets` | `{ "amounts": [n per target] }` adding up to exactly `amount`, each ≤ the target's `max` (and ≥ 1 with `atLeastOne`). With `combat` and `lethalFirst`, damage may go to the `defender` target (trample) only once every blocker has its `lethal` amount. `{ "skip": true }` when `maySkip`. (0.2) |
| `confirm` | `title`, `card` (Ref or null), `labels: [yes, no]`, `defaultYes` | `{ "value": true/false }` |
| `text` | `title`, `message`, `initial`, `numeric` | `{ "value": "text" }` (or `null` to cancel) |

**Options** are Refs with `index`, plus, depending on what they are: `card` (a full Card, for cards,
including cards in a library while you search it), `cardName` (a card name, for "name a card"),
`symbol` (`W` `U` `B` `R` `G` `C`, for colors) or `number`.

**`style`** says which screen fits: `cards` (card picker with images), `players`, `colors`, `numbers`,
`cardNames` (every card name in the game, ~35,000: needs a search box), or `list` (modes, abilities,
creature types, piles, anything else).

**`assign` targets** are Refs with `index`, `max`, and optionally `card`, `lethal` (combat: damage that is
lethal to that blocker), `defender: true` (the player or planeswalker behind the blockers), `symbol`
(dividing mana among colors).

What uses which:

- `choose`: search your library / graveyard / exile, discard from a revealed hand, choose modes, an
  ability of a card, kicker and other optional costs, colors, creature types, card names, piles, players,
  revealed cards (`revealOnly`), split / adventure / MDFC faces.
- `order`: simultaneous triggers, replacement effects, cards going to the top or bottom of a library,
  scry and surveil ("choose cards to put on the bottom", then their order), cost payment order.
- `number`: X, "how many", life to pay, counters.
- `assign`: combat damage among several blockers and trample, "divide N damage among any number of
  targets", prevention shields, mana of several colors.
- `confirm`: optional triggers ("you may"), the commander going to the command zone, optional costs.

Forge's desktop version asks many yes/no questions through the two prompt buttons (relabelled "Yes" and
"No"). The server turns every one of those into a `confirm` request, and switches the prompt buttons off
while it is open. The commander one ("put it into the command zone instead?", for a graveyard, exile, hand
or library) carries `commanderMove: true` and plain labels.

Mulligans, attacking, blocking, targets on the table, and paying mana are not requests: they use the
prompt's buttons and clicks on cards and players (`action` messages).

## AI vs AI

`watch_game` plays a game between two Forge AIs for the client to watch: a testing ground for finding the
cards the AI plays badly. It answers like `start_game` (`game_starting` with `watching: true` and also
`playerName`, `playerProfile`, `playerAvatar` for the first seat, then `game_started`, `state`, `event`,
`game_over`), except:

- Nobody plays. `state.game` carries `watching: true` and `watchSpeed`; the prompt's buttons are always off,
  no `request` is ever sent and `action` messages are ignored. Both hands are visible (`hidden` is false).
- The engine sets the pace: after each thing worth seeing (a spell cast or resolving, a land, attackers,
  blockers, a new turn) it holds the game for a moment, divided by the speed (1x, 2x, 4x). At speed `0` the
  game waits at the next event until the speed goes up again.
- Every game is logged when it ends or is stopped, in the `ai-vs-ai` folder of the engine's settings
  (`%APPDATA%\BattleForThePlanes\engine\Forge\ai-vs-ai` on Windows): one text file per game (the seats,
  the result, what each AI cast and activated, the cards each still held at the end, the battlefield, the
  warnings Forge printed about cards its AI has no logic for, and Forge's play-by-play), plus one line per
  game in `results.tsv`.

`python tools/watch_test.py [commander|constructed]` checks all of this against a running engine.

## Deck editor (0.3)

The server holds the deck being edited and applies Forge's deck rules; the client sends small changes and
draws what comes back. One deck is open at a time per connection.

### `card_search`

| field | meaning |
|-------|---------|
| `tag` | anything; echoed in the answer so a stale answer can be told from a fresh one |
| `q` | words to look for. Also understands `t:dragon` (type), `o:flying` (rules text), `n:bolt` (name), `s:mh3` (set), `r:mythic`, `mv:3` / `mv>=5`, `c:wu` (color), `id:wu` (color identity), `pow>=4`, `tou<=2`, `year>=2020`, `is:legendary` / `is:commander` / `is:basic` / `is:multicolor` / `is:colorless` / `is:permanent`, quoted phrases as in `o:"draw a card"`, and `-` in front of a term to leave its matches out |
| `colors` | letters of `WUBRG`, `C` for colorless, plus `M` for "multicolor only". Lands count by the mana they make. |
| `types` | any of `Creatures`, `Planeswalkers`, `Instants`, `Sorceries`, `Artifacts`, `Enchantments`, `Lands` |
| `mv` | mana values to show (7 means 7 or more) |
| `rarities` | any of `C`, `U`, `R`, `M` |
| `set` | a set code |
| `inName`, `inType`, `inText` | where plain words in `q` are looked for (default all three) |
| `commandersOnly` | only cards that can lead a Commander deck |
| `legalOnly` | default true: only cards the open deck may hold (its format, its commander's colors, no joke cards) |
| `sort`, `desc` | `name`, `mv`, `color`, `type`, `rarity` or `newest` |
| `offset`, `limit` | paging |

Each card in `cards` is `{ name, set, manaCost, mv, typeLine, group, colors, identity, rarity, text,
power?, toughness?, loyalty?, basic?, img?, num?, style? }`. `img` is where Scryfall keeps that printing's picture,
after `https://api.scryfall.com/cards/`: `set/number/lang?format=image&version=normal` (plus `&face=front`
for cards with two faces), built the way Forge builds its own download links. Asking Scryfall by set and
number is allowed 10 times a second; asking by name only 2. `num` is the printing's collector number and
`style`, for a special version, which kind (`full art`, `borderless`, `showcase`, `extended art`, `alternate art`...):
one set can print a card several ways, so the client keys its pictures by name, set and number (`SET#number`), and
`editor_op` and `card_printings` take and give `set` as `SET#number` for one exact version. With a `collection`
that names `printings`, search results show each owned card in the version the player got. While a deck is open they also carry `inMain`, `inSide`,
`isCommander`, `max` (copies allowed; 99 = any number), `limit` (copies the deck's rules allow, before the
collection limits `max`; lets the client update `max` right after crafting), `issue` (why it isn't allowed, if so) and
`canCommand`.

### `editor_op`

| `op` | fields | what it does |
|------|--------|--------------|
| `add` | `card`, `set`, `section` (`main` / `sideboard`), `count` | Adds copies, up to what the format allows. |
| `remove` | `card`, `set`, `section`, `count` (0 = all) | Takes copies out. |
| `set` | `card`, `set`, `section`, `count` | Sets the number of copies. |
| `move` | `card`, `section`, `to`, `count` | Moves copies between the deck and the sideboard. |
| `commander` / `uncommander` | `card`, `set` | Seats a commander (a second one only with Partner and the like), or puts it back among the cards. |
| `printing` | `card`, `section`, `set`, `newSet` | Swaps the copies for another printing. |
| `rename` | `name` | |
| `format` | `format` | Changes a 60-card deck's format. |
| `lands` | — | Adds basic lands in the colors of the deck's spells: first up to about 4 cards in 10, pressed again up to the deck's full size. |
| `import` | `text` | Replaces the cards with a pasted list. |
| `clear` | `section` (or nothing for everything) | |
| `undo` / `redo` | — | Up to 60 steps. |

### The `deck` in `editor`

```jsonc
{
  "id": "my:Dragon Hoard",        // null until first saved
  "name": "Dragon Hoard", "kind": "commander", "format": "Commander",
  "dirty": true,                  // differs from what is on disk (undoing back to the saved state clears it)
  "canUndo": true, "canRedo": false,
  "sections": {                   // cards as in `cards`, plus count, section, max, issue?, canCommand?
    "commander": [ ... ], "main": [ ... ], "sideboard": [ ... ]
  },
  "counts": { "main": 99, "sideboard": 0, "commander": 1, "total": 100,
              "target": 100, "mainTarget": 99, "exact": true, "sideMax": 10 },
  "commanders": ["Ao, the Dawn Sky"], "identity": "W",
  "artCard": "Ao, the Dawn Sky", "artSet": "NEO",
  "stats": { "curve": [0,5,17,14,14,5,4,3],       // non-land cards by mana value, 0 to 7+
             "creatureCurve": [0,3,8,8,12,4,4,2], "types": { "Creatures": 41, "Lands": 38 },
             "pips": { "W": 32, "U": 0, "B": 15, "R": 0, "G": 29 },
             "lands": 38, "creatures": 41, "otherSpells": 21, "avgMv": 3.35 },
  "problems": [],                 // what stands between the deck and a game, in plain words
  "legal": true
}
```

## Limited events (0.3)

Quick Draft, Sealed and Cube Draft runs live in the engine, saved in Forge's user folder under `planes-limited/`, so a
run survives closing the game. Coins, prizes and the collection stay the client's own: the engine never charges or pays.
Every answer that carries a run is `{ "type": "limited", "event": run }`; a refused request answers
`{ "type": "limited_error", "message": ... }`.

| message | fields | what it does |
|---------|--------|--------------|
| `limited_options` | none | Answers `limited_options`: `sets` (code and name of each set with packs, newest first) and `cubes`, with `weeklyCube` (the cube of the week, changing each Monday). |
| `limited_list` | none | Answers `limited_list`: `events`, every saved run (summaries). |
| `limited_new` | `kind` (`draft`, `sealed` or `cube`), `set` (draft and sealed), `cube` (cube), `players` (optional: the other seven seats' names, as the client shows them; missing ones are filled in) | Starts a run. A draft (and a cube) seats the player with seven AI drafters, three packs each, passed left, right, left; sealed opens six packs at once. |
| `limited_get` | `id` | The run in full: its `pack` (the player's pack to pick from, while drafting), `pool` (the player's cards, each with `key`), `main` and `lands`. |
| `limited_pick` | `id`, `index` (in `pack`) | Picks a card; the AI drafters pick theirs at the same time. After the last pick the run moves to `build` and the AI decks are built. |
| `limited_deck` | `id`, `main` (card keys from the pool), `lands` (`{ "W": n, ... }`, basic lands are free) | Saves the deck. Cards not in the pool are left out. `deckProblem` says what stops it (fewer than 40 cards). |
| `limited_autobuild` | `id` | Forge's limited deck builder makes a deck from the pool and saves it. |
| `start_game` | `limited` (a run id), `opponent` (optional AI choice) | Plays the run's next game: the player's 40-card deck against the next AI drafter's, 20 life, best of one. `game_starting` echoes `limited` and `limitedGame` (wins + losses so far). |
| `limited_result` | `id`, `game`, `won` | Counts a game once (a repeat of the same `game` is ignored). |
| `limited_finish` | `id` | Ends a run early (Retire); its record stays for the prizes. |
| `limited_drop` | `id` | Forgets a run (after the client has paid its prizes). Answers `limited_dropped`. |

A run: `id`, `kind`, `name`, `source` (set code or cube name), `stage` (`draft`, `build` or `done`), `wins`, `losses`,
`deckSize`, `deckSaved`, `deckProblem`, `nextOpponent` (`name`, `colors`), and while drafting `round`, `rounds`, `pick`,
`picksPerRound`. A card key is `Name|SET|collector number`.

## Versioning

`protocol` in `hello`/`welcome` is `MAJOR.MINOR`. Adding fields or message kinds bumps MINOR and must not
break older clients; renaming or removing anything bumps MAJOR.

## AI skill and deck power

How well an AI plays and the deck it brings (engine: `AiSkill.java`, `DeckPower.java`).

**Skill** is a hidden level from 1 to 6: `novice`, `apprentice`, `adept`, `veteran`, `expert`, `master`. It is the
AI's own and never comes from a rank: in ranked play everyone, human or AI, starts each season Unranked. The
levers are Forge's lookahead (Flat Monte Carlo: off for novice and apprentice, light for adept, then Forge's
Default, Hard and Hardest settings), land and mulligan planning (off for novice), how early it plays safe at low
life, and slips: a novice forgets a spell it meant to cast (for the rest of that turn) or keeps an attacker
home about 1 time in 3, an apprentice 1 in 5, an adept 1 in 12, and misses a block half as often (never at 10
life or less). Land drops and responses are never slips. No level cheats. Each level has a
`rating` (Elo-like, 1000 to 1750) for matching ranked AIs later. The menus offer three of them: Easy
(`apprentice`), Normal (`veteran`) and Hard (`master`).

**Style** is apart from skill: `aggressive` (Forge's Reckless personality), `balanced` (Default), `defensive`
(Cautious), or `auto`, which follows the deck (fast and full of creatures: aggressive; few creatures and many
answers: defensive; else balanced). The engine makes one Forge AI profile per skill and style.

Three more styles are **personalities** (engine: `AiPersonality.java`), listed after the plain styles in
`ai_options` with `"personality": true`, and sent as the `style` like any other: `gambler` (risky attacks; now and
then sends in every creature Forge held back, unless the crack-back would kill it; keeps riskier hands; casts its
coin-flip and dice cards whenever it can; loses more often than a balanced AI by design), `control-mage` (counters
more; casts instant removal and card draw on the opponent's turn, after attackers are declared or at the end step;
won't tap below the cost of its cheapest instant answer, though never two of its turns in a row) and `hoarder`
(keeps its creatures home until an attack is lethal, or has two more attackers than the defender has blockers and
gets a third of its life through, then sends everything; from its ninth turn one more attacker than blockers is
enough). Like the plain styles they change style, not skill, and never cheat. `"random"` picks a plain style only.

**Deck power** is a score from 0 to 100 and a tier from 1 to 5 (`Casual`, `Focused`, `Strong`, `Tuned`, `Elite`),
worked out from the cards: how many of Forge's cube lists hold each card (the biggest part), Forge's Commander
bracket check and Game Changers, removal and counterspells, card draw, ramp, tutors, the average mana value, and
cards Forge's AI can't play well (these take points off). Tiers are fifths of a pool: Commander decks against
Forge's Commander precons, 60-card decks against Forge's quest opponent decks (whose authors' difficulty counts
for half). An AI with no deck picked brings one from its level's tiers: novice 1-2, apprentice 1-2, adept 2-3,
veteran 3-4, expert 3-5, master 4-5. `duel:Name` is the deck id of a quest opponent deck.

`deck_power` answers with `tiers` (the five names), `levels` (as in `ai_options`) and `decks`: `{ id: { score,
tier, tierName, bracket?, gameChangers?, style, quality, avgManaValue, removal, draw, ramp, tutors, aiUnfit,
authorDifficulty? } }` for every deck in the library.

## Ranked bots

The ranked ladders are played against bots that look like players (the client's `Meta/RankedBots.cs` keeps a
crowd of 75,000 of them, their records and ranks; the engine knows nothing of ranks and only plays the ones you meet). A bot has a hidden skill level and a deck of its own,
which it brings every game. The client sends it as an ordinary opponent with two more fields:

- `deckTier` (1-5): the bot's deck tier, one its skill level brings (novice and apprentice 1-2, adept 2-3, veteran
  3-4, expert 3-5, master 4-5).
- `seed` (a whole number): picks one deck of that tier from the pool, the same one every time (`DeckPower.pickFor`).
  Commander decks come from Forge's precons. 60-card decks come from the quest decks legal in your deck's format, so
  the bot has one deck per format. When the deck is already at the table, the next one of the tier stands in. When
  the tier has nothing legal, the nearest tiers are tried; when no quest deck at all is legal, Forge builds one as
  for any AI.

`game_starting` answers as usual (`opponentDeck`, `opponentDeckTier`, `opponents[].deck` and `.deckTier`). An
opponent without `deckTier` and `seed` gets a deck that suits its skill, different each game, as before.
