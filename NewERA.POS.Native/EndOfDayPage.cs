namespace NewERA.POS.Native;

// The page that lists the day's orders, from which the end-of-day receipt is printed.
public partial class Form1
{
    private void ShowEndOfDay()
    {
        var today = DateTime.Now.Date;
        var loaded = orders.Load(today);
        var dayOrders = loaded.Orders.Where(o => o.CreatedAt.Date == today).OrderByDescending(o => o.Id).ToList();
        // Bills left unpaid on earlier days are in the unpaid total, so they are listed too.
        var earlier = openOrders.Where(o => o.CreatedAt.Date != today).OrderByDescending(o => o.Id).ToList();
        var report = EndOfDay.For(today, dayOrders, openOrders, loaded.Unreadable.Count);

        using var dialog = CreateDialog(T($"日结 {today:yyyy-MM-dd}", $"End of day {today:yyyy-MM-dd}"));
        dialog.ClientSize = FitToScreen(1100, 760);

        var totals = new FitLabel
        {
            Text = T($"堂食 {report.DineInCount} 单 £{report.DineInTotal:0.00}　·　外卖 {report.TakeawayCount} 单 £{report.TakeawayTotal:0.00}　·　合计 {report.Count} 单 £{report.Total:0.00}",
                $"Restaurant {report.DineInCount}: £{report.DineInTotal:0.00}  ·  Takeaway {report.TakeawayCount}: £{report.TakeawayTotal:0.00}  ·  Total {report.Count}: £{report.Total:0.00}"),
            TextSize = 20,
            Bold = true,
            Align = StringAlignment.Center
        };
        var details = T($"已减优惠 £{report.Discounts:0.00}　·　含服务费 £{report.ServiceCharges:0.00}",
            $"Discounts £{report.Discounts:0.00}  ·  Service charge included £{report.ServiceCharges:0.00}");
        if (report.UnpaidCount > 0)
            details += "\n" + T($"未结账桌台 {report.UnpaidTables}：£{report.UnpaidTotal:0.00}", $"Not yet paid, tables {report.UnpaidTables}: £{report.UnpaidTotal:0.00}");
        if (report.Unreadable > 0)
            details += "\n" + T($"警告：{report.Unreadable} 个订单文件无法读取，未计入。", $"Warning: {report.Unreadable} order file(s) could not be read and are not included.");
        var extra = new FitLabel
        {
            Text = details,
            TextSize = 14,
            ForeColor = report.UnpaidCount > 0 || report.Unreadable > 0 ? Theme.Danger : Theme.Muted,
            Align = StringAlignment.Center
        };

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

        var close = new FitButton(T("关闭", "Close")) { DialogResult = DialogResult.Cancel };
        dialog.CancelButton = close;
        var print = new FitButton(T("打印日结小票", "Print end-of-day receipt"), ButtonKind.Success) { TextSize = 20 };
        print.Click += (_, _) =>
        {
            if (!EnsurePrinter(dialog)) return;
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

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(10));
        AddRow(layout, totals, 44);
        AddRow(layout, extra, 66);
        AddRow(layout, Columns((list, 0), (detail, 470)), 0);
        AddRow(layout, Columns((close, 200), (print, 0)), 64);
        dialog.Controls.Add(layout);

        var rows = new List<(FitButton Button, SavedOrder Order)>();
        void Select(SavedOrder order)
        {
            foreach (var (button, other) in rows)
                button.Kind = other == order ? ButtonKind.Selected : other.Unpaid ? ButtonKind.Danger : ButtonKind.Plain;
            ShowOrderDetail(detail, order);
        }

        dialog.Shown += (_, _) =>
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

            if (dayOrders.Count == 0) Heading(T("今天没有订单", "No orders today"));
            AddOrders(dayOrders, "HH:mm");
            if (earlier.Count > 0) Heading(T("之前未结账", "Unpaid from earlier days"));
            AddOrders(earlier, "MM-dd HH:mm");
            if (rows.Count > 0) Select(rows[0].Order);
        };

        var dragScroll = new DragScroll(list, detail);
        Application.AddMessageFilter(dragScroll);
        try
        {
            dialog.ShowDialog(this);
        }
        finally
        {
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

    /// <summary>Everything on one order: its dishes, note and amounts.</summary>
    private void ShowOrderDetail(FlowLayoutPanel panel, SavedOrder order)
    {
        panel.SuspendLayout();
        DisposeChildren(panel);
        panel.AutoScrollPosition = Point.Empty;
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
