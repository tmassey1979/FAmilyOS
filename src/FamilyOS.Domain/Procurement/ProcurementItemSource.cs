using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Procurement;

/// <summary>
/// Records that a specific meal entry or recipe push contributed an ingredient quantity to a
/// shopping item. The (FamilyId, SourceKey, IngredientKey) triple is unique, which makes meal and
/// recipe conversions idempotent: a retry or an overlapping day/week conversion updates the same
/// contribution instead of adding another shopping line.
/// </summary>
public class ProcurementItemSource : Entity
{
    public Guid FamilyId { get; private set; }
    public Guid ProcurementItemId { get; private set; }
    public string SourceKey { get; private set; } = string.Empty;
    public string IngredientKey { get; private set; } = string.Empty;
    /// <summary>Quantity in the shopping base unit (tsp for volume, g for weight), or null when unmeasured.</summary>
    public decimal? BaseQuantity { get; private set; }
    public string BaseUnit { get; private set; } = string.Empty;

    private ProcurementItemSource() { }

    public static ProcurementItemSource Create(
        Guid familyId, Guid procurementItemId, string sourceKey, string ingredientKey, decimal? baseQuantity, string baseUnit)
    {
        if (string.IsNullOrWhiteSpace(sourceKey)) throw new ArgumentException("Source key required.", nameof(sourceKey));
        if (string.IsNullOrWhiteSpace(ingredientKey)) throw new ArgumentException("Ingredient key required.", nameof(ingredientKey));
        return new ProcurementItemSource
        {
            FamilyId = familyId,
            ProcurementItemId = procurementItemId,
            SourceKey = sourceKey,
            IngredientKey = ingredientKey,
            BaseQuantity = baseQuantity,
            BaseUnit = baseUnit ?? string.Empty
        };
    }

    public void UpdateQuantity(decimal? baseQuantity)
    {
        if (BaseQuantity == baseQuantity) return;
        BaseQuantity = baseQuantity;
        MarkUpdated();
    }

    /// <summary>Moves a released contribution (its old item was bought or dropped) onto a new open item.</summary>
    public void Reassign(Guid procurementItemId, decimal? baseQuantity)
    {
        ProcurementItemId = procurementItemId;
        BaseQuantity = baseQuantity;
        MarkUpdated();
    }
}
