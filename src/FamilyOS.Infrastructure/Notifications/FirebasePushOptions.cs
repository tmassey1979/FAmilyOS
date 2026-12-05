using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace FamilyOS.Infrastructure.Notifications;

/// <summary>Non-secret Firebase project settings plus service-account JSON loaded from deployment secrets.</summary>
public sealed record FirebasePushOptions(string ProjectId, string ServiceAccountJson)
{
    public static FirebasePushOptions? FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var encoded = configuration["Firebase:ServiceAccountJsonBase64"];
        var json = configuration["Firebase:ServiceAccountJson"];

        if (!string.IsNullOrWhiteSpace(encoded))
        {
            try
            {
                json = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException(
                    "Firebase:ServiceAccountJsonBase64 must contain a base64-encoded service-account JSON document.", ex);
            }
        }

        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var type = root.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;
        var projectId = configuration["Firebase:ProjectId"];
        if (string.IsNullOrWhiteSpace(projectId)
            && root.TryGetProperty("project_id", out var projectElement))
            projectId = projectElement.GetString();

        var credentialProjectId = root.TryGetProperty("project_id", out var credentialProject)
            ? credentialProject.GetString()
            : null;

        if (!string.Equals(type, "service_account", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(projectId)
            || !string.Equals(projectId, credentialProjectId, StringComparison.Ordinal)
            || !root.TryGetProperty("private_key", out var privateKey)
            || string.IsNullOrWhiteSpace(privateKey.GetString())
            || !root.TryGetProperty("client_email", out var clientEmail)
            || string.IsNullOrWhiteSpace(clientEmail.GetString()))
        {
            throw new InvalidOperationException(
                "Firebase service-account configuration is incomplete. Supply a service-account JSON key for the configured Firebase project.");
        }

        return new FirebasePushOptions(projectId, json);
    }
}
