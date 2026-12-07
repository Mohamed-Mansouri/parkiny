using Microsoft.EntityFrameworkCore;

namespace Parkiny.Api.Modules.Core.Data;

/// <summary>
/// The only context that maps the <c>core</c> schema (research.md R7). Other modules use the core
/// services, never these tables.
/// </summary>
public sealed class CoreDbContext(DbContextOptions<CoreDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<User> Users => Set<User>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<AccountAction> AccountActions => Set<AccountAction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasKey(u => u.Id);
            e.Property(u => u.GoogleSubject).HasMaxLength(255).IsRequired();
            e.Property(u => u.Email).HasMaxLength(320).IsRequired();
            e.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            e.Property(u => u.Phone).HasMaxLength(16);
            e.Property(u => u.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(u => u.GoogleSubject).IsUnique();
            e.HasIndex(u => u.Email);
            e.HasIndex(u => u.DisplayName);
            e.HasMany(u => u.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserRole>(e =>
        {
            e.ToTable("UserRoles");
            e.HasKey(r => new { r.UserId, r.Role });
            e.Property(r => r.Role).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<AccountAction>(e =>
        {
            e.ToTable("AccountActions");
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).UseIdentityColumn();
            e.Property(a => a.Action).HasConversion<string>().HasMaxLength(20);
            e.Property(a => a.Detail).HasMaxLength(50).IsRequired();
            e.HasIndex(a => a.TargetUserId);
        });
    }
}
