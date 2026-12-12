using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;

namespace RushOrder.Domain.Entities;

public sealed class Table : TenantEntity
{
    public Guid RestaurantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int Capacity { get; private set; }
    public string? Zone { get; private set; }
    public string QrCode { get; private set; } = string.Empty;
    public string QrUrl { get; private set; } = string.Empty;
    public TableStatus Status { get; private set; } = TableStatus.Free;
    public double? PositionX { get; private set; }
    public double? PositionY { get; private set; }

    // Size on the floor plan, in the same units as the position: pixels at 100 % zoom.
    public TableShape Shape { get; private set; } = TableShape.Square;
    public double Width { get; private set; } = DefaultSize;
    public double Height { get; private set; } = DefaultSize;

    // Who is sitting at an occupied table. Cleared when the table stops being occupied.
    public int? GuestCount { get; private set; }
    public DateTimeOffset? OccupiedSince { get; private set; }
    public Guid? WaiterId { get; private set; }

    public const double DefaultSize = 96;
    public const double MinSize = 48;
    public const double MaxSize = 480;

    private Table() { } // EF Core

    private Table(
        Guid tenantId,
        Guid restaurantId,
        string name,
        int capacity,
        string? zone,
        string baseUrl) : base(tenantId)
    {
        if (restaurantId == Guid.Empty)
            throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (capacity <= 0)
            throw new ArgumentException("Capacity must be greater than zero.", nameof(capacity));

        RestaurantId = restaurantId;
        Name = name.Trim();
        Capacity = capacity;
        Zone = zone?.Trim();
        QrCode = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        QrUrl = $"{baseUrl.TrimEnd('/')}/{QrCode}";
    }

    /// <summary>Used when no deployment address is given, as in unit tests.</summary>
    public const string DefaultQrBaseUrl = "https://menu.rushorder.app/t";

    public static Table Create(
        Guid tenantId,
        Guid restaurantId,
        string name,
        int capacity,
        string? zone = null,
        string baseUrl = DefaultQrBaseUrl)
        => new(tenantId, restaurantId, name, capacity, zone, baseUrl);

    public void SetPosition(double x, double y)
    {
        PositionX = x;
        PositionY = y;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetLayout(double x, double y, double width, double height, TableShape shape)
    {
        if (x < 0 || y < 0)
            throw new ArgumentException("The position cannot be negative.");
        if (width is < MinSize or > MaxSize || height is < MinSize or > MaxSize)
            throw new ArgumentException($"Width and height must be between {MinSize} and {MaxSize}.");
        if (!Enum.IsDefined(shape))
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown table shape.");

        PositionX = x;
        PositionY = y;
        Width = width;
        Height = height;
        Shape = shape;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetStatus(TableStatus newStatus)
    {
        if (Status == newStatus) return;
        Status = newStatus;
        if (newStatus == TableStatus.Occupied)
        {
            OccupiedSince = DateTimeOffset.UtcNow;
        }
        else
        {
            GuestCount = null;
            OccupiedSince = null;
            WaiterId = null;
        }
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseDomainEvent(new TableStatusChangedEvent(Id, RestaurantId, newStatus));
    }

    public bool CanBeOpened => Status is TableStatus.Free or TableStatus.Reserved;

    /// <summary>Seats guests at a free or reserved table.</summary>
    public void Open(int guestCount, Guid? waiterId)
    {
        if (!CanBeOpened)
            throw new InvalidOperationException($"Cannot open a table in status {Status}.");
        if (guestCount <= 0)
            throw new ArgumentException("Guest count must be greater than zero.", nameof(guestCount));

        SetStatus(TableStatus.Occupied);
        GuestCount = guestCount;
        WaiterId = waiterId;
    }

    /// <summary>The guests of <paramref name="source"/> move here with their seating time and waiter;
    /// the table they leave needs cleaning.</summary>
    public void TakeOverFrom(Table source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Id == Id)
            throw new InvalidOperationException("A table cannot take over its own guests.");
        if (Status != TableStatus.Free)
            throw new InvalidOperationException($"Guests can only move to a free table, not one in status {Status}.");
        if (source.Status != TableStatus.Occupied)
            throw new InvalidOperationException($"Only an occupied table can move, not one in status {source.Status}.");

        var guests = source.GuestCount;
        var since = source.OccupiedSince;
        var waiter = source.WaiterId;

        SetStatus(TableStatus.Occupied);
        GuestCount = guests;
        OccupiedSince = since ?? OccupiedSince;
        WaiterId = waiter;
        source.MarkCleaning();
    }

    public void MarkClean()
    {
        if (Status != TableStatus.Cleaning)
            throw new InvalidOperationException($"Only a table waiting to be cleaned can be marked clean, not one in status {Status}.");
        SetStatus(TableStatus.Free);
    }

    public void MarkOccupied() => SetStatus(TableStatus.Occupied);
    public void MarkFree() => SetStatus(TableStatus.Free);
    public void MarkCleaning() => SetStatus(TableStatus.Cleaning);
    public void MarkReserved() => SetStatus(TableStatus.Reserved);

    public void UpdateDetails(string name, int capacity, string? zone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (capacity <= 0)
            throw new ArgumentException("Capacity must be greater than zero.", nameof(capacity));
        Name = name.Trim();
        Capacity = capacity;
        Zone = zone?.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetQrCode(string qrCode, string qrUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(qrCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(qrUrl);
        QrCode = qrCode;
        QrUrl = qrUrl;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
