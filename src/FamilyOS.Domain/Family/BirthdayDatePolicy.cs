namespace FamilyOS.Domain.Family;

/// <summary>
/// Resolves the household-local calendar date used to celebrate a member's birthday.
/// Leap-day birthdays are observed on February 28 in non-leap years.
/// </summary>
public static class BirthdayDatePolicy
{
    public static DateOnly GetObservedBirthday(DateOnly dateOfBirth, int year)
    {
        if (year < dateOfBirth.Year)
            throw new ArgumentOutOfRangeException(nameof(year), "Birthday year cannot precede the birth year.");

        var day = Math.Min(dateOfBirth.Day, DateTime.DaysInMonth(year, dateOfBirth.Month));
        return new DateOnly(year, dateOfBirth.Month, day);
    }

    public static bool IsBirthday(DateOnly dateOfBirth, DateOnly localDate)
        => GetObservedBirthday(dateOfBirth, localDate.Year) == localDate;
}
