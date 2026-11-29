using FamilyOS.Domain.Finance;

namespace FamilyOS.Domain.Tests.Finance;

public class BillTests
{
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();
    private static readonly Guid EnvelopeId = Guid.NewGuid();

    [Fact]
    public void Create_sets_next_due_to_start()
    {
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var bill = Bill.Create(
            FamilyId, "Electric", 150_00, BillCadence.Monthly, EnvelopeId, MemberId,
            startUtc: start, payee: "City Power");

        Assert.Equal(start, bill.NextDueUtc);
        Assert.Equal(BillStatus.Active, bill.Status);
        Assert.Equal(EnvelopeId, bill.EnvelopeId);
    }

    [Fact]
    public void RecordPayment_advances_monthly()
    {
        var start = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var bill = Bill.Create(
            FamilyId, "Rent", 1800_00, BillCadence.Monthly, EnvelopeId, MemberId, startUtc: start);

        bill.RecordPayment(start);
        Assert.Equal(start.AddMonths(1), bill.NextDueUtc);
        Assert.Equal(start, bill.LastPaidUtc);
        Assert.Equal(BillStatus.Active, bill.Status);
    }

    [Fact]
    public void OneTime_payment_ends_bill()
    {
        var bill = Bill.Create(
            FamilyId, "Car repair", 400_00, BillCadence.OneTime, EnvelopeId, MemberId);
        bill.RecordPayment(DateTime.UtcNow);
        Assert.Equal(BillStatus.Ended, bill.Status);
        Assert.Null(bill.NextDueUtc);
    }

    [Fact]
    public void IsDue_respects_next_due_date()
    {
        var start = DateTime.UtcNow.Date.AddDays(5);
        var bill = Bill.Create(
            FamilyId, "Internet", 80_00, BillCadence.Monthly, EnvelopeId, MemberId, startUtc: start);
        Assert.False(bill.IsDue(DateTime.UtcNow));
        Assert.True(bill.IsDue(start));
    }
}
