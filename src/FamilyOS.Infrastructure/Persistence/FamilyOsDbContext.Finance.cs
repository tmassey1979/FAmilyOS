using FamilyOS.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Infrastructure.Persistence;

public partial class FamilyOsDbContext
{
    public DbSet<BudgetEnvelope> BudgetEnvelopes => Set<BudgetEnvelope>();
    public DbSet<EnvelopeLedgerEntry> EnvelopeLedgerEntries => Set<EnvelopeLedgerEntry>();
    public DbSet<Allowance> Allowances => Set<Allowance>();
    public DbSet<PhysicalAccount> PhysicalAccounts => Set<PhysicalAccount>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<SavingsGoal> SavingsGoals => Set<SavingsGoal>();

    private static void ConfigureFinance(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BudgetEnvelope>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.Name });
            e.HasIndex(x => x.PhysicalAccountId);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.BackingKind).HasConversion<string>().HasMaxLength(30);
            e.HasMany(x => x.Ledger).WithOne().HasForeignKey(x => x.EnvelopeId);
            e.Navigation(x => x.Ledger).HasField("_ledger");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<EnvelopeLedgerEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.EnvelopeId);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.CorrelationId);
            e.HasIndex(x => x.ExternalRef).IsUnique().HasFilter("\"ExternalRef\" LIKE 'task-reward:%'").HasDatabaseName("UX_EnvelopeLedgerEntries_TaskReward_ExternalRef");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Memo).HasMaxLength(500);
            e.Property(x => x.ExternalRef).HasMaxLength(200);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Allowance>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.BeneficiaryMemberId });
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Cadence).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<PhysicalAccount>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.Name });
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.AccountType).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Institution).HasMaxLength(200);
            e.Property(x => x.LastFour).HasMaxLength(4);
            e.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<SavingsGoal>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.OwnerMemberId, x.IsArchived });
            e.HasIndex(x => x.EnvelopeId);
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Bill>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.EnvelopeId);
            e.HasIndex(x => new { x.FamilyId, x.NextDueUtc });
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Payee).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.Cadence).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasQueryFilter(x => !x.IsDeleted);
        });
    }
}
