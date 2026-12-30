namespace NewERA.POS.Server;

// The menu and its categories.
public sealed partial class PosStore
{
    private static MenuData Menu(Db db) => new()
    {
        Categories = db.Query("SELECT name FROM categories ORDER BY position", r => r.GetString(0)),
        Items = db.Query("""
            SELECT id, version, code, name_en, name_zh, category, price_pence
            FROM menu_items ORDER BY position, id
            """, ReadItem)
    };

    private static MenuItem ReadItem(Microsoft.Data.Sqlite.SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Version = r.GetInt32(1),
        Code = r.GetString(2),
        NameEn = r.GetString(3),
        NameZh = r.GetString(4),
        Category = r.GetString(5),
        Price = Money.FromPence(r.GetInt64(6))
    };

    private static MenuItem? FindItem(Db db, long id) =>
        db.Query("SELECT id, version, code, name_en, name_zh, category, price_pence FROM menu_items WHERE id = @p0", ReadItem, id)
            .SingleOrDefault();

    public MenuItem AddItem(AddItemRequest request)
    {
        var item = Checked(request.Item);
        var hash = Hash(request.Item);
        return ChangeMenu(db =>
        {
            if (Request(db, request.RequestId) is { } earlier)
            {
                var added = FindItem(db, earlier.ItemId ?? 0);
                if (added == null) return item;
                // The till changed the form before retrying: the same dish takes the new details.
                if (earlier.Hash != hash)
                {
                    SetItem(db, added.Id, item);
                    db.Execute("UPDATE requests SET hash = @p1 WHERE id = @p0", request.RequestId, hash);
                }
                return FindItem(db, added.Id)!;
            }
            AddCategory(db, item.Category);
            var id = InsertItem(db, item);
            Remember(db, request.RequestId, hash, itemId: id);
            return FindItem(db, id)!;
        });
    }

    public MenuItem UpdateItem(MenuItem request)
    {
        var item = Checked(request);
        return ChangeMenu(db =>
        {
            var current = FindItem(db, item.Id)
                ?? throw Refuse(ErrorCodes.ItemChanged, "This dish was deleted on the other till.");
            var same = current.Code == item.Code && current.NameEn == item.NameEn && current.NameZh == item.NameZh &&
                       current.Category == item.Category && current.Price == item.Price;
            if (current.Version != item.Version)
                return same ? current : throw Refuse(ErrorCodes.ItemChanged, "This dish was changed on the other till.");
            SetItem(db, item.Id, item);
            return FindItem(db, item.Id)!;
        });
    }

    private static void SetItem(Db db, int id, MenuItem item)
    {
        AddCategory(db, item.Category);
        db.Execute("""
            UPDATE menu_items SET version = version + 1, code = @p1, name_en = @p2, name_zh = @p3, category = @p4, price_pence = @p5
            WHERE id = @p0
            """, id, item.Code, item.NameEn, item.NameZh, item.Category, Money.ToPence(item.Price));
    }

    public bool DeleteItem(int id, int version) => ChangeMenu(db =>
    {
        if (FindItem(db, id) is not { } current) return true;
        if (current.Version != version) throw Refuse(ErrorCodes.ItemChanged, "This dish was changed on the other till.");
        db.Execute("DELETE FROM menu_items WHERE id = @p0", id);
        return true;
    });

    private static MenuItem Checked(MenuItem? item)
    {
        if (item == null) throw Invalid("The dish is missing.");
        if (string.IsNullOrWhiteSpace(item.NameZh) && string.IsNullOrWhiteSpace(item.NameEn))
            throw Invalid("A dish needs a Chinese or English name.");
        if (item.Price is < 0 or > MaximumPrice) throw Invalid("The price is not valid.");
        return new MenuItem
        {
            Id = item.Id,
            Version = item.Version,
            Code = item.Code?.Trim() ?? "",
            NameEn = item.NameEn?.Trim() ?? "",
            NameZh = item.NameZh?.Trim() ?? "",
            Category = item.Category?.Trim() ?? "",
            Price = item.Price
        };
    }

    private static void AddCategory(Db db, string name)
    {
        if (name.Length == 0) return;
        db.Execute("INSERT OR IGNORE INTO categories (name, position) SELECT @p0, COALESCE(MAX(position), 0) + 1 FROM categories", name);
    }

    private static long InsertItem(Db db, MenuItem item) => db.Insert("""
        INSERT INTO menu_items (version, position, code, name_en, name_zh, category, price_pence)
        SELECT 1, COALESCE(MAX(position), 0) + 1, @p0, @p1, @p2, @p3, @p4 FROM menu_items
        """, item.Code, item.NameEn, item.NameZh, item.Category, Money.ToPence(item.Price));
}
