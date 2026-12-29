using System.Drawing.Printing;

namespace NewERA.POS.Native;

/// <summary>Prints lines of text, wrapping to the paper width and continuing onto further pages.</summary>
internal sealed class Receipt
{
    private sealed record Row(string Text, Font Font, string Right = "", StringAlignment Align = StringAlignment.Near, bool Rule = false);

    private static readonly Font Body = new("Microsoft YaHei", 11, FontStyle.Regular);
    private static readonly Font Item = new("Microsoft YaHei", 15, FontStyle.Bold);
    private static readonly Font Title = new("Microsoft YaHei", 17, FontStyle.Bold);

    private const string CompanyName = "NEWERA Brighton Ltd";
    private const string VatNumber = "246648184";

    private readonly List<Row> rows = [];
    private int next;
    private bool compact;

    /// <summary>The company name and VAT number at the top of every receipt.</summary>
    private void AddLetterhead()
    {
        Add(CompanyName, Title, align: StringAlignment.Center);
        Add($"VAT No. / 增值税号: {VatNumber}", align: StringAlignment.Center);
    }

    public static Receipt ForOrder(SavedOrder order)
    {
        var receipt = new Receipt();
        receipt.AddLetterhead();
        receipt.Add($"Order / 订单 #{order.Id}", Title);
        receipt.Add(order.CreatedAt.ToString("yyyy-MM-dd HH:mm"));
        receipt.Add(order.OrderType == "Takeaway" ? "外卖 / Takeaway" : "堂食 / Restaurant");
        if (order.OrderType == "Takeaway")
        {
            if (!string.IsNullOrWhiteSpace(order.CustomerName)) receipt.Add($"Name / 姓名: {order.CustomerName}");
            if (!string.IsNullOrWhiteSpace(order.PhoneNumber)) receipt.Add($"Phone / 电话: {order.PhoneNumber}");
        }
        else if (order.TableNumber.HasValue)
        {
            receipt.Add($"Table / 桌号: {order.TableNumber}", Title);
        }
        receipt.Rule();

        foreach (var line in order.Lines)
            receipt.AddPricedLine(line);

        receipt.Rule();
        receipt.Add("Subtotal / 小计", right: $"£{order.Subtotal:0.00}");
        if (order.Discount > 0)
            receipt.Add($"Discount / 优惠 {order.DiscountPercent:0.#}% (food)", right: $"-£{order.Discount:0.00}");
        if (order.ServiceCharge > 0)
            receipt.Add($"Service / 服务费 {order.ServicePercent:0.#}%", right: $"+£{order.ServiceCharge:0.00}");
        receipt.Add("TOTAL / 合计", Title, $"£{order.Total:0.00}");
        if (!string.IsNullOrWhiteSpace(order.Note))
        {
            foreach (var noteLine in $"Note / 备注: {order.Note}".Split('\n'))
                receipt.Add(noteLine.TrimEnd('\r'));
        }
        receipt.Add("Thank you / 谢谢", align: StringAlignment.Center);
        return receipt;
    }

    private void AddPricedLine(CartLine line)
    {
        Add(line.Item.FullName, Item);
        Add($"{line.Quantity} x £{line.UnitPrice:0.00}", Item, $"£{line.UnitPrice * line.Quantity:0.00}");
        foreach (var extra in line.Extras)
        {
            var count = extra.Quantity * line.Quantity;
            Add($"    → {extra.Item.FullName}" + (count > 1 ? $" (x{count})" : ""),
                right: extra.UnitPrice > 0 ? $"£{extra.UnitPrice * count:0.00}" : "");
        }
    }

    public static Receipt? ForFoodOrder(SavedOrder order)
    {
        var foodLines = order.Lines.Where(line => !Categories.IsDrink(line.Item.Category)).ToList();
        if (foodLines.Count == 0) return null;

        var receipt = new Receipt();
        receipt.AddLetterhead();
        receipt.Add($"Food order / 菜品订单 #{order.Id}", Title);
        receipt.Add(order.CreatedAt.ToString("yyyy-MM-dd HH:mm"));
        if (order.OrderType == "Takeaway")
        {
            if (!string.IsNullOrWhiteSpace(order.CustomerName)) receipt.Add($"Name / 姓名: {order.CustomerName}");
            if (!string.IsNullOrWhiteSpace(order.PhoneNumber)) receipt.Add($"Phone / 电话: {order.PhoneNumber}");
        }
        else if (order.TableNumber.HasValue)
        {
            receipt.Add($"Table / 桌号: {order.TableNumber}", Title);
        }
        receipt.Rule();

        foreach (var line in foodLines)
        {
            receipt.Add($"{line.Quantity} x {line.Item.FullName}", Item);
            foreach (var extra in line.Extras)
                receipt.Add($"    → {extra.Item.FullName}" + (extra.Quantity > 1 ? $" (x{extra.Quantity})" : ""), Item);
        }
        if (!string.IsNullOrWhiteSpace(order.Note))
        {
            foreach (var noteLine in $"Note / 备注: {order.Note}".Split('\n'))
                receipt.Add(noteLine.TrimEnd('\r'));
        }
        return receipt;
    }

