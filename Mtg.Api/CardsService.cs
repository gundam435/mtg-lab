using Microsoft.Data.Sqlite;

namespace Mtg.Api;

// Read-only access to the rebuildable card reference DB (cards.db). Opened in
// ReadOnly mode so nothing here can ever mutate the reference data. This is the
// only place that touches cards.db; play data lives in MtgDbContext (play.db).
public class CardsService
{
    private readonly string _connStr;

    public CardsService(IConfiguration config)
    {
        var path = config["CardsDbPath"]
            ?? Environment.GetEnvironmentVariable("MTG_CARDS_DB_PATH")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "data", "cards.db");
        _connStr = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connStr);
        c.Open();
        return c;
    }

    public record CardRow(string Name, string? Type, string? MainType, string? ManaCost,
        double? Cmc, string? Colors, string? Pt, string? Loyalty, string? Text);

    public record LegalityRow(string Format, string Status);
    public record PrintingRow(string? SetCode, string? Num, string? Rarity);

    public IEnumerable<CardRow> Search(string? q, string? maintype, int limit = 50)
    {
        using var con = Open();
        var cmd = con.CreateCommand();
        var where = new List<string> { "side = 'front'" };
        if (!string.IsNullOrWhiteSpace(q))
        {
            where.Add("name LIKE $q");
            cmd.Parameters.AddWithValue("$q", "%" + q + "%");
        }
        if (!string.IsNullOrWhiteSpace(maintype))
        {
            where.Add("maintype = $mt");
            cmd.Parameters.AddWithValue("$mt", maintype);
        }
        cmd.CommandText = $@"SELECT name, type, maintype, manacost, cmc, colors, pt, loyalty, text
            FROM cards WHERE {string.Join(" AND ", where)} ORDER BY name LIMIT $lim";
        cmd.Parameters.AddWithValue("$lim", limit);
        return ReadCards(cmd);
    }

    public CardRow? Get(string name)
    {
        using var con = Open();
        var cmd = con.CreateCommand();
        cmd.CommandText = @"SELECT name, type, maintype, manacost, cmc, colors, pt, loyalty, text
            FROM cards WHERE name = $n AND side = 'front' LIMIT 1";
        cmd.Parameters.AddWithValue("$n", name);
        return ReadCards(cmd).FirstOrDefault();
    }

    public IEnumerable<LegalityRow> Legalities(string name)
    {
        using var con = Open();
        var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT format, status FROM legalities WHERE card_name = $n ORDER BY format";
        cmd.Parameters.AddWithValue("$n", name);
        using var r = cmd.ExecuteReader();
        var list = new List<LegalityRow>();
        while (r.Read()) list.Add(new LegalityRow(r.GetString(0), r.GetString(1)));
        return list;
    }

    public IEnumerable<PrintingRow> Printings(string name)
    {
        using var con = Open();
        var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT set_code, num, rarity FROM printings WHERE card_name = $n";
        cmd.Parameters.AddWithValue("$n", name);
        using var r = cmd.ExecuteReader();
        var list = new List<PrintingRow>();
        while (r.Read())
            list.Add(new PrintingRow(r.IsDBNull(0) ? null : r.GetString(0),
                r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)));
        return list;
    }

    // Informational only - the VTT never blocks an illegal deck, but this lets
    // deckbuilding surface unknown names and format-illegal cards.
    public record DeckCheckRow(string Name, bool Known, string? Status);

    public List<DeckCheckRow> CheckDeck(string format, IEnumerable<string> names)
    {
        using var con = Open();
        var result = new List<DeckCheckRow>();
        foreach (var name in names.Distinct())
        {
            var cmd = con.CreateCommand();
            cmd.CommandText = @"SELECT
                    (SELECT 1 FROM cards WHERE name = $n AND side = 'front' LIMIT 1),
                    (SELECT status FROM legalities WHERE card_name = $n AND format = $f LIMIT 1)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$f", format);
            using var r = cmd.ExecuteReader();
            r.Read();
            var known = !r.IsDBNull(0);
            var status = r.IsDBNull(1) ? null : r.GetString(1);
            result.Add(new DeckCheckRow(name, known, status));
        }
        return result;
    }

    private static IEnumerable<CardRow> ReadCards(SqliteCommand cmd)
    {
        using var r = cmd.ExecuteReader();
        var list = new List<CardRow>();
        while (r.Read())
        {
            list.Add(new CardRow(
                r.GetString(0),
                r.IsDBNull(1) ? null : r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetDouble(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8)));
        }
        return list;
    }
}
