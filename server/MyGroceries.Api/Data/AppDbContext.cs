using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Settings.Domain;
using MyGroceries.Features.Stores.Domain;
using MyGroceries.Features.Trips.Domain;

namespace MyGroceries.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<AccountSettings> AccountSettings => Set<AccountSettings>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Chain> Chains => Set<Chain>();
    public DbSet<Sighting> Sightings => Set<Sighting>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptDailyCount> ReceiptDailyCounts => Set<ReceiptDailyCount>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<ReceiptName> ReceiptNames => Set<ReceiptName>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AccountSettings>(e =>
        {
            // One settings row per account.
            e.HasKey(x => x.AccountId);
            e.Property(x => x.CurrencySymbol).HasMaxLength(Features.Settings.Domain.AccountSettings.CurrencySymbolMaxLength);
            e.Property(x => x.DisplayUnits).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.MyBudgetAddress).HasMaxLength(Features.Settings.Domain.AccountSettings.MyBudgetAddressMaxLength);
            e.Property(x => x.MyBudgetCategory).HasMaxLength(Features.Settings.Domain.AccountSettings.MyBudgetCategoryMaxLength);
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
            e.Property(x => x.SoldAs).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Barcode).HasMaxLength(Item.BarcodeMaxLength);
            // A barcode names one Item per account (SQLite treats each NULL as distinct, so Items may have none).
            e.HasIndex(x => new { x.AccountId, x.Barcode }).IsUnique();
            // An Item goes with its Product.
            e.HasOne(x => x.Product).WithMany(p => p.Items).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Chain>(e =>
        {
            // NOCASE: two names differing only in case are the same Chain.
            e.Property(x => x.Name).HasMaxLength(Chain.NameMaxLength).UseCollation("NOCASE");
            e.HasIndex(x => new { x.AccountId, x.Name }).IsUnique();
        });

        builder.Entity<Store>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Store.NameMaxLength);
            // Removing a Chain detaches its Stores; they stay.
            e.HasOne<Chain>().WithMany().HasForeignKey(x => x.ChainId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Sighting>(e =>
        {
            // The client makes the id, so it is only unique within an account: another account's id never clashes.
            e.HasKey(x => new { x.AccountId, x.Id });
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PriceBasis.Package);
            e.Property(x => x.ConditionKind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ConditionText).HasMaxLength(Sighting.ConditionTextMaxLength);
            // An Item or Store with Sightings cannot be deleted (the services refuse first).
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.ItemId);
            e.HasIndex(x => x.StoreId);
            e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<Receipt>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.PhotoType).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Problem).HasMaxLength(500);
            // Removing a Store only drops the proposal.
            e.HasOne<Store>().WithMany().HasForeignKey(x => x.ProposedStoreId).OnDelete(DeleteBehavior.SetNull);
            // The worker re-queues the Queued receipts at startup.
            e.HasIndex(x => x.Status);
        });

        builder.Entity<ReceiptDailyCount>(e => e.HasKey(x => new { x.AccountId, x.Day }));

        builder.Entity<Trip>(e =>
        {
            // A Store with Trips cannot be removed (the service refuses first).
            e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.NoAction);
            // One Trip per receipt; a confirmed receipt cannot be deleted.
            e.HasOne<Receipt>().WithOne().HasForeignKey<Trip>(x => x.ReceiptId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.AccountId, x.Date });
        });

        builder.Entity<ReceiptName>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(ReceiptName.TextMaxLength);
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PriceBasis.Package);
            // Removing a Chain, a Store or an Item removes its Receipt names (they never block the removal).
            e.HasOne<Chain>().WithMany().HasForeignKey(x => x.ChainId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
            // One Item per line text, per Chain and per Store that has no Chain.
            e.HasIndex(x => new { x.ChainId, x.Text }).IsUnique().HasFilter("\"ChainId\" IS NOT NULL");
            e.HasIndex(x => new { x.StoreId, x.Text }).IsUnique().HasFilter("\"StoreId\" IS NOT NULL");
            e.HasIndex(x => x.ItemId);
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
