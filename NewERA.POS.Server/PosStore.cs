using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace NewERA.POS.Server;

/// <summary>A request that was refused; nothing was saved.</summary>
public sealed class PosException(int status, ErrorResponse error) : Exception(error.Message)
{
    public int Status { get; } = status;
    public ErrorResponse Error { get; } = error;
}

/// <summary>
/// The only code that touches the database. Requests are handled one at a time, so order numbers,
/// version checks and "one order per table" cannot race between the two tills.
/// </summary>
public sealed partial class PosStore
{
    public const int TableCount = 25;
    // A table bill left unpaid for longer than this is no longer shown as busy.
    private const int OpenBillDays = 14;
    private const decimal MaximumPrice = 100000m;
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";

    private readonly string connectionString;
    private readonly Func<DateTime> clock;
    private readonly object gate = new();
    // Changes on every start, so tills reload after a restart or a restore.
    private readonly string boot = Guid.NewGuid().ToString("N");
    private long menuRevision, orderRevision;

    public PosStore(string databasePath, Func<DateTime>? clock = null)
    {
        this.clock = clock ?? (() => DateTime.Now);
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath))!;
        Directory.CreateDirectory(directory);
        connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, ForeignKeys = true }.ToString();
        CreateSchema();
    }

    private void CreateSchema()
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode = WAL";
            command.ExecuteNonQuery();
        }
        Transaction(db =>
        {
            db.Execute("""
                CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS categories (name TEXT PRIMARY KEY, position INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS menu_items (
                    id INTEGER PRIMARY KEY AUTOINCREMENT, version INTEGER NOT NULL, position INTEGER NOT NULL,
                    code TEXT NOT NULL, name_en TEXT NOT NULL, name_zh TEXT NOT NULL, category TEXT NOT NULL,
                    price_pence INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS tables (number INTEGER PRIMARY KEY);
                CREATE TABLE IF NOT EXISTS orders (
                    id INTEGER PRIMARY KEY AUTOINCREMENT, version INTEGER NOT NULL,
                    created_at TEXT NOT NULL, updated_at TEXT NOT NULL,
                    order_type TEXT NOT NULL CHECK (order_type IN ('Restaurant', 'Takeaway')),
                    customer_name TEXT NOT NULL, phone TEXT NOT NULL,
                    table_number INTEGER REFERENCES tables (number),
                    subtotal_pence INTEGER NOT NULL, discount_tenths INTEGER NOT NULL, discount_pence INTEGER NOT NULL,
                    service_tenths INTEGER NOT NULL, service_pence INTEGER NOT NULL, total_pence INTEGER NOT NULL,
                    note TEXT NOT NULL, unpaid INTEGER NOT NULL, paid_at TEXT, cancelled INTEGER NOT NULL);
                CREATE INDEX IF NOT EXISTS orders_created ON orders (created_at);
                CREATE INDEX IF NOT EXISTS orders_unpaid ON orders (unpaid, updated_at);
                CREATE TABLE IF NOT EXISTS order_lines (
                    id INTEGER PRIMARY KEY, order_id INTEGER NOT NULL REFERENCES orders (id),
                    parent_id INTEGER REFERENCES order_lines (id), quantity INTEGER NOT NULL,
                    code TEXT NOT NULL, name_en TEXT NOT NULL, name_zh TEXT NOT NULL, category TEXT NOT NULL,
                    menu_price_pence INTEGER NOT NULL, override_pence INTEGER);
                CREATE INDEX IF NOT EXISTS order_lines_order ON order_lines (order_id);
                CREATE TABLE IF NOT EXISTS requests (id TEXT PRIMARY KEY, hash TEXT NOT NULL, order_id INTEGER, item_id INTEGER);
                """);
            for (var table = 1; table <= TableCount; table++)
                db.Execute("INSERT OR IGNORE INTO tables (number) VALUES (@p0)", table);
            return true;
        });
    }

    private T Transaction<T>(Func<Db, T> work)
    {
        lock (gate)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var result = work(new Db(connection, transaction));
            transaction.Commit();
            return result;
        }
    }

    private T ChangeOrders<T>(Func<Db, T> work)
    {
        lock (gate)
        {
            var result = Transaction(work);
            orderRevision++;
            return result;
        }
    }

    private T ChangeMenu<T>(Func<Db, T> work)
    {
        lock (gate)
        {
            var result = Transaction(work);
            menuRevision++;
            return result;
        }
    }

    public SyncResponse Sync(string menuStamp, string ordersStamp)
    {
        lock (gate)
        {
            var menu = $"{boot}:{menuRevision}";
            // The date is included because old unpaid bills drop off without anything being saved.
            var orders = $"{boot}:{orderRevision}:{clock():yyyyMMdd}";
            return Transaction(db => new SyncResponse(menu, orders,
                menu == menuStamp ? null : Menu(db),
                orders == ordersStamp ? null : Open(db)));
        }
    }

    public DayResponse Day() => Transaction(db =>
    {
        var today = clock().Date;
        var dayOrders = Orders(db, "substr(created_at, 1, 10) = @p0", today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        dayOrders.Reverse();
        return new DayResponse(today, dayOrders, Open(db));
    });

    // Orders

    public SavedOrder Place(PlaceOrderRequest request)
    {
        var draft = Checked(request.Order);
        var hash = Hash(request.Order);
        return ChangeOrders(db =>
        {
            if (Replay(db, request.RequestId, hash) is { } saved) return saved;
            if (draft.Lines.Count == 0) throw Invalid("An order needs at least one item.");
            if (draft.Takeaway && draft.CustomerName.Length == 0) throw Invalid("A takeaway order needs a customer name.");
            if (!draft.Takeaway)
            {
                if (draft.TableNumber is not (>= 1 and <= TableCount)) throw Invalid("Choose a table.");
                var open = Open(db, draft.TableNumber);
                if (open.Count > 0)
                    throw Refuse(ErrorCodes.TableBusy, $"Table {draft.TableNumber} already has an order.", openOrders: open);
            }

            var bill = Bill.For(draft.Lines, draft.DiscountPercent, draft.ServicePercent);
            var now = Time(clock());
            var id = db.Insert("""
                INSERT INTO orders (version, created_at, updated_at, order_type, customer_name, phone, table_number,
                    subtotal_pence, discount_tenths, discount_pence, service_tenths, service_pence, total_pence,
                    note, unpaid, cancelled)
                VALUES (1, @p0, @p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8, @p9, @p10, @p11, @p12, 0)
                """,
                now, draft.Takeaway ? "Takeaway" : "Restaurant",
                draft.Takeaway ? draft.CustomerName : "", draft.Takeaway ? draft.PhoneNumber : "",
                draft.Takeaway ? null : draft.TableNumber,
                Money.ToPence(bill.Subtotal), Money.ToTenths(draft.DiscountPercent), Money.ToPence(bill.Discount),
                Money.ToTenths(draft.ServicePercent), Money.ToPence(bill.ServiceCharge), Money.ToPence(bill.Total),
                draft.Note, !draft.Takeaway);
            AddLines(db, id, draft.Lines);
            Remember(db, request.RequestId, hash, orderId: id);
            return Find(db, id)!;
        });
    }

    /// <summary>
    /// Saves the table's changed order under its own number. A table with several orders is combined into
    /// the first. Removing every line cancels the order.
    /// </summary>
    public SavedOrder ChangeTable(int table, ChangeTableRequest request)
    {
        var draft = Checked(request.Order);
        if (request.Expected is not { Count: > 0 }) throw Invalid("There is no order to change.");
        var hash = Hash(new { table, request.Expected, request.Order });
        return ChangeOrders(db =>
        {
            if (Replay(db, request.RequestId, hash) is { } saved) return saved;
            var open = Open(db, table);
            if (!Same(open, request.Expected))
                throw Refuse(ErrorCodes.OrderChanged, $"Table {table} was changed on the other till.",
                    Find(db, request.Expected.Min(o => o.Id)), open);

            var bill = Bill.For(draft.Lines, draft.DiscountPercent, draft.ServicePercent);
            var cancelled = draft.Lines.Count == 0;
            var now = Time(clock());
            var id = open[0].Id;
            db.Execute("""
                UPDATE orders SET version = version + 1, updated_at = @p1, subtotal_pence = @p2, discount_tenths = @p3,
                    discount_pence = @p4, service_tenths = @p5, service_pence = @p6, total_pence = @p7, note = @p8,
                    unpaid = @p9, cancelled = @p10
                WHERE id = @p0
                """,
                id, now, Money.ToPence(bill.Subtotal), Money.ToTenths(draft.DiscountPercent), Money.ToPence(bill.Discount),
                Money.ToTenths(draft.ServicePercent), Money.ToPence(bill.ServiceCharge), Money.ToPence(bill.Total),
                draft.Note, !cancelled, cancelled);
            db.Execute("DELETE FROM order_lines WHERE order_id = @p0", id);
            AddLines(db, id, draft.Lines);
            foreach (var merged in open.Skip(1))
                db.Execute("UPDATE orders SET version = version + 1, updated_at = @p1, unpaid = 0, cancelled = 1 WHERE id = @p0", merged.Id, now);
            Remember(db, request.RequestId, hash, orderId: id);
            return Find(db, id)!;
        });
    }

    /// <summary>Marks every open bill on the table as paid, provided they are still as the till showed them.</summary>
    public List<SavedOrder> PayTable(int table, PayTableRequest request)
    {
        if (request.Expected is not { Count: > 0 }) throw Invalid("There is no order to pay.");
        return ChangeOrders(db =>
        {
            var open = Open(db, table);
            if (Same(open, request.Expected))
            {
                var now = Time(clock());
                foreach (var order in open)
                    db.Execute("UPDATE orders SET version = version + 1, updated_at = @p1, unpaid = 0, paid_at = @p1 WHERE id = @p0", order.Id, now);
            }
            var paid = request.Expected.Select(o => Find(db, o.Id)).OfType<SavedOrder>().ToList();
            // Also true when this is a retry of a payment that already went through.
            var done = paid.Count == request.Expected.Count && request.Expected.All(expected =>
                paid.Any(o => o.Id == expected.Id && o.PaidAt != null && !o.Cancelled && o.Version == expected.Version + 1));
            return done
                ? paid
                : throw Refuse(ErrorCodes.OrderChanged, $"Table {table} was changed on the other till.",
                    Find(db, request.Expected.Min(o => o.Id)), open);
        });
    }

    /// <summary>
    /// Settles a request the till never got an answer to. Returns the order if it was saved. If not, the
    /// request is blocked, so that a copy still on its way cannot save it later.
    /// </summary>
    public SavedOrder? Abandon(string requestId) => Transaction(db =>
    {
        var request = Request(db, requestId);
        if (request == null) Remember(db, requestId, "");
        return request?.OrderId is { } id ? Find(db, id) : null;
    });

    private static bool Same(List<SavedOrder> open, List<OrderVersion> expected) =>
        open.Select(o => new OrderVersion(o.Id, o.Version)).SequenceEqual(expected.OrderBy(o => o.Id));

    private static OrderDraft Checked(OrderDraft? draft)
    {
        if (draft?.Lines == null) throw Invalid("The order is missing.");
        if (draft.DiscountPercent is < 0 or > 100 || draft.ServicePercent is < 0 or > 100)
            throw Invalid("A percentage must be from 0 to 100.");
        foreach (var line in draft.Lines)
        {
            CheckLine(line);
            foreach (var extra in line.Extras)
            {
                CheckLine(extra);
                if (extra.Extras.Count > 0) throw Invalid("An add-on cannot have add-ons.");
            }
        }
        return new OrderDraft
        {
            Takeaway = draft.Takeaway,
            TableNumber = draft.TableNumber,
            CustomerName = draft.CustomerName?.Trim() ?? "",
            PhoneNumber = draft.PhoneNumber?.Trim() ?? "",
            DiscountPercent = draft.DiscountPercent,
            ServicePercent = draft.ServicePercent,
            Note = draft.Note ?? "",
            Lines = draft.Lines
        };

        static void CheckLine(CartLine line)
        {
            if (line?.Item == null || line.Extras == null || line.Quantity is < 1 or > 10000)
                throw Invalid("An order line is not valid.");
            if (line.UnitPrice is < 0 or > MaximumPrice || line.Item.Price is < 0 or > MaximumPrice)
                throw Invalid("A price is not valid.");
        }
    }

    private static void AddLines(Db db, long orderId, List<CartLine> lines)
    {
        long Add(CartLine line, long? parent) => db.Insert("""
            INSERT INTO order_lines (order_id, parent_id, quantity, code, name_en, name_zh, category, menu_price_pence, override_pence)
            VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8)
            """,
            orderId, parent, line.Quantity, line.Item.Code ?? "", line.Item.NameEn ?? "", line.Item.NameZh ?? "",
            line.Item.Category ?? "", Money.ToPence(line.Item.Price),
            line.PriceOverride is { } price ? Money.ToPence(price) : null);

        foreach (var line in lines)
        {
            var id = Add(line, null);
            foreach (var extra in line.Extras) Add(extra, id);
        }
    }

    private List<SavedOrder> Open(Db db, int? table = null)
    {
        var since = Time(clock().AddDays(-OpenBillDays));
        return table == null
            ? Orders(db, "unpaid = 1 AND updated_at >= @p0", since)
            : Orders(db, "unpaid = 1 AND updated_at >= @p0 AND table_number = @p1", since, table);
    }

    private static SavedOrder? Find(Db db, long id) => Orders(db, "id = @p0", id).SingleOrDefault();

    /// <summary>Orders matching <paramref name="where"/>, lowest number first, with their lines.</summary>
    private static List<SavedOrder> Orders(Db db, string where, params object?[] values)
    {
        var orders = db.Query($"""
            SELECT id, version, created_at, order_type, customer_name, phone, table_number, subtotal_pence,
                discount_tenths, discount_pence, service_tenths, service_pence, total_pence, note, unpaid,
                paid_at, cancelled
            FROM orders WHERE {where} ORDER BY id
            """,
            r => new SavedOrder
            {
                Id = r.GetInt32(0),
                Version = r.GetInt32(1),
                CreatedAt = Time(r.GetString(2)),
                OrderType = r.GetString(3),
                CustomerName = r.GetString(4),
                PhoneNumber = r.GetString(5),
                TableNumber = r.IsDBNull(6) ? null : r.GetInt32(6),
                Subtotal = Money.FromPence(r.GetInt64(7)),
                DiscountPercent = Money.FromTenths(r.GetInt64(8)),
                Discount = Money.FromPence(r.GetInt64(9)),
                ServicePercent = Money.FromTenths(r.GetInt64(10)),
                ServiceCharge = Money.FromPence(r.GetInt64(11)),
                Total = Money.FromPence(r.GetInt64(12)),
                Note = r.GetString(13),
                Unpaid = r.GetBoolean(14),
                PaidAt = r.IsDBNull(15) ? null : Time(r.GetString(15)),
                Cancelled = r.GetBoolean(16)
            }, values);

        var byId = orders.ToDictionary(o => (long)o.Id);
        var lines = new Dictionary<long, CartLine>();
        var rows = db.Query($"""
            SELECT id, order_id, parent_id, quantity, code, name_en, name_zh, category, menu_price_pence, override_pence
            FROM order_lines WHERE order_id IN (SELECT id FROM orders WHERE {where}) ORDER BY id
            """,
            r => (Id: r.GetInt64(0), Order: r.GetInt64(1), Parent: r.IsDBNull(2) ? (long?)null : r.GetInt64(2),
                Line: new CartLine
                {
                    Quantity = r.GetInt32(3),
                    Item = new MenuItem
                    {
                        Code = r.GetString(4),
                        NameEn = r.GetString(5),
                        NameZh = r.GetString(6),
                        Category = r.GetString(7),
                        Price = Money.FromPence(r.GetInt64(8))
                    },
                    PriceOverride = r.IsDBNull(9) ? null : Money.FromPence(r.GetInt64(9))
                }), values);
        foreach (var row in rows)
        {
            lines[row.Id] = row.Line;
            if (row.Parent is { } parent) lines[parent].Extras.Add(row.Line);
            else byId[row.Order].Lines.Add(row.Line);
        }
        return orders;
    }

    // Requests, so that a retry never saves anything twice.

    private sealed record RequestRow(string Hash, long? OrderId, long? ItemId);

    private static RequestRow? Request(Db db, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw Invalid("The request has no id.");
        return db.Query("SELECT hash, order_id, item_id FROM requests WHERE id = @p0",
            r => new RequestRow(r.GetString(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.IsDBNull(2) ? null : r.GetInt64(2)), id)
            .SingleOrDefault();
    }

    private static void Remember(Db db, string id, string hash, long? orderId = null, long? itemId = null) =>
        db.Execute("INSERT INTO requests (id, hash, order_id, item_id) VALUES (@p0, @p1, @p2, @p3)", id, hash, orderId, itemId);

    /// <summary>The order this request already saved, or null if it is new.</summary>
    private static SavedOrder? Replay(Db db, string requestId, string hash)
    {
        if (Request(db, requestId) is not { } request) return null;
        if (request.Hash.Length == 0) throw Refuse(ErrorCodes.Abandoned, "This request was given up and was not saved.");
        var order = Find(db, request.OrderId!.Value)!;
        return request.Hash == hash
            ? order
            : throw Refuse(ErrorCodes.AlreadySaved, $"An earlier attempt was already saved as order #{order.Id}.", order);
    }

    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static string Time(DateTime time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static DateTime Time(string text) => DateTime.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture);

    private static PosException Invalid(string message) => new(400, new ErrorResponse(ErrorCodes.Invalid, message));

    private static PosException Refuse(string code, string message, SavedOrder? order = null, List<SavedOrder>? openOrders = null) =>
        new(409, new ErrorResponse(code, message, order, openOrders));
}
