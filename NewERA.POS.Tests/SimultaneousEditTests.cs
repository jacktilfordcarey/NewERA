namespace NewERA.POS.Tests;

public sealed class SimultaneousEditTests : IAsyncLifetime
{
    private readonly TestServer server = new();
    public Task InitializeAsync() => server.InitializeAsync();
    public Task DisposeAsync() => server.DisposeAsync();

    private Task<SavedOrder> Seat(int table = 1) =>
        server.Till1.Place(Make.Place(Make.Table(table, Make.Line("food", 10m))));

    [Fact]
    public async Task A_save_over_the_other_tills_change_is_rejected_with_the_newer_version()
    {
        var seen = await Seat();
        await server.Till2.ChangeTable(1, Make.Change(Make.Table(1, Make.Line("food", 10m, 2)), seen));

        var error = await Make.Refused(server.Till1.ChangeTable(1, Make.Change(Make.Table(1, Make.Line("soup", 3m)), seen)));

        Assert.Equal(ErrorCodes.OrderChanged, error.Code);
        Assert.Equal((2, 20m), (error.Order!.Version, error.Order.Total));
        Assert.Equal(20m, Assert.Single(error.OpenOrders!).Total);
    }

    [Fact]
    public async Task Of_two_saves_at_the_same_moment_exactly_one_wins()
    {
        var seen = await Seat();
        var saves = new[] { server.Till1, server.Till2 }
            .Select(till => till.ChangeTable(1, Make.Change(Make.Table(1, Make.Line("food", 10m, 3)), seen)))
            .ToArray();

        await Assert.ThrowsAsync<PosRejectedException>(() => Task.WhenAll(saves));

        _ = Assert.Single(saves, save => save.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_table_gets_one_order_even_if_both_tills_place_at_once()
    {
        var places = new[] { server.Till1, server.Till2 }
            .Select(till => till.Place(Make.Place(Make.Table(7, Make.Line("food", 10m)))))
            .ToArray();

        var error = await Make.Refused(Task.WhenAll(places));

        Assert.Equal(ErrorCodes.TableBusy, error.Code);
        Assert.Single((await server.Till1.Sync()).OpenOrders!);
    }

    [Fact]
    public async Task Paying_is_rejected_if_the_bill_changed_and_safe_to_retry()
    {
        var seen = await Seat();
        var changed = await server.Till2.ChangeTable(1, Make.Change(Make.Table(1, Make.Line("food", 10m, 2)), seen));

        Assert.Equal(ErrorCodes.OrderChanged, (await Make.Refused(server.Till1.PayTable(1, Make.Pay(seen)))).Code);

        await server.Till1.PayTable(1, Make.Pay(changed));
        var again = Assert.Single(await server.Till1.PayTable(1, Make.Pay(changed)));
        Assert.False(again.Unpaid);
        Assert.Empty((await server.Till2.Sync()).OpenOrders!);
    }

    [Fact]
    public async Task A_paid_order_cannot_be_changed_by_a_till_that_had_it_open()
    {
        var seen = await Seat();
        await server.Till2.PayTable(1, Make.Pay(seen));

        var error = await Make.Refused(server.Till1.ChangeTable(1, Make.Change(Make.Table(1, Make.Line("food", 10m, 2)), seen)));

        Assert.NotNull(error.Order!.PaidAt);
        Assert.Empty(error.OpenOrders!);
    }

    [Fact]
    public async Task Removing_every_line_cancels_and_a_retried_save_is_applied_once()
    {
        var seen = await Seat();
        var request = Make.Change(Make.Table(1), seen);

        await server.Till1.ChangeTable(1, request);
        var order = await server.Till1.ChangeTable(1, request);

        Assert.Equal((true, false, 2, 0m), (order.Cancelled, order.Unpaid, order.Version, order.Total));
    }

    [Fact]
    public async Task The_other_till_sees_changes_on_its_next_check_and_nothing_when_unchanged()
    {
        var before = await server.Till2.Sync();

        await Seat();
        var after = await server.Till2.Sync(before.MenuStamp, before.OrdersStamp);
        var again = await server.Till2.Sync(after.MenuStamp, after.OrdersStamp);

        Assert.Null(after.Menu);
        Assert.Single(after.OpenOrders!);
        Assert.Null(again.OpenOrders);
    }

    [Fact]
    public async Task A_menu_edit_over_the_other_tills_edit_is_rejected()
    {
        var item = await server.Till1.AddItem(new("add", Make.Item("dish", 8m)));
        await server.Till2.UpdateItem(new MenuItem { Id = item.Id, Version = item.Version, NameZh = "dish", NameEn = "dish", Category = "鸡", Price = 9m });

        item.Price = 7m;

        Assert.Equal(ErrorCodes.ItemChanged, (await Make.Refused(server.Till1.UpdateItem(item))).Code);
        Assert.Equal(ErrorCodes.ItemChanged, (await Make.Refused(server.Till1.DeleteItem(item.Id, item.Version))).Code);
        Assert.Equal(9m, Assert.Single((await server.Till1.Sync()).Menu!.Items).Price);
    }
}
