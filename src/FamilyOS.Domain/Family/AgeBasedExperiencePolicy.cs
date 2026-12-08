using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Family;

/// <summary>
/// Resolves the default experience for a member from their date of birth.
/// The caller must pass the member's local calendar date; this policy never
/// reads the system clock or converts timestamps.
/// </summary>
public static class AgeBasedExperiencePolicy
{
    public static FamilyRole? GetSuggestedRole(DateOnly? dateOfBirth, DateOnly localDate)
    {
        if (dateOfBirth is null)
            return null;

        var age = CalculateAge(dateOfBirth.Value, localDate);
        return age switch
        {
            < 12 => FamilyRole.Child,
            < 18 => FamilyRole.Teen,
            _ => FamilyRole.Adult
        };
    }

    public static string GetExperienceBand(DateOnly? dateOfBirth, DateOnly localDate)
    {
        if (dateOfBirth is null)
            return "Child";

        var age = CalculateAge(dateOfBirth.Value, localDate);
        return age switch
        {
            >= 1 and <= 5 => "Toddler",
            < 12 => "Child",
            < 18 => "Teen",
            _ => "Adult"
        };
    }

    public static int CalculateAge(DateOnly dateOfBirth, DateOnly localDate)
    {
        if (dateOfBirth > localDate)
            throw new ArgumentOutOfRangeException(nameof(dateOfBirth), "Date of birth cannot be in the future.");

        var age = localDate.Year - dateOfBirth.Year;
        if (localDate < dateOfBirth.AddYears(age))
            age--;

        return age;
    }
}
