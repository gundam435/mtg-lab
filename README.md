# MTG Lab

Playtest Magic decks against Claude as a thinking opponent — Legacy, Vintage,
Old School, Premodern — with full game history persisted for long-term iteration.

It's a **manual virtual tabletop**: the app holds state and records actions but
enforces no rules. Claude is the rules authority and the opponent. See
[CLAUDE.md](CLAUDE.md) for the full design and API.

## Quick start

```bash
# 1. (one time) build the card reference DB from the Cockatrice xml
python tools/ingest_cards.py            # -> data/cards.db

# 2. run the API (auto-applies migrations -> data/play.db)
dotnet run --project Mtg.Api            # http://localhost:5063
```

## Layout

```
Mtg.Api/         ASP.NET Core + EF Core SQLite API
  Entities/      Deck, DeckVersion, DeckCard, Game, GamePlayer, GameCard, GameLogEntry, GameNote
  Controllers/   Cards (read-only), Decks, Games (+ action API), Notes
  CardsService   read-only access to cards.db
tools/           ingest_cards.py — Cockatrice cards.xml -> cards.db
rules/           comprehensive_rules.txt — the rules authority Claude reads
data/            cards.db (rebuildable reference) + play.db (EF-managed play data)
```
