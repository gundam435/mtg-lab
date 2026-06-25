using Microsoft.AspNetCore.Mvc;

namespace Mtg.Api.Controllers;

[ApiController]
[Route("api/cards")]
public class CardsController : ControllerBase
{
    private readonly CardsService _cards;
    public CardsController(CardsService cards) => _cards = cards;

    [HttpGet]
    public IActionResult Search([FromQuery] string? q, [FromQuery] string? maintype, [FromQuery] int limit = 50)
        => Ok(_cards.Search(q, maintype, Math.Clamp(limit, 1, 200)));

    [HttpGet("{name}")]
    public IActionResult Get(string name)
    {
        var card = _cards.Get(name);
        if (card is null) return NotFound(new { name, known = false });
        return Ok(new
        {
            card,
            legalities = _cards.Legalities(name),
            printings = _cards.Printings(name),
        });
    }

    public record DeckCheckRequest(string Format, List<string> Names);

    // Informational deck check - reports unknown names + format status. Never blocks.
    [HttpPost("check")]
    public IActionResult Check([FromBody] DeckCheckRequest body)
        => Ok(_cards.CheckDeck(body.Format, body.Names ?? new()));
}
