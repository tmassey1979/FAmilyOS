using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FamilyOS.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private static readonly Regex UsernamePattern = new("^[a-zA-Z0-9._-]{3,32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<AuthController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("account-registration")]
    [RequestSizeLimit(16_384)]
    public async Task<IActionResult> Register([FromBody] RegisterAccountRequest request, CancellationToken ct)
    {
        var username = request.Username?.Trim();
        var email = request.Email?.Trim();

        if (string.IsNullOrWhiteSpace(username) || !UsernamePattern.IsMatch(username))
            return BadRequest(new { error = "Username must be 3–32 characters and contain only letters, numbers, periods, underscores, or hyphens." });
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254
            || !MailAddress.TryCreate(email, out var parsedEmail)
            || !string.Equals(parsedEmail.Address, email, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Enter a valid email address." });
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length is < 12 or > 128
            || !Regex.IsMatch(request.Password, "[A-Z]", RegexOptions.CultureInvariant)
            || !Regex.IsMatch(request.Password, "[a-z]", RegexOptions.CultureInvariant)
            || !Regex.IsMatch(request.Password, "[0-9]", RegexOptions.CultureInvariant))
            return BadRequest(new { error = "Password must be 12–128 characters and include an uppercase letter, a lowercase letter, and a number." });

        var authorityValue = _configuration["Keycloak:Authority"];
        var clientId = _configuration["Keycloak:RegistrationClientId"] ?? "familyos-registration";
        var clientSecret = _configuration["Keycloak:RegistrationClientSecret"];
        if (!Uri.TryCreate(authorityValue, UriKind.Absolute, out var authority)
            || string.IsNullOrWhiteSpace(clientSecret))
        {
            _logger.LogError("Account registration is unavailable because server-side Keycloak provisioning is not configured.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Account registration is temporarily unavailable. Please try again later." });
        }

        var realm = _configuration["Keycloak:Realm"] ?? "familyos";
        var origin = authority.GetLeftPart(UriPartial.Authority);
        var client = _httpClientFactory.CreateClient("keycloak-registration");
        try
        {
            using var tokenResponse = await client.PostAsync(
                $"{origin}/realms/{Uri.EscapeDataString(realm)}/protocol/openid-connect/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = clientId,
                    ["client_secret"] = clientSecret
                }),
                ct);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                _logger.LogError("Keycloak registration service-account authentication failed with status {StatusCode}.", (int)tokenResponse.StatusCode);
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "Account registration is temporarily unavailable. Please try again later." });
            }

            using var tokenDocument = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
            var accessToken = tokenDocument.RootElement.GetProperty("access_token").GetString();
            if (string.IsNullOrWhiteSpace(accessToken))
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "Account registration is temporarily unavailable. Please try again later." });

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var usersEndpoint = $"{origin}/admin/realms/{Uri.EscapeDataString(realm)}/users";
            var userPayload = new
            {
                username,
                email,
                enabled = true,
                emailVerified = false,
                firstName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim(),
                requiredActions = new[] { "VERIFY_EMAIL" },
                credentials = new[]
                {
                    new { type = "password", value = request.Password, temporary = false }
                }
            };

            using var createResponse = await client.PostAsJsonAsync(usersEndpoint, userPayload, ct);
            if (createResponse.StatusCode == HttpStatusCode.Conflict)
                return Conflict(new { error = "An account with that username or email already exists." });
            if (!createResponse.IsSuccessStatusCode)
            {
                _logger.LogError("Keycloak user provisioning failed with status {StatusCode}.", (int)createResponse.StatusCode);
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "Account registration is temporarily unavailable. Please try again later." });
            }

            var location = createResponse.Headers.Location;
            var userId = location?.Segments.LastOrDefault()?.Trim('/');
            if (string.IsNullOrWhiteSpace(userId))
            {
                _logger.LogError("Keycloak created a user but did not return a user identifier.");
                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "Your account was created, but verification could not be started. Please contact support." });
            }

            using var verificationResponse = await client.PutAsync(
                $"{origin}/admin/realms/{Uri.EscapeDataString(realm)}/users/{Uri.EscapeDataString(userId)}/execute-actions-email",
                System.Net.Http.Json.JsonContent.Create(new[] { "VERIFY_EMAIL" }),
                ct);
            if (!verificationResponse.IsSuccessStatusCode)
            {
                _logger.LogError("Keycloak created user {UserId}, but verification email dispatch failed with status {StatusCode}.", userId, (int)verificationResponse.StatusCode);
                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "Your account was created, but the verification email could not be sent. Please contact support." });
            }

            _logger.LogInformation("New FamilyOS account provisioned; verification email requested for user {UserId}.", userId);
            return Accepted(new { message = "Account created. Check your email to verify your address before signing in." });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError("Keycloak account registration request failed: {ExceptionType}.", ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Account registration is temporarily unavailable. Please try again later." });
        }
        catch (JsonException ex)
        {
            _logger.LogError("Keycloak account registration response was invalid: {ExceptionType}.", ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Account registration is temporarily unavailable. Please try again later." });
        }
    }
}

public sealed record RegisterAccountRequest(string Username, string Email, string Password, string? DisplayName = null);
