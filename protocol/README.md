# Battle for the Planes engine protocol — version 0.1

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
| `start_game` | `deck` (name or null = random), `opponentDeck` (name or null = random) | Starts a 1-vs-1 Commander game, you vs the Forge AI. |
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

---

## Server → client

| type | fields |
|------|--------|
| `welcome` | `protocol`, `server`, `disclaimer` (the Wizards Fan Content Policy notice) |
| `decks` | `decks`: array of `{ name, commanders: [card names] }` |
| `game_starting` | `yourDeck`, `opponentDeck` |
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
    "selectMin": 0, "selectMax": 0 // how many cards the prompt wants picked, when it is a card selection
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

| kind | fields | answer |
|------|--------|--------|
| `choose` | `title`, `min`, `max`, `revealOnly`, `options: [Ref + index]` | `{ "choices": [indices] }` — between `min` and `max` items (`max` ≥ 0). When `revealOnly` is true it is just a list to show; answer `choices: []`. |
| `order` | `title`, `caption`, `min`, `max`, `options` | `{ "choices": [indices in order] }` — first = first/top. Missing items are appended in original order. |
| `confirm` | `title`, `card` (Ref or null), `labels: [yes, no]`, `defaultYes` | `{ "value": true/false }` |
| `text` | `title`, `message`, `initial`, `numeric` | `{ "value": "text" }` (or `null` to cancel) |

Covered by `choose`: picking abilities ("which ability of this card?"), modes, colors, card names,
numbers, "choose a card from your library", single and multiple entity choices, option dialogs.

### Not interactive yet (v0.1)

Forge answers these automatically for now; making them interactive is a later protocol version:

- Dividing combat damage among several blockers / trample: lethal to each blocker in order, rest to the
  last blocker or to the player.
- "Divide X among targets" effects: split as evenly as possible.
- Rearranging cards (e.g. some "look at the top N and put them back in any order" effects).
- Sideboarding.

## Versioning

`protocol` in `hello`/`welcome` is `MAJOR.MINOR`. Adding fields or message kinds bumps MINOR and must not
break older clients; renaming or removing anything bumps MAJOR.
