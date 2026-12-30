using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using NewERA.POS.Server;

namespace NewERA.POS.Tests;

/// <summary>A real server on a free port with its own empty database, and two tills connected to it.</summary>
public sealed class TestServer : IAsyncLifetime
{
    public DateTime Now = new(2026, 12, 30, 12, 0, 0);
    public string Folder { get; } = Directory.CreateTempSubdirectory("newera-pos-test-").FullName;
    public PosStore Store { get; private set; } = null!;
    public PosClient Till1 { get; private set; } = null!;
    public PosClient Till2 { get; private set; } = null!;
    private WebApplication app = null!;

    public async Task InitializeAsync()
    {
        Store = new PosStore(Path.Combine(Folder, "pos.db"), () => Now);
        app = PosServer.Build(Store, "http://127.0.0.1:0");
        await app.StartAsync();
        Till1 = new PosClient(app.Urls.First());
        Till2 = new PosClient(app.Urls.First());
    }

    public async Task DisposeAsync()
    {
        Till1.Dispose();
        Till2.Dispose();
        await app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(Folder, true);
    }
}

internal static class Make
{
    public static MenuItem Item(string name, decimal price, string category = "鸡", string code = "") =>
        new() { NameZh = name, NameEn = name, Price = price, Category = category, Code = code };

    public static CartLine Line(string name, decimal price, int quantity = 1, string category = "鸡", decimal? edited = null) =>
        new() { Item = Item(name, price, category), Quantity = quantity, PriceOverride = edited };

    public static OrderDraft Table(int table, params CartLine[] lines) => new() { TableNumber = table, Lines = [.. lines] };

    public static OrderDraft Takeaway(params CartLine[] lines) => new() { Takeaway = true, CustomerName = "Li", Lines = [.. lines] };

    public static PlaceOrderRequest Place(OrderDraft draft) => new(Guid.NewGuid().ToString(), draft);

    public static ChangeTableRequest Change(OrderDraft draft, params SavedOrder[] seen) =>
        new(Guid.NewGuid().ToString(), seen.Select(o => new OrderVersion(o.Id, o.Version)).ToList(), draft);

    public static PayTableRequest Pay(params SavedOrder[] seen) =>
        new(seen.Select(o => new OrderVersion(o.Id, o.Version)).ToList());

    public static async Task<ErrorResponse> Refused(Task request) =>
        (await Assert.ThrowsAsync<PosRejectedException>(() => request)).Error;
}
