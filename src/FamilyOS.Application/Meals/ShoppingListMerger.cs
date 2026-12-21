using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Meals;

/// <summary>One ingredient amount contributed by a meal entry or a recipe push.</summary>
/// <param name="SourceKey">Stable id of what is being shopped for, e.g. "meal-entry:{id}" or "recipe:{id}".</param>
/// <param name="IngredientKey">Stable id of the ingredient within that source.</param>
/// <param name="DisplayName">Name shown on the shopping list.</param>
/// <param name="BaseQuantity">Quantity in the base unit, or null when the line is unmeasured text.</param>
/// <param name="BaseUnit">"tsp", "g", "each", another recipe unit, or "" when unmeasured.</param>
public sealed record ShoppingContribution(
    string SourceKey, string IngredientKey, string DisplayName, decimal? BaseQuantity, string BaseUnit);

/// <summary>
/// Turns meal and recipe ingredients into shopping items idempotently.
/// Each (source, ingredient) pair is recorded once, so retrying a conversion, converting a day and then
/// its week, or re-pushing a recipe at new servings updates the same contribution instead of adding
/// another line. Contributions from different meals for the same ingredient and unit are summed on one item.
/// </summary>
public static class ShoppingListMerger
{
    public const string MealEntrySourcePrefix = "meal-entry:";
    public const string RecipeSourcePrefix = "recipe:";

    public static string MealEntrySource(Guid entryId) => $"{MealEntrySourcePrefix}{entryId:N}";
    public static string RecipeSource(Guid recipeId) => $"{RecipeSourcePrefix}{recipeId:N}";
    public static string StructuredIngredientKey(Guid ingredientId, string unit) => $"ing:{ingredientId:N}:{unit}";

