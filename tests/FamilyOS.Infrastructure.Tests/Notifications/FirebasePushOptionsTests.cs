using FamilyOS.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using System.Text;

namespace FamilyOS.Infrastructure.Tests.Notifications;

public sealed class FirebasePushOptionsTests
{
    private const string ServiceAccountJson = """
        {
          "type": "service_account",
          "project_id": "familyos-65edf",
          "private_key": "-----BEGIN PRIVATE KEY-----\\nnot-a-real-key\\n-----END PRIVATE KEY-----\\n",
          "client_email": "firebase-adminsdk@example.iam.gserviceaccount.com"
        }
        """;

    [Fact]
    public void FromConfiguration_ReturnsNull_WhenCredentialIsNotConfigured()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Null(FirebasePushOptions.FromConfiguration(configuration));
    }

    [Fact]
    public void FromConfiguration_ReadsProjectIdFromServiceAccount()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ServiceAccountJson"] = ServiceAccountJson
            })
            .Build();

        var options = FirebasePushOptions.FromConfiguration(configuration);

        Assert.NotNull(options);
        Assert.Equal("familyos-65edf", options.ProjectId);
        Assert.Equal(ServiceAccountJson, options.ServiceAccountJson);
    }

    [Fact]
    public void FromConfiguration_ReadsBase64CredentialWithMatchingExplicitProjectId()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ProjectId"] = "familyos-65edf",
                ["Firebase:ServiceAccountJsonBase64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(ServiceAccountJson))
            })
            .Build();

        var options = FirebasePushOptions.FromConfiguration(configuration);

        Assert.NotNull(options);
        Assert.Equal("familyos-65edf", options.ProjectId);
        Assert.Equal(ServiceAccountJson, options.ServiceAccountJson);
    }

    [Fact]
    public void FromConfiguration_RejectsProjectIdThatDoesNotMatchCredential()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ProjectId"] = "another-project",
                ["Firebase:ServiceAccountJson"] = ServiceAccountJson
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => FirebasePushOptions.FromConfiguration(configuration));
    }

    [Fact]
    public void FromConfiguration_RejectsMalformedBase64()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ServiceAccountJsonBase64"] = "not base64!"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => FirebasePushOptions.FromConfiguration(configuration));
    }

    [Fact]
    public void FromConfiguration_RejectsNonServiceAccountJson()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:ServiceAccountJson"] = """{"type":"authorized_user"}"""
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => FirebasePushOptions.FromConfiguration(configuration));
    }
}
