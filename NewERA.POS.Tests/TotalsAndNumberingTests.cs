namespace NewERA.POS.Tests;

public sealed class TotalsAndNumberingTests : IAsyncLifetime
{
    private readonly TestServer server = new();
    public Task InitializeAsync() => server.InitializeAsync();
    public Task DisposeAsync() => server.DisposeAsync();

    [Fact]
    public async Task Discount_is_food_only_and_service_is_on_everything()
    {
        var draft = Make.Table(1, Make.Line("food", 40m), Make.Line("beer", 10m, category: "瓶装啤酒"));
        draft.DiscountPercent = 10;
        draft.ServicePercent = 10;

        var order = await server.Till1.Place(Make.Place(draft));

        Assert.Equal((50m, 4m, 5m, 51m), (order.Subtotal, order.Discount, order.ServiceCharge, order.Total));
    }

    [Theory]
    [InlineData("10.50", "10", "1.10")] // An exact 5p tie goes up.
    [InlineData("10.49", "10", "1.00")]
    [InlineData("0.50", "10", "0.10")]
    [InlineData("8.80", "12.5", "1.10")]
    [InlineData("33.33", "15", "5.00")]
    public async Task Percentages_round_to_the_nearest_ten_pence(string price, string percent, string expected)
    {
        var draft = Make.Takeaway(Make.Line("food", decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));
        draft.ServicePercent = decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture);

        var order = await server.Till1.Place(Make.Place(draft));

        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), order.ServiceCharge);
    }

    [Fact]
    public async Task Amounts_read_back_from_pence_match_the_till_calculation()
    {
        var random = new Random(1);
        for (var table = 1; table <= 25; table++)
        {
            var dish = Make.Line("dish", random.Next(1, 3000) / 100m, random.Next(1, 4), edited: table % 3 == 0 ? random.Next(0, 3000) / 100m : null);
            dish.Extras.Add(Make.Line("extra", random.Next(0, 200) / 100m, random.Next(1, 3), "加"));
            var draft = Make.Table(table, dish, Make.Line("tea", random.Next(1, 500) / 100m, 2, "茶/咖啡"));
            draft.DiscountPercent = random.Next(0, 1001) / 10m;
            draft.ServicePercent = random.Next(0, 1001) / 10m;
            var bill = Bill.For(draft.Lines, draft.DiscountPercent, draft.ServicePercent);

            var order = await server.Till1.Place(Make.Place(draft));

            Assert.Equal((bill.Subtotal, bill.Discount, bill.ServiceCharge, bill.Total), (order.Subtotal, order.Discount, order.ServiceCharge, order.Total));
            Assert.Equal((draft.DiscountPercent, draft.ServicePercent), (order.DiscountPercent, order.ServicePercent));
            Assert.Equal(bill.Total, Bill.For(order.Lines, order.DiscountPercent, order.ServicePercent).Total);
        }
    }

    [Fact]
    public async Task Order_lines_keep_the_name_and_price_used_when_ordered()
    {
        var item = await server.Till1.AddItem(new("add", Make.Item("Old name", 8m)));
        var placed = await server.Till1.Place(Make.Place(Make.Table(1, new CartLine { Item = item, PriceOverride = 6.5m })));

        item.NameEn = item.NameZh = "New name";
        item.Price = 20m;
        await server.Till2.UpdateItem(item);

        var line = Assert.Single(Assert.Single((await server.Till2.Sync()).OpenOrders!).Lines);
        Assert.Equal(("Old name", 8m, 6.5m), (line.Item.NameEn, line.Item.Price, line.UnitPrice));
        Assert.Equal(6.5m, placed.Total);
    }

    [Fact]
    public async Task Numbers_are_unique_when_both_tills_order_at_once()
    {
        var orders = await Task.WhenAll(Enumerable.Range(0, 40).Select(i =>
            (i % 2 == 0 ? server.Till1 : server.Till2).Place(Make.Place(Make.Takeaway(Make.Line("food", 1m))))));

        Assert.Equal(Enumerable.Range(1, 40), orders.Select(o => o.Id).Order());
    }

    [Fact]
    public async Task A_retry_returns_the_saved_order_instead_of_making_another()
    {
        var request = Make.Place(Make.Table(3, Make.Line("food", 5m)));

        var first = await server.Till1.Place(request);
        var retried = await server.Till1.Place(request);

        Assert.Equal(first.Id, retried.Id);
        Assert.Single((await server.Till1.Day()).DayOrders);
        var changed = await Make.Refused(server.Till1.Place(request with { Order = Make.Table(3, Make.Line("food", 5m, 2)) }));
        Assert.Equal((ErrorCodes.AlreadySaved, first.Id), (changed.Code, changed.Order!.Id));
    }

    [Fact]
    public async Task An_abandoned_request_can_no_longer_save_and_a_saved_one_is_reported()
    {
        var late = Make.Place(Make.Table(4, Make.Line("food", 5m)));
        Assert.Null(await server.Till1.Abandon(late.RequestId));
        Assert.Equal(ErrorCodes.Abandoned, (await Make.Refused(server.Till1.Place(late))).Code);

        var saved = Make.Place(Make.Table(4, Make.Line("food", 5m)));
        var order = await server.Till1.Place(saved);
        Assert.Equal(order.Id, (await server.Till1.Abandon(saved.RequestId))!.Id);
    }

    [Fact]
    public async Task End_of_day_covers_both_tills_by_the_host_clock()
    {
        server.Now = new DateTime(2026, 12, 29, 23, 59, 0);
        var yesterday = await server.Till1.Place(Make.Place(Make.Table(1, Make.Line("food", 5m))));
        server.Now = new DateTime(2026, 12, 30, 0, 1, 0);
        var mine = await server.Till1.Place(Make.Place(Make.Table(2, Make.Line("food", 7m))));
        var theirs = await server.Till2.Place(Make.Place(Make.Takeaway(Make.Line("food", 9m))));

        var day = await server.Till2.Day();
        var report = EndOfDay.For(day.Today, day.DayOrders, day.OpenOrders);

        Assert.Equal([theirs.Id, mine.Id], day.DayOrders.Select(o => o.Id));
        Assert.Contains(day.OpenOrders, o => o.Id == yesterday.Id);
        Assert.Equal((2, 16m, 2, 12m), (report.Count, report.Total, report.UnpaidCount, report.UnpaidTotal));
    }
}
