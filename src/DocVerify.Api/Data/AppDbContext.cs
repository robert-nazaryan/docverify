using DocVerify.Api.Documents;
using Microsoft.EntityFrameworkCore;

namespace DocVerify.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentPage> DocumentPages => Set<DocumentPage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.Property(d => d.FileName).HasMaxLength(255);
            e.Property(d => d.ContentType).HasMaxLength(100);
            // store as text, easier to read in the db than ints
            e.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(d => d.Status);
            e.Property(d => d.ExtractionJson).HasColumnType("jsonb");
            // default so the migration works on a table that already has rows
            e.Property(d => d.ReviewReasons).HasDefaultValueSql("'{}'");
            e.HasMany(d => d.Pages).WithOne().HasForeignKey(p => p.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentPage>(e =>
        {
            e.ToTable("document_pages");
            e.Property(p => p.Source).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(p => new { p.DocumentId, p.PageNumber }).IsUnique();
        });
    }
}
