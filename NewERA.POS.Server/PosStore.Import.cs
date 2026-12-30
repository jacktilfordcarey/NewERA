using System.Text.Json;

namespace NewERA.POS.Server;

public sealed record ImportReport(int Categories, int MenuItems, int Orders, int Unpaid, List<string> Notes);

// The one-time move from the old menu.json and order files. The files are only ever read.
public sealed partial class PosStore
{
    private sealed record OldOrder(SavedOrder Order, DateTime Written);

    private static readonly JsonSerializerOptions OldFiles = new() { PropertyNameCaseInsensitive = true };

    /// <param name="hostFolder">The old POS folder of the host PC; its menu is the one kept.</param>
    /// <param name="secondFolder">A copy of the other till's POS folder. Its orders are given new numbers.</param>
    public ImportReport Import(string hostFolder, string? secondFolder = null)
    {
        var notes = new List<string>();
        var unreadable = new List<string>();

        var menu = ReadMenu(hostFolder, unreadable)
            ?? throw new InvalidOperationException(unreadable.Count > 0
                ? $"Nothing was imported. Could not read {unreadable[0]}"
                : $"There is no menu.json in {hostFolder}");
        var host = ReadOrders(hostFolder, unreadable);
        var second = new List<OldOrder>();
        if (secondFolder != null)
        {
            if (!Directory.Exists(secondFolder)) throw new InvalidOperationException($"There is no folder {secondFolder}");
            if (ReadMenu(secondFolder, unreadable) is { } other) Compare(menu, other, notes);
            second = ReadOrders(secondFolder, unreadable);
        }
        // Leaving an order out could lose an unpaid table, so it is all or nothing.
        if (unreadable.Count > 0)
            throw new InvalidOperationException("Nothing was imported. These files could not be read:" + Environment.NewLine + string.Join(Environment.NewLine, unreadable));

        var orders = Combine(host, second, notes);

        return ChangeOrders(db =>
        {
            if (db.Number("SELECT (SELECT COUNT(*) FROM meta WHERE key = 'imported') + (SELECT COUNT(*) FROM orders) + (SELECT COUNT(*) FROM menu_items)") > 0)
                throw new InvalidOperationException("Nothing was imported. The database already has data, and the import is only done once.");

            foreach (var category in menu.Categories.Concat(menu.Items.Select(item => item.Category)))
                AddCategory(db, category);
            foreach (var item in menu.Items)
                InsertItem(db, item);
            foreach (var order in orders)
                InsertOld(db, order);
            db.Execute("INSERT INTO meta (key, value) VALUES ('imported', @p0)", Time(clock()));
            menuRevision++;

            var report = new ImportReport((int)db.Number("SELECT COUNT(*) FROM categories"), menu.Items.Count,
                orders.Count, orders.Count(o => o.Order.Unpaid), notes);
            return report;
        });
    }

    private static MenuData? ReadMenu(string folder, List<string> unreadable)
    {
        var path = Path.Combine(folder, "menu.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<MenuData>(File.ReadAllText(path), OldFiles)
                ?? throw new JsonException("The file is empty.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            unreadable.Add($"{path}: {ex.Message}");
            return null;
        }
    }

    private static List<OldOrder> ReadOrders(string folder, List<string> unreadable)
    {
        var orders = new List<OldOrder>();
        var directory = Path.Combine(folder, "orders");
        if (!Directory.Exists(directory)) return orders;
        foreach (var file in Directory.GetFiles(directory, "order-*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var order = JsonSerializer.Deserialize<SavedOrder>(File.ReadAllText(file))
                    ?? throw new JsonException("The file is empty.");
                orders.Add(new OldOrder(order, File.GetLastWriteTime(file)));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                unreadable.Add($"{file}: {ex.Message}");
            }
        }
        return orders;
    }

    private static void Compare(MenuData host, MenuData second, List<string> notes)
    {
        static string Name(MenuItem item) => $"{item.Category} | {item.Code} {item.FullName}";
        var hostItems = host.Items.ToLookup(Name);
        var secondItems = second.Items.ToLookup(Name);
        foreach (var group in secondItems)
        {
            if (!hostItems.Contains(group.Key))
                notes.Add($"Menu: only on the second till, NOT imported: {group.Key} £{group.First().Price:0.00}");
            else if (hostItems[group.Key].First().Price != group.First().Price)
                notes.Add($"Menu: price differs, host kept: {group.Key} host £{hostItems[group.Key].First().Price:0.00}, second £{group.First().Price:0.00}");
        }
        foreach (var group in hostItems.Where(group => !secondItems.Contains(group.Key)))
            notes.Add($"Menu: only on the host, imported: {group.Key}");
    }

    /// <summary>The host's orders keep their numbers; the second till's follow on from them.</summary>
    private static List<OldOrder> Combine(List<OldOrder> host, List<OldOrder> second, List<string> notes)
    {
        var orders = host.ToList();
        var added = new List<OldOrder>();
        foreach (var other in second)
        {
            // The same number made at the same instant is one order, from a folder copied between the PCs.
            var index = orders.FindIndex(o => o.Order.Id == other.Order.Id && o.Order.CreatedAt == other.Order.CreatedAt);
            if (index < 0) added.Add(other);
            else
            {
                if (other.Written > orders[index].Written) orders[index] = other;
                notes.Add($"Order #{other.Order.Id} was on both PCs and was imported once, using the newer file.");
            }
        }

        var number = orders.Select(o => o.Order.Id).DefaultIfEmpty(0).Max();
        foreach (var order in added.OrderBy(o => o.Order.CreatedAt))
        {
            var old = order.Order.Id;
            order.Order.Id = ++number;
            var was = $"原单号 Old #{old}";
            order.Order.Note = string.IsNullOrWhiteSpace(order.Order.Note) ? was : $"{order.Order.Note}; {was}";
            notes.Add($"Second till order #{old} is now #{number}.");
            orders.Add(order);
        }
        return orders;
    }

    /// <summary>Keeps the amounts exactly as they were charged; nothing is worked out again.</summary>
    private void InsertOld(Db db, OldOrder old)
    {
        var order = old.Order;
        if (order.TableNumber is { } table)
            db.Execute("INSERT OR IGNORE INTO tables (number) VALUES (@p0)", table);
        db.Execute("""
            INSERT INTO orders (id, version, created_at, updated_at, order_type, customer_name, phone, table_number,
                subtotal_pence, discount_tenths, discount_pence, service_tenths, service_pence, total_pence,
                note, unpaid, paid_at, cancelled)
            VALUES (@p0, 1, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8, @p9, @p10, @p11, @p12, @p13, @p14, @p15, @p16)
            """,
            order.Id, Time(order.CreatedAt), Time(old.Written), order.OrderType == "Takeaway" ? "Takeaway" : "Restaurant",
            order.CustomerName ?? "", order.PhoneNumber ?? "", order.TableNumber,
            Money.ToPence(order.Subtotal), Money.ToTenths(order.DiscountPercent), Money.ToPence(order.Discount),
            Money.ToTenths(order.ServicePercent), Money.ToPence(order.ServiceCharge), Money.ToPence(order.Total),
            order.Note ?? "", order.Unpaid, order.PaidAt is { } paid ? Time(paid) : null, order.Cancelled);
        AddLines(db, order.Id, order.Lines);
    }
}
