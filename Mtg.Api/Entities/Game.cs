namespace Mtg.Api.Entities;

// A single game of Magic. Turn/phase/priority are tracked here; per-player
// scalars (life, mana) live on GamePlayer, and every card object lives in
// GameCard. The app never enforces rules - it just records state and actions.
public class Game
{
    public int Id { get; set; }
    public string Format { get; set; } = "legacy";
    public string Status { get; set; } = "setup";    // setup | active | complete

    public int? PlayerDeckVersionId { get; set; }     // "player" seat = the user
    public int? OpponentDeckVersionId { get; set; }   // "opponent" seat = Claude

    public string? OnThePlay { get; set; }            // player | opponent
    public int Turn { get; set; } = 0;
    public string? Phase { get; set; }                // upkeep, draw, main1, combat, ...
    public string? ActiveSeat { get; set; }           // whose turn
    public string? PrioritySeat { get; set; }         // who holds priority

    public string? Result { get; set; }               // player | opponent | draw
    public string? ResultReason { get; set; }         // "conceded", "decked", "lethal combat"
    public string? Notes { get; set; }

    public List<GamePlayer> Players { get; } = new();
    public List<GameCard> Cards { get; } = new();
    public List<GameLogEntry> Log { get; } = new();

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
}
