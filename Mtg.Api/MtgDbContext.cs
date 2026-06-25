using Mtg.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mtg.Api;

// Owns play.db (decks, games, live state, learnings). The card reference data
// lives in a separate, rebuildable cards.db and is read via CardsService - we
// never let EF manage it, so re-ingesting cards can't wipe play history.
public class MtgDbContext : DbContext
{
    public MtgDbContext(DbContextOptions<MtgDbContext> options) : base(options) { }

    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<DeckVersion> DeckVersions => Set<DeckVersion>();
    public DbSet<DeckCard> DeckCards => Set<DeckCard>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GamePlayer> GamePlayers => Set<GamePlayer>();
    public DbSet<GameCard> GameCards => Set<GameCard>();
    public DbSet<GameLogEntry> GameLog => Set<GameLogEntry>();
    public DbSet<GameNote> GameNotes => Set<GameNote>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Deck>(e =>
        {
            e.HasIndex(x => x.Format);
            e.HasIndex(x => x.Name);
        });

        b.Entity<DeckVersion>(e =>
        {
            e.HasIndex(x => new { x.DeckId, x.Version }).IsUnique();
            e.HasOne(x => x.Deck).WithMany(d => d.Versions)
                .HasForeignKey(x => x.DeckId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DeckCard>(e =>
        {
            e.HasIndex(x => x.DeckVersionId);
            e.HasIndex(x => x.CardName);
            e.HasOne(x => x.DeckVersion).WithMany(v => v.Cards)
                .HasForeignKey(x => x.DeckVersionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Game>(e =>
        {
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.Format);
        });

        b.Entity<GamePlayer>(e =>
        {
            e.HasIndex(x => new { x.GameId, x.Seat }).IsUnique();
            e.HasOne(x => x.Game).WithMany(g => g.Players)
                .HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<GameCard>(e =>
        {
            e.HasIndex(x => new { x.GameId, x.Zone });
            e.HasIndex(x => x.AttachedToId);
            e.HasOne(x => x.Game).WithMany(g => g.Cards)
                .HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<GameLogEntry>(e =>
        {
            e.HasIndex(x => new { x.GameId, x.Seq }).IsUnique();
            e.HasOne(x => x.Game).WithMany(g => g.Log)
                .HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<GameNote>(e =>
        {
            e.HasIndex(x => x.GameId);
            e.HasIndex(x => x.DeckId);
            e.HasIndex(x => x.Kind);
        });
    }
}

public class MtgDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<MtgDbContext>
{
    public MtgDbContext CreateDbContext(string[] args)
    {
        var dbPath = Environment.GetEnvironmentVariable("MTG_DB_PATH")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "data", "play.db");
        var options = new DbContextOptionsBuilder<MtgDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;
        return new MtgDbContext(options);
    }
}
