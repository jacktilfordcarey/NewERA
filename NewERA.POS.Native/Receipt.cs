using System.Drawing.Printing;

namespace NewERA.POS.Native;

/// <summary>Prints lines of text, wrapping to the paper width and continuing onto further pages.</summary>
internal sealed class Receipt
{
    private sealed record Row(string Text, Font Font, string Right = "", StringAlignment Align = StringAlignment.Near, bool Rule = false, float Indent = 0);

    private static readonly Font Small = new("Microsoft YaHei", 9, FontStyle.Regular);
    private static readonly Font Body = new("Microsoft YaHei", 11, FontStyle.Regular);
    private static readonly Font Item = new("Microsoft YaHei", 15, FontStyle.Bold);
    private static readonly Font Title = new("Microsoft YaHei", 17, FontStyle.Bold);
    // The table number or takeaway at the top of the front-of-house and kitchen slips.
    private static readonly Font ServiceHeading = new("Microsoft YaHei", 15, FontStyle.Bold);
    private static readonly Font CustomerName = new("Microsoft YaHei", 13, FontStyle.Bold);

    private const float Indent = 20;
    private const float CustomerScale = 1.15F;

    private const string CompanyName = "NEWERA Brighton Ltd";
    private const string VatNumber = "246648184";

    private readonly List<Row> rows = [];
    private int next;
    private bool compact;
    private float scale = 1;

    /// <summary>The company name and VAT number at the top of every receipt.</summary>
    private void AddLetterhead(string vatLabel, Font? nameFont = null)
    {
        Add(CompanyName, nameFont ?? Item, align: StringAlignment.Center);
        Add($"{vatLabel}: {VatNumber}", align: StringAlignment.Center);
    }

    /// <summary>Front-of-house staff slip: Chinese names with English in small, and the total.</summary>
    public static Receipt ForStaff(SavedOrder order, bool updated = false, bool reprint = false)
    {
        var receipt = new Receipt();
        receipt.AddServiceHeader(order, updated ? DateTime.Now : order.CreatedAt);
        if (updated)
            receipt.Add(order.Cancelled ? "订单取消 CANCELLED" : "改单 UPDATED", Title, align: StringAlignment.Center);
        if (reprint)
            receipt.AddReprintMark();
        foreach (var line in order.Lines)
            receipt.AddDish(line);
        receipt.AddNote(order.Note, "备注 / Note");
        receipt.Rule();
        receipt.Add("合计 / TOTAL", Item, $"£{order.Total:0.00}");
        return receipt;
    }

    /// <summary>Kitchen slip: food only, with no prices. Null when the order is only drinks.</summary>
    public static Receipt? ForKitchen(SavedOrder order, bool reprint = false)
    {
        var foodLines = order.Lines.Where(line => !Categories.IsDrink(line.Item.Category)).ToList();
        if (foodLines.Count == 0) return null;

        var receipt = new Receipt();
        receipt.AddServiceHeader(order, order.CreatedAt);
        if (reprint)
            receipt.AddReprintMark();
        foreach (var line in foodLines)
            receipt.AddDish(line);
        receipt.AddNote(order.Note, "备注 / Note");
        return receipt;
    }

    // So that nobody cooks or serves the same order twice.
    private void AddReprintMark() => Add("重打 REPRINT", Title, align: StringAlignment.Center);

    /// <summary>Kitchen slip for a changed order: only what is different. Null when the kitchen has nothing to do.</summary>
    public static Receipt? ForKitchenChanges(SavedOrder before, SavedOrder after)
    {
        var changes = KitchenChanges.Between(before.Lines, after.Lines);
        var hasFood = before.Lines.Concat(after.Lines).Any(line => !Categories.IsDrink(line.Item.Category));
        var noteChanged = before.Note != after.Note;
        if (changes.Count == 0 && !(noteChanged && hasFood)) return null;

        var receipt = new Receipt();
        receipt.AddServiceHeader(after, DateTime.Now);
        receipt.Add(after.Cancelled ? "订单取消 CANCELLED" : "改单 CHANGE", Title, align: StringAlignment.Center);
        foreach (var change in changes)
        {
            receipt.Add(change.Kind switch
            {
                ChangeKind.Cancel => "✕ 取消 CANCEL",
                ChangeKind.Add => "＋ 加菜 ADD",
                _ => "改 ALTER"
            }, Title);
            if (change.Was is { } was)
            {
                receipt.Add("不是加菜 / not an extra dish");
                receipt.AddBilingual($"{change.Quantity} x ", change.Line.Item);
                receipt.AddExtras("原 WAS:", was, change.Quantity);
                receipt.AddExtras("现 NOW:", change.Line, change.Quantity);
            }
            else
            {
                receipt.AddDish(change.Line, change.Quantity);
            }
            receipt.Rule();
        }
        if (noteChanged && string.IsNullOrWhiteSpace(after.Note))
            receipt.Add("备注取消 / Note removed", Item);
        else
            receipt.AddNote(after.Note, noteChanged ? "新备注 / New note" : "备注 / Note");
        return receipt;
    }

