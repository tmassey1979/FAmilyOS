using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Procurement;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Procurement;

public record ProcurementItemDto(
    Guid Id, string Name, string? Brand, string? Size, string? Category,
    decimal? Quantity, decimal? EstimatedPrice, decimal? ActualPrice,
    string? PreferredStore, ProcurementItemStatus Status, DateTime CreatedAtUtc,
    Guid? RequestId = null,
    DateTime? PurchasedAtUtc = null,
    string? PurchasedStore = null);

public record CartDto(Guid Id, string StoreName, List<ProcurementItemDto> Items, bool IsActive);

public record GetProcurementQueueQuery() : IRequest<List<ProcurementItemDto>>;
public record GetCartsQuery() : IRequest<List<CartDto>>;
public record AddToCartCommand(Guid ProcurementItemId, Guid CartId) : IRequest<ProcurementItemDto>;
public record CreateCartCommand(string StoreName) : IRequest<CartDto>;
public record CreateQueueItemCommand(
    string Name,
    string? Brand = null,
    string? Size = null,
    string? Category = null,
    decimal? Quantity = 1,
    decimal? EstimatedPrice = null,
    string? PreferredStore = null,
    Guid? RequestId = null) : IRequest<ProcurementItemDto>;
public record HoldItemCommand(Guid ProcurementItemId) : IRequest<ProcurementItemDto>;
public record DeferItemCommand(Guid ProcurementItemId) : IRequest<ProcurementItemDto>;
public record MarkNoLongerNeededCommand(Guid ProcurementItemId) : IRequest<ProcurementItemDto>;
public record RemoveFromCartCommand(Guid ProcurementItemId) : IRequest<ProcurementItemDto>;
public record AbandonCartCommand(Guid CartId) : IRequest<CartDto>;
public record MarkPurchasedCommand(Guid ProcurementItemId, decimal ActualPrice, string? Store) : IRequest<ProcurementItemDto>;
public record GetProductHistoryQuery() : IRequest<List<ProductDto>>;
/// <summary>Purchased items, newest first. Page with <paramref name="BeforeUtc"/> = the last item's purchase time.</summary>
public record GetPurchaseHistoryQuery(DateTime? BeforeUtc = null, int Take = 50) : IRequest<List<ProcurementItemDto>>;
public record ProductDto(Guid Id, string Name, string? Brand, string? Size, string? Category, decimal? TypicalPrice, int PurchaseCount, DateTime? LastPurchasedAtUtc);

