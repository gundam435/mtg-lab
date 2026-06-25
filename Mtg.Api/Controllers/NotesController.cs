using Mtg.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mtg.Api.Controllers;

// The iterate-and-learn layer: learnings/critique that outlive a single game.
// Attach to a game (in-game observation) and/or a deck (cross-game lesson).
[ApiController]
[Route("api/notes")]
public class NotesController : ControllerBase
{
    private readonly MtgDbContext _db;
    public NotesController(MtgDbContext db) => _db = db;

    public record CreateNote(string Content, string Kind = "note", int? GameId = null, int? DeckId = null);

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? gameId = null, [FromQuery] int? deckId = null,
        [FromQuery] string? kind = null)
    {
        var q = _db.GameNotes.AsNoTracking();
        if (gameId != null) q = q.Where(n => n.GameId == gameId);
        if (deckId != null) q = q.Where(n => n.DeckId == deckId);
        if (kind != null) q = q.Where(n => n.Kind == kind);
        return Ok(await q.OrderByDescending(n => n.CreatedAt).ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<GameNote>> Create([FromBody] CreateNote body)
    {
        var note = new GameNote
        {
            Content = body.Content, Kind = body.Kind,
            GameId = body.GameId, DeckId = body.DeckId,
        };
        _db.GameNotes.Add(note);
        await _db.SaveChangesAsync();
        return note;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var n = await _db.GameNotes.FindAsync(id);
        if (n is null) return NotFound();
        _db.GameNotes.Remove(n);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
