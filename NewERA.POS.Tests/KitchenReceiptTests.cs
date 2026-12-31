using System.Collections;
using System.Reflection;
using NewERA.POS.Native;

namespace NewERA.POS.Tests;

public sealed class KitchenReceiptTests
{
    [Fact]
    public void Changed_slip_shows_table_and_only_changed_food()
    {
        var before = Order(Line("unchanged"), Line("reduced", 2), Line("modified", extra: "old extra"));
        before.Note = "unchanged note";
        var after = Order(Line("unchanged"), Line("reduced"), Line("modified", extra: "new extra"), Line("added", 2));
        after.Note = before.Note;

        var rows = Rows(Receipt.ForKitchenChanges(before, after)!);

        Assert.Contains(rows, row => row.Contains("TABLE 8"));
        Assert.Contains(rows, row => row.Contains("#42"));
        Assert.Contains(rows, row => row.Contains("CANCEL"));
        Assert.Contains("1 x reduced", rows);
        Assert.Contains(rows, row => row.Contains("ALTER"));
        Assert.Contains("1 x modified", rows);
        Assert.Contains(rows, row => row.Contains("old extra"));
        Assert.Contains(rows, row => row.Contains("new extra"));
        Assert.Contains(rows, row => row.Contains("ADD"));
        Assert.Contains("2 x added", rows);
        Assert.DoesNotContain(rows, row => row.Contains("unchanged"));
    }

    [Fact]
    public void Changed_notes_include_takeaway_details_and_note_removal_is_explicit()
    {
        var before = Order(Line("food"));
        before.OrderType = "Takeaway";
        before.CustomerName = "Customer";
        before.PhoneNumber = "12345";
        before.Note = "old note";
        var after = Order(Line("food"));
        after.OrderType = "Takeaway";
        after.CustomerName = before.CustomerName;
        after.PhoneNumber = before.PhoneNumber;
        after.Note = "new note";

        var rows = Rows(Receipt.ForKitchenChanges(before, after)!);
        Assert.Contains(rows, row => row.Contains("TAKEAWAY"));
        Assert.Contains(rows, row => row.Contains("Customer"));
        Assert.Contains(rows, row => row.Contains("12345"));
        Assert.Contains(rows, row => row.Contains("new note"));
        Assert.DoesNotContain(rows, row => row.Contains("old note") || row.Contains("food"));

        after.Note = "";
        Assert.Contains(Rows(Receipt.ForKitchenChanges(before, after)!), row => row.Contains("Note removed"));
    }

    [Fact]
    public void Unchanged_food_and_drink_or_price_changes_do_not_print()
    {
        var before = Order(Line("food"), Line("drink", category: "茶/咖啡"));
        var after = Order(Line("food"), Line("drink", 2, category: "茶/咖啡"));
        after.Lines[0].PriceOverride = 5m;

        Assert.Null(Receipt.ForKitchenChanges(before, after));
    }

    private static SavedOrder Order(params CartLine[] lines) => new() { Id = 42, TableNumber = 8, Lines = [.. lines] };

    private static CartLine Line(string name, int quantity = 1, string? extra = null, string category = "鸡") => new()
    {
        Item = new MenuItem { NameZh = name, NameEn = name, Category = category },
        Quantity = quantity,
        Extras = extra == null ? [] : [Line(extra)]
    };

    private static List<string> Rows(Receipt receipt)
    {
        var rows = (IEnumerable)typeof(Receipt).GetField("rows", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(receipt)!;
        return rows.Cast<object>().Select(row => (string)row.GetType().GetProperty("Text")!.GetValue(row)!).ToList();
    }
}
