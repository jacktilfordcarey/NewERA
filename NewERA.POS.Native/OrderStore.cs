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
