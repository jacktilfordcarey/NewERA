using System.Text.Json;

namespace NewERA.POS.Native;

// Changing the order already placed for a table.
public partial class Form1
{
    // The table's order as it was placed, while it is being changed; null while taking a new order.
    private SavedOrder? editing;

    private static List<CartLine> Copy(IEnumerable<CartLine> lines) =>
        JsonSerializer.Deserialize<List<CartLine>>(JsonSerializer.Serialize(lines))!;

    /// <summary>Puts the table's placed order on the order panel. Dishes already tapped in are added to it.</summary>
    private void StartEditing(int table)
    {
        var open = OpenOrders(table);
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

        var added = cart.ToList();
        var placed = Copy(before.Lines);
        foreach (var line in placed)
        {
            UseMenuItem(line);
            line.Extras.ForEach(UseMenuItem);
        }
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

    // So that tapping the dish again adds to its line. A dish edited in the menu since keeps what was ordered.
    private void UseMenuItem(CartLine line) =>
        line.Item = menu.Items.FirstOrDefault(item =>
            item.Code == line.Item.Code && item.NameZh == line.Item.NameZh && item.NameEn == line.Item.NameEn &&
            item.Category == line.Item.Category && item.Price == line.Item.Price) ?? line.Item;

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
        var cancelled = cart.Count == 0;
        if (cancelled && MessageBox.Show(this,
                $"取消桌号 {table} 的整张订单？\nCancel the whole order for table {table}?",
                "取消订单 / Cancel order", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        if (!EnsurePrinter()) return;

        var bill = CurrentBill();
        var order = new SavedOrder
        {
            Id = before.Id,
            CreatedAt = before.CreatedAt,
            TableNumber = table,
            Subtotal = bill.Subtotal,
            DiscountPercent = discount.Percent,
            Discount = bill.Discount,
            ServicePercent = service.Percent,
            ServiceCharge = bill.ServiceCharge,
            Total = bill.Total,
            Unpaid = !cancelled,
            Cancelled = cancelled,
            Note = note.Text,
            Lines = Copy(cart)
        };
        try
        {
            orders.Save(order);
            foreach (var merged in OpenOrders(table).Where(o => o.Id != order.Id))
            {
                merged.Unpaid = false;
                merged.Cancelled = true;
                orders.Save(merged);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"修改无法保存。\nThe changes could not be saved.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        openOrders.RemoveAll(o => o.TableNumber == table);
        if (order.Unpaid) openOrders.Add(order);

        var failures = new List<string>();
        var documentName = $"NewERA POS Receipt {order.Id} Change";
        if (receiptPrinter.Length > 0)
            Attempt(failures, receiptPrinter, () => Receipt.ForStaff(order, updated: true).Print(receiptPrinter, documentName + " Staff", compactPrinter1Receipt));
        if (secondPrinter.Length > 0 && Receipt.ForKitchenChanges(before, order) is { } slip)
            Attempt(failures, secondPrinter, () => slip.Print(secondPrinter, documentName + " Kitchen", copies: 2));

        ClearOrder();
        if (failures.Count == 0)
            status.Text = T($"订单 #{order.Id} 已更新", $"Order #{order.Id} updated");
        else
            MessageBox.Show(this, "修改已保存，但打印失败。请告知厨房。\nChanges saved, but printing failed. Tell the kitchen.\n" + string.Join("\n", failures), "打印失败 / Print failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    /// <summary>The order panel's buttons say whether they place a new order or save a changed one.</summary>
    private void ShowOrderMode()
    {
        placeButton.Text = editing == null ? T("下单并打印", "Place & Print") : T("保存修改并打印", "Save changes & Print");
        clearButton.Text = editing == null ? T("清除订单", "Clear") : T("放弃修改", "Discard");
    }
}
