using System.Text.Json;
using NewERA.POS.Server;

namespace NewERA.POS.Tests;

public sealed class ImportTests : IAsyncLifetime
{
    private readonly TestServer server = new();
    public Task InitializeAsync() => server.InitializeAsync();
    public Task DisposeAsync() => server.DisposeAsync();

    private string OldFolder(string name, decimal price, params SavedOrder[] orders)
    {
        var folder = Path.Combine(server.Folder, name);
        Directory.CreateDirectory(Path.Combine(folder, "orders"));
        File.WriteAllText(Path.Combine(folder, "menu.json"), JsonSerializer.Serialize(new MenuData
        {
            Categories = ["鸡", "瓶装啤酒"],
            Items = [Make.Item("chicken", price, code: "1"), Make.Item("beer", 4m, "瓶装啤酒")]
        }));
        foreach (var order in orders)
        {
            var path = Path.Combine(folder, "orders", $"order-{order.Id:D6}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(order));
            File.SetLastWriteTime(path, order.CreatedAt.AddMinutes(1));
        }
        return folder;
    }

    private SavedOrder Old(int id, int hour, int? table, bool unpaid = false) => new()
    {
        Id = id,
        CreatedAt = server.Now.Date.AddHours(hour),
        OrderType = table == null ? "Takeaway" : "Restaurant",
        TableNumber = table,
        // Deliberately not what today's rules would give: stored amounts must be kept as charged.
        Subtotal = 15.10m, DiscountPercent = 10, Discount = 1.23m, Total = 13.87m,
        Unpaid = unpaid,
        Lines = [Make.Line("chicken", 7.55m, 2, edited: 7m)]
    };

    private static Dictionary<string, (string, DateTime)> Snapshot(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, file => (File.ReadAllText(file), File.GetLastWriteTimeUtc(file)));

    [Fact]
    public async Task Both_tills_are_imported_with_the_second_renumbered_and_originals_untouched()
    {
        var host = OldFolder("host", 9m, Old(1, 9, 1), Old(2, 10, 5, unpaid: true));
        var second = OldFolder("second", 9.5m, Old(1, 8, null), Old(2, 11, 5, unpaid: true));
        var before = (Snapshot(host), Snapshot(second));

        var report = server.Store.Import(host, second);

        Assert.Equal(before.Item1, Snapshot(host));
        Assert.Equal(before.Item2, Snapshot(second));
        var orders = (await server.Till1.Day()).DayOrders.OrderBy(o => o.Id).ToList();
        Assert.Equal([1, 2, 3, 4], orders.Select(o => o.Id));
        Assert.Equal(["", "", "原单号 Old #1", "原单号 Old #2"], orders.Select(o => o.Note));
        Assert.All(orders, o => Assert.Equal((15.10m, 1.23m, 13.87m), (o.Subtotal, o.Discount, o.Total)));
        Assert.Equal((7.55m, 7m, 2), (orders[0].Lines[0].Item.Price, orders[0].Lines[0].UnitPrice, orders[0].Lines[0].Quantity));
        var synced = await server.Till1.Sync();
        Assert.Equal([2, 4], synced.OpenOrders!.Select(o => o.Id));
        // The host's menu is the one kept, and the difference is reported.
        Assert.Equal(9m, synced.Menu!.Items[0].Price);
        Assert.Equal(["鸡", "瓶装啤酒"], synced.Menu.Categories);
        Assert.Contains(report.Notes, note => note.Contains("price differs"));
        Assert.Equal(5, (await server.Till2.Place(Make.Place(Make.Takeaway(Make.Line("food", 1m))))).Id);
    }

    [Fact]
    public async Task An_unreadable_file_imports_nothing_and_a_second_import_is_refused()
    {
        var host = OldFolder("host", 9m, Old(1, 9, 1));
        var broken = Path.Combine(host, "orders", "order-000002.json");
        File.WriteAllText(broken, "{ half");

        var failure = Assert.Throws<InvalidOperationException>(() => server.Store.Import(host));
        Assert.Contains("order-000002.json", failure.Message);
        Assert.Empty((await server.Till1.Sync()).Menu!.Items);

        File.Delete(broken);
        server.Store.Import(host);
        Assert.Throws<InvalidOperationException>(() => server.Store.Import(host));
        Assert.Single((await server.Till1.Day()).DayOrders);
    }

    [Fact]
    public async Task A_bad_amount_part_way_through_rolls_the_whole_import_back()
    {
        var bad = Old(2, 10, 2);
        bad.Total = 13.871m;
        var host = OldFolder("host", 9m, Old(1, 9, 1), bad);

        Assert.Throws<ArgumentException>(() => server.Store.Import(host));

        Assert.Empty((await server.Till1.Day()).DayOrders);
        Assert.Empty((await server.Till1.Sync()).Menu!.Items);
    }

    [Fact]
    public async Task A_backup_restores_what_was_there()
    {
        var database = Path.Combine(server.Folder, "pos.db");
        var backup = Path.Combine(server.Folder, "backup.db");
        await server.Till1.Place(Make.Place(Make.Takeaway(Make.Line("food", 1m))));
        DatabaseFiles.Copy(database, backup);
        await server.Till1.Place(Make.Place(Make.Takeaway(Make.Line("food", 2m))));

        var kept = DatabaseFiles.Restore(backup, database);

        Assert.True(File.Exists(kept));
        Assert.Single((await server.Till1.Day()).DayOrders);
    }
}
