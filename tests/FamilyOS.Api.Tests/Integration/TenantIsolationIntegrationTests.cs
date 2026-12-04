using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

public sealed class TenantIsolationIntegrationTests : IClassFixture<FamilyOsApiFactory>
{
    private readonly FamilyOsApiFactory _factory;

    public TenantIsolationIntegrationTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Member_cannot_read_or_modify_a_task_owned_by_another_household()
    {
        using var householdA = _factory.CreateAuthenticatedClient("integration-user-a");
        using var householdB = _factory.CreateAuthenticatedClient("integration-user-b");

        var createFamilyA = await householdA.PostAsJsonAsync("/api/family", new
        {
            name = "Integration Household A",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Household A"
        });
        Assert.True(createFamilyA.StatusCode == HttpStatusCode.OK, await createFamilyA.Content.ReadAsStringAsync());

        var createFamilyB = await householdB.PostAsJsonAsync("/api/family", new
        {
            name = "Integration Household B",
            timeZone = "America/Chicago",
            currency = "USD",
            ownerDisplayName = "Household B"
        });
        Assert.True(createFamilyB.StatusCode == HttpStatusCode.OK, await createFamilyB.Content.ReadAsStringAsync());

        var createTask = await householdB.PostAsJsonAsync("/api/tasks", new
        {
            title = "Household B private task",
            description = "Must never be visible to household A",
            assignToMemberId = (Guid?)null,
            priority = "Normal",
            dueDate = (DateTime?)null,
            category = (string?)null,
            calendarBacked = false,
            estimatedDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, createTask.StatusCode);

        using var taskJson = JsonDocument.Parse(await createTask.Content.ReadAsStringAsync());
        var taskId = taskJson.RootElement.GetProperty("id").GetGuid();

        var crossHouseholdRead = await householdA.GetAsync($"/api/tasks/{taskId:D}");
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdRead.StatusCode);

        var crossHouseholdWrite = await householdA.PutAsJsonAsync($"/api/tasks/{taskId:D}", new
        {
            title = "Unauthorized change",
            description = "Household A must not mutate this",
            priority = "Urgent",
            category = (string?)null,
            dueDate = (DateTime?)null,
            clearDueDate = false
        });
        Assert.Equal(HttpStatusCode.NotFound, crossHouseholdWrite.StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_cannot_access_family_task_routes()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
