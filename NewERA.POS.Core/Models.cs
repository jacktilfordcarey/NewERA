using System.Text.Json.Serialization;

namespace NewERA.POS;

public sealed class MenuItem
{
    /// <summary>Given by the server; codes and names are not unique. Zero on the copy kept in a saved order.</summary>
    public int Id { get; set; }

    /// <summary>Goes up on every edit, so one till cannot silently overwrite the other's.</summary>
    public int Version { get; set; }

    public string Code { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }

    /// <summary>Both names, or one if the other is missing or the same.</summary>
    [JsonIgnore]
    public string FullName => string.Join(" / ", new[] { NameZh, NameEn }.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
}

public sealed class MenuData
{
    public List<string> Categories { get; set; } = [];
    public List<MenuItem> Items { get; set; } = [];
}

public sealed class CartLine
{
    public MenuItem Item { get; set; } = new();
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// A price typed in for this order only. Null means the menu price. The menu item itself is
    /// never changed, so the next order starts from the menu price again.
    /// </summary>
    public decimal? PriceOverride { get; set; }

    /// <summary>The price charged for one: the override if there is one, otherwise the menu price.</summary>
    [JsonIgnore]
    public decimal UnitPrice => PriceOverride ?? Item.Price;

    /// <summary>Add-ons and "no / less" requests for this dish. Their quantities are per portion.</summary>
    public List<CartLine> Extras { get; set; } = [];
}

public sealed class SavedOrder
{
    public int Id { get; set; }

    /// <summary>Goes up on every save. A till's change is rejected if the order has moved on.</summary>
    public int Version { get; set; }

    public DateTime CreatedAt { get; set; }
    public string OrderType { get; set; } = "Restaurant";
    public string CustomerName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public int? TableNumber { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Discount { get; set; }
    public decimal ServicePercent { get; set; }
    public decimal ServiceCharge { get; set; }
    public decimal Total { get; set; }
    public string Note { get; set; } = "";
    public List<CartLine> Lines { get; set; } = [];

    /// <summary>
    /// True while a table's bill has not been paid. Takeaways, and orders saved before this
    /// field existed, read as false, so they never mark a table busy.
    /// </summary>
    public bool Unpaid { get; set; }
    public DateTime? PaidAt { get; set; }

    /// <summary>Every dish was removed, or the order was merged into another. Not counted in the day's figures.</summary>
    public bool Cancelled { get; set; }
}

/// <summary>
/// The amounts for an order. The discount applies to food only. The service charge applies to the whole
/// order, food and drinks, before the discount, so the same percentage of each matches on a food-only order.
/// </summary>
public readonly record struct Bill(decimal Subtotal, decimal Food, decimal Discount, decimal ServiceCharge)
{
    public decimal Drinks => Subtotal - Food;
    public decimal Total => Subtotal - Discount + ServiceCharge;

    public static Bill For(IEnumerable<CartLine> lines, decimal discountPercent, decimal servicePercent)
    {
        decimal subtotal = 0, food = 0;
        foreach (var line in lines)
        {
            var amount = (line.UnitPrice + line.Extras.Sum(extra => extra.UnitPrice * extra.Quantity)) * line.Quantity;
            subtotal += amount;
            if (!Categories.IsDrink(line.Item.Category)) food += amount;
        }
        return new Bill(subtotal, food, Percent(food, discountPercent), Percent(subtotal, servicePercent));
    }

    private static decimal Percent(decimal amount, decimal percent) =>
        Math.Round(amount * percent / 10m, MidpointRounding.AwayFromZero) / 10m;
}

public static class Categories
{
    private static readonly Dictionary<string, string> Translations = new(StringComparer.Ordinal)
    {
        ["午餐套餐"] = "Lunch Set Meals",
        ["鱼"] = "Fish",
        ["猪肉"] = "Pork",
        ["牛羊"] = "Beef & Lamb",
        ["鸡鸭"] = "Chicken & Duck",
        ["干锅"] = "Dry Pot",
        ["家常"] = "Home-style",
        ["凉菜"] = "Cold Dishes",
        ["海鲜"] = "Seafood",
        ["青菜"] = "Vegetables",
        ["甜品"] = "Desserts",
        ["主食"] = "Staples",
        ["家常小炒"] = "Home-style Stir-fry",
        ["汤"] = "Soup",
        ["牛"] = "Beef",
        ["日式豆腐"] = "Japanese Tofu",
        ["火锅"] = "Hot Pot",
        ["头盘"] = "Appetizers",
        ["鸡"] = "Chicken",
        ["炒面"] = "Fried Noodles",
        ["新菜"] = "New Dishes",
        ["套餐"] = "Set Meals",
        ["加"] = "Add-ons",
        ["免"] = "No / Less",
        ["鲜鱿"] = "Squid",
        ["汤（大）"] = "Large Soups",
        ["瓶装啤酒"] = "Bottled Beer",
        ["香槟/气泡酒"] = "Champagne / Sparkling",
        ["红葡萄酒"] = "Red Wines",
        ["桃红葡萄酒"] = "Rosé Wines",
        ["软饮料"] = "Soft Drinks",
        ["烈酒"] = "Spirits",
        ["茶/咖啡"] = "Tea / Coffee",
        ["白葡萄酒"] = "White Wines",
        ["调饮"] = "Mixers / Options"
    };

    private static readonly HashSet<string> Drinks = new(StringComparer.Ordinal)
    {
        "瓶装啤酒", "香槟/气泡酒", "红葡萄酒", "桃红葡萄酒", "软饮料",
        "烈酒", "茶/咖啡", "白葡萄酒", "White Wines", "调饮", "自制饮料"
    };

    /// <summary>The Chinese part of a name such as "汤 (Soup)".</summary>
    public static string Key(string category) => category.Split('(', 2)[0].Trim();

    /// <summary>A sub-category is named "parent > child", such as "外卖 > 汤 (Soup)".</summary>
    public static string? Parent(string category) =>
        category.IndexOf('>') is var at && at >= 0 ? category[..at].Trim() : null;

    public static bool IsDrink(string category)
    {
        var key = Key(category);
        var parentSeparator = key.LastIndexOf('>');
        if (parentSeparator >= 0) key = key[(parentSeparator + 1)..].Trim();
        return Drinks.Contains(key);
    }

    /// <summary>Add-ons and "no / less" requests, which belong to the dish ordered before them.</summary>
    public static bool IsModifier(string category) => Key(category) is "加" or "免";

    public static string Name(string category, bool english)
    {
        // Some imported names look like "炒面 (Fried Noodles", with no closing bracket.
        var parts = category[(category.IndexOf('>') + 1)..].Split('(', 2);
        var chinese = parts[0].Trim();
        if (chinese.Length == 0) return category;
        if (!english) return chinese;
        if (Translations.TryGetValue(chinese, out var translated)) return translated;
        var bracketed = parts.Length > 1 ? parts[1].Trim().TrimEnd(')').Trim() : "";
        return bracketed.Length > 0 ? bracketed : chinese;
    }
}
