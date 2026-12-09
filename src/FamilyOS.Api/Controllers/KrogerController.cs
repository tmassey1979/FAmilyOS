using FamilyOS.Infrastructure.Identity;
using FamilyOS.Infrastructure.Kroger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace FamilyOS.Api.Controllers;

/// <summary>
/// Household-authenticated proxy for Kroger's public catalog and location APIs.
/// Kroger credentials remain on the API host; no provider token is sent to the app.
/// </summary>
[ApiController]
[Route("api/kroger")]
[Authorize(Policy = FamilyAuthPolicies.FamilyMember)]
public sealed class KrogerController : ControllerBase
{
    private readonly IKrogerApiClient _kroger;

    public KrogerController(IKrogerApiClient kroger) => _kroger = kroger;

    [HttpGet("status")]
    public ActionResult<KrogerIntegrationStatusDto> Status()
        => Ok(new KrogerIntegrationStatusDto(_kroger.IsConfigured));

    [HttpGet("products")]
    public async Task<ActionResult<JsonDocument>> SearchProducts(
        [FromQuery] string term,
        [FromQuery] string? locationId,
        [FromQuery] string? brand,
        [FromQuery] string? fulfillment,
        [FromQuery] int limit = 20,
        [FromQuery] int start = 0,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term))
            return BadRequest(new { message = "Enter a product name to search." });
        if (term.Length > 120)
            return BadRequest(new { message = "Search terms must be 120 characters or fewer." });
        if (limit is < 1 or > 50 || start < 0)
            return BadRequest(new { message = "Limit must be 1–50 and start cannot be negative." });
        if (!_kroger.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Kroger search is not configured on this FamilyOS server." });

        return Ok(await _kroger.SearchProductsAsync(
            new KrogerProductSearch(term.Trim(), locationId, limit, start, brand, fulfillment), ct));
    }

    [HttpGet("products/{productId}")]
    public async Task<ActionResult<JsonDocument>> GetProduct(
        string productId, [FromQuery] string? locationId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(productId) || productId.Length > 100)
            return BadRequest(new { message = "A valid Kroger product ID is required." });
        if (!_kroger.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Kroger search is not configured on this FamilyOS server." });

        return Ok(await _kroger.GetProductAsync(productId, locationId, ct));
    }

    [HttpGet("locations")]
    public async Task<ActionResult<JsonDocument>> SearchLocations(
        [FromQuery] string? zipCode,
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        [FromQuery] int radiusInMiles = 20,
        [FromQuery] int limit = 10,
        [FromQuery] int start = 0,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(zipCode) && (!latitude.HasValue || !longitude.HasValue))
            return BadRequest(new { message = "Provide a ZIP code or both latitude and longitude." });
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return BadRequest(new { message = "The location coordinates are invalid." });
        if (radiusInMiles is < 1 or > 100 || limit is < 1 or > 50 || start < 0)
            return BadRequest(new { message = "Radius must be 1–100 miles, limit 1–50, and start cannot be negative." });
        if (!_kroger.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Kroger search is not configured on this FamilyOS server." });

        return Ok(await _kroger.SearchLocationsAsync(
            new KrogerLocationSearch(zipCode?.Trim(), latitude, longitude, radiusInMiles, limit, start), ct));
    }

    [HttpGet("locations/{locationId}")]
    public async Task<ActionResult<JsonDocument>> GetLocation(string locationId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(locationId) || locationId.Length > 100)
            return BadRequest(new { message = "A valid Kroger location ID is required." });
        if (!_kroger.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Kroger search is not configured on this FamilyOS server." });

        return Ok(await _kroger.GetLocationAsync(locationId, ct));
    }
}

public sealed record KrogerIntegrationStatusDto(bool CatalogSearchConfigured);
