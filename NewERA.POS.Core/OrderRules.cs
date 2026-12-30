namespace NewERA.POS;

// In the order the kitchen should read them.
public enum ChangeKind { Cancel, Change, Add }

/// <summary>Something the kitchen has to do differently. <paramref name="Was"/> is the old version of a changed dish.</summary>
public sealed record DishChange(ChangeKind Kind, int Quantity, CartLine Line, CartLine? Was = null);

public static class KitchenChanges
{
    public static List<DishChange> Between(IEnumerable<CartLine> before, IEnumerable<CartLine> after)
    {
        // Dishes that are the same before and after cancel out, however they are split into lines.
        var net = after.Select(line => (Line: line, line.Quantity))
            .Concat(before.Select(line => (Line: line, Quantity: -line.Quantity)))
            .Where(x => !Categories.IsDrink(x.Line.Item.Category))
            .GroupBy(x => Version(x.Line))
            .Select(group => (group.First().Line, Quantity: group.Sum(x => x.Quantity)))
            .ToList();
        var removed = net.Where(x => x.Quantity < 0).Select(x => (x.Line, Quantity: -x.Quantity)).ToList();

        var changes = new List<DishChange>();
        foreach (var (line, quantity) in net.Where(x => x.Quantity > 0))
        {
            var remaining = quantity;
            // The same dish with different add-ons is a change to it, not another one to cook.
            for (var index = 0; index < removed.Count && remaining > 0; index++)
            {
                var (was, count) = removed[index];
                if (count == 0 || Dish(was) != Dish(line)) continue;
                var changed = Math.Min(count, remaining);
                changes.Add(new DishChange(ChangeKind.Change, changed, line, was));
                removed[index] = (was, count - changed);
                remaining -= changed;
            }
            if (remaining > 0) changes.Add(new DishChange(ChangeKind.Add, remaining, line));
        }
        changes.AddRange(removed.Where(x => x.Quantity > 0).Select(x => new DishChange(ChangeKind.Cancel, x.Quantity, x.Line)));
        return changes.OrderBy(change => change.Kind).ToList();
    }

    private static string Dish(CartLine line) => $"{line.Item.Code}\n{line.Item.NameZh}\n{line.Item.NameEn}";

    private static string Version(CartLine line) =>
        Dish(line) + string.Concat(line.Extras.Select(extra => $"\n{extra.Quantity} x {Dish(extra)}").Order());
}

/// <summary>The figures on the end-of-day receipt.</summary>
public sealed record EndOfDay(
    DateTime Date,
    int DineInCount, decimal DineInTotal,
    int TakeawayCount, decimal TakeawayTotal,
    decimal Discounts, decimal ServiceCharges,
    int UnpaidCount, decimal UnpaidTotal, string UnpaidTables,
    int DrinkCount, decimal DrinksTotal,
    int Unreadable)
{
    public int Count => DineInCount + TakeawayCount;
    public decimal Total => DineInTotal + TakeawayTotal;

    /// <param name="dayOrders">Every order placed on <paramref name="date"/>.</param>
    /// <param name="openOrders">Every table bill that is still unpaid, whichever day it was placed.</param>
    public static EndOfDay For(DateTime date, IReadOnlyCollection<SavedOrder> dayOrders, IReadOnlyCollection<SavedOrder> openOrders, int unreadable)
    {
        dayOrders = dayOrders.Where(o => !o.Cancelled).ToList();
        var takeaways = dayOrders.Where(o => o.OrderType == "Takeaway").ToList();
        var dineIn = dayOrders.Where(o => o.OrderType != "Takeaway").ToList();
        var tables = openOrders.Where(o => o.TableNumber.HasValue).Select(o => o.TableNumber!.Value).Distinct().Order();
        return new EndOfDay(
            date.Date,
            dineIn.Count, dineIn.Sum(o => o.Total),
            takeaways.Count, takeaways.Sum(o => o.Total),
            dayOrders.Sum(o => o.Discount), dayOrders.Sum(o => o.ServiceCharge),
            openOrders.Count, openOrders.Sum(o => o.Total), string.Join(", ", tables),
            dayOrders.Sum(o => o.Lines.Where(line => Categories.IsDrink(line.Item.Category)).Sum(line => line.Quantity)),
            // At the prices charged, before any service charge. Drinks are never discounted.
            dayOrders.Sum(o => Bill.For(o.Lines, 0, 0).Drinks),
            unreadable);
    }
}

/// <summary>The search box on the end-of-day page.</summary>
public static class OrderSearch
{
    public static bool Matches(SavedOrder order, string query)
    {
        query = query.Trim();
        if (query.Length == 0) return true;

        // A number is an order number, a table number or part of a phone number; "#" means order number only.
        var digits = query.TrimStart('#').Replace(" ", "");
        if (digits.Length > 0 && digits.All(char.IsAsciiDigit))
        {
            if (int.TryParse(digits, out var number) && (order.Id == number || (!query.StartsWith('#') && order.TableNumber == number)))
                return true;
            return digits.Length >= 4 && order.PhoneNumber.Replace(" ", "").Contains(digits);
        }

        bool Has(string text) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
        if (order.OrderType == "Takeaway" && (Has("takeaway") || Has("外卖"))) return true;
        return Has(order.CustomerName) || Has(order.Note) ||
               order.Lines.SelectMany(line => line.Extras.Prepend(line)).Any(line =>
                   Has(line.Item.NameZh) || Has(line.Item.NameEn) || line.Item.Code.Trim().Equals(query, StringComparison.OrdinalIgnoreCase));
    }
}
