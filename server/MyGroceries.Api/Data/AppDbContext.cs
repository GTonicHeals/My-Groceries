using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Settings.Domain;

namespace MyGroceries.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<AccountSettings> AccountSettings => Set<AccountSettings>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Item> Items => Set<Item>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AccountSettings>(e =>
        {
            // One settings row per account.
            e.HasKey(x => x.AccountId);
            e.Property(x => x.CurrencySymbol).HasMaxLength(Features.Settings.Domain.AccountSettings.CurrencySymbolMaxLength);
            e.Property(x => x.DisplayUnits).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Product.NameMaxLength);
            e.Property(x => x.Measure).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<Item>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Item.NameMaxLength);
            e.Property(x => x.Brand).HasMaxLength(Item.BrandMaxLength);
            // An Item goes with its Product.
            e.HasOne(x => x.Product).WithMany(p => p.Items).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        ApplyAccountOwnership(builder);
    }

    /// <summary>Every <see cref="IAccountOwned"/> entity gets a required foreign key to its account, deleted with it.</summary>
    private static void ApplyAccountOwnership(ModelBuilder builder)
    {
        foreach (var entity in builder.Model.GetEntityTypes()
                     .Where(t => typeof(IAccountOwned).IsAssignableFrom(t.ClrType)).ToList())
        {
            builder.Entity(entity.ClrType)
                .HasOne(typeof(AppUser))
                .WithMany()
                .HasForeignKey(nameof(IAccountOwned.AccountId))
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
