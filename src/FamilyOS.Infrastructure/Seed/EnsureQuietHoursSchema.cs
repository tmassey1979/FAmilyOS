using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Infrastructure.Seed;

/// <summary>Ensures quiet-hours columns exist independently of optional demo seeding.</summary>
public static class EnsureQuietHoursSchema
{
    public static async Task RunAsync(FamilyOsDbContext db, ILogger logger, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(logger);

        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE familyos.\"FamilyMembers\" ADD COLUMN IF NOT EXISTS \"QuietHoursEnabled\" boolean NOT NULL DEFAULT false;" +
            "ALTER TABLE familyos.\"FamilyMembers\" ADD COLUMN IF NOT EXISTS \"QuietHoursStartMinutes\" integer NULL;" +
            "ALTER TABLE familyos.\"FamilyMembers\" ADD COLUMN IF NOT EXISTS \"QuietHoursEndMinutes\" integer NULL;",
            ct);

        logger.LogInformation("Quiet-hours schema ensured on FamilyMembers.");
    }
}
