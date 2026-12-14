using Microsoft.EntityFrameworkCore;

namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>
/// The only context that maps the <c>builder</c> schema (M1, research.md B1). Its own migrations and
/// migrations history table (<c>builder.__EFMigrationsHistory</c>). No foreign key into <c>core</c>:
/// <see cref="Parking.OwnerId"/> is a plain user id. Other modules use M1's services, never these tables.
/// </summary>
public sealed class ParkingBuilderDbContext(DbContextOptions<ParkingBuilderDbContext> options) : DbContext(options)
{
    public const string Schema = "builder";

    public DbSet<Parking> Parkings => Set<Parking>();

    public DbSet<OpeningPeriod> OpeningPeriods => Set<OpeningPeriod>();

    public DbSet<Level> Levels => Set<Level>();

    public DbSet<Zone> Zones => Set<Zone>();

    public DbSet<Space> Spaces => Set<Space>();

    public DbSet<Aisle> Aisles => Set<Aisle>();

    public DbSet<Entrance> Entrances => Set<Entrance>();

    /// <summary>003: one background image per level at most.</summary>
    public DbSet<LevelImage> LevelImages => Set<LevelImage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Parking>(e =>
        {
            e.ToTable("Parkings");
            e.HasKey(p => p.Id);
            e.Property(p => p.Name).HasMaxLength(100).IsRequired();
            e.Property(p => p.Address).HasMaxLength(200).IsRequired();
            e.Property(p => p.Latitude).HasPrecision(9, 6);
            e.Property(p => p.Longitude).HasPrecision(9, 6);
            e.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(p => new { p.OwnerId, p.Status });
            e.HasMany(p => p.OpeningPeriods).WithOne().HasForeignKey(o => o.ParkingId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Levels).WithOne().HasForeignKey(l => l.ParkingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OpeningPeriod>(e =>
        {
            e.ToTable("OpeningPeriods", t => t.HasCheckConstraint("CK_OpeningPeriods_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6"));
            e.HasKey(o => new { o.ParkingId, o.DayOfWeek });
        });

        modelBuilder.Entity<Level>(e =>
        {
            e.ToTable("Levels");
            e.HasKey(l => l.Id);
            e.Property(l => l.Name).HasMaxLength(30).IsRequired();
            // Unique among levels that aren't removed; the default SQL Server collation is case-insensitive.
            e.HasIndex(l => new { l.ParkingId, l.Name }).IsUnique().HasFilter("[RemovedAt] IS NULL");
            e.HasMany(l => l.Zones).WithOne().HasForeignKey(z => z.LevelId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(l => l.Spaces).WithOne().HasForeignKey(s => s.LevelId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(l => l.Aisles).WithOne().HasForeignKey(a => a.LevelId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(l => l.Entrances).WithOne().HasForeignKey(x => x.LevelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Zone>(e =>
        {
            e.ToTable("Zones");
            e.HasKey(z => z.Id);
            e.Property(z => z.Id).ValueGeneratedNever();
            e.Property(z => z.Letter).HasMaxLength(3).IsRequired();
        });

        modelBuilder.Entity<Space>(e =>
        {
            e.ToTable("Spaces");
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedNever();
            e.Property(s => s.Code).HasMaxLength(10).IsRequired();
            e.Property(s => s.Type).HasConversion<string>().HasMaxLength(20);
            // FR-009: a code is unique in the parking among spaces that aren't removed (B7, B9).
            e.HasIndex(s => new { s.ParkingId, s.Code }).IsUnique().HasFilter("[RemovedAt] IS NULL");
            // Deleting a parking reaches its spaces through its levels; this key only guards the column.
            e.HasOne<Parking>().WithMany().HasForeignKey(s => s.ParkingId).OnDelete(DeleteBehavior.NoAction);
            // SQL Server refuses a second cascade path from Level to Space (Level → Zone → Space), so the
            // database key is NO ACTION and the layout save sets ZoneId to null before it deletes a zone
            // (data-model.md "Relationships"). EF does the same for tracked spaces (ClientSetNull).
            e.HasOne<Zone>().WithMany().HasForeignKey(s => s.ZoneId).OnDelete(DeleteBehavior.ClientSetNull);
        });

        modelBuilder.Entity<Aisle>(e =>
        {
            e.ToTable("Aisles");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedNever();
            e.Property(a => a.Direction).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<Entrance>(e =>
        {
            e.ToTable("Entrances");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        });

        // 003 data-model.md LevelImage: one per level, removed with it.
        modelBuilder.Entity<LevelImage>(e =>
        {
            e.ToTable("LevelImages");
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedNever();
            e.Property(i => i.ContentType).HasMaxLength(20).IsRequired();
            e.Property(i => i.Bytes).HasColumnType("varbinary(max)").IsRequired();
            e.HasIndex(i => i.LevelId).IsUnique();
            e.HasOne<Level>().WithOne().HasForeignKey<LevelImage>(i => i.LevelId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
