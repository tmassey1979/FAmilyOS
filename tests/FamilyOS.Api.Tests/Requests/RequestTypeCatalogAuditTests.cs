using System.Reflection;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Requests;
using FamilyOS.Infrastructure.Persistence;
using FamilyOS.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Tests.Requests;

/// <summary>
/// Audits the built-in request type catalog the server seeds (#35): every question must be
/// renderable by the app (defined type, label, unique key, options for choices).
/// The app-side half of the contract is RequestQuestionTypePolicyTests in FamilyOS.Maui.Tests.
/// </summary>
public sealed class RequestTypeCatalogAuditTests
{
    private static List<RequestTypeDefinition> SeedCatalog()
    {
        using var db = new FamilyOsDbContext(new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var method = typeof(SeedData).GetMethod("AddMissingRequestTypes", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException(nameof(SeedData), "AddMissingRequestTypes");
        method.Invoke(null, [db, new HashSet<RequestTypeCode>()]);
        return db.RequestTypeDefinitions.Local.ToList();
    }

    [Fact]
    public void Catalog_is_seeded_with_one_definition_per_code()
    {
        var catalog = SeedCatalog();

        Assert.NotEmpty(catalog);
        Assert.Equal(catalog.Count, catalog.Select(x => x.Code).Distinct().Count());
        Assert.All(catalog, type => Assert.False(string.IsNullOrWhiteSpace(type.Name)));
    }

    [Fact]
    public void Every_question_is_renderable_by_the_app()
    {
        var problems = new List<string>();
        foreach (var type in SeedCatalog())
        {
            var questions = type.GetQuestions();
            if (questions.Count == 0)
                problems.Add($"{type.Code}: no questions");

            foreach (var duplicate in questions.GroupBy(q => q.Key).Where(g => g.Count() > 1))
                problems.Add($"{type.Code}: duplicate key '{duplicate.Key}'");

            foreach (var question in questions)
            {
                var where = $"{type.Code}.{question.Key}";
                if (string.IsNullOrWhiteSpace(question.Key))
                    problems.Add($"{type.Code}: question without key");
                if (string.IsNullOrWhiteSpace(question.Label))
                    problems.Add($"{where}: missing label");
                if (!Enum.IsDefined(question.Type))
                    problems.Add($"{where}: undefined type {(int)question.Type}");
                if (question.Type == QuestionType.Choice && (question.Options is null || question.Options.Count(o => !string.IsNullOrWhiteSpace(o)) < 2))
                    problems.Add($"{where}: choice question needs at least two options");
                if (question.Type != QuestionType.Choice && question.Options is { Count: > 0 })
                    problems.Add($"{where}: options on a non-choice question are ignored by the app");
            }
        }

        Assert.True(problems.Count == 0, "Request catalog problems:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void Seeding_is_idempotent_for_existing_codes()
    {
        using var db = new FamilyOsDbContext(new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var method = typeof(SeedData).GetMethod("AddMissingRequestTypes", BindingFlags.NonPublic | BindingFlags.Static)!;
        var existing = Enum.GetValues<RequestTypeCode>().ToHashSet();

        method.Invoke(null, [db, existing]);

        Assert.Empty(db.RequestTypeDefinitions.Local);
    }
}
