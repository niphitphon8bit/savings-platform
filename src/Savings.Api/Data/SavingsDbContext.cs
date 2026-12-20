using Microsoft.EntityFrameworkCore;
using Savings.Domain;

namespace Savings.Api.Data;

/// <summary>
/// One DbContext per HTTP request (scoped). It is the unit of work: everything added or changed
/// before one SaveChangesAsync call is written in one database transaction.
/// </summary>
public sealed class SavingsDbContext(DbContextOptions<SavingsDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Fund> Funds => Set<Fund>();
    public DbSet<Deposit> Deposits => Set<Deposit>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Fund>(fund =>
        {
            fund.HasKey(f => f.Code);
            fund.Property(f => f.Code).HasMaxLength(10);
            fund.Property(f => f.Name).HasMaxLength(100);
            fund.Property(f => f.UnitPrice).HasPrecision(18, 4);
            fund.HasData(
                new Fund { Code = "WORLD", Name = "World Index Fund", UnitPrice = 125.40m },
                new Fund { Code = "BONDS", Name = "Euro Government Bond Fund", UnitPrice = 98.75m },
                new Fund { Code = "GREEN", Name = "Sustainable Equity Fund", UnitPrice = 54.20m });
        });

        model.Entity<Account>(account =>
        {
            account.HasKey(a => a.Id);
            account.Property(a => a.OwnerName).HasMaxLength(Account.MaxOwnerNameLength);
            account.Property(a => a.Cash).HasPrecision(18, 2);
            account.Property(a => a.Version).IsConcurrencyToken();
            account.HasMany(a => a.Holdings).WithOne().HasForeignKey(h => h.AccountId);
            account.Navigation(a => a.Holdings).HasField("_holdings");
        });

        model.Entity<Holding>(holding =>
        {
            holding.HasKey(h => new { h.AccountId, h.FundCode });
            holding.Property(h => h.Units).HasPrecision(18, 4);
            holding.HasOne<Fund>().WithMany().HasForeignKey(h => h.FundCode);
        });

        model.Entity<Deposit>(deposit =>
        {
            ConfigureLedgerEntry(deposit);
            deposit.Property(d => d.Amount).HasPrecision(18, 2);
        });

        model.Entity<Order>(order =>
        {
            ConfigureLedgerEntry(order);
            order.Property(o => o.Side).HasConversion<string>().HasMaxLength(4);
            order.Property(o => o.Units).HasPrecision(18, 4);
            order.Property(o => o.UnitPrice).HasPrecision(18, 4);
            order.Property(o => o.CashAmount).HasPrecision(18, 2);
            order.HasOne<Fund>().WithMany().HasForeignKey(o => o.FundCode);
        });
    }

    private static void ConfigureLedgerEntry<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entry)
        where T : LedgerEntry
    {
        entry.HasKey(e => e.Id);
        entry.Property(e => e.IdempotencyKey).HasMaxLength(100);
        entry.Property(e => e.RequestFingerprint).HasMaxLength(200);
        entry.HasOne<Account>().WithMany().HasForeignKey(e => e.AccountId);

        // The database, not the code, guarantees one row per key: two requests racing
        // with the same key can both pass a "does it exist?" check, but only one INSERT succeeds.
        entry.HasIndex(e => new { e.AccountId, e.IdempotencyKey }).IsUnique();
        entry.HasIndex(e => new { e.AccountId, e.CreatedAtUtc });
    }
}