    public static Receipt ForOpenTable(int table, IReadOnlyList<SavedOrder> orders)
    {
        var receipt = new Receipt();
        receipt.AddLetterhead();
        receipt.Add("Customer receipt / 顾客小票", Title, align: StringAlignment.Center);
        receipt.Add($"Table / 桌号: {table}", Title);
        receipt.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        receipt.Rule();

        foreach (var order in orders)
        {
            receipt.Add($"Order / 订单 #{order.Id}", Item);
            foreach (var line in order.Lines)
                receipt.AddPricedLine(line);
            if (!string.IsNullOrWhiteSpace(order.Note))
            {
                foreach (var noteLine in $"Note / 备注: {order.Note}".Split('\n'))
                    receipt.Add(noteLine.TrimEnd('\r'));
            }
        }

        var subtotal = orders.Sum(order => order.Subtotal);
        var discount = orders.Sum(order => order.Discount);
        var serviceCharge = orders.Sum(order => order.ServiceCharge);
        var total = orders.Sum(order => order.Total);
        receipt.Rule();
        receipt.Add("Subtotal / 小计", right: $"£{subtotal:0.00}");
        if (discount > 0)
            receipt.Add("Discount / 优惠 (food)", right: $"-£{discount:0.00}");
        if (serviceCharge > 0)
            receipt.Add("Service / 服务费", right: $"+£{serviceCharge:0.00}");
        receipt.Add("TOTAL / 合计", Title, $"£{total:0.00}");
        receipt.Add("Thank you / 谢谢", align: StringAlignment.Center);
        return receipt;
    }

    public static Receipt ForEndOfDay(EndOfDay day)
    {
        var receipt = new Receipt();
        receipt.AddLetterhead();
        receipt.Add("End of day / 日结", Title, align: StringAlignment.Center);
        receipt.Add(day.Date.ToString("yyyy-MM-dd"), Item, align: StringAlignment.Center);
        receipt.Add("Printed / 打印: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        receipt.Rule();

        receipt.Add("Restaurant / 堂食", Item);
        receipt.Add($"{Orders(day.DineInCount)} / 单", right: $"£{day.DineInTotal:0.00}");
        receipt.Add("Takeaway / 外卖", Item);
        receipt.Add($"{Orders(day.TakeawayCount)} / 单", right: $"£{day.TakeawayTotal:0.00}");
        receipt.Rule();

        receipt.Add($"TOTAL / 合计 ({day.Count})", Title, $"£{day.Total:0.00}");
        // Both are already counted in the total above; they are listed for the record.
        receipt.Add("Discounts given / 已减优惠", right: $"£{day.Discounts:0.00}");
        receipt.Add("Service charge incl. / 含服务费", right: $"£{day.ServiceCharges:0.00}");

        if (day.UnpaidCount > 0)
        {
            receipt.Rule();
            receipt.Add("Unpaid / 未结账", Item, $"£{day.UnpaidTotal:0.00}");
            receipt.Add($"Tables / 桌号: {day.UnpaidTables}");
        }
        if (day.Unreadable > 0)
        {
            receipt.Rule();
            receipt.Add($"WARNING: {day.Unreadable} order file(s) could not be read and are NOT in these totals.", Item);
        }
        return receipt;
    }

    internal static string Orders(int count) => count == 1 ? "1 order" : $"{count} orders";

    public static Receipt TestPage(string printer)
    {
        var receipt = new Receipt();
        receipt.Add("NEWERA POS 打印测试", Title, align: StringAlignment.Center);
        receipt.Add("Printer: " + printer);
        receipt.Add("打印机测试成功 / Printer test");
        return receipt;
    }

    public void Print(string printer, string documentName, bool compact = false, int copies = 1)
    {
        if (copies < 1) throw new ArgumentOutOfRangeException(nameof(copies));
        this.compact = compact;
        for (var copy = 1; copy <= copies; copy++)
        {
            using var document = new PrintDocument
            {
                DocumentName = copies == 1 ? documentName : $"{documentName} {copy}"
            };
            document.PrinterSettings.PrinterName = printer;
            document.BeginPrint += (_, _) => next = 0;
            document.PrintPage += PrintPage;
            document.Print();
        }
    }

    private void Add(string text, Font? font = null, string right = "", StringAlignment align = StringAlignment.Near) =>
        rows.Add(new Row(text, font ?? Body, right, align));

    private void Rule() => rows.Add(new Row("", Body, Rule: true));

    private void PrintPage(object sender, PrintPageEventArgs e)
    {
        // The drawing origin is the printable area, which on receipt paper is narrower than the page.
        // Some drivers report a printable area larger than the chosen paper, so take the smaller.
        var paper = e.PageSettings.PrintableArea;
        var landscape = e.PageSettings.Landscape;
        var width = Math.Min(e.PageBounds.Width, landscape ? paper.Height : paper.Width) - 8;
        var height = Math.Min(e.PageBounds.Height, landscape ? paper.Width : paper.Height);
        var g = e.Graphics!;
        float x = 4;
        float y = 4;

        for (; next < rows.Count; next++)
        {
            var row = rows[next];
            using var compactFont = compact
                ? new Font(row.Font.FontFamily, row.Font.Size * 0.6F, row.Font.Style, row.Font.Unit)
                : null;
            var font = compactFont ?? row.Font;
            var rightWidth = row.Right.Length == 0 ? 0 : g.MeasureString(row.Right, font).Width + 2;
            var textWidth = (int)Math.Max(1, width - rightWidth);
            var rowHeight = row.Rule ? 8 : g.MeasureString(row.Text, font, textWidth).Height + 3;
            if (y + rowHeight > height && y > 4)
            {
                e.HasMorePages = true;
                return;
            }

            if (row.Rule)
            {
                g.DrawLine(Pens.Black, x, y + 4, x + width, y + 4);
            }
            else
            {
                using var format = new StringFormat { Alignment = row.Align };
                g.DrawString(row.Text, font, Brushes.Black, new RectangleF(x, y, textWidth, rowHeight), format);
                if (row.Right.Length > 0)
                    g.DrawString(row.Right, font, Brushes.Black, x + width - rightWidth, y);
            }
            y += rowHeight;
        }
        e.HasMorePages = false;
    }
}
