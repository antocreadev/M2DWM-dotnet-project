using Microsoft.EntityFrameworkCore;
using projet_net.Models;

namespace projet_net.Data;

public class AppDbContext : DbContext
{
  public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

  public DbSet<User> Users => Set<User>();
  public DbSet<Document> Documents => Set<Document>();
  public DbSet<DocumentSimilarity> DocumentSimilarities => Set<DocumentSimilarity>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    base.OnModelCreating(modelBuilder);

    // User configuration
    modelBuilder.Entity<User>(entity =>
    {
      entity.HasKey(u => u.Id);
      entity.HasIndex(u => u.Email).IsUnique();
      entity.Property(u => u.Email).IsRequired().HasMaxLength(256);
      entity.Property(u => u.PasswordHash).IsRequired();
      entity.Property(u => u.Name).IsRequired().HasMaxLength(100);
    });

    // Document configuration
    modelBuilder.Entity<Document>(entity =>
    {
      entity.HasKey(d => d.Id);
      entity.Property(d => d.FileName).IsRequired().HasMaxLength(500);
      entity.Property(d => d.OriginalFileName).IsRequired().HasMaxLength(500);
      entity.Property(d => d.ContentType).IsRequired().HasMaxLength(100);

      entity.HasOne(d => d.User)
                .WithMany(u => u.Documents)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade);
    });

    // DocumentSimilarity configuration (graphe de similarité)
    modelBuilder.Entity<DocumentSimilarity>(entity =>
    {
      entity.HasKey(ds => ds.Id);

      // Index unique pour éviter les doublons (source, target)
      entity.HasIndex(ds => new { ds.SourceDocumentId, ds.TargetDocumentId }).IsUnique();

      entity.HasOne(ds => ds.SourceDocument)
                .WithMany(d => d.SimilaritiesAsSource)
                .HasForeignKey(ds => ds.SourceDocumentId)
                .OnDelete(DeleteBehavior.Cascade);

      entity.HasOne(ds => ds.TargetDocument)
                .WithMany(d => d.SimilaritiesAsTarget)
                .HasForeignKey(ds => ds.TargetDocumentId)
                .OnDelete(DeleteBehavior.Restrict); // Éviter les cascades multiples
    });
  }
}
