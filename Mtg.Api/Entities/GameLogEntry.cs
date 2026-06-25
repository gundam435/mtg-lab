namespace Mtg.Api.Entities;

// Append-only history of everything that happened. Replaying the log reproduces
// the game; this is the queryable record for long-term analysis.
public class GameLogEntry
{
    public int Id { get; set; }
    public int GameId { get; set; }
    public Game? Game { get; set; }

    public int Seq { get; set; }                       // monotonic per game
    public string Actor { get; set; } = "system";      // player | opponent | system
    public string ActionType { get; set; } = null!;    // move_card, set_tapped, draw, pass_priority, ...
    public string? PayloadJson { get; set; }           // the raw action args
    public string? Description { get; set; }           // human-readable line for the play log

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
