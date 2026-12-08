using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Family;

public class Family : Entity
{
    public string Name { get; private set; } = string.Empty;
    public string? TimeZone { get; private set; }
    public string? Currency { get; private set; }

    /// <summary>USD value of one child reward Star. Default: 100 Stars = $1.00.</summary>
    public decimal StarValueInUsd { get; private set; } = 0.01m;

    private readonly List<FamilyMember> _members = new();
    public IReadOnlyCollection<FamilyMember> Members => _members.AsReadOnly();

    private readonly List<DeclineReason> _declineReasons = new();
    public IReadOnlyCollection<DeclineReason> DeclineReasons => _declineReasons.AsReadOnly();

    private Family() { }

    public static Family Create(string name, string? timeZone = "America/Chicago", string? currency = "USD")
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Family name is required.", nameof(name));

        var family = new Family
        {
            Name = name.Trim(),
            TimeZone = timeZone,
            Currency = currency
        };

        family.SeedDefaultDeclineReasons();
        return family;
    }

    public FamilyMember AddMember(User user, FamilyRole role, string displayName)
    {
        var existing = _members.FirstOrDefault(m => m.UserId == user.Id && !m.IsDeleted);
        if (existing is not null)
        {
            if (existing.IsActive)
                throw new InvalidOperationException("User is already an active member of this family.");

            existing.Reactivate(role, displayName);
            MarkUpdated();
            return existing;
        }

        var member = FamilyMember.Create(this.Id, user.Id, role, displayName);
        _members.Add(member);
        MarkUpdated();
        return member;
    }

    public void UpdateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Family name is required.", nameof(name));
        Name = name.Trim();
        MarkUpdated();
    }

    public void SetStarValueInUsd(decimal value)
    {
        if (value <= 0m || value > 1m)
            throw new ArgumentOutOfRangeException(nameof(value), "One Star must be worth more than $0 and no more than $1.");
        StarValueInUsd = decimal.Round(value, 6, MidpointRounding.AwayFromZero);
        MarkUpdated();
    }

    public long ConvertUsdMinorToStars(long usdMinor)
    {
        if (usdMinor < 0)
            throw new ArgumentOutOfRangeException(nameof(usdMinor));
        return decimal.ToInt64(decimal.Round((usdMinor / 100m) / StarValueInUsd, 0, MidpointRounding.AwayFromZero));
    }

    public long ConvertStarsToUsdMinor(long stars)
    {
        if (stars < 0)
            throw new ArgumentOutOfRangeException(nameof(stars));
        return decimal.ToInt64(decimal.Round(stars * StarValueInUsd * 100m, 0, MidpointRounding.AwayFromZero));
    }

    public void UpdateDetails(string name, string? timeZone, string? currency)
    {
        UpdateName(name);
        if (!string.IsNullOrWhiteSpace(timeZone))
            TimeZone = timeZone.Trim();
        if (!string.IsNullOrWhiteSpace(currency))
            Currency = currency.Trim().ToUpperInvariant();
        MarkUpdated();
    }

    private void SeedDefaultDeclineReasons()
    {
        var defaults = new[]
        {
            ("Can't do it today", 1),
            ("Already committed", 2),
            ("Don't know how", 3),
            ("Not my responsibility", 4),
            ("Other", 5)
        };

        foreach (var (text, order) in defaults)
            _declineReasons.Add(DeclineReason.Create(this.Id, text, order));
    }

    public DeclineReason AddDeclineReason(string text, int sortOrder)
    {
        var reason = DeclineReason.Create(this.Id, text, sortOrder);
        _declineReasons.Add(reason);
        MarkUpdated();
        return reason;
    }
}
