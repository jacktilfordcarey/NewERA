namespace NewERA.POS;

/// <summary>What a till asks the server to save. The server works out the amounts, the number and the time.</summary>
public sealed class OrderDraft
{
    public bool Takeaway { get; set; }
    public string CustomerName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public int? TableNumber { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal ServicePercent { get; set; }
    public string Note { get; set; } = "";
    public List<CartLine> Lines { get; set; } = [];
}

/// <summary>An order as a till last saw it. A save is rejected if the server's version has moved on.</summary>
public sealed record OrderVersion(int Id, int Version);

// A request id stays the same when a request is retried, so the server can tell a retry from a second order.
public sealed record PlaceOrderRequest(string RequestId, OrderDraft Order);

public sealed record ChangeTableRequest(string RequestId, List<OrderVersion> Expected, OrderDraft Order);

public sealed record PayTableRequest(List<OrderVersion> Expected);

public sealed record AddItemRequest(string RequestId, MenuItem Item);

/// <summary>The order a request saved, or null if it never reached the server and now never will.</summary>
public sealed record AbandonResponse(SavedOrder? Order);

/// <summary>Menu and open table bills, each sent only when it differs from the stamp the till already has.</summary>
public sealed record SyncResponse(string MenuStamp, string OrdersStamp, MenuData? Menu, List<SavedOrder>? OpenOrders);

/// <summary>Everything for the end-of-day page, by the host's clock and across both tills.</summary>
public sealed record DayResponse(DateTime Today, List<SavedOrder> DayOrders, List<SavedOrder> OpenOrders);

public static class ErrorCodes
{
    public const string Invalid = "invalid";
    public const string TableBusy = "table_busy";
    public const string OrderChanged = "order_changed";
    public const string AlreadySaved = "already_saved";
    public const string Abandoned = "abandoned";
    public const string ItemChanged = "item_changed";
}

/// <param name="Order">The newer version of the order, when there is one.</param>
/// <param name="OpenOrders">The table's unpaid orders as they are now.</param>
public sealed record ErrorResponse(string Code, string Message, SavedOrder? Order = null, List<SavedOrder>? OpenOrders = null);
