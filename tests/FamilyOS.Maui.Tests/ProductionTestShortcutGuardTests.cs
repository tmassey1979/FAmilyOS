using System.Text.RegularExpressions;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Production builds must not offer test-account shortcuts or seeded test credentials (#37).
/// Scans every MAUI source file's string literals for test-account wording.
/// </summary>
public sealed class ProductionTestShortcutGuardTests
{
    private static readonly Regex StringLiteral = new("\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.Compiled);
    private static readonly Regex TestShortcut = new(
        @"\btest\s+(account|user|login|credential|password)s?\b|@integration\.test|@familyos\.test",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void Maui_sources_do_not_expose_test_account_shortcuts()
    {
        var root = FindMauiSourceRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                     .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                         && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match literal in StringLiteral.Matches(lines[i]))
                {
                    if (TestShortcut.IsMatch(literal.Value))
                        offenders.Add($"{Path.GetRelativePath(root, file)}:{i + 1} {literal.Value}");
                }
            }
        }

        Assert.True(offenders.Count == 0, "Test-account wording found:\n" + string.Join('\n', offenders));
    }

    private static string FindMauiSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "FamilyOS.Maui");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("Could not locate src/FamilyOS.Maui from the test output directory.");
    }
}
