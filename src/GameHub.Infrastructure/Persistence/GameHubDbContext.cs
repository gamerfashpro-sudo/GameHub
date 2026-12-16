using GameHub.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameHub.Infrastructure.Persistence;

public sealed class GameHubDbContext(DbContextOptions<GameHubDbContext> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameCollection> Collections => Set<GameCollection>();
    public DbSet<CollectionGame> CollectionGames => Set<CollectionGame>();
    public DbSet<PlaySession> PlaySessions => Set<PlaySession>();
    public DbSet<Platform> Platforms => Set<Platform>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Game>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.PlatformId, x.PlatformGameId }).IsUnique();
            entity.HasIndex(x => x.Title);
            entity.Property(x => x.Title).HasMaxLength(300).IsRequired();
            entity.Property(x => x.PlatformId).HasMaxLength(40).IsRequired();
            entity.Property(x => x.PlatformGameId).HasMaxLength(120);
        });

        modelBuilder.Entity<GameCollection>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Name).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<CollectionGame>(entity =>
        {
            entity.HasKey(x => new { x.CollectionId, x.GameId });
            entity.HasOne<GameCollection>().WithMany().HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Game>().WithMany().HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlaySession>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.GameId, x.StartedAtUtc });
            entity.HasIndex(x => x.ProcessId);
            entity.HasOne<Game>().WithMany().HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Platform>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });
    }
}
