namespace FamilyOS.Maui.Services;

/// <summary>
/// Builds the distinct "Created by / Sent to / Assigned reviewer" labels for a request so
/// one generic "Assigned" label is never used for different identities.
/// </summary>
public static class RequestIdentityLabelPolicy
{
    public static IReadOnlyList<string> Describe(
        Guid requesterMemberId,
        string requesterName,
        Guid? recipientMemberId,
        string? recipientName,
        Guid? reviewerMemberId,
        string? reviewerName,
        Guid? currentMemberId,
        bool isChildExperience)
    {
        var labels = new List<string>
        {
            requesterMemberId == currentMemberId
                ? (isChildExperience ? "You asked" : "Created by you")
                : (isChildExperience ? $"From {requesterName}" : $"Created by {requesterName}")
        };

        if (recipientMemberId is Guid recipientId)
        {
            var name = string.IsNullOrWhiteSpace(recipientName) ? "a family member" : recipientName;
            labels.Add(recipientId == currentMemberId
                ? (isChildExperience ? "For you" : "Sent to you")
                : (isChildExperience ? $"For {name}" : $"Sent to {name}"));
        }

        // Children see that their family is reviewing, not who; adults see the named reviewer.
        if (!isChildExperience && reviewerMemberId is Guid reviewerId)
        {
            var name = string.IsNullOrWhiteSpace(reviewerName) ? "a family reviewer" : reviewerName;
            labels.Add(reviewerId == currentMemberId ? "Assigned reviewer: you" : $"Assigned reviewer: {name}");
        }

        return labels;
    }

    /// <summary>Active family members other than the signed-in member, ordered by name.</summary>
    public static IReadOnlyList<(Guid Id, string Name)> RecipientOptions(
        IEnumerable<(Guid Id, string Name, bool IsActive)> members,
        Guid? currentMemberId)
        => members
            .Where(m => m.IsActive && m.Id != currentMemberId && !string.IsNullOrWhiteSpace(m.Name))
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => (m.Id, m.Name))
            .ToList();
}