public class ProcurementHandlers :
    IRequestHandler<GetProcurementQueueQuery, List<ProcurementItemDto>>,
    IRequestHandler<GetCartsQuery, List<CartDto>>,
    IRequestHandler<AddToCartCommand, ProcurementItemDto>,
    IRequestHandler<CreateCartCommand, CartDto>,
    IRequestHandler<CreateQueueItemCommand, ProcurementItemDto>,
    IRequestHandler<HoldItemCommand, ProcurementItemDto>,
    IRequestHandler<DeferItemCommand, ProcurementItemDto>,
    IRequestHandler<MarkNoLongerNeededCommand, ProcurementItemDto>,
    IRequestHandler<RemoveFromCartCommand, ProcurementItemDto>,
    IRequestHandler<AbandonCartCommand, CartDto>,
    IRequestHandler<MarkPurchasedCommand, ProcurementItemDto>,
    IRequestHandler<GetPurchaseHistoryQuery, List<ProcurementItemDto>>,
    IRequestHandler<GetProductHistoryQuery, List<ProductDto>>
{
    private readonly IFamilyOsDbContext _db;
    private readonly ICurrentUserService _current;

    public ProcurementHandlers(IFamilyOsDbContext db, ICurrentUserService current)
    {
        _db = db;
        _current = current;
    }

    public async Task<List<ProcurementItemDto>> Handle(GetProcurementQueueQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();

        var items = await _db.ProcurementItems.AsNoTracking()
            .Where(p => p.FamilyId == _current.FamilyId &&
                        (p.Status == ProcurementItemStatus.Queued ||
                         p.Status == ProcurementItemStatus.Approved ||
                         p.Status == ProcurementItemStatus.Held ||
                         p.Status == ProcurementItemStatus.Deferred))
            .OrderBy(p => p.CreatedAtUtc)
            .ToListAsync(ct);

        return items.Select(ToDto).ToList();
    }

    public async Task<List<CartDto>> Handle(GetCartsQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();

        var carts = await _db.Carts.AsNoTracking()
            .Where(c => c.FamilyId == _current.FamilyId && c.IsActive)
            .ToListAsync(ct);

        var result = new List<CartDto>();
        foreach (var cart in carts)
        {
            var items = await _db.ProcurementItems.AsNoTracking()
                .Where(p => p.FamilyId == _current.FamilyId
                    && p.CartId == cart.Id
                    && p.Status == ProcurementItemStatus.InCart)
                .ToListAsync(ct);
            result.Add(new CartDto(cart.Id, cart.StoreName, items.Select(ToDto).ToList(), cart.IsActive));
        }
        return result;
    }

    public async Task<ProcurementItemDto> Handle(AddToCartCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        var cart = await _db.Carts
            .FirstOrDefaultAsync(c => c.Id == cmd.CartId && c.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("Cart", cmd.CartId);

        item.AddToCart(cart.Id);
        cart.AddItem(item.Id);
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<CartDto> Handle(CreateCartCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var cart = Cart.Create(_current.FamilyId!.Value, cmd.StoreName, _current.MemberId);
        _db.Carts.Add(cart);
        await _db.SaveChangesAsync(ct);
        return new CartDto(cart.Id, cart.StoreName, new(), cart.IsActive);
    }

    public async Task<ProcurementItemDto> Handle(CreateQueueItemCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        if (string.IsNullOrWhiteSpace(cmd.Name))
            throw new BusinessRuleException("Name is required.");

        if (cmd.RequestId.HasValue)
        {
            var exists = await _db.Requests.AnyAsync(
                r => r.Id == cmd.RequestId && r.FamilyId == _current.FamilyId, ct);
            if (!exists) throw new NotFoundException("Request", cmd.RequestId.Value);
        }

        var item = ProcurementItem.Create(
            _current.FamilyId!.Value,
            cmd.Name.Trim(),
            _current.MemberId!.Value,
            requestId: cmd.RequestId,
            brand: cmd.Brand,
            size: cmd.Size,
            category: cmd.Category,
            quantity: cmd.Quantity ?? 1,
            estimatedPrice: cmd.EstimatedPrice,
            preferredStore: cmd.PreferredStore);

        _db.ProcurementItems.Add(item);
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<ProcurementItemDto> Handle(HoldItemCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        item.Hold();
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<ProcurementItemDto> Handle(DeferItemCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        item.Defer();
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<ProcurementItemDto> Handle(MarkNoLongerNeededCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        item.MarkNoLongerNeeded();
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<ProcurementItemDto> Handle(RemoveFromCartCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        if (item.CartId is Guid cartId)
        {
            var cart = await _db.Carts.FirstOrDefaultAsync(c => c.Id == cartId && c.FamilyId == _current.FamilyId, ct);
            cart?.RemoveItem(item.Id);
        }

        item.RemoveFromCart();
        await _db.SaveChangesAsync(ct);
        return ToDto(item);
    }

    public async Task<CartDto> Handle(AbandonCartCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();

        var cart = await _db.Carts
            .FirstOrDefaultAsync(c => c.Id == cmd.CartId && c.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("Cart", cmd.CartId);

        var items = await _db.ProcurementItems
            .Where(p => p.CartId == cart.Id && p.FamilyId == _current.FamilyId)
            .ToListAsync(ct);

        foreach (var item in items)
            item.ReturnToQueue();

        cart.Abandon();
        await _db.SaveChangesAsync(ct);
        return new CartDto(cart.Id, cart.StoreName, new(), cart.IsActive);
    }

    public async Task<ProcurementItemDto> Handle(MarkPurchasedCommand cmd, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAdult();
        if (cmd.ActualPrice < 0)
            throw new ValidationException("actualPrice", "Price cannot be negative.");
        if (cmd.Store?.Trim().Length > 120)
            throw new ValidationException("store", "Store name must be 120 characters or fewer.");

        var item = await _db.ProcurementItems
            .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct)
            ?? throw new NotFoundException("ProcurementItem", cmd.ProcurementItemId);

        // A retried or double-tapped purchase returns the recorded purchase instead of counting it again.
        if (item.Status == ProcurementItemStatus.Purchased)
            return ToDto(item);
        if (!item.CanBePurchased)
            throw new DomainException($"This item is {item.Status} and can no longer be bought. Add it to the list again if it is needed.");

        var product = await _db.Products
            .FirstOrDefaultAsync(p => p.FamilyId == _current.FamilyId &&
                p.Name.ToLower() == item.Name.ToLower() &&
                (item.Brand == null || p.Brand == item.Brand), ct);

        if (product == null)
        {
            product = Product.Create(_current.FamilyId!.Value, item.Name, item.Brand, item.Size, item.Category);
            _db.Products.Add(product);
            await _db.SaveChangesAsync(ct);
        }

        product.RecordPurchase(cmd.ActualPrice, cmd.Store);
        item.MarkPurchased(cmd.ActualPrice, product.Id, cmd.Store);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the item first. If it was the same purchase, answer with it.
            var current = await _db.ProcurementItems.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == cmd.ProcurementItemId && p.FamilyId == _current.FamilyId, ct);
            if (current?.Status == ProcurementItemStatus.Purchased)
                return ToDto(current);
            throw;
        }
        return ToDto(item);
    }

    public async Task<List<ProcurementItemDto>> Handle(GetPurchaseHistoryQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();
        if (query.Take is < 1 or > 200)
            throw new ValidationException("take", "Take must be between 1 and 200.");

        var familyId = _current.FamilyId!.Value;
        var purchases = _db.ProcurementItems.AsNoTracking()
            .Where(p => p.FamilyId == familyId
                && p.Status == ProcurementItemStatus.Purchased
                && p.PurchasedAtUtc != null);
        if (query.BeforeUtc is { } requested)
        {
            var before = requested.Kind == DateTimeKind.Local
                ? requested.ToUniversalTime()
                : DateTime.SpecifyKind(requested, DateTimeKind.Utc);
            purchases = purchases.Where(p => p.PurchasedAtUtc < before);
        }

        var items = await purchases
            .OrderByDescending(p => p.PurchasedAtUtc)
            .ThenByDescending(p => p.Id)
            .Take(query.Take)
            .ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<List<ProductDto>> Handle(GetProductHistoryQuery query, CancellationToken ct)
    {
        await _current.EnsureLoadedAsync(ct);
        EnsureAuth();

        return await _db.Products.AsNoTracking()
            .Where(p => p.FamilyId == _current.FamilyId)
            .OrderByDescending(p => p.LastPurchasedAtUtc)
            .Select(p => new ProductDto(p.Id, p.Name, p.Brand, p.Size, p.Category, p.TypicalPrice, p.PurchaseCount, p.LastPurchasedAtUtc))
            .ToListAsync(ct);
    }

    private void EnsureAuth()
    {
        if (!_current.IsAuthenticated || !_current.FamilyId.HasValue)
            throw new ForbiddenException("Not authenticated.");
    }

    private void EnsureAdult()
    {
        EnsureAuth();
        if (_current.Role is not (FamilyRole.Owner or FamilyRole.Adult))
            throw new ForbiddenException("Only Adults and Owners can manage procurement.");
    }

    private static ProcurementItemDto ToDto(ProcurementItem p) =>
        new(p.Id, p.Name, p.Brand, p.Size, p.Category, p.Quantity,
            p.EstimatedPrice, p.ActualPrice, p.PreferredStore, p.Status, p.CreatedAtUtc, p.RequestId,
            p.PurchasedAtUtc, p.PurchasedStore);
}
