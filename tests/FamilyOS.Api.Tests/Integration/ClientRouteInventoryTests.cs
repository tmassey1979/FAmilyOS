using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FamilyOS.Api.Tests.Integration;

/// <summary>
/// Route inventory for #46: every FamilyOS API path the MAUI client calls must map to an
/// endpoint the API actually registers. Paths are read from the MAUI source so a renamed
/// or removed server route fails CI instead of surfacing as a 404 on a device.
/// </summary>
public sealed class ClientRouteInventoryTests : IClassFixture<FamilyOsApiFactory>
{
    private const string Wildcard = "{*}";
    private readonly FamilyOsApiFactory _factory;

    public ClientRouteInventoryTests(FamilyOsApiFactory factory) => _factory = factory;

    [Fact]
    public void Every_client_api_path_maps_to_a_registered_server_endpoint()
    {
        var serverRoutes = GetServerRoutes();
        var clientRoutes = GetClientRoutes();

        Assert.True(clientRoutes.Count > 100, $"Expected the MAUI client route inventory to be populated; found {clientRoutes.Count}.");

        var unmatched = clientRoutes
            .Where(client => !serverRoutes.Any(server => Matches(client.Segments, server.Segments) && Accepts(server, client.Method)))
            .Select(client => $"{client.Method ?? "ANY"} {client.Path} ({string.Join(", ", client.Sources.Distinct())})")
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.True(unmatched.Count == 0,
            "MAUI client calls API paths with no registered endpoint:\n" + string.Join("\n", unmatched));
    }

    [Theory]
    [InlineData("api/tasks/{*}/cancel", "api/tasks/{id:guid}/cancel", true)]
    [InlineData("api/tasks/mine", "api/tasks/{id:guid}", true)]
    [InlineData("api/tasks/{*}", "api/tasks/mine", true)]
    [InlineData("api/tasks/{*}/cancel", "api/tasks/{id:guid}", false)]
    [InlineData("api/task/mine", "api/tasks/mine", false)]
    [InlineData("api/Tasks/Mine", "api/tasks/mine", true)]
    public void Path_matching_treats_parameters_as_single_segments(string client, string server, bool expected)
    {
        var pattern = RoutePatternFactory.Parse(server);

        Assert.Equal(expected, Matches(Split(client), ToSegments(pattern)));
    }

    [Fact]
    public void Client_inventory_detects_http_methods_for_most_calls()
    {
        var routes = GetClientRoutes();

        Assert.True(routes.Count(route => route.Method is not null) * 2 > routes.Count,
            "Most client calls should have a detectable HTTP method; update the method heuristic.");
    }

    [Theory]
    [InlineData("PostAsync<BillDto>($\"api/finance/bills/{id}/pause\", new { }, ct);", "POST")]
    [InlineData("return SendAsync<T>(HttpMethod.Put, \"api/me/quiet-hours\", content, ct);", "PUT")]
    [InlineData("await _http.DeleteAsync(\n            $\"api/notifications/devices?token={t}\", ct);", "DELETE")]
    [InlineData("var path = $\"api/location/history/{memberId:D}\";", null)]
    public void Client_http_method_is_inferred_from_the_calling_statement(string source, string? expected)
    {
        var index = source.IndexOf("\"api/", StringComparison.Ordinal);

        Assert.Equal(expected, InferMethod(source, index));
    }

    [Theory]
    [InlineData("GetAsync<T>($\"api/finance/bills?includeEnded={x.ToString().ToLowerInvariant()}\", ct);", "api/finance/bills")]
    [InlineData("var path = $\"api/meals/week?weekStart={Uri.EscapeDataString(w.ToString(\"O\"))}\";", "api/meals/week")]
    [InlineData("$\"api/invites/{Uri.EscapeDataString(NormalizeCode(code))}/accept\"", "api/invites/{*}/accept")]
    [InlineData("\"api/kroger/locations?\" + query", "api/kroger/locations")]
    [InlineData("$\"api/tasks/{{literal}}/{id:D}\"", "api/tasks/{literal}/{*}")]
    public void Client_paths_are_extracted_from_source(string source, string expected)
    {
        var paths = ExtractApiPaths(source).ToList();

        Assert.Equal(new[] { expected }, paths);
    }

    private sealed record ServerRoute(IReadOnlyList<string?> Segments, IReadOnlyList<string>? Methods);

