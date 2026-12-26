namespace NewERA.POS.Native;

public sealed class MenuItem
{
    public string Code { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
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
}

public sealed class SavedOrder
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string OrderType { get; set; } = "Restaurant";
    public string CustomerName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public int? TableNumber { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public string Note { get; set; } = "";
    public List<CartLine> Lines { get; set; } = [];
}

internal static class Categories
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
        "烈酒", "茶/咖啡", "白葡萄酒", "White Wines", "调饮"
    };

    public static bool IsDrink(string category) => Drinks.Contains(category);

    public static string Name(string category, bool english)
    {
        // Some imported names look like "炒面 (Fried Noodles", with no closing bracket.
        var parts = category.Split('(', 2);
        var chinese = parts[0].Trim();
        if (chinese.Length == 0) return category;
        if (!english) return chinese;
        if (Translations.TryGetValue(chinese, out var translated)) return translated;
        var bracketed = parts.Length > 1 ? parts[1].Trim().TrimEnd(')').Trim() : "";
        return bracketed.Length > 0 ? bracketed : chinese;
    }
}
