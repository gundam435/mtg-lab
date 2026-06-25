using Microsoft.AspNetCore.Mvc;

namespace Mtg.Api.Controllers;

// Serves card art in-place from the Cockatrice image cache (1.8GB, not copied
// into the repo). Path is configurable; resolves a card name to a set folder
// via cards.db printings, then probes disk for "{root}/{set}/{name}.jpg".
[ApiController]
[Route("api/images")]
public class ImagesController : ControllerBase
{
    private readonly string _root;
    private readonly CardsService _cards;

    public ImagesController(IConfiguration config, CardsService cards)
    {
        _cards = cards;
        _root = config["CardImagesPath"]
            ?? Environment.GetEnvironmentVariable("MTG_IMAGES_PATH")
            ?? @"C:\Users\satis\OneDrive\Desktop\2022 PC Projects Items\Desktop Items\CockatricePortable\data\pics\downloadedPics";
    }

    // Direct path: /api/images/set/10E/Brushland
    [HttpGet("set/{set}/{name}")]
    public IActionResult BySet(string set, string name)
    {
        var file = Resolve(set, name);
        return file is null ? NotFound() : PhysicalFile(file, "image/jpeg");
    }

    // Convenience: /api/images/Brainstorm[?set=MMQ] - picks a printing that
    // actually has art on disk, preferring the requested set if given.
    [HttpGet("{name}")]
    public IActionResult ByName(string name, [FromQuery] string? set = null)
    {
        if (set != null && Resolve(set, name) is { } direct)
            return PhysicalFile(direct, "image/jpeg");

        foreach (var p in _cards.Printings(name))
        {
            if (p.SetCode is null) continue;
            if (Resolve(p.SetCode, name) is { } f)
                return PhysicalFile(f, "image/jpeg");
        }
        return NotFound(new { name, found = false });
    }

    // Safe join: strip any separators/traversal, confirm result stays under root.
    private string? Resolve(string set, string name)
    {
        var safeSet = Path.GetFileName(set.Trim());
        var safeName = Path.GetFileName(name.Trim());
        if (string.IsNullOrEmpty(safeSet) || string.IsNullOrEmpty(safeName)) return null;

        var rootFull = Path.GetFullPath(_root);
        var candidate = Path.GetFullPath(Path.Combine(rootFull, safeSet, safeName + ".jpg"));
        if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return null;
        return System.IO.File.Exists(candidate) ? candidate : null;
    }
}
