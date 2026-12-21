using FamilyOS.Domain.Family;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Infrastructure.Persistence;

public partial class FamilyOsDbContext
{
    public DbSet<FamilyInvite> FamilyInvites => Set<FamilyInvite>();

    private static void ConfigureInvites(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FamilyInvite>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.IsRevoked });
            e.Property(x => x.Code).HasMaxLength(16).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EmailHint).HasMaxLength(320);
            // Invites are single-use. Accept and revoke both guard on the state they read, so
            // concurrent accepts (or an accept racing a revoke) commit at most one transition;
            // the loser's whole SaveChanges, including any new membership, rolls back as a 409.
            e.Property(x => x.AcceptedAtUtc).IsConcurrencyToken();
            e.Property(x => x.IsRevoked).IsConcurrencyToken();
            e.HasQueryFilter(x => !x.IsDeleted);
        });
    }
}
