namespace Mtg.Api.Entities;

// Per-seat scalar state. Mana pool and misc counters (poison, energy, etc.) are
// JSON so we don't need a column per exotic resource.
public class GamePlayer
{
    public int Id { get; set; }
    public int GameId { get; set; }
    public Game? Game { get; set; }

    public string Seat { get; set; } = null!;         // player | opponent
    public int Life { get; set; } = 20;

    public string ManaPool { get; set; } = "{}";      // JSON e.g. {"W":1,"U":2,"C":1}
    public string Counters { get; set; } = "{}";      // JSON e.g. {"poison":3,"energy":5}
}
