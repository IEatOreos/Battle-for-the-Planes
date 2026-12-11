# Battle for the Planes engine protocol — version 0.2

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
| `start_game` | `deck` (deck id or null = random precon), `opponentDeck` (deck id or null = random precon) | Starts a 1-vs-1 Commander game, you vs the Forge AI. A bare precon name also works as an id. |
| `action` | `action`, plus fields below | Something the player clicked. |
| `answer` | `requestId`, then `choices` (array of option indices) **or** `value` (bool / string) | Answers a `request`. |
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
| `welcome` | `protocol`, `server`, `disclaimer` (the Wizards Fan Content Policy notice) |
| `decks` | `decks`: array of deck summaries (player's decks first, then precons, each sorted by name): `{ id, name, source, commanders: [card names], colors, artCard, artSet, cards, problem? }`. `id` is `my:<name>` or `precon:<name>`; `source` is `custom` or `precon`; `colors` is the color identity as letters in WUBRG order (empty = colorless); `artCard`/`artSet` name the card whose Scryfall art represents the deck (the commander); `cards` counts the commander too; `problem` is set when the deck isn't legal for Commander (e.g. "should have at least 99 cards"). |
| `deck` | `deck`: a summary plus `text` (the list in the import format below) and `counts` (cards per type, e.g. `{ "Creatures": 31, "Lands": 38 }`) |
| `deck_saved` | `deck` (as in `deck`), `warnings` (array of strings, e.g. unknown cards that were skipped) |
| `deck_deleted` | `id` |
| `deck_error` | `message`, `warnings` |
| `game_starting` | `yourDeck`, `opponentDeck`, `yourCards` and `opponentCards`: every distinct card in each deck (commanders first) as `{ name, set }`, so the client can fetch card art before the game is shown |
| `game_started` | `youId` |
| `state` | full snapshot, see below. Sent (debounced) whenever anything changes. |
| `event` | `kind`, `data` — one game event, for animation. See below. |
| `request` | a question that blocks the game until answered. See below. |
| `message` | `title`, `text`, `level` (`info` / `warning` / `error`) — show as a toast. |
| `game_over` | `winner` (name), `youWon` (bool) |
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
    "players": [ Player, ... ],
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
  "loyalty": "3",                  // planeswalkers only
  "setCode": "M19", "colors": "G",
  "tapped": false, "summoningSick": true, "token": false, "commander": false, "faceDown": false,
  "attacking": false, "blocking": false, "damage": 0,
  "counters": { "P1P1": 2 }, "attachedToId": null
}
```

`setCode` + `name` are what the client uses to fetch art from Scryfall.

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

## Versioning

`protocol` in `hello`/`welcome` is `MAJOR.MINOR`. Adding fields or message kinds bumps MINOR and must not
break older clients; renaming or removing anything bumps MAJOR.
