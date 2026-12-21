using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class RequestIdentityLabelPolicyTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Sam = Guid.NewGuid();
    private static readonly Guid Pat = Guid.NewGuid();

    [Fact]
    public void Incoming_request_names_sender_and_marks_me_as_recipient()
    {
        var labels = RequestIdentityLabelPolicy.Describe(Sam, "Sam", Me, "Me", null, null, Me, isChildExperience: false);

        Assert.Equal(["Created by Sam", "Sent to you"], labels);
    }

    [Fact]
    public void Outgoing_request_separates_recipient_from_assigned_reviewer()
    {
        var labels = RequestIdentityLabelPolicy.Describe(Me, "Me", Sam, "Sam", Pat, "Pat", Me, isChildExperience: false);

        Assert.Equal(["Created by you", "Sent to Sam", "Assigned reviewer: Pat"], labels);
    }

    [Fact]
    public void Child_labels_use_simple_language_and_hide_reviewer_identity()
    {
        var labels = RequestIdentityLabelPolicy.Describe(Me, "Me", Sam, "Sam", Pat, "Pat", Me, isChildExperience: true);

        Assert.Equal(["You asked", "For Sam"], labels);
    }

    [Fact]
    public void Recipient_options_exclude_me_and_inactive_members()
    {
        var options = RequestIdentityLabelPolicy.RecipientOptions(
            [(Me, "Me", true), (Sam, "Sam", true), (Pat, "Pat", false), (Guid.NewGuid(), "Alex", true)], Me);

        Assert.Equal(["Alex", "Sam"], options.Select(o => o.Name));
    }
}
