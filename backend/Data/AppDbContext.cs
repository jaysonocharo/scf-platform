using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Models;

namespace ScfPlatform.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<LedgerAccount> LedgerAccounts => Set<LedgerAccount>();
    public DbSet<CorporateBuyer> CorporateBuyers => Set<CorporateBuyer>();
    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasIndex(u => u.KraPin).IsUnique();
        });

        modelBuilder.Entity<LedgerAccount>(entity =>
        {
            entity.HasOne(a => a.User)
                  .WithMany(u => u.LedgerAccounts)
                  .HasForeignKey(a => a.UserId);
        });

        modelBuilder.Entity<CorporateBuyer>(entity =>
        {
            entity.HasIndex(b => b.KraPin).IsUnique();
            entity.Property(b => b.AvgDelayDays).HasPrecision(6, 2);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasIndex(i => i.InvoiceNumber).IsUnique();
            entity.HasIndex(i => i.EtimsControlHash).IsUnique();
            entity.Property(i => i.FaceValue).HasPrecision(14, 2);
            entity.Property(i => i.PredictedDelayDays).HasPrecision(6, 2);

            entity.HasOne(i => i.SmeUser)
                  .WithMany()
                  .HasForeignKey(i => i.SmeUserId);

            entity.HasOne(i => i.Buyer)
                  .WithMany()
                  .HasForeignKey(i => i.BuyerId);
        });
    }
}