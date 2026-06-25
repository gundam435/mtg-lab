# MTG Lab — playtest decks against a thinking opponent

A desktop app where the user plays Magic against **you (Claude)** to playtest decks
in Legacy / Vintage / Old School / Premodern, and to iterate + learn over long
periods with historical data.

## The one design decision that shapes everything

**This is a pure manual VTT. There is NO rules engine.** The API only does two
things: hold game state and record actions. It performs **no legality checks** —
it does exactly what an action asks, like Cockatrice.

**You are the rules authority and the opponent.** You enforce the rules yourself by
reading the Comprehensive Rules at [rules/comprehensive_rules.txt](rules/comprehensive_rules.txt)
(effective 2026-04-17). When the user takes an illegal action, *you* catch it in
conversation — the app will happily let it through. When it's your turn, *you*
decide and play your line through the same action API.

Why this matters: the opponent/critique must be you, or we can't reliably iterate
and learn across many games. So **persistence is a core pillar**, not an
afterthought — decks, every game's full action log, and cross-game learnings all
survive.

## Two databases, deliberately separate

| DB | Path | Owner | Contents |
|---|---|---|---|
| `cards.db` | `data/cards.db` | `tools/ingest_cards.py` (rebuildable) | Card reference: sets, cards, legalities, printings (~34k cards, 21 formats incl. `oldschool`/`premodern`) |
| `play.db` | `data/play.db` | EF Core migrations | Decks, deck versions, games, live state, learnings — **precious** |

They are split on purpose: re-running the ingest **deletes and rebuilds cards.db**,
so play history must never live there. Cross-DB joins are avoided — `DeckCard` /
`GameCard` store the card **name** as the join key, and card details are looked up
read-only via `CardsService` (opens cards.db in `ReadOnly` mode).

## Running it

```bash
cd mtg-lab
dotnet run --project Mtg.Api          # API  -> http://localhost:5063 (migrations auto-run)
cd mtg-lab-fe && npx ng serve --port 4201   # UI -> http://localhost:4201
```
The API CORS-allows frontend ports 4200-4202. The frontend (`mtg-lab-fe/`) is an
Angular 20 standalone app mirroring the wh40k-sim UI. Its first surface is a
**read-only board viewer** (`board.page.ts`): pick a game, see both seats' zones
with real card art, life/mana, and the play log (auto-refreshes every 2s). Play
itself still happens through conversation + the action API, not by dragging cards.

Rebuild the card reference (only when cards.xml changes):
```bash
python tools/ingest_cards.py          # rebuilds data/cards.db from the Cockatrice xml
```

Schema changes to play.db go through EF migrations:
```bash
dotnet ef migrations add <Name> --project Mtg.Api --startup-project Mtg.Api
# the API applies pending migrations on the next `dotnet run`
```

## Data model (play.db)

- `Deck` → `DeckVersion` (immutable snapshots, so tweaks are comparable) → `DeckCard` (qty, board=main|side)
- `Game` holds turn/phase/active/priority + result. Per-seat scalars on `GamePlayer`
  (life, mana pool JSON, counters JSON). Every card object is a `GameCard` row
  (zone, position, tapped, facedown, counters JSON, attachedTo, token flag).
- `GameLogEntry` — append-only, one row per action (seq, actor, type, payload, description).
  Replaying the log reproduces the game; this is the queryable record.
- `GameNote` — learnings / critique (kind = note|learning|critique|line|misplay),
  attachable to a game and/or a deck. The iterate-and-learn layer.

## API

### Cards (read-only reference)
```
GET  /api/cards?q=Brainstorm&maintype=Instant&limit=50
GET  /api/cards/{name}                 # card + legalities + printings
POST /api/cards/check  { format, names[] }   # informational: unknown names + format status. NEVER blocks.
```

### Card art (served in-place, not copied)
```
GET  /api/images/{name}[?set=MMQ]      # resolves a printing with art on disk; 404 if none
GET  /api/images/set/{set}/{name}      # direct: e.g. /api/images/set/10E/Brushland
```
Backed by the Cockatrice image cache (~1.8GB, 457 sets, ~12k jpgs) at
`data/pics/downloadedPics/<SET>/<Card Name>.jpg`. Path is configurable via
`CardImagesPath` (appsettings) / `MTG_IMAGES_PATH`. Not copied into the repo;
re-point the config if the cache moves.

### Decks
```
GET  /api/decks?format=legacy
GET  /api/decks/{id}?version=N         # latest if version omitted
POST /api/decks        { name, format, archetype?, notes?, cards[]?|text?, versionLabel? }
POST /api/decks/{id}/versions  { cards[]?|text?, label?, notes? }
```
`text` accepts a raw decklist (`4 Brainstorm` per line); a `Sideboard`/`SB:` line
flips subsequent lines to the side board.

### Games + the Action API
```
GET  /api/games?status=active
GET  /api/games/{id}                   # full state: game, players, zoneCounts, cards, recentLog
POST /api/games        { format, playerDeckVersionId?, opponentDeckVersionId?, onThePlay }
                                       # seats player=user, opponent=Claude; libraries seeded + shuffled from main board
POST /api/games/{id}/action  { type, actor, payload, description? }
```

**Actions (primitives, no legality checks):**
`move_card` (cardId, toZone, toSeat?, position?) · `set_tapped` · `set_facedown` ·
`set_counter` (key,value; 0 removes) · `attach` (attachedToId|null) · `set_annotation` ·
`create_token` (seat,name,zone) · `draw` (seat,count) · `mill` · `shuffle` ·
`mulligan` (London: hand→library, reshuffle, draw 7; bottoming is a follow-up `move_card`) ·
`untap_all` (seat) · `set_life` (seat, life|delta) · `set_player_counter` ·
`add_mana` (seat, mana{}) · `clear_mana` · `set_phase` (turn,phase,activeSeat,prioritySeat) ·
`pass_priority` (toggles) · `set_result` (result,reason → completes game).

Position convention: lower `Position` = top of library (draw takes the minimum);
zones append to the end by default. Moving off battlefield/stack auto-clears
tapped + attachment.

## How to run a game (your loop as the opponent + arbiter)

1. Create the deck(s) and a game; seat the user as `player`, yourself as `opponent`.
2. Manage the turn structure with `set_phase` / `pass_priority`; you are the
   timekeeper since the app won't advance phases.
3. The user describes intent in plain language ("I Brainstorm, then crack a fetch").
   You translate to the right primitive actions, **after** checking legality
   against the Comprehensive Rules. If something's illegal, say so instead of doing it.
4. On your turn, decide your line and play it through the same actions.
5. Record observations as `GameNote`s — misplays, key decision points, deck weaknesses.
   At game end, `set_result` and write a `critique`/`learning` note tied to the deck
   so the next game starts smarter.

## Conventions
- ASCII only in JSON bodies sent via bash/curl (shells mangle Unicode em-dashes/arrows).
- This is a fresh app — no compat shims / redirect aliases / dead code.