    /// <summary>The customer's receipt for one order.</summary>
    public static Receipt ForCustomer(SavedOrder order) => ForCustomer([order], order.CreatedAt);

    /// <summary>One customer receipt covering every unpaid order on a table.</summary>
    public static Receipt ForOpenTable(IReadOnlyList<SavedOrder> orders) => ForCustomer(orders, DateTime.Now);

    /// <summary>English only, with every item priced, the VAT number and the totals.</summary>
    private static Receipt ForCustomer(IReadOnlyList<SavedOrder> orders, DateTime time)
    {
        var receipt = new Receipt { scale = CustomerScale };
        receipt.AddLetterhead("VAT No.", CustomerName);
        receipt.Add(time.ToString("yyyy-MM-dd HH:mm"));
        receipt.Add("Order: " + string.Join(", ", orders.Select(order => $"#{order.Id}")));
        var first = orders[0];
        if (first.OrderType == "Takeaway")
        {
            receipt.Add("Takeaway", Item);
            if (!string.IsNullOrWhiteSpace(first.CustomerName)) receipt.Add($"Name: {first.CustomerName}");
            if (!string.IsNullOrWhiteSpace(first.PhoneNumber)) receipt.Add($"Phone: {first.PhoneNumber}");
        }
        else if (first.TableNumber.HasValue)
        {
            receipt.Add($"Table: {first.TableNumber}", Item);
        }
        receipt.Rule();

        foreach (var order in orders)
        {
            foreach (var line in order.Lines)
                receipt.AddPricedLine(line);
            receipt.AddNote(order.Note, "Note");
        }
        receipt.Rule();

        var discount = orders.Sum(order => order.Discount);
        // The service charge is shown to customers as "VAT".
        var vat = orders.Sum(order => order.ServiceCharge);
        if (discount > 0 || vat > 0)
            receipt.Add("Subtotal", right: $"£{orders.Sum(order => order.Subtotal):0.00}");
        if (discount > 0)
            receipt.Add("Discount", right: $"-£{discount:0.00}");
        if (vat > 0)
            receipt.Add("VAT", right: $"£{vat:0.00}");
        receipt.Add("TOTAL", Item, $"£{orders.Sum(order => order.Total):0.00}");
        receipt.Add("Thank you!", align: StringAlignment.Center);
        return receipt;
    }

    /// <summary>Takeaway or the table number in bold, then the time and any takeaway details.</summary>
    private void AddServiceHeader(SavedOrder order, DateTime time)
    {
        var takeaway = order.OrderType == "Takeaway";
        Add(takeaway ? "外卖 TAKEAWAY" : $"桌号 TABLE {order.TableNumber}", ServiceHeading, align: StringAlignment.Center);
        Add($"#{order.Id}   {time:yyyy-MM-dd HH:mm}", align: StringAlignment.Center);
        if (takeaway)
        {
            if (!string.IsNullOrWhiteSpace(order.CustomerName)) Add($"姓名 / Name: {order.CustomerName}");
            if (!string.IsNullOrWhiteSpace(order.PhoneNumber)) Add($"电话 / Phone: {order.PhoneNumber}");
        }
        Rule();
    }

    private void AddDish(CartLine line, int? quantity = null)
    {
        var portions = quantity ?? line.Quantity;
        AddBilingual($"{portions} x ", line.Item);
        foreach (var extra in line.Extras)
            AddExtra(extra, portions);
    }

