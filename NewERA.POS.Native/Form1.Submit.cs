using System.Text.Json;

namespace NewERA.POS.Native;

// Sending orders to the server, and printing only what it has saved.
public partial class Form1
{
    /// <summary>
    /// A new order or a change that was sent without an answer yet. It is kept on disk, so closing the
    /// app cannot lead to the same order being entered twice.
    /// </summary>
    private sealed record Pending(PlaceOrderRequest? Place, ChangeTableRequest? Change, SavedOrder? Before, bool Compact)
    {
        public string RequestId => Place?.RequestId ?? Change!.RequestId;
    }

    private readonly string pendingPath = Path.Combine(AppContext.BaseDirectory, "pending.json");
    private Pending? pending;
    private bool submitting;

    private void LoadPending()
    {
        try
        {
            if (File.Exists(pendingPath))
                pending = JsonSerializer.Deserialize<Pending>(File.ReadAllText(pendingPath));
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            MessageBox.Show("上次未确认的订单记录无法读取。请在日结页面核对。\nThe record of an unconfirmed order could not be read. Check the orders on the End of day page.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void KeepPending(Pending? value)
    {
        if (value == null) File.Delete(pendingPath);
        else
        {
            var temporary = pendingPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(value));
            File.Move(temporary, pendingPath, true);
        }
        pending = value;
    }

    private static bool SameContent(object first, object second) =>
        JsonSerializer.Serialize(first) == JsonSerializer.Serialize(second);

    /// <summary>
    /// Sends the order until the server answers or the user gives up. Returns null if it is not confirmed,
    /// in which case nothing may be printed. Throws <see cref="PosRejectedException"/> if the server refused it.
    /// </summary>
    private SavedOrder? Submit(Pending attempt)
    {
        try
        {
            KeepPending(attempt);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"订单未发送。\nThe order was not sent.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
        while (true)
        {
            try
            {
                var order = Ask(() => attempt.Place != null
                    ? server.Place(attempt.Place)
                    : server.ChangeTable(attempt.Before!.TableNumber!.Value, attempt.Change!));
                KeepPending(null);
                return order;
            }
            catch (PosRejectedException)
            {
                KeepPending(null);
                throw;
            }
            catch (PosUnavailableException ex)
            {
                SetConnected(false);
                if (MessageBox.Show(this,
                        $"服务器没有确认订单，未打印任何小票。重试？\nThe server has not confirmed the order, so nothing was printed. Try again?\n\n{ex.Message}",
                        "未确认 / Not confirmed", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry)
                    return null;
            }
        }
    }

    /// <summary>
    /// Finds out what happened to an unconfirmed send before anything different is sent. True if it was
    /// never saved, so it is safe to carry on. If it was saved, its slips are printed now.
    /// </summary>
    private bool ResolvePending()
    {
        if (pending is not { } attempt) return true;
        var wasSubmitting = submitting;
        submitting = true;
        try
        {
            SavedOrder? saved;
            try
            {
                saved = Ask(() => server.Abandon(attempt.RequestId));
            }
            catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException)
            {
                SetConnected(false);
                MessageBox.Show(this, "连接不到服务器，上一张订单仍未确认。\nThe server cannot be reached, so the last order is still unconfirmed.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            KeepPending(null);
            RefreshNow();
            if (saved == null)
            {
                if (editing == null && cart.Count == 0)
                    MessageBox.Show(this, "刚才未确认的订单没有保存，也没有打印。如仍需要，请重新下单。\nThe unconfirmed order was not saved or printed. Enter it again if it is still wanted.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            if (attempt.Place != null) PrintNewOrder(saved, attempt.Compact);
            else PrintChangedOrder(attempt.Before!, saved, attempt.Compact);
            MessageBox.Show(this,
                $"上一次发送的订单已保存为 #{saved.Id}，现已打印。请先核对屏幕上的内容再发送。\nThe earlier attempt had been saved as order #{saved.Id}, and it has now been printed. Check what is on screen before sending it.",
                "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        finally
        {
            submitting = wasSubmitting;
        }
    }

    // Printing. The order is already saved by now, so a failed slip is offered again and nothing is lost.

    private sealed record PrintJob(string Printer, Action Print);

    private bool PrintSlips(List<PrintJob> jobs, string failureMessage)
    {
        while (true)
        {
            var failures = new List<string>();
            var failed = new List<PrintJob>();
            foreach (var job in jobs)
            {
                try
                {
                    job.Print();
                }
                catch (Exception ex)
                {
                    failed.Add(job);
                    failures.Add($"{job.Printer}: {ex.Message}");
                }
            }
            if (failed.Count == 0) return true;
            if (MessageBox.Show(this, $"{failureMessage}\n\n{string.Join("\n", failures)}", "打印失败 / Print failed",
                    MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry)
                return false;
            jobs = failed;
        }
    }

    /// <summary>
    /// Printer 1 gets the staff slip and the customer receipt; printer 2 gets two copies of the kitchen slip.
    /// </summary>
    private void PrintNewOrder(SavedOrder order, bool compactPrinter1)
    {
        var documentName = $"NewERA POS Receipt {order.Id}";
        var jobs = new List<PrintJob>();
        if (EnsurePrinter())
        {
            var printer = receiptPrinter;
            jobs.Add(new(printer, () => Receipt.ForStaff(order).Print(printer, documentName + " Staff", compactPrinter1)));
            jobs.Add(new(printer, () => Receipt.ForCustomer(order).Print(printer, documentName + " Customer", compactPrinter1)));
        }
        if (secondPrinter.Length > 0 && Receipt.ForKitchen(order) is { } kitchen)
        {
            var printer = secondPrinter;
            jobs.Add(new(printer, () => kitchen.Print(printer, documentName + " Kitchen", copies: 2)));
        }
        if (PrintSlips(jobs, $"订单 #{order.Id} 已保存，但打印失败。重试打印？（取消后可在日结页面重打）\nOrder #{order.Id} is saved, but printing failed. Print again? (You can also reprint it from End of day.)"))
            status.Text = T($"已发送小票 #{order.Id}", $"Receipt #{order.Id} sent");
    }

    /// <summary>Printer 1 gets an updated staff slip and the kitchen is told only what is different.</summary>
    private void PrintChangedOrder(SavedOrder before, SavedOrder order, bool compactPrinter1)
    {
        var documentName = $"NewERA POS Receipt {order.Id} Change";
        var jobs = new List<PrintJob>();
        if (EnsurePrinter())
        {
            var printer = receiptPrinter;
            jobs.Add(new(printer, () => Receipt.ForStaff(order, updated: true).Print(printer, documentName + " Staff", compactPrinter1)));
        }
        if (secondPrinter.Length > 0 && Receipt.ForKitchenChanges(before, order) is { } slip)
        {
            var printer = secondPrinter;
            jobs.Add(new(printer, () => slip.Print(printer, documentName + " Kitchen", copies: 2)));
        }
        if (PrintSlips(jobs, $"订单 #{order.Id} 的修改已保存，但打印失败。重试打印？如取消，请告知厨房。\nThe changes to order #{order.Id} are saved, but printing failed. Print again? If you cancel, tell the kitchen."))
            status.Text = T($"订单 #{order.Id} 已更新", $"Order #{order.Id} updated");
    }
}
