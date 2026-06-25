using Mtg.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Mtg.Api.Controllers;

[ApiController]
[Route("api/games")]
public class GamesController : ControllerBase
{
    private readonly MtgDbContext _db;
    public GamesController(MtgDbContext db) => _db = db;

    public record CreateGame(string Format = "legacy", int? PlayerDeckVersionId = null,
        int? OpponentDeckVersionId = null, string OnThePlay = "player");

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status = null)
    {
        var q = _db.Games.AsNoTracking();
        if (status != null) q = q.Where(g => g.Status == status);
        return Ok(await q.OrderByDescending(g => g.StartedAt)
            .Select(g => new { g.Id, g.Format, g.Status, g.Turn, g.Phase, g.Result, g.StartedAt, g.EndedAt })
            .ToListAsync());
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id) => await StateResult(id);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateGame body)
    {
        var game = new Game
        {
            Format = body.Format, Status = "active",
            PlayerDeckVersionId = body.PlayerDeckVersionId,
            OpponentDeckVersionId = body.OpponentDeckVersionId,
            OnThePlay = body.OnThePlay, Turn = 0,
        };
        _db.Games.Add(game);
        await _db.SaveChangesAsync();

        _db.GamePlayers.Add(new GamePlayer { GameId = game.Id, Seat = "player", Life = 20 });
        _db.GamePlayers.Add(new GamePlayer { GameId = game.Id, Seat = "opponent", Life = 20 });

        await SeedLibraryAsync(game.Id, "player", body.PlayerDeckVersionId);
        await SeedLibraryAsync(game.Id, "opponent", body.OpponentDeckVersionId);

        await LogAsync(game.Id, "system", "create_game",
            JsonSerializer.Serialize(body), $"Game created ({body.Format}); {body.OnThePlay} on the play.");
        await _db.SaveChangesAsync();
        return await StateResult(game.Id);
    }

    // Build a seeded, shuffled library from a deck version's main board.
    private async Task SeedLibraryAsync(int gameId, string seat, int? deckVersionId)
    {
        if (deckVersionId is null) return;
        var cards = await _db.DeckCards.AsNoTracking()
            .Where(c => c.DeckVersionId == deckVersionId && c.Board == "main").ToListAsync();
        var rng = new Random();
        var instances = cards.SelectMany(c => Enumerable.Range(0, c.Quantity).Select(_ => c.CardName))
            .OrderBy(_ => rng.Next()).ToList();
        for (int i = 0; i < instances.Count; i++)
            _db.GameCards.Add(new GameCard
            {
                GameId = gameId, CardName = instances[i],
                OwnerSeat = seat, ControllerSeat = seat,
                Zone = "library", Position = i,
            });
    }

    // ---- The universal action endpoint. Applies a primitive mutation with NO
    // ---- legality checks, appends a log entry, and returns the new state.
    public record ActionRequest(string Type, string Actor = "system",
        JsonElement Payload = default, string? Description = null);

    [HttpPost("{id:int}/action")]
    public async Task<IActionResult> Act(int id, [FromBody] ActionRequest req)
    {
        var game = await _db.Games.FindAsync(id);
        if (game is null) return NotFound();
        var p = req.Payload;

        string desc = req.Description ?? req.Type;
        switch (req.Type)
        {
            case "move_card":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                var toZone = Str(p, "toZone") ?? c.Zone;
                c.Zone = toZone;
                if (Str(p, "toSeat") is { } seat) c.ControllerSeat = seat;
                c.Position = TryInt(p, "position") ?? await NextPosition(id, toZone);
                if (toZone is not ("battlefield" or "stack")) { c.Tapped = false; c.AttachedToId = null; }
                desc = req.Description ?? $"{c.CardName} -> {toZone}";
                break;
            }
            case "set_tapped":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                c.Tapped = p.GetProperty("tapped").GetBoolean();
                desc = req.Description ?? $"{c.CardName} {(c.Tapped ? "tapped" : "untapped")}";
                break;
            }
            case "set_facedown":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                c.FaceDown = p.GetProperty("faceDown").GetBoolean();
                break;
            }
            case "set_counter":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                var d = Dict(c.Counters);
                var key = p.GetProperty("key").GetString()!;
                var val = p.GetProperty("value").GetInt32();
                if (val == 0) d.Remove(key); else d[key] = val;
                c.Counters = JsonSerializer.Serialize(d);
                desc = req.Description ?? $"{c.CardName} {key}={val}";
                break;
            }
            case "attach":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                c.AttachedToId = TryInt(p, "attachedToId");
                break;
            }
            case "set_annotation":
            {
                var c = await Card(p.GetProperty("cardId").GetInt32());
                if (c is null) return BadRequest("unknown cardId");
                c.Annotation = Str(p, "annotation");
                break;
            }
            case "create_token":
            {
                var seat = p.GetProperty("seat").GetString()!;
                var card = new GameCard
                {
                    GameId = id, CardName = p.GetProperty("name").GetString()!,
                    OwnerSeat = seat, ControllerSeat = seat, IsToken = true,
                    Zone = Str(p, "zone") ?? "battlefield",
                    Annotation = Str(p, "annotation"),
                };
                card.Position = await NextPosition(id, card.Zone);
                _db.GameCards.Add(card);
                desc = req.Description ?? $"create token {card.CardName} ({seat})";
                break;
            }
            case "draw":
            {
                var seat = p.GetProperty("seat").GetString()!;
                var n = TryInt(p, "count") ?? 1;
                var top = await _db.GameCards
                    .Where(x => x.GameId == id && x.ControllerSeat == seat && x.Zone == "library")
                    .OrderBy(x => x.Position).Take(n).ToListAsync();
                var handBase = await NextPosition(id, "hand");
                for (int i = 0; i < top.Count; i++) { top[i].Zone = "hand"; top[i].Position = handBase + i; }
                desc = req.Description ?? $"{seat} draws {top.Count}";
                break;
            }
            case "mill":
            {
                var seat = p.GetProperty("seat").GetString()!;
                var n = TryInt(p, "count") ?? 1;
                var top = await _db.GameCards
                    .Where(x => x.GameId == id && x.ControllerSeat == seat && x.Zone == "library")
                    .OrderBy(x => x.Position).Take(n).ToListAsync();
                var gyBase = await NextPosition(id, "graveyard");
                for (int i = 0; i < top.Count; i++) { top[i].Zone = "graveyard"; top[i].Position = gyBase + i; }
                desc = req.Description ?? $"{seat} mills {top.Count}";
                break;
            }
            case "shuffle":
            {
                var seat = p.GetProperty("seat").GetString()!;
                await ShuffleLibrary(id, seat);
                desc = req.Description ?? $"{seat} shuffles library";
                break;
            }
            case "mulligan":
            {
                // London mulligan: hand back into library, reshuffle, draw 7.
                // Bottoming N is a follow-up move_card per the rules arbiter.
                var seat = p.GetProperty("seat").GetString()!;
                var hand = await _db.GameCards
                    .Where(x => x.GameId == id && x.ControllerSeat == seat && x.Zone == "hand").ToListAsync();
                foreach (var h in hand) h.Zone = "library";
                await _db.SaveChangesAsync();
                await ShuffleLibrary(id, seat);
                var top = await _db.GameCards
                    .Where(x => x.GameId == id && x.ControllerSeat == seat && x.Zone == "library")
                    .OrderBy(x => x.Position).Take(7).ToListAsync();
                for (int i = 0; i < top.Count; i++) { top[i].Zone = "hand"; top[i].Position = i; }
                desc = req.Description ?? $"{seat} mulligans (new 7)";
                break;
            }
            case "set_life":
            {
                var pl = await Player(id, p.GetProperty("seat").GetString()!);
                if (pl is null) return BadRequest("unknown seat");
                pl.Life = TryInt(p, "life") ?? pl.Life + (TryInt(p, "delta") ?? 0);
                desc = req.Description ?? $"{pl.Seat} life = {pl.Life}";
                break;
            }
            case "set_player_counter":
            {
                var pl = await Player(id, p.GetProperty("seat").GetString()!);
                if (pl is null) return BadRequest("unknown seat");
                var d = Dict(pl.Counters);
                var key = p.GetProperty("key").GetString()!;
                var val = p.GetProperty("value").GetInt32();
                if (val == 0) d.Remove(key); else d[key] = val;
                pl.Counters = JsonSerializer.Serialize(d);
                break;
            }
            case "add_mana":
            {
                var pl = await Player(id, p.GetProperty("seat").GetString()!);
                if (pl is null) return BadRequest("unknown seat");
                var pool = Dict(pl.ManaPool);
                foreach (var m in p.GetProperty("mana").EnumerateObject())
                    pool[m.Name] = pool.GetValueOrDefault(m.Name) + m.Value.GetInt32();
                pl.ManaPool = JsonSerializer.Serialize(pool);
                break;
            }
            case "clear_mana":
            {
                var pl = await Player(id, p.GetProperty("seat").GetString()!);
                if (pl is null) return BadRequest("unknown seat");
                pl.ManaPool = "{}";
                break;
            }
            case "untap_all":
            {
                var seat = p.GetProperty("seat").GetString()!;
                var perms = await _db.GameCards
                    .Where(x => x.GameId == id && x.ControllerSeat == seat && x.Zone == "battlefield" && x.Tapped)
                    .ToListAsync();
                foreach (var c in perms) c.Tapped = false;
                desc = req.Description ?? $"{seat} untaps {perms.Count}";
                break;
            }
            case "set_phase":
            {
                if (TryInt(p, "turn") is { } t) game.Turn = t;
                if (Str(p, "phase") is { } ph) game.Phase = ph;
                if (Str(p, "activeSeat") is { } a) game.ActiveSeat = a;
                if (Str(p, "prioritySeat") is { } pr) game.PrioritySeat = pr;
                desc = req.Description ?? $"T{game.Turn} {game.Phase} (active {game.ActiveSeat})";
                break;
            }
            case "pass_priority":
            {
                game.PrioritySeat = game.PrioritySeat == "player" ? "opponent" : "player";
                desc = req.Description ?? $"priority -> {game.PrioritySeat}";
                break;
            }
            case "set_result":
            {
                game.Result = Str(p, "result");
                game.ResultReason = Str(p, "reason");
                game.Status = "complete";
                game.EndedAt = DateTime.UtcNow;
                desc = req.Description ?? $"result: {game.Result} ({game.ResultReason})";
                break;
            }
            default:
                return BadRequest($"unknown action type: {req.Type}");
        }

        await LogAsync(id, req.Actor, req.Type, p.ValueKind == JsonValueKind.Undefined ? null : p.GetRawText(), desc);
        await _db.SaveChangesAsync();
        return await StateResult(id);
    }

    // ---- helpers ----
    private Task<GameCard?> Card(int cardId) => _db.GameCards.FirstOrDefaultAsync(c => c.Id == cardId);
    private Task<GamePlayer?> Player(int gameId, string seat) =>
        _db.GamePlayers.FirstOrDefaultAsync(x => x.GameId == gameId && x.Seat == seat);

    private async Task<int> NextPosition(int gameId, string zone) =>
        (await _db.GameCards.Where(x => x.GameId == gameId && x.Zone == zone).MaxAsync(x => (int?)x.Position) ?? -1) + 1;

    private async Task ShuffleLibrary(int gameId, string seat)
    {
        var lib = await _db.GameCards
            .Where(x => x.GameId == gameId && x.ControllerSeat == seat && x.Zone == "library").ToListAsync();
        var rng = new Random();
        var order = lib.OrderBy(_ => rng.Next()).ToList();
        for (int i = 0; i < order.Count; i++) order[i].Position = i;
    }

    private async Task LogAsync(int gameId, string actor, string type, string? payload, string? desc)
    {
        var seq = (await _db.GameLog.Where(l => l.GameId == gameId).MaxAsync(l => (int?)l.Seq) ?? 0) + 1;
        _db.GameLog.Add(new GameLogEntry
        {
            GameId = gameId, Seq = seq, Actor = actor,
            ActionType = type, PayloadJson = payload, Description = desc,
        });
    }

    private async Task<IActionResult> StateResult(int id)
    {
        var game = await _db.Games.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id);
        if (game is null) return NotFound();
        var players = await _db.GamePlayers.AsNoTracking().Where(x => x.GameId == id).ToListAsync();
        var cards = await _db.GameCards.AsNoTracking().Where(x => x.GameId == id)
            .OrderBy(x => x.ControllerSeat).ThenBy(x => x.Zone).ThenBy(x => x.Position).ToListAsync();
        var zoneCounts = cards.GroupBy(c => new { c.ControllerSeat, c.Zone })
            .ToDictionary(g => $"{g.Key.ControllerSeat}/{g.Key.Zone}", g => g.Count());
        var log = await _db.GameLog.AsNoTracking().Where(l => l.GameId == id)
            .OrderByDescending(l => l.Seq).Take(40).ToListAsync();
        return Ok(new { game, players, zoneCounts, cards, recentLog = log });
    }

    private static string? Str(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
    private static int? TryInt(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32() : null;
    private static Dictionary<string, int> Dict(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, int>>(json) ?? new();
}
