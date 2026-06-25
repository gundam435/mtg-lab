namespace Mtg.Api.Entities;

// Learnings and critique. Attaches to a game (in-game observation) and/or a deck
// (cross-game lesson). This is the iterate-and-learn layer that outlives any
// single game.
public class GameNote
{
    public int Id { get; set; }
    public int? GameId { get; set; }
    public int? DeckId { get; set; }

    public string Kind { get; set; } = "note";        // note | learning | critique | line | misplay
    public string Content { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
