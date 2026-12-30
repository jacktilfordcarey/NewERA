using System.Text.Json;

namespace NewERA.POS.Native;

// Changing the order already placed for a table.
public partial class Form1
{
    // The table's order as it was placed, while it is being changed; null while taking a new order.
    private SavedOrder? editing;
    // The versions of the table's orders when editing started; the save is refused if they have moved on.
    private List<OrderVersion> editingVersions = [];

    private static List<CartLine> Copy(IEnumerable<CartLine> lines) =>
        JsonSerializer.Deserialize<List<CartLine>>(JsonSerializer.Serialize(lines))!;

    /// <summary>Puts the table's placed order on the order panel. Dishes already tapped in are added to it.</summary>
    private void StartEditing(int table)
    {
        var open = OpenOrders(table);
        if (open.Count == 0) return;
        // Normally one order; a table that has several is combined into the first.
        var before = new SavedOrder
        {
            Id = open[0].Id,
            CreatedAt = open[0].CreatedAt,
            TableNumber = table,
            DiscountPercent = open.Max(o => o.DiscountPercent),
            ServicePercent = open.Max(o => o.ServicePercent),
            Note = JoinNotes(open.Select(o => o.Note)),
            Lines = Copy(open.SelectMany(o => o.Lines))
        };
        editingVersions = Versions(open);

        var added = cart.ToList();
        var placed = Copy(before.Lines);
        cart.Clear();
        cart.AddRange(placed);
        cart.AddRange(added);
        lastDish = added.LastOrDefault(IsDish);
        if (discount.Percent == 0) discount.Set(before.DiscountPercent);
        if (service.Percent == 0) service.Set(before.ServicePercent);
        note.Text = JoinNotes([before.Note, note.Text]);
        selectedTable = table;
        editing = before;
        RefreshTableButton();
        ShowOrderMode();
        RenderCart();
    }

    private static string JoinNotes(IEnumerable<string> notes) =>
        string.Join("; ", notes.Where(text => !string.IsNullOrWhiteSpace(text)).Distinct());

    private bool HasChanges() =>
        editing != null &&
        (discount.Percent != editing.DiscountPercent || service.Percent != editing.ServicePercent || note.Text != editing.Note ||
         JsonSerializer.Serialize(cart) != JsonSerializer.Serialize(editing.Lines));

    /// <summary>
    /// Closes the order being changed, asking first if that would lose changes. The placed order stays as it was.
    /// Returns false if the user wants to carry on changing it.
    /// </summary>
    private bool LeaveEditing(IWin32Window? owner = null)
    {
        if (editing == null) return true;
        if (HasChanges() && MessageBox.Show(owner ?? this,
                $"放弃桌号 {editing.TableNumber} 未保存的修改？原订单保持不变。\nDiscard the unsaved changes to table {editing.TableNumber}? The placed order stays as it was.",
                "放弃修改 / Discard changes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return false;
        ClearOrder();
        return true;
    }

    /// <summary>
    /// Saves the changed order under its own number. Printer 1 gets an updated staff slip and the kitchen
    /// is told only what is different.
    /// </summary>
    private void SaveChanges()
    {
        var before = editing!;
        var table = before.TableNumber!.Value;
        if (!HasChanges())
        {
            ClearOrder();
            status.Text = T("订单没有修改", "No changes to the order");
            return;
        }
        var draft = new OrderDraft
        {
            TableNumber = table,
            DiscountPercent = discount.Percent,
            ServicePercent = service.Percent,
            Note = note.Text,
            Lines = Copy(cart)
        };
        var retry = pending?.Change is { } earlier && SameContent(earlier.Order, draft) && SameContent(earlier.Expected, editingVersions);
        if (!retry && cart.Count == 0 && MessageBox.Show(this,
                $"取消桌号 {table} 的整张订单？\nCancel the whole order for table {table}?",
                "取消订单 / Cancel order", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        if (!retry && !ResolvePending()) return;
        if (!EnsurePrinter()) return;

        var compact = compactPrinter1Receipt;
        var attempt = retry ? pending! : new Pending(null, new ChangeTableRequest(Guid.NewGuid().ToString("N"), editingVersions, draft), before, compact);
        SavedOrder? order;
        try
        {
            order = Submit(attempt);
        }
        catch (PosRejectedException ex) when (ex.Error.Code == ErrorCodes.OrderChanged)
        {
            ShowNewerVersion(before, ex.Error);
            return;
        }
        catch (PosRejectedException ex)
        {
            MessageBox.Show(this, $"修改无法保存。\nThe changes could not be saved.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (order == null) return;

        SetOpenOrders(table, order.Unpaid ? [order] : []);
        PrintChangedOrder(before, order, compact);
        ClearOrder();
        RefreshNow();
    }

    /// <summary>The save was refused: shows the order as it is now, and lists what was not saved.</summary>
    private void ShowNewerVersion(SavedOrder before, ErrorResponse error)
    {
        var table = before.TableNumber!.Value;
        var unsaved = string.Join("\n", UnsavedChanges(before));
        ClearOrder();
        var latest = error.OpenOrders ?? [];
        SetOpenOrders(table, latest);
        RefreshNow();

        string message;
        if (latest.Count > 0)
        {
            StartEditing(table);
            message = $"桌号 {table} 已在另一台收银机上修改，现显示最新版本。以下修改没有保存：\nTable {table} was changed on the other till. The newer version is now shown. These changes were NOT saved:";
        }
        else
        {
            var (chinese, english) = error.Order is { Cancelled: true } ? ("取消", "cancelled") : ("结账", "paid");
            message = $"桌号 {table} 已在另一台收银机上{chinese}。以下修改没有保存：\nTable {table} was {english} on the other till. These changes were NOT saved:";
        }
        MessageBox.Show(this, $"{message}\n\n{unsaved}", "订单已更改 / Order changed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private IEnumerable<string> UnsavedChanges(SavedOrder before)
    {
        static string Describe(CartLine line) =>
            $"{line.Item.FullName} £{line.UnitPrice:0.00}" +
            string.Concat(line.Extras.Select(extra => $" + {extra.Quantity} x {extra.Item.FullName} £{extra.UnitPrice:0.00}"));

        var changes = cart.Select(line => (Dish: Describe(line), line.Quantity))
            .Concat(before.Lines.Select(line => (Dish: Describe(line), Quantity: -line.Quantity)))
            .GroupBy(x => x.Dish)
            .Select(group => (Dish: group.Key, Quantity: group.Sum(x => x.Quantity)))
            .Where(x => x.Quantity != 0);
        foreach (var (dish, quantity) in changes)
            yield return $"{(quantity > 0 ? "+" : "−")}{Math.Abs(quantity)}  {dish}";
        if (discount.Percent != before.DiscountPercent) yield return $"优惠 / Discount {discount.Percent}%";
        if (service.Percent != before.ServicePercent) yield return $"服务费 / Service {service.Percent}%";
        if (note.Text != before.Note) yield return $"备注 / Note: {note.Text}";
    }

    /// <summary>The order panel's buttons say whether they place a new order or save a changed one.</summary>
    private void ShowOrderMode()
    {
        placeButton.Text = editing == null ? T("下单并打印", "Place & Print") : T("保存修改并打印", "Save changes & Print");
        clearButton.Text = editing == null ? T("清除订单", "Clear") : T("放弃修改", "Discard");
    }
}
