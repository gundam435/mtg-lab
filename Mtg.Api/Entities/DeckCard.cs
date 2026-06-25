namespace Mtg.Api.Entities;

// One line of a deck list. CardName is the join key into the read-only cards.db
// reference; we deliberately do not FK across databases.
public class DeckCard
{
    public int Id { get; set; }
    public int DeckVersionId { get; set; }
    public DeckVersion? DeckVersion { get; set; }

    public string CardName { get; set; } = null!;
    public int Quantity { get; set; } = 1;
    public string Board { get; set; } = "main";      // main | side
}
