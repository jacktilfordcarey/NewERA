using System.Text.Json;

namespace NewERA.POS.Native;

/// <summary>Orders that were read from disk, and the files that could not be read.</summary>
internal sealed record LoadedOrders(List<SavedOrder> Orders, List<string> Unreadable);

/// <summary>Keeps each order in its own JSON file.</summary>
internal sealed class OrderStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string directory;

    public OrderStore(string directory)
    {
        this.directory = directory;
        Directory.CreateDirectory(directory);
    }

    private string PathFor(int id) => Path.Combine(directory, $"order-{id:D6}.json");

    public int NextId()
    {
        var max = 0;
        foreach (var file in Directory.GetFiles(directory, "order-*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file).Replace("order-", "");
            if (int.TryParse(name, out var id)) max = Math.Max(max, id);
        }
        return max + 1;
    }

    /// <summary>Writes through a temporary file, so a crash cannot leave a half-written order behind.</summary>
    public void Save(SavedOrder order)
    {
        var path = PathFor(order.Id);
        var temporary = Path.ChangeExtension(path, ".tmp");
        File.WriteAllText(temporary, JsonSerializer.Serialize(order, Options));
        File.Move(temporary, path, true);
    }

    /// <summary>
    /// Reads the orders whose files were written since <paramref name="since"/>. Paying an order rewrites
    /// its file, so this also finds an order that was placed earlier and settled later. Checking the file
    /// date first keeps this quick however many orders have built up.
    /// </summary>
    public LoadedOrders Load(DateTime since)
    {
        var loaded = new LoadedOrders([], []);
        foreach (var file in Directory.EnumerateFiles(directory, "order-*.json"))
        {
            if (File.GetLastWriteTime(file) < since) continue;
            try
            {
                if (JsonSerializer.Deserialize<SavedOrder>(File.ReadAllText(file)) is { } order)
                    loaded.Orders.Add(order);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                loaded.Unreadable.Add(Path.GetFileName(file));
            }
        }
        return loaded;
    }
}

/// <summary>The figures on the end-of-day receipt.</summary>
internal sealed record EndOfDay(
    DateTime Date,
    int DineInCount, decimal DineInTotal,
    int TakeawayCount, decimal TakeawayTotal,
    decimal Discounts, decimal ServiceCharges,
    int UnpaidCount, decimal UnpaidTotal, string UnpaidTables,
    int Unreadable)
{
    public int Count => DineInCount + TakeawayCount;
    public decimal Total => DineInTotal + TakeawayTotal;

    /// <param name="dayOrders">Every order placed on <paramref name="date"/>.</param>
    /// <param name="openOrders">Every table bill that is still unpaid, whichever day it was placed.</param>
    public static EndOfDay For(DateTime date, IReadOnlyCollection<SavedOrder> dayOrders, IReadOnlyCollection<SavedOrder> openOrders, int unreadable)
    {
        var takeaways = dayOrders.Where(o => o.OrderType == "Takeaway").ToList();
        var dineIn = dayOrders.Where(o => o.OrderType != "Takeaway").ToList();
        var tables = openOrders.Where(o => o.TableNumber.HasValue).Select(o => o.TableNumber!.Value).Distinct().Order();
        return new EndOfDay(
            date.Date,
            dineIn.Count, dineIn.Sum(o => o.Total),
            takeaways.Count, takeaways.Sum(o => o.Total),
            dayOrders.Sum(o => o.Discount), dayOrders.Sum(o => o.ServiceCharge),
            openOrders.Count, openOrders.Sum(o => o.Total), string.Join(", ", tables),
            unreadable);
    }
}
