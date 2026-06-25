namespace Mtg.Api.Entities;

// A single card object in a game. One row per physical card (and per token).
// Zone + Position give ordering within a zone (library order, stack order).
// AttachedToId is a self-reference for auras/equipment/anything stuck to it.
public class GameCard
{
    public int Id { get; set; }
    public int GameId { get; set; }
    public Game? Game { get; set; }

    public string CardName { get; set; } = null!;     // joins to cards.db; tokens use a descriptive name
    public string OwnerSeat { get; set; } = null!;     // player | opponent
    public string ControllerSeat { get; set; } = null!;

    public string Zone { get; set; } = "library";      // library | hand | battlefield | graveyard | exile | stack | command
    public int Position { get; set; } = 0;             // order within zone (0 = top of library / bottom of stack)

    public bool Tapped { get; set; }
    public bool FaceDown { get; set; }
    public bool IsToken { get; set; }

    public string Counters { get; set; } = "{}";       // JSON e.g. {"+1/+1":2,"loyalty":4}
    public int? AttachedToId { get; set; }             // this card is attached to GameCard.Id
    public string? Annotation { get; set; }            // free text: chosen modes, "copy of X", etc.

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
