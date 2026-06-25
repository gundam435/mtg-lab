using Mtg.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Mtg.Api.Controllers;

[ApiController]
[Route("api/decks")]
public partial class DecksController : ControllerBase
{
    private readonly MtgDbContext _db;
    public DecksController(MtgDbContext db) => _db = db;

    public record CardLine(string CardName, int Quantity = 1, string Board = "main");

    // Either pass structured `cards`, or a raw `text` decklist ("4 Brainstorm").
    // A "Sideboard"/"SB:" marker (or a blank-line break) flips lines to side.
    public record CreateDeck(string Name, string Format = "legacy", string? Archetype = null,
        string? Notes = null, List<CardLine>? Cards = null, string? Text = null, string? VersionLabel = null);

    public record CreateVersion(List<CardLine>? Cards = null, string? Text = null, string? Label = null, string? Notes = null);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? format = null)
    {
        var q = _db.Decks.AsNoTracking();
        if (format != null) q = q.Where(d => d.Format == format);
        var decks = await q.OrderByDescending(d => d.UpdatedAt)
            .Select(d => new
            {
                d.Id, d.Name, d.Format, d.Archetype, d.Notes, d.CreatedAt, d.UpdatedAt,
                Versions = d.Versions.Count,
                LatestVersion = d.Versions.Max(v => (int?)v.Version),
            }).ToListAsync();
        return Ok(decks);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, [FromQuery] int? version = null)
    {
        var deck = await _db.Decks.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (deck is null) return NotFound();

        var vQuery = _db.DeckVersions.AsNoTracking().Where(v => v.DeckId == id);
        var ver = version is null
            ? await vQuery.OrderByDescending(v => v.Version).FirstOrDefaultAsync()
            : await vQuery.FirstOrDefaultAsync(v => v.Version == version);

        List<DeckCard> cards = ver is null
            ? new()
            : await _db.DeckCards.AsNoTracking().Where(c => c.DeckVersionId == ver.Id)
                .OrderBy(c => c.Board).ThenBy(c => c.CardName).ToListAsync();

        return Ok(new { deck, version = ver, cards });
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDeck body)
    {
        var deck = new Deck
        {
            Name = body.Name, Format = body.Format,
            Archetype = body.Archetype, Notes = body.Notes,
        };
        _db.Decks.Add(deck);
        await _db.SaveChangesAsync();

        var ver = await AddVersionAsync(deck.Id, body.Cards, body.Text, body.VersionLabel, null);
        return Ok(new { deck, version = ver });
    }

    [HttpPost("{id:int}/versions")]
    public async Task<IActionResult> AddVersion(int id, [FromBody] CreateVersion body)
    {
        if (!await _db.Decks.AnyAsync(d => d.Id == id)) return NotFound();
        var ver = await AddVersionAsync(id, body.Cards, body.Text, body.Label, body.Notes);
        var cards = await _db.DeckCards.AsNoTracking().Where(c => c.DeckVersionId == ver.Id).ToListAsync();
        return Ok(new { version = ver, cards });
    }

    private async Task<DeckVersion> AddVersionAsync(int deckId, List<CardLine>? cards, string? text, string? label, string? notes)
    {
        var next = (await _db.DeckVersions.Where(v => v.DeckId == deckId).MaxAsync(v => (int?)v.Version) ?? 0) + 1;
        var ver = new DeckVersion { DeckId = deckId, Version = next, Label = label, Notes = notes };
        _db.DeckVersions.Add(ver);
        await _db.SaveChangesAsync();

        var lines = cards ?? ParseDecklist(text);
        foreach (var l in lines)
            _db.DeckCards.Add(new DeckCard
            {
                DeckVersionId = ver.Id, CardName = l.CardName,
                Quantity = l.Quantity, Board = l.Board,
            });

        var deck = await _db.Decks.FindAsync(deckId);
        if (deck != null) deck.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ver;
    }

    [GeneratedRegex(@"^\s*(\d+)\s*[xX]?\s+(.+?)\s*$")]
    private static partial Regex LineRx();

    private static List<CardLine> ParseDecklist(string? text)
    {
        var result = new List<CardLine>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        var board = "main";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (Regex.IsMatch(line, @"^(sideboard|sb)\b", RegexOptions.IgnoreCase)
                || line.Equals("//Sideboard", StringComparison.OrdinalIgnoreCase))
            {
                board = "side";
                continue;
            }
            var m = LineRx().Match(line);
            if (m.Success)
                result.Add(new CardLine(m.Groups[2].Value.Trim(), int.Parse(m.Groups[1].Value), board));
            else
                result.Add(new CardLine(line, 1, board));
        }
        return result;
    }
}
