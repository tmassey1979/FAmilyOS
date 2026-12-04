using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests.Services;

public sealed class OfflineMutationUrlTests
{
    [Fact]
    public void Resolves_api_relative_paths_against_configured_base()
    {
        var result = OfflineMutationUrl.Create(
            new Uri("https://api.example/"),
            "/api/tasks");

        Assert.Equal("https://api.example/api/tasks", result.ToString());
    }

    [Fact]
    public void Preserves_configured_api_path_prefix()
    {
        var result = OfflineMutationUrl.Create(
            new Uri("https://api.example/familyos/"),
            "api/tasks");

        Assert.Equal("https://api.example/familyos/api/tasks", result.ToString());
    }

    [Theory]
    [InlineData("https://attacker.example/collect")]
    [InlineData("//attacker.example/collect")]
    [InlineData("../outside")]
    [InlineData("api/../../outside")]
    [InlineData(@"api\..\outside")]
    public void Rejects_external_or_base_escaping_mutation_paths(string path)
    {
        Assert.Throws<ArgumentException>(() =>
            OfflineMutationUrl.Create(new Uri("https://api.example/familyos/"), path));
    }
}
