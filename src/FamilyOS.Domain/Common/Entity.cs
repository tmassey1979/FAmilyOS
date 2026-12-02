namespace FamilyOS.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
    public DateTime CreatedAtUtc { get; protected set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; protected set; }
    public bool IsDeleted { get; protected set; }

    private readonly List<object> _domainEvents = new();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    protected void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
    public void ClearDomainEvents() => _domainEvents.Clear();

    public void MarkUpdated() => UpdatedAtUtc = DateTime.UtcNow;
    public void SoftDelete()
    {
        IsDeleted = true;
        MarkUpdated();
    }

    /// <summary>Restores a soft-deleted entity without changing its identity or creation timestamp.</summary>
    public void Restore()
    {
        if (!IsDeleted) return;
        IsDeleted = false;
        MarkUpdated();
    }
}