    private IReadOnlyList<ServerRoute> GetServerRoutes()
    {
        var sources = _factory.Services.GetServices<EndpointDataSource>();
        return sources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => new ServerRoute(
                ToSegments(endpoint.RoutePattern),
                endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.ToList()))
            .ToList();
    }

    private static bool Accepts(ServerRoute server, string? method) =>
        method is null
        || server.Methods is null
        || server.Methods.Count == 0
        || server.Methods.Contains(method, StringComparer.OrdinalIgnoreCase);

    /// <summary>Literal segments as text; parameter segments as null.</summary>
    private static IReadOnlyList<string?> ToSegments(RoutePattern pattern) =>
        pattern.PathSegments
            .Select(segment => segment.Parts.Count == 1 && segment.Parts[0] is RoutePatternLiteralPart literal
                ? literal.Content
                : null)
            .ToList();

    private static bool Matches(IReadOnlyList<string> client, IReadOnlyList<string?> server)
    {
        if (client.Count != server.Count)
            return false;

        for (var i = 0; i < client.Count; i++)
        {
            if (server[i] is null || client[i].Contains(Wildcard, StringComparison.Ordinal))
                continue;
            if (!string.Equals(client[i], server[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static IReadOnlyList<string> Split(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private sealed record ClientRoute(string Path, string? Method, IReadOnlyList<string> Segments, List<string> Sources);

    private static readonly Regex MethodToken = new(
        @"HttpMethod\.(?<verb>Get|Post|Put|Delete|Patch)\b|\b(?<verb>Get|Post|Put|Delete|Patch)(?:AsJson|FromJson)?Async\b",
        RegexOptions.Compiled);

    /// <summary>
    /// Infers the HTTP verb from the statement that contains the literal: the text between
    /// the previous statement or block boundary and the literal. Returns null when the path
    /// is only assigned to a variable or the call shape is not recognised.
    /// </summary>
    internal static string? InferMethod(string source, int literalIndex)
    {
        var start = source.LastIndexOfAny(new[] { ';', '{', '}' }, Math.Max(0, literalIndex - 1));
        var statement = source[(start + 1)..literalIndex];
        if (Regex.IsMatch(statement, @"\bvar\s+\w+\s*=\s*\$?$"))
            return null;

        var matches = MethodToken.Matches(statement);
        return matches.Count == 0 ? null : matches[^1].Groups["verb"].Value.ToUpperInvariant();
    }

    private static IReadOnlyList<ClientRoute> GetClientRoutes()
    {
        var root = FindRepoRoot();
        var mauiRoot = Path.Combine(root, "src", "FamilyOS.Maui");
        var routes = new Dictionary<string, ClientRoute>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(mauiRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(mauiRoot, file);
            if (relative.StartsWith("bin", StringComparison.Ordinal) || relative.StartsWith("obj", StringComparison.Ordinal))
                continue;

            var source = File.ReadAllText(file);
            foreach (var (path, literalIndex) in ExtractApiPathsWithIndex(source))
            {
                var method = InferMethod(source, literalIndex);
                var key = $"{method} {path}";
                if (!routes.TryGetValue(key, out var route))
                    routes[key] = route = new ClientRoute(path, method, Split(path), new List<string>());
                route.Sources.Add(Path.GetFileName(file));
            }
        }

        return routes.Values.ToList();
    }

    /// <summary>
    /// Extracts <c>"api/..."</c> and <c>$"api/..."</c> literals. Interpolation holes become
    /// <c>{*}</c>; nested quotes inside holes are skipped; the query string is dropped.
    /// </summary>
    internal static IEnumerable<string> ExtractApiPaths(string source) =>
        ExtractApiPathsWithIndex(source).Select(x => x.Path);

    internal static IEnumerable<(string Path, int LiteralIndex)> ExtractApiPathsWithIndex(string source)
    {
        var index = 0;
        while ((index = source.IndexOf("\"api/", index, StringComparison.Ordinal)) >= 0)
        {
            var literalIndex = index;
            var interpolated = index > 0 && source[index - 1] == '$';
            var builder = new StringBuilder();
            var depth = 0;
            var i = index + 1;
            var inHoleString = false;

            for (; i < source.Length; i++)
            {
                var c = source[i];
                if (depth > 0)
                {
                    if (c == '"')
                        inHoleString = !inHoleString;
                    else if (!inHoleString && c == '{')
                        depth++;
                    else if (!inHoleString && c == '}')
                        depth--;
                    continue;
                }

                if (c == '"' || c == '\n')
                    break;

                if (interpolated && c == '{')
                {
                    if (i + 1 < source.Length && source[i + 1] == '{')
                    {
                        builder.Append('{');
                        i++;
                        continue;
                    }

                    depth = 1;
                    builder.Append(Wildcard);
                    continue;
                }

                if (interpolated && c == '}' && i + 1 < source.Length && source[i + 1] == '}')
                {
                    builder.Append('}');
                    i++;
                    continue;
                }

                builder.Append(c);
            }

            index = i + 1;
            var path = builder.ToString();
            var query = path.IndexOf('?');
            if (query >= 0)
                path = path[..query];
            path = path.TrimEnd('/');
            if (path.Length > "api".Length)
                yield return (path, interpolated ? literalIndex - 1 : literalIndex);
        }
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FamilyOS.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate the FamilyOS repository root.");
    }
}