    private void AddExtra(CartLine extra, int portions)
    {
        var count = extra.Quantity * portions;
        AddBilingual("→ ", extra.Item, count > 1 ? $" (x{count})" : "", Indent);
    }

    /// <summary>The add-ons of one version of a changed dish.</summary>
    private void AddExtras(string label, CartLine line, int portions)
    {
        Add(line.Extras.Count == 0 ? $"{label} 无 none" : label);
        foreach (var extra in line.Extras)
            AddExtra(extra, portions);
    }

    /// <summary>The Chinese name in large type, with the English name in small underneath.</summary>
    private void AddBilingual(string prefix, MenuItem item, string suffix = "", float indent = 0)
    {
        var chinese = string.IsNullOrWhiteSpace(item.NameZh) ? EnglishItemName(item) : item.NameZh.Trim();
        Add(prefix + chinese + suffix, Item, indent: indent);
        var english = item.NameEn.Trim();
        if (english.Length > 0 && english != chinese) Add(english, Small, indent: indent + Indent);
    }

    private void AddPricedLine(CartLine line)
    {
        Add($"{line.Quantity} x {EnglishItemName(line.Item)}", right: $"£{line.UnitPrice * line.Quantity:0.00}");
        foreach (var extra in line.Extras)
        {
            var count = extra.Quantity * line.Quantity;
            var amount = extra.UnitPrice * count;
            Add($"→ {EnglishItemName(extra.Item)}" + (count > 1 ? $" (x{count})" : ""),
                right: amount == 0 ? "" : $"£{amount:0.00}", indent: Indent);
        }
    }

    private void AddNote(string note, string label)
    {
        if (string.IsNullOrWhiteSpace(note)) return;
        foreach (var noteLine in $"{label}: {note}".Split('\n'))
            Add(noteLine.TrimEnd('\r'));
    }

    private static string EnglishItemName(MenuItem item) =>
        !string.IsNullOrWhiteSpace(item.NameEn) ? item.NameEn.Trim()
        : !string.IsNullOrWhiteSpace(item.Code) ? $"Item {item.Code.Trim()}"
        : "Item";

    public static Receipt ForEndOfDay(EndOfDay day)
    {
        var receipt = new Receipt();
        receipt.AddLetterhead("VAT No. / 增值税号");
        receipt.Add("End of day / 日结", Title, align: StringAlignment.Center);
        receipt.Add(day.Date.ToString("yyyy-MM-dd"), Item, align: StringAlignment.Center);
        receipt.Add("Printed / 打印: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        receipt.Rule();

        receipt.Add("Restaurant / 堂食", Item);
        receipt.Add($"{Orders(day.DineInCount)} / 单", right: $"£{day.DineInTotal:0.00}");
        receipt.Add("Takeaway / 外卖", Item);
        receipt.Add($"{Orders(day.TakeawayCount)} / 单", right: $"£{day.TakeawayTotal:0.00}");
        receipt.Rule();

        receipt.Add("TOTAL / 合计", Item, $"£{day.Total:0.00}");
        receipt.Add($"{Orders(day.Count)} / 单");
        // All are already counted in the total above; they are listed for the record.
        receipt.Add($"Drinks / 饮品 ({day.DrinkCount})", right: $"£{day.DrinksTotal:0.00}");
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

    private void Add(string text, Font? font = null, string right = "", StringAlignment align = StringAlignment.Near, float indent = 0) =>
        rows.Add(new Row(text, font ?? Body, right, align, Indent: indent));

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
            var factor = scale * (compact ? 0.6F : 1);
            using var resized = factor == 1
                ? null
                : new Font(row.Font.FontFamily, row.Font.Size * factor, row.Font.Style, row.Font.Unit);
            var font = resized ?? row.Font;
            var rightWidth = row.Right.Length == 0 ? 0 : g.MeasureString(row.Right, font).Width + 2;
            var textWidth = (int)Math.Max(1, width - rightWidth - row.Indent);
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
                g.DrawString(row.Text, font, Brushes.Black, new RectangleF(x + row.Indent, y, textWidth, rowHeight), format);
                if (row.Right.Length > 0)
                    g.DrawString(row.Right, font, Brushes.Black, x + width - rightWidth, y);
            }
            y += rowHeight;
        }
        e.HasMorePages = false;
    }
}
