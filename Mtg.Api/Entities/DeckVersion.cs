namespace Mtg.Api.Entities;

// An immutable snapshot of a deck list. New tweaks create a new version so we
// can compare win rates across iterations.
public class DeckVersion
{
    public int Id { get; set; }
    public int DeckId { get; set; }
    public Deck? Deck { get; set; }

    public int Version { get; set; }                 // 1, 2, 3... per deck
    public string? Label { get; set; }               // "added 2nd Force", "post-sideboard tuning"
    public string? Notes { get; set; }

    public List<DeckCard> Cards { get; } = new();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
