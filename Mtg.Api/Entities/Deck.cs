namespace Mtg.Api.Entities;

// A deck the user is iterating on. The actual card list lives in DeckVersions,
// so the history of changes survives for long-term learning.
public class Deck
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Format { get; set; } = "legacy";   // legacy | vintage | oldschool | premodern | ...
    public string? Archetype { get; set; }            // freeform: "Reanimator", "UR Delver", "The Deck"
    public string? Notes { get; set; }

    public List<DeckVersion> Versions { get; } = new();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
