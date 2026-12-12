using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Domain;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<SpendingLimit> SpendingLimits => Set<SpendingLimit>();
    public DbSet<LedgerOperation> LedgerOperations => Set<LedgerOperation>();
    public DbSet<CachedRate> CachedRates => Set<CachedRate>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<RequestLog> RequestLogs => Set<RequestLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Wallet>(entity =>
        {
            entity.Property(wallet => wallet.Name).HasMaxLength(100).IsRequired();
            entity.Property(wallet => wallet.CurrencyCode).HasMaxLength(3).IsRequired();
            entity.Property(wallet => wallet.Balance).HasPrecision(18, 4);
        });

        modelBuilder.Entity<SpendingLimit>(entity =>
        {
            entity.Property(limit => limit.MonthlyLimit).HasPrecision(18, 4);
            entity.HasOne(limit => limit.Wallet)
                .WithMany(wallet => wallet.SpendingLimits)
                .HasForeignKey(limit => limit.WalletId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LedgerOperation>(entity =>
        {
            entity.Property(operation => operation.Amount).HasPrecision(18, 4);
            entity.Property(operation => operation.CurrencyCode).HasMaxLength(3).IsRequired();
            entity.Property(operation => operation.OperationType).HasMaxLength(30).IsRequired();
            entity.HasIndex(operation => operation.IdempotencyKey)
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL");
            entity.HasOne(operation => operation.Wallet)
                .WithMany(wallet => wallet.Operations)
                .HasForeignKey(operation => operation.WalletId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CachedRate>(entity =>
        {
            entity.HasKey(rate => rate.CurrencyCode);
            entity.Property(rate => rate.CurrencyCode).HasMaxLength(3);
            entity.Property(rate => rate.RateToUah).HasPrecision(18, 6);
            entity.Property(rate => rate.Source).HasMaxLength(30).IsRequired();
        });

        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.Property(apiKey => apiKey.Key).HasMaxLength(200).IsRequired();
            entity.Property(apiKey => apiKey.ClientName).HasMaxLength(100).IsRequired();
            entity.HasIndex(apiKey => apiKey.Key).IsUnique();
        });

        modelBuilder.Entity<RequestLog>(entity =>
        {
            entity.Property(log => log.ClientName).HasMaxLength(100);
            entity.Property(log => log.Method).HasMaxLength(10).IsRequired();
            entity.Property(log => log.Path).HasMaxLength(500).IsRequired();
            entity.HasOne(log => log.ApiKey)
                .WithMany(apiKey => apiKey.RequestLogs)
                .HasForeignKey(log => log.ApiKeyId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