    public static string TextIngredientKey(string line)
    {
        var key = "text:" + string.Join(' ', line.Trim().ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return key.Length <= 300 ? key : key[..300];
    }

    /// <summary>Combines duplicate (source, ingredient) rows, e.g. a recipe listing the same ingredient twice.</summary>
    public static List<ShoppingContribution> Combine(IEnumerable<ShoppingContribution> contributions)
        => contributions
            .Where(c => !string.IsNullOrWhiteSpace(c.DisplayName))
            .GroupBy(c => (c.SourceKey, c.IngredientKey))
            .Select(g => g.First() with
            {
                BaseQuantity = g.Any(c => c.BaseQuantity is null) ? null : g.Sum(c => c.BaseQuantity!.Value)
            })
            .ToList();

    /// <param name="releaseClosedSources">
    /// When false (meal entries), a contribution whose earlier item was already bought or dropped is
    /// not added again. When true (explicit recipe push), it starts a new open item.
    /// </param>
    /// <returns>How many new shopping items were created.</returns>
    public static async Task<int> MergeAsync(
        IFamilyOsDbContext db,
        Guid familyId,
        Guid memberId,
        IReadOnlyList<ShoppingContribution> contributions,
        string category,
        bool releaseClosedSources,
        CancellationToken ct)
    {
        contributions = Combine(contributions);
        if (contributions.Count == 0) return 0;

        var sourceKeys = contributions.Select(c => c.SourceKey).Distinct().ToList();
        var existingSources = await db.ProcurementItemSources
            .Where(s => s.FamilyId == familyId && sourceKeys.Contains(s.SourceKey))
            .ToListAsync(ct);
        var openItems = await db.ProcurementItems
            .Where(i => i.FamilyId == familyId
                && (i.Status == ProcurementItemStatus.Queued || i.Status == ProcurementItemStatus.InCart))
            .ToListAsync(ct);
        var openIds = openItems.Select(i => i.Id).ToList();
        var openItemSources = openIds.Count == 0
            ? new List<ProcurementItemSource>()
            : await db.ProcurementItemSources
                .Where(s => s.FamilyId == familyId && openIds.Contains(s.ProcurementItemId))
                .ToListAsync(ct);

        var openById = openItems.ToDictionary(i => i.Id);
        var sourcesByItem = openItems.ToDictionary(i => i.Id, _ => new List<ProcurementItemSource>());
        foreach (var source in openItemSources)
            sourcesByItem[source.ProcurementItemId].Add(source);
        var byKey = existingSources.ToDictionary(s => (s.SourceKey, s.IngredientKey));

        var touched = new HashSet<Guid>();
        var created = 0;

        ProcurementItem FindOrCreate(ShoppingContribution c)
        {
            foreach (var item in openItems)
            {
                if (!string.Equals(item.Name, c.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                var sources = sourcesByItem[item.Id];
                if (sources.Count == 0)
                {
                    // A manually added or pre-existing line with the same text: reuse it for unmeasured lines.
                    if (c.BaseQuantity is null) return item;
                    continue;
                }
                if (sources.All(s => s.BaseUnit == c.BaseUnit && (s.BaseQuantity is null) == (c.BaseQuantity is null)))
                    return item;
            }

            var createdItem = ProcurementItem.Create(familyId, c.DisplayName, memberId, category: category);
            db.ProcurementItems.Add(createdItem);
            openItems.Add(createdItem);
            openById[createdItem.Id] = createdItem;
            sourcesByItem[createdItem.Id] = new List<ProcurementItemSource>();
            created++;
            return createdItem;
        }

        foreach (var c in contributions)
        {
            if (byKey.TryGetValue((c.SourceKey, c.IngredientKey), out var existing))
            {
                if (openById.ContainsKey(existing.ProcurementItemId))
                {
                    if (existing.BaseQuantity != c.BaseQuantity)
                    {
                        existing.UpdateQuantity(c.BaseQuantity);
                        touched.Add(existing.ProcurementItemId);
                    }
                    continue;
                }

                if (!releaseClosedSources) continue;

                var target = FindOrCreate(c);
                existing.Reassign(target.Id, c.BaseQuantity);
                sourcesByItem[target.Id].Add(existing);
                touched.Add(target.Id);
                continue;
            }

            var item = FindOrCreate(c);
            var source = ProcurementItemSource.Create(familyId, item.Id, c.SourceKey, c.IngredientKey, c.BaseQuantity, c.BaseUnit);
            db.ProcurementItemSources.Add(source);
            sourcesByItem[item.Id].Add(source);
            byKey[(c.SourceKey, c.IngredientKey)] = source;
            touched.Add(item.Id);
        }

        foreach (var id in touched)
        {
            var measured = sourcesByItem[id].Where(s => s.BaseQuantity is not null).ToList();
            if (measured.Count == 0) continue;
            var unit = measured[0].BaseUnit;
            if (measured.Any(s => s.BaseUnit != unit)) continue;
            openById[id].SetPlannedAmount(ShoppingQuantities.FormatAmount(measured.Sum(s => s.BaseQuantity!.Value), unit));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent conversion recorded the same contribution first (unique source key).
            // Nothing from this attempt was saved; a retry will see the other request's items.
            throw new DomainException("The shopping list was updated at the same time. Refresh and try again.");
        }

        return created;
    }
}

/// <summary>Unit normalization shared by meal and recipe shopping conversion.</summary>
public static class ShoppingQuantities
{
    public static string NormalizeUnit(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit)) return "";
        return unit.Trim().ToLowerInvariant() switch
        {
            "tsp" or "teaspoon" or "teaspoons" or "tbsp" or "tablespoon" or "tablespoons" or "cup" or "cups" or "fl oz" or "fluid ounce" or "fluid ounces" or "ml" or "milliliter" or "milliliters" or "l" or "liter" or "liters" => "tsp",
            "oz" or "ounce" or "ounces" or "lb" or "lbs" or "pound" or "pounds" or "g" or "gram" or "grams" or "kg" or "kilogram" or "kilograms" => "g",
            "each" or "ea" or "item" or "items" => "each",
            var other => other
        };
    }

    public static decimal ToBase(decimal quantity, string? rawUnit)
    {
        var unit = rawUnit?.Trim().ToLowerInvariant() ?? "";
        return unit switch
        {
            "tbsp" or "tablespoon" or "tablespoons" => quantity * 3m,
            "cup" or "cups" => quantity * 48m,
            "fl oz" or "fluid ounce" or "fluid ounces" => quantity * 6m,
            "ml" or "milliliter" or "milliliters" => quantity * 0.202884m,
            "l" or "liter" or "liters" => quantity * 202.884m,
            "oz" or "ounce" or "ounces" => quantity * 28.3495m,
            "lb" or "lbs" or "pound" or "pounds" => quantity * 453.592m,
            "kg" or "kilogram" or "kilograms" => quantity * 1000m,
            _ => quantity
        };
    }

    /// <summary>Formats a base quantity in the largest sensible display unit, e.g. 96 tsp as "2 cup".</summary>
    public static string FormatAmount(decimal quantity, string unit)
    {
        string displayUnit;
        decimal displayQuantity;
        if (unit == "tsp")
        {
            if (quantity >= 48m) { displayUnit = "cup"; displayQuantity = quantity / 48m; }
            else if (quantity >= 3m) { displayUnit = "tbsp"; displayQuantity = quantity / 3m; }
            else { displayUnit = "tsp"; displayQuantity = quantity; }
        }
        else if (unit == "g")
        {
            if (quantity >= 453.592m) { displayUnit = "lb"; displayQuantity = quantity / 453.592m; }
            else if (quantity >= 28.3495m) { displayUnit = "oz"; displayQuantity = quantity / 28.3495m; }
            else { displayUnit = "g"; displayQuantity = quantity; }
        }
        else { displayUnit = unit; displayQuantity = quantity; }

        return string.Join(" ", new[]
        {
            displayQuantity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            displayUnit
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }
}
