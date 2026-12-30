namespace NewERA.POS.Native;

// The page that lists the day's orders, from which the end-of-day receipt is printed.
public partial class Form1
{
    private void ShowEndOfDay()
    {
        DayResponse first;
        try
        {
            first = Ask(() => server.Day());
        }
        catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException)
        {
            SetConnected(false);
            MessageBox.Show(this, $"连接不到服务器，无法日结。\nThe server cannot be reached, so the day's figures are not available.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // "Today" is the date on the host PC, and the figures cover both tills.
        var today = first.Today.Date;
        var dayOrders = new List<SavedOrder>();
        var earlier = new List<SavedOrder>();
        EndOfDay report = null!;

        using var dialog = CreateDialog(T($"日结 {today:yyyy-MM-dd}", $"End of day {today:yyyy-MM-dd}"));
        dialog.ClientSize = FitToScreen(1100, 760);

        var totals = new FitLabel { TextSize = 20, Bold = true, Align = StringAlignment.Center };
        var extra = new FitLabel { TextSize = 14, Align = StringAlignment.Center };

        void ShowDay(DayResponse day)
        {
            today = day.Today.Date;
            dayOrders = day.DayOrders;
            // Bills left unpaid on earlier days are in the unpaid total, so they are listed too.
            earlier = day.OpenOrders.Where(o => o.CreatedAt.Date != today).OrderByDescending(o => o.Id).ToList();
            report = EndOfDay.For(today, dayOrders, day.OpenOrders);

            totals.Text = T($"堂食 {report.DineInCount} 单 £{report.DineInTotal:0.00}　·　外卖 {report.TakeawayCount} 单 £{report.TakeawayTotal:0.00}　·　合计 {report.Count} 单 £{report.Total:0.00}",
                    $"Restaurant {report.DineInCount}: £{report.DineInTotal:0.00}  ·  Takeaway {report.TakeawayCount}: £{report.TakeawayTotal:0.00}  ·  Total {report.Count}: £{report.Total:0.00}")
                + "\n" + T($"其中饮品 {report.DrinkCount} 件 £{report.DrinksTotal:0.00}（未含服务费）",
                    $"Of which drinks ({report.DrinkCount}): £{report.DrinksTotal:0.00} before service charge");
            var details = T($"已减优惠 £{report.Discounts:0.00}　·　含服务费 £{report.ServiceCharges:0.00}",
                $"Discounts £{report.Discounts:0.00}  ·  Service charge included £{report.ServiceCharges:0.00}");
            if (report.UnpaidCount > 0)
                details += "\n" + T($"未结账桌台 {report.UnpaidTables}：£{report.UnpaidTotal:0.00}", $"Not yet paid, tables {report.UnpaidTables}: £{report.UnpaidTotal:0.00}");
            extra.Text = details;
            extra.ForeColor = report.UnpaidCount > 0 ? Theme.Danger : Theme.Muted;
            totals.Invalidate();
            extra.Invalidate();
        }
        ShowDay(first);

        static FlowLayoutPanel Scroller() => new()
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(Theme.S(3))
        };
        var list = Scroller();
        var detail = Scroller();
        var search = new TextBox { PlaceholderText = T("搜索订单号、桌号、姓名、电话或菜品", "Search order, table, name, phone or dish") };

        SavedOrder? selected = null;
        var customerCopy = new FitButton(T("重打顾客小票", "Reprint customer receipt")) { TextSize = 14 };
        var staffCopy = new FitButton(T("重打前台单", "Reprint front slip")) { TextSize = 14 };
        var kitchenCopy = new FitButton(T("重打厨房单", "Reprint kitchen slips")) { TextSize = 14 };
        Action fill = () => { };

        // Reads the figures again, so that nothing is printed from an out-of-date copy.
        bool Reload()
        {
            try
            {
                ShowDay(Ask(() => server.Day(), dialog));
            }
            catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException)
            {
                SetConnected(false);
                MessageBox.Show(dialog, $"连接不到服务器，未打印。\nThe server cannot be reached, so nothing was printed.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            fill();
            return true;
        }

        void Reprint(string printer, Receipt receipt, string document, int copies = 1)
        {
            try
            {
                receipt.Print(printer, $"NewERA POS {document} {selected!.Id} Reprint", copies: copies);
                MessageBox.Show(dialog, T($"订单 #{selected.Id} 已发送打印。", $"Order #{selected.Id} sent to the printer."), "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, $"无法打印到 {printer}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        // The order being looked at as it is now, or null if it can no longer be printed.
        SavedOrder? Current()
        {
            var id = selected?.Id;
            return Reload() && selected is { Cancelled: false } order && order.Id == id ? order : null;
        }
        customerCopy.Click += (_, _) =>
        {
            if (EnsurePrinter(dialog) && Current() is { } order) Reprint(receiptPrinter, Receipt.ForCustomer(order), "Customer receipt");
        };
        staffCopy.Click += (_, _) =>
        {
            if (EnsurePrinter(dialog) && Current() is { } order) Reprint(receiptPrinter, Receipt.ForStaff(order, reprint: true), "Front slip");
        };
        kitchenCopy.Click += (_, _) =>
        {
            if (secondPrinter.Length == 0)
                MessageBox.Show(dialog, T("打印机 2 未启用。", "Printer 2 is off."), "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else if (Current() is { } order && Receipt.ForKitchen(order, reprint: true) is { } slip)
                Reprint(secondPrinter, slip, "Kitchen", copies: 2);
        };

        var close = new FitButton(T("关闭", "Close")) { DialogResult = DialogResult.Cancel };
        dialog.CancelButton = close;
        var print = new FitButton(T("打印日结小票", "Print end-of-day receipt"), ButtonKind.Success) { TextSize = 20 };
        print.Click += (_, _) =>
        {
            if (!EnsurePrinter(dialog) || !Reload()) return;
            try
            {
                Receipt.ForEndOfDay(report).Print(receiptPrinter, $"NewERA POS End of day {today:yyyy-MM-dd}");
                status.Text = T("已发送日结小票", "End-of-day receipt sent");
                dialog.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, $"无法打印到 {receiptPrinter}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        var left = NewGrid();
        AddRow(left, new InputBox(search), 52);
        AddRow(left, list, 0);
        var right = NewGrid();
        AddRow(right, detail, 0);
        AddRow(right, Columns((customerCopy, 0), (staffCopy, 0), (kitchenCopy, 0)), 64);

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(10));
        AddRow(layout, totals, 68);
        AddRow(layout, extra, 56);
        AddRow(layout, Columns((left, 0), (right, 470)), 0);
        AddRow(layout, Columns((close, 200), (print, 0)), 64);
        dialog.Controls.Add(layout);

        var rows = new List<(FitButton Button, SavedOrder Order)>();
        void Select(SavedOrder? order)
        {
            selected = order;
            foreach (var (button, other) in rows)
                button.Kind = other == order ? ButtonKind.Selected : other.Unpaid ? ButtonKind.Danger : ButtonKind.Plain;
            var printable = order is { Cancelled: false };
            customerCopy.Enabled = staffCopy.Enabled = printable;
            kitchenCopy.Enabled = printable && order!.Lines.Any(line => !Categories.IsDrink(line.Item.Category));
            ShowOrderDetail(detail, order);
        }

        void Fill()
        {
            var width = list.Width - SystemInformation.VerticalScrollBarWidth - Theme.S(8);
            void Heading(string text) => list.Controls.Add(new FitLabel
            {
                Dock = DockStyle.None,
                Size = new Size(width, Theme.S(40)),
                Text = text,
                Bold = true,
                ForeColor = Theme.Muted
            });
            void AddOrders(IEnumerable<SavedOrder> group, string timeFormat)
            {
                foreach (var order in group)
                {
                    var button = new FitButton($"#{order.Id}  ·  {order.CreatedAt.ToString(timeFormat)}  ·  {OrderPlace(order)}")
                    {
                        Dock = DockStyle.None,
                        Size = new Size(width, Theme.S(68)),
                        TextSize = 16,
                        SubtitleSize = 14,
                        Subtitle = string.Join("  ·  ", new[] { order.Cancelled ? "" : $"£{order.Total:0.00}", OrderState(order) }.Where(part => part.Length > 0))
                    };
                    button.Click += (_, _) => Select(order);
                    rows.Add((button, order));
                    list.Controls.Add(button);
                }
            }

            list.SuspendLayout();
            var scrolled = -list.AutoScrollPosition.Y;
            var previous = selected?.Id;
            rows.Clear();
            DisposeChildren(list);
            list.AutoScrollPosition = Point.Empty;
            var found = dayOrders.Where(o => OrderSearch.Matches(o, search.Text)).ToList();
            var foundEarlier = earlier.Where(o => OrderSearch.Matches(o, search.Text)).ToList();
            if (search.Text.Trim().Length > 0)
            {
                if (found.Count + foundEarlier.Count == 0) Heading(T("没有找到订单", "No matching orders"));
            }
            else if (found.Count == 0) Heading(T("今天没有订单", "No orders today"));
            AddOrders(found, "HH:mm");
            if (foundEarlier.Count > 0) Heading(T("之前未结账", "Unpaid from earlier days"));
            AddOrders(foundEarlier, "MM-dd HH:mm");
            list.ResumeLayout();
            list.PerformLayout();
            list.AutoScrollPosition = new Point(0, scrolled);
            // Keeps the order being looked at, if the search still shows it.
            var shown = rows.Select(row => row.Order).ToList();
            Select(shown.FirstOrDefault(o => o.Id == previous) ?? shown.FirstOrDefault());
        }
        fill = Fill;

        search.TextChanged += (_, _) =>
        {
            list.AutoScrollPosition = Point.Empty;
            Fill();
        };
        dialog.Shown += (_, _) =>
        {
            Fill();
            // The search box shows what it searches only while it is not focused.
            close.Select();
        };

        // Orders placed, changed or paid on either till appear while the page is open.
        async void Refetch()
        {
            try
            {
                var day = await server.Day();
                if (dialog.IsDisposed) return;
                ShowDay(day);
                Fill();
            }
            catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException or ObjectDisposedException)
            {
                // The status line reports a lost connection.
            }
        }

        var dragScroll = new DragScroll(list, detail);
        Application.AddMessageFilter(dragScroll);
        DataChanged += Refetch;
        try
        {
            dialog.ShowDialog(this);
        }
        finally
        {
            DataChanged -= Refetch;
            Application.RemoveMessageFilter(dragScroll);
        }
    }

    private string OrderPlace(SavedOrder order) =>
        order.OrderType == "Takeaway"
            ? $"{T("外卖", "Takeaway")} {order.CustomerName}".Trim()
            : T($"桌号 {order.TableNumber}", $"Table {order.TableNumber}");

    // Takeaways are not tracked as paid or unpaid, so they have no state unless cancelled.
    private string OrderState(SavedOrder order) =>
        order.Cancelled ? T("已取消", "Cancelled")
        : order.Unpaid ? T("未结账", "Unpaid")
        : order.OrderType == "Takeaway" ? ""
        : T("已结账", "Paid");

    /// <summary>Everything on one order: its dishes, note and amounts. Empty when there is no order.</summary>
    private void ShowOrderDetail(FlowLayoutPanel panel, SavedOrder? order)
    {
        panel.SuspendLayout();
        DisposeChildren(panel);
        panel.AutoScrollPosition = Point.Empty;
        if (order == null)
        {
            panel.ResumeLayout();
            return;
        }
        var width = panel.Width - SystemInformation.VerticalScrollBarWidth - Theme.S(8);

        void Line(string text, string amount = "", bool bold = false, int indent = 0, Color? color = null)
        {
            var font = Theme.Font(15, bold);
            var amountWidth = amount.Length == 0 ? 0 : Theme.S(100);
            var textWidth = width - amountWidth - Theme.S(indent);
            var height = Theme.TextHeight(text, font, textWidth) + Theme.S(6);
            var row = new Panel { Size = new Size(width, height), Margin = Padding.Empty };
            row.Paint += (_, e) =>
            {
                Theme.DrawText(e.Graphics, text, font, color ?? Theme.Ink, new Rectangle(Theme.S(indent), 0, textWidth, height), StringAlignment.Near, StringAlignment.Near);
                if (amount.Length > 0)
                    Theme.DrawText(e.Graphics, amount, font, color ?? Theme.Ink, new Rectangle(width - amountWidth, 0, amountWidth, height), StringAlignment.Far, StringAlignment.Near);
            };
            panel.Controls.Add(row);
        }

        void Rule() => panel.Controls.Add(new Panel { Size = new Size(width, 1), BackColor = Theme.Border, Margin = new Padding(0, Theme.S(6), 0, Theme.S(6)) });

        string Name(MenuItem item) => Categories.IsModifier(item.Category) ? item.FullName : ItemName(item);

        Line($"#{order.Id}  ·  {OrderPlace(order)}", bold: true);
        var paid = order.PaidAt is { } time ? $" {time:HH:mm}" : "";
        Line($"{order.CreatedAt:yyyy-MM-dd HH:mm}  {OrderState(order)}{paid}".TrimEnd(), color: Theme.Muted);
        if (!string.IsNullOrWhiteSpace(order.PhoneNumber)) Line(order.PhoneNumber, color: Theme.Muted);
        Rule();

        if (order.Cancelled)
        {
            Line(T("订单已取消，未计入合计。", "This order was cancelled and is not in the totals."), color: Theme.Danger);
        }
        else
        {
            foreach (var line in order.Lines)
            {
                Line($"{line.Quantity} × {Name(line.Item)}", $"£{line.UnitPrice * line.Quantity:0.00}");
                foreach (var addOn in line.Extras)
                {
                    var count = addOn.Quantity * line.Quantity;
                    var amount = addOn.UnitPrice * count;
                    Line($"→ {Name(addOn.Item)}" + (count > 1 ? $" (x{count})" : ""), amount == 0 ? "" : $"£{amount:0.00}", indent: 18);
                }
            }
            if (!string.IsNullOrWhiteSpace(order.Note)) Line(T($"备注：{order.Note}", $"Note: {order.Note}"), color: Theme.Warning);
            Rule();
            if (order.Discount > 0 || order.ServiceCharge > 0) Line(T("小计", "Subtotal"), $"£{order.Subtotal:0.00}");
            if (order.Discount > 0) Line(T("优惠", "Discount"), $"-£{order.Discount:0.00}");
            if (order.ServiceCharge > 0) Line(T("服务费", "Service charge"), $"£{order.ServiceCharge:0.00}");
            Line(T("合计", "TOTAL"), $"£{order.Total:0.00}", bold: true);
        }
        panel.ResumeLayout();
        panel.PerformLayout();
    }
}
