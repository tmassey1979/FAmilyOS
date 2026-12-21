using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Meals;
using FamilyOS.Domain.Procurement;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FamilyOS.Application.Meals;

public record MealEntryDto(
    Guid Id, DateTime DayUtc, string Slot, string DishName, string? Notes, string? IngredientsCsv, Guid? RecipeId = null);

public record MealPlanDto(
    Guid Id, DateTime WeekStartUtc, string? Notes, List<MealEntryDto> Entries);

public record GetMealPlanWeekQuery(DateTime? WeekStartUtc = null) : IRequest<MealPlanDto>;

public record UpsertMealEntryCommand(
    DateTime DayUtc,
    string Slot,
    string DishName,
    string? Notes = null,
    string? IngredientsCsv = null,
    DateTime? WeekStartUtc = null,
    Guid? RecipeId = null,
    Guid? EntryId = null
) : IRequest<MealEntryDto>;

public record RemoveMealEntryCommand(Guid EntryId) : IRequest;

public record PushMealIngredientsToQueueCommand(DateTime? WeekStartUtc = null, DateTime? DayUtc = null) : IRequest<int>;

public class MealCommandHandlers :
    IRequestHandler<GetMealPlanWeekQuery, MealPlanDto>,
    IRequestHandler<UpsertMealEntryCommand, MealEntryDto>,
    IRequestHandler<RemoveMealEntryCommand>,
    IRequestHandler<PushMealIngredientsToQueueCommand, int>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;
    private readonly ILogger<MealCommandHandlers> _logger;

    public MealCommandHandlers(IFamilyOsDbContext db, ICurrentUserService current, ILogger<MealCommandHandlers> logger)
    {
        _db = db;
        _current = current;
        _logger = logger;
    }

    public async Task<MealPlanDto> Handle(GetMealPlanWeekQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var week = MealPlan.ToMonday(query.WeekStartUtc ?? DateTime.UtcNow);
        var plan = await LoadOrCreateAsync(week, ct);
        return ToDto(plan);
    }

    public async Task<MealEntryDto> Handle(UpsertMealEntryCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        if (!Enum.TryParse<MealSlot>(cmd.Slot, ignoreCase: true, out var slot))
            throw new ValidationException("Slot", "Slot must be Breakfast, Lunch, Dinner, or Snack.");

        if (cmd.RecipeId is Guid recipeId)
        {
            var recipeIsAvailable = await _db.Recipes.AsNoTracking().AnyAsync(recipe =>
                recipe.Id == recipeId
                && (recipe.FamilyId == _current.FamilyId || recipe.FamilyId == Guid.Empty), ct);
            if (!recipeIsAvailable)
                throw new NotFoundException("Recipe", recipeId);
        }

        var operationId = Guid.NewGuid();
        var week = MealPlan.ToMonday(cmd.WeekStartUtc ?? cmd.DayUtc);
        _logger.LogInformation(
            "Meal upsert {OperationId} started. FamilyId={FamilyId}, MemberId={MemberId}, DayUtc={DayUtc:o}, WeekStartUtc={WeekStartUtc:o}, Slot={Slot}, RecipeId={RecipeId}",
            operationId, _current.FamilyId, _current.MemberId, cmd.DayUtc, week, slot, cmd.RecipeId);
        var plan = await LoadOrCreateAsync(week, ct);
        var entry = cmd.EntryId is Guid entryId
            ? plan.UpdateEntry(entryId, cmd.DishName, cmd.Notes, cmd.IngredientsCsv, cmd.RecipeId)
            : plan.AddEntry(cmd.DayUtc, slot, cmd.DishName, cmd.Notes, cmd.IngredientsCsv, cmd.RecipeId);
        if (cmd.EntryId is null)
            _db.MealEntries.Add(entry);
        _logger.LogInformation(
            "Meal upsert {OperationId} aggregate updated. MealPlanId={MealPlanId}, EntryId={EntryId}, WasExisting={WasExisting}, EntryCount={EntryCount}",
            operationId, plan.Id, entry.Id, cmd.EntryId is not null, plan.Entries.Count);
        try
        {
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Meal upsert {OperationId} saved. EntryId={EntryId}", operationId, entry.Id);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogError(ex,
                "Meal upsert {OperationId} concurrency failure. MealPlanId={MealPlanId}, EntryId={EntryId}, WasExisting={WasExisting}, FailedEntries={FailedEntries}",
                operationId, plan.Id, entry.Id, cmd.EntryId is not null,
                string.Join("; ", ex.Entries.Select(e => $"{e.Metadata.ClrType.Name}:{e.State}")));
            throw;
        }
        return ToEntryDto(entry);
    }

    public async Task Handle(RemoveMealEntryCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var operationId = Guid.NewGuid();
        _logger.LogInformation("Meal remove {OperationId} started. EntryId={EntryId}, FamilyId={FamilyId}, MemberId={MemberId}",
            operationId, cmd.EntryId, _current.FamilyId, _current.MemberId);
        var entry = await _db.MealEntries
            .FirstOrDefaultAsync(e => e.Id == cmd.EntryId && e.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("MealEntry", cmd.EntryId);
        _logger.LogInformation(
            "Meal remove {OperationId}: entry loaded. EntryId={EntryId}, MealPlanId={MealPlanId}, DayUtc={DayUtc:o}, Slot={Slot}, IsDeleted={IsDeleted}",
            operationId, entry.Id, entry.MealPlanId, entry.DayUtc, entry.Slot, entry.IsDeleted);
        var plan = await _db.MealPlans
            .Include(p => p.Entries)
            .FirstOrDefaultAsync(p => p.Id == entry.MealPlanId
                && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("MealPlan", entry.MealPlanId);
        _logger.LogInformation("Meal remove {OperationId}: plan loaded. MealPlanId={MealPlanId}, EntryCount={EntryCount}, TargetInAggregate={TargetInAggregate}",
            operationId, plan.Id, plan.Entries.Count, plan.Entries.Any(e => e.Id == cmd.EntryId));
        plan.RemoveEntry(cmd.EntryId);
        try
        {
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Meal remove {OperationId} saved. EntryId={EntryId}", operationId, cmd.EntryId);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogError(ex, "Meal remove {OperationId} concurrency failure. EntryId={EntryId}, MealPlanId={MealPlanId}, FailedEntries={FailedEntries}",
                operationId, cmd.EntryId, plan.Id,
                string.Join("; ", ex.Entries.Select(e => $"{e.Metadata.ClrType.Name}:{e.State}")));
            throw;
        }
    }

    public async Task<int> Handle(PushMealIngredientsToQueueCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        var week = MealPlan.ToMonday(cmd.WeekStartUtc ?? DateTime.UtcNow);
        var plan = await _db.MealPlans
            .AsNoTracking()
            .Include(p => p.Entries)
            .FirstOrDefaultAsync(p => p.FamilyId == _current.FamilyId && p.WeekStartUtc == week, ct);
        if (plan is null) return 0;

        var plannedEntries = plan.Entries.Where(e => !e.IsDeleted
            && (cmd.DayUtc is null || e.DayUtc.Date == cmd.DayUtc.Value.Date)).ToList();
        var contributions = new List<ShoppingContribution>();
        foreach (var entry in plannedEntries.Where(e => e.RecipeId is null))
            AddTextLines(contributions, ShoppingListMerger.MealEntrySource(entry.Id), entry.IngredientList());

        var recipeIds = plannedEntries.Where(e => e.RecipeId.HasValue)
            .Select(e => e.RecipeId!.Value).Distinct().ToList();
        if (recipeIds.Count > 0)
        {
            var recipeRows = await (from row in _db.RecipeIngredients.AsNoTracking()
                                    join ingredient in _db.IngredientCatalog.AsNoTracking()
                                        on row.IngredientId equals ingredient.Id
                                    join recipe in _db.Recipes.AsNoTracking()
                                        on row.RecipeId equals recipe.Id
                                    where recipeIds.Contains(row.RecipeId)
                                        && (recipe.FamilyId == _current.FamilyId || recipe.FamilyId == Guid.Empty)
                                    select new
                                    {
                                        row.RecipeId, row.IngredientId, ingredient.Name,
                                        row.Quantity, row.Unit
                                    }).ToListAsync(ct);
            var rowsByRecipe = recipeRows.GroupBy(x => x.RecipeId).ToDictionary(g => g.Key, g => g.ToList());

            var legacyRecipeIds = recipeIds.Where(id => !rowsByRecipe.ContainsKey(id)).ToList();
            var legacyById = new Dictionary<Guid, string?>();
            if (legacyRecipeIds.Count > 0)
            {
                var legacyRecipes = await _db.Recipes.AsNoTracking()
                    .Where(x => legacyRecipeIds.Contains(x.Id)
                        && (x.FamilyId == _current.FamilyId || x.FamilyId == Guid.Empty))
                    .Select(x => new { x.Id, x.IngredientsCsv }).ToListAsync(ct);
                legacyById = legacyRecipes.ToDictionary(x => x.Id, x => x.IngredientsCsv);
            }

            // Each planned entry is its own source, so a recipe planned twice contributes twice,
            // while converting the same entry again (retry, or day then week) changes nothing.
            foreach (var entry in plannedEntries.Where(e => e.RecipeId.HasValue))
            {
                var sourceKey = ShoppingListMerger.MealEntrySource(entry.Id);
                if (rowsByRecipe.TryGetValue(entry.RecipeId!.Value, out var rows))
                {
                    foreach (var row in rows)
                    {
                        var unit = ShoppingQuantities.NormalizeUnit(row.Unit);
                        contributions.Add(new ShoppingContribution(
                            sourceKey,
                            ShoppingListMerger.StructuredIngredientKey(row.IngredientId, unit),
                            row.Name,
                            row.Quantity is null ? null : ShoppingQuantities.ToBase(row.Quantity.Value, row.Unit),
                            unit));
                    }
                }
                else if (legacyById.TryGetValue(entry.RecipeId!.Value, out var csv) && !string.IsNullOrWhiteSpace(csv))
                {
                    AddTextLines(contributions, sourceKey,
                        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
            }
        }

        return await ShoppingListMerger.MergeAsync(
            _db, _current.FamilyId!.Value, _current.MemberId!.Value, contributions,
            category: "Meal plan", releaseClosedSources: false, ct);
    }

    private static void AddTextLines(List<ShoppingContribution> contributions, string sourceKey, IEnumerable<string> lines)
    {
        foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x)))
            contributions.Add(new ShoppingContribution(
                sourceKey, ShoppingListMerger.TextIngredientKey(line), line.Trim(), null, ""));
    }

    private async Task<MealPlan> LoadOrCreateAsync(DateTime weekStart, CancellationToken ct)
    {
        var plan = await _db.MealPlans
            .Include(p => p.Entries)
            .FirstOrDefaultAsync(p => p.FamilyId == _current.FamilyId && p.WeekStartUtc == weekStart, ct);
        if (plan is not null) return plan;

        plan = MealPlan.Create(_current.FamilyId!.Value, weekStart);
        _db.MealPlans.Add(plan);
        await _db.SaveChangesAsync(ct);
        return plan;
    }

    private void EnsureAuth()
    {
        if (!_current.IsAuthenticated || _current.FamilyId is null)
            throw new UnauthorizedException();
    }

    private static MealPlanDto ToDto(MealPlan plan) => new(
        plan.Id,
        plan.WeekStartUtc,
        plan.Notes,
        plan.Entries.Where(e => !e.IsDeleted)
            .OrderBy(e => e.DayUtc)
            .ThenBy(e => e.Slot)
            .Select(ToEntryDto)
            .ToList());

    private static MealEntryDto ToEntryDto(MealEntry e) => new(
        e.Id, e.DayUtc, e.Slot.ToString(), e.DishName, e.Notes, e.IngredientsCsv, e.RecipeId);
}
