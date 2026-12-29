using System.Drawing.Printing;
using System.Text.Json;

namespace NewERA.POS.Native;

public partial class Form1 : Form
{
    private const int TableCount = 25;
    private const int SearchLimit = 100;
    // A table bill left unpaid for longer than this is no longer shown as busy.
    private const int OpenBillDays = 14;

    private static readonly Color[] CategoryStripes =
    [
        Color.FromArgb(16, 150, 110),
        Color.FromArgb(37, 120, 200),
        Color.FromArgb(225, 130, 30),
        Color.FromArgb(200, 70, 130),
        Color.FromArgb(120, 90, 200),
        Color.FromArgb(190, 150, 20)
    ];

    private readonly string menuPath = Path.Combine(AppContext.BaseDirectory, "menu.json");
    private readonly string printersPath = Path.Combine(AppContext.BaseDirectory, "printers.json");
    private readonly OrderStore orders = new(Path.Combine(AppContext.BaseDirectory, "orders"));
    // Table bills that have not been paid yet; their tables show as busy.
    private readonly List<SavedOrder> openOrders = [];
    private MenuData menu = new();
    private readonly List<CartLine> cart = [];
    // The food line that add-ons and "no / less" requests attach to.
    private CartLine? lastDish;
    private string? activeCategory;
    private bool showEnglish;
    private bool drinkMode;
    private bool takeaway;
    private bool compactPrinter1Receipt;
    private int selectedTable = 1;
    private string receiptPrinter = "";
    private string secondPrinter = "";
    private int cartWidth;

    private readonly FitButton chineseButton = new("中文", ButtonKind.HeaderSelected);
    private readonly FitButton englishButton = new("EN", ButtonKind.Header);
    private readonly FitButton addButton = new("", ButtonKind.Header);
    private readonly FitButton manageButton = new("", ButtonKind.Header);
    private readonly FitButton endOfDayButton = new("", ButtonKind.Header);
    private readonly FitButton printerButton = new("", ButtonKind.Header) { TextSize = 14, SubtitleSize = 12 };
    private readonly FitButton secondPrinterButton = new("", ButtonKind.Header) { TextSize = 14, SubtitleSize = 12 };

    private readonly FitButton foodButton = new("", ButtonKind.Selected);
    private readonly FitButton drinksButton = new();
    private readonly TextBox search = new();
    private readonly FitButton backButton = new();
    private readonly FitLabel categoryTitle = new() { TextSize = 22, Bold = true };
    private readonly TableLayoutPanel crumbs = NewGrid();
    private readonly FlowLayoutPanel menuGrid = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };

    private readonly FitButton dineInButton = new("", ButtonKind.Selected);
    private readonly FitButton takeawayButton = new();
    private readonly FitButton tableButton = new() { TextSize = 18 };
    private readonly FitButton compactReceiptButton = new("", ButtonKind.Plain) { TextSize = 13, SubtitleSize = 12 };
    private readonly TableLayoutPanel takeawayFields = NewGrid();
    private readonly TextBox customerName = new();
    private readonly TextBox phoneNumber = new();
    private readonly FitLabel cartTitle = new() { TextSize = 18, Bold = true };
    private readonly FitButton clearButton = new("", ButtonKind.Danger) { TextSize = 14 };
    private readonly FlowLayoutPanel cartGrid = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Margin = Padding.Empty
    };
    private readonly FitLabel subtotalLabel = new() { TextSize = 16 };
    private readonly FitLabel drinksNote = new() { TextSize = 13, ForeColor = Theme.Muted, Align = StringAlignment.Far };
    private readonly PercentRow discount = new();
    private readonly PercentRow service = new();
    private readonly FitLabel totalCaption = new() { TextSize = 20, Bold = true };
    private readonly FitLabel totalLabel = new() { TextSize = 38, Bold = true, Align = StringAlignment.Far, ForeColor = Theme.Primary };
    private readonly TextBox note = new();
    private readonly FitButton placeButton = new("", ButtonKind.Success) { TextSize = 22 };
    private readonly FitLabel status = new() { TextSize = 13, ForeColor = Theme.Muted, Align = StringAlignment.Center };

    public Form1()
    {
        LoadOpenOrders();
        LoadMenu();
        BuildInterface();
        ApplyLanguage();
        var dragScroll = new DragScroll(menuGrid, cartGrid);
        Application.AddMessageFilter(dragScroll);
        Disposed += (_, _) => Application.RemoveMessageFilter(dragScroll);
        Load += (_, _) =>
        {
            LoadPrinters();
            RenderMenu();
            RenderCart();
        };
    }

    private string T(string chinese, string english) => showEnglish ? english : chinese;

    private string ItemName(MenuItem item)
    {
        var (preferred, other) = showEnglish ? (item.NameEn, item.NameZh) : (item.NameZh, item.NameEn);
        return (string.IsNullOrWhiteSpace(preferred) ? other : preferred).Trim();
    }

    private void LoadMenu()
    {
        if (File.Exists(menuPath))
        {
            try
            {
                menu = JsonSerializer.Deserialize<MenuData>(File.ReadAllText(menuPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MenuData();
            }
            catch (JsonException ex)
            {
                // Keep the unreadable file so the next save cannot destroy the menu.
                File.Copy(menuPath, menuPath + ".bak", true);
                MessageBox.Show($"菜单文件无法读取，已备份为 menu.json.bak。\nThe menu file could not be read and was backed up to menu.json.bak.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        if (menu.Categories.Count == 0) menu.Categories = ["Restaurant", "Takeaway", "Drinks"];
        if (!File.Exists(menuPath)) SaveMenu();
    }

    private void SaveMenu() =>
        File.WriteAllText(menuPath, JsonSerializer.Serialize(menu, new JsonSerializerOptions { WriteIndented = true }));

    private static TableLayoutPanel NewGrid() => new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    private static TableLayoutPanel Columns(params (Control Control, int Width)[] cells)
    {
        var grid = NewGrid();
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.ColumnCount = cells.Length;
        for (var column = 0; column < cells.Length; column++)
        {
            var (control, width) = cells[column];
            // A width of zero means "share the remaining space".
            grid.ColumnStyles.Add(width == 0
                ? new ColumnStyle(SizeType.Percent, 100)
                : new ColumnStyle(SizeType.Absolute, Theme.S(width)));
            grid.Controls.Add(control, column, 0);
        }
        return grid;
    }

    private static void AddRow(TableLayoutPanel grid, Control control, int height)
    {
        grid.RowStyles.Add(height == 0
            ? new RowStyle(SizeType.Percent, 100)
            : new RowStyle(SizeType.Absolute, Theme.S(height)));
        grid.Controls.Add(control, 0, grid.RowStyles.Count - 1);
    }

    private void BuildInterface()
    {
        Text = "NewERA POS";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Background;
        ForeColor = Theme.Ink;
        Font = Theme.Font(15);
        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        MinimumSize = new Size(Math.Min(Theme.S(1180), screen.Width), Math.Min(Theme.S(660), screen.Height));
        Size = screen.Size;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;

        var brand = new FitLabel { Text = "NEWERA POS", TextSize = 24, Bold = true, ForeColor = Color.White };
        var header = Columns((brand, 0), (chineseButton, 72), (englishButton, 72), (addButton, 130), (manageButton, 150), (endOfDayButton, 130), (printerButton, 190), (secondPrinterButton, 190));
        header.Dock = DockStyle.Top;
        header.Height = Theme.S(68);
        header.BackColor = Theme.Header;
        header.Padding = new Padding(Theme.S(10), Theme.S(5), Theme.S(8), Theme.S(5));

        var left = NewGrid();
        left.Padding = new Padding(Theme.S(8));
        AddRow(left, Columns((foodButton, 130), (drinksButton, 130), (new InputBox(search, 18), 0)), 62);
        crumbs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        crumbs.ColumnCount = 2;
        crumbs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
        crumbs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        crumbs.Controls.Add(backButton, 0, 0);
        crumbs.Controls.Add(categoryTitle, 1, 0);
        AddRow(left, crumbs, 56);
        AddRow(left, menuGrid, 0);

        var right = NewGrid();
        right.BackColor = Theme.Surface;
        right.Padding = new Padding(Theme.S(10), Theme.S(8), Theme.S(10), Theme.S(4));
        AddRow(right, Columns((dineInButton, 0), (takeawayButton, 0)), 50);

        takeawayFields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        takeawayFields.ColumnCount = 2;
        takeawayFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        takeawayFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        takeawayFields.Controls.Add(new InputBox(customerName), 0, 0);
        takeawayFields.Controls.Add(new InputBox(phoneNumber), 1, 0);
        takeawayFields.Visible = false;
        var context = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        context.Controls.Add(tableButton);
        context.Controls.Add(takeawayFields);
        AddRow(right, context, 50);

        AddRow(right, Columns((cartTitle, 0), (compactReceiptButton, 112), (clearButton, 78)), 44);
        AddRow(right, cartGrid, 0);
        AddRow(right, Columns((subtotalLabel, 0), (drinksNote, 0)), 28);
        AddRow(right, Columns(discount.Cells()), 46);
        AddRow(right, Columns(service.Cells()), 46);
        AddRow(right, Columns((totalCaption, 140), (totalLabel, 0)), 52);
        AddRow(right, new InputBox(note), 40);
        AddRow(right, placeButton, 60);
        AddRow(right, status, 22);

        var body = Columns((left, 0), (right, 460));
        Controls.Add(body);
        Controls.Add(header);

        chineseButton.Click += (_, _) => SetLanguage(false);
        englishButton.Click += (_, _) => SetLanguage(true);
        addButton.Click += (_, _) => ShowItemDialog(null);
        manageButton.Click += (_, _) => ShowManageMenuDialog();
        endOfDayButton.Click += (_, _) => PrintEndOfDay();
        printerButton.Click += (_, _) => ChoosePrinter();
        secondPrinterButton.Click += (_, _) => ChooseSecondPrinter();
        foodButton.Click += (_, _) => SetDrinkMode(false);
        drinksButton.Click += (_, _) => SetDrinkMode(true);
        // From a sub-category, back goes up one level; from search results, to the category list.
        backButton.Click += (_, _) =>
            ShowCategory(search.TextLength == 0 && activeCategory != null ? ParentCategory(activeCategory) : null);
        search.TextChanged += (_, _) => RenderMenu();
        menuGrid.SizeChanged += (_, _) => LayoutTiles();
        dineInButton.Click += (_, _) => SetTakeaway(false);
        takeawayButton.Click += (_, _) =>
        {
            if (LeaveEditing()) SetTakeaway(true);
        };
        tableButton.Click += (_, _) => ShowTableDialog();
        clearButton.Click += (_, _) =>
        {
            if (editing != null)
            {
                LeaveEditing();
                return;
            }
            if (cart.Count == 0) return;
            if (MessageBox.Show(this, "清除当前订单？\nClear current order?", "确认 / Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                ClearOrder();
        };
        compactReceiptButton.Click += (_, _) =>
        {
            compactPrinter1Receipt = !compactPrinter1Receipt;
            UpdateCompactReceiptButton();
        };
        cartGrid.SizeChanged += (_, _) =>
        {
            if (cartGrid.Width != cartWidth) RenderCart();
        };
        discount.Changed += UpdateTotal;
        service.Changed += UpdateTotal;
        placeButton.Click += (_, _) => PlaceOrder();
    }

    private void SetLanguage(bool english)
    {
        showEnglish = english;
        chineseButton.Kind = english ? ButtonKind.Header : ButtonKind.HeaderSelected;
        englishButton.Kind = english ? ButtonKind.HeaderSelected : ButtonKind.Header;
        ApplyLanguage();
        RenderMenu();
        RenderCart();
    }

    private void ApplyLanguage()
    {
        addButton.Text = T("添加菜品", "Add item");
        manageButton.Text = T("管理菜单", "Manage menu");
        endOfDayButton.Text = T("日结", "End of day");
        printerButton.Text = T("打印机 1", "Printer 1");
        secondPrinterButton.Text = T("打印机 2", "Printer 2");
        ShowPrinterNames();
        foodButton.Text = T("菜单", "Food");
        drinksButton.Text = T("饮品", "Drinks");
        search.PlaceholderText = T("搜索名称或编号", "Search name or code");
        backButton.Text = T("← 返回", "← Back");
        dineInButton.Text = T("堂食", "Dine in");
        takeawayButton.Text = T("外卖", "Takeaway");
        RefreshTableButton();
        customerName.PlaceholderText = T("顾客姓名", "Customer name");
        phoneNumber.PlaceholderText = T("电话（选填）", "Phone (optional)");
        discount.ClearButton.Text = T("清除", "Clear");
        service.ClearButton.Text = T("清除", "Clear");
        UpdateCompactReceiptButton();
        totalCaption.Text = T("合计", "TOTAL");
        note.PlaceholderText = T("订单备注", "Order note");
        ShowOrderMode();
        status.Text = T("就绪", "Ready");
    }

    private void UpdateCompactReceiptButton()
    {
        compactReceiptButton.Text = T("打印机 1", "Printer 1");
        compactReceiptButton.Subtitle = compactPrinter1Receipt
            ? T("小字", "Small print")
            : T("正常", "Normal print");
        compactReceiptButton.Kind = compactPrinter1Receipt ? ButtonKind.Selected : ButtonKind.Plain;
    }

    private void SetDrinkMode(bool drinks)
    {
        drinkMode = drinks;
        foodButton.Kind = drinks ? ButtonKind.Plain : ButtonKind.Selected;
        drinksButton.Kind = drinks ? ButtonKind.Selected : ButtonKind.Plain;
        ShowCategory(null);
    }

    private void ShowCategory(string? categoryName)
    {
        activeCategory = categoryName;
        if (search.TextLength > 0) search.Clear(); // TextChanged renders the menu.
        else RenderMenu();
    }

    private static void DisposeChildren(Control parent)
    {
        while (parent.Controls.Count > 0)
            parent.Controls[0].Dispose();
    }

    private void RenderMenu()
    {
        var query = search.Text.Trim();
        var searching = query.Length > 0;
        var showBack = searching || activeCategory != null;

        menuGrid.SuspendLayout();
        DisposeChildren(menuGrid);
        menuGrid.AutoScrollPosition = Point.Empty;
        backButton.Visible = showBack;
        crumbs.ColumnStyles[0].Width = showBack ? Theme.S(130) : 0;

        if (searching)
        {
            var matches = menu.Items.Where(i =>
                i.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.NameZh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Code.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            categoryTitle.Text = matches.Count > SearchLimit
                ? T($"显示前 {SearchLimit} 个，共 {matches.Count} 个结果", $"First {SearchLimit} of {matches.Count} results")
                : T($"搜索结果 {matches.Count} 个", $"{matches.Count} results");
            foreach (var item in matches.Take(SearchLimit))
                menuGrid.Controls.Add(CreateItemTile(item));
        }
        else if (activeCategory == null)
        {
            categoryTitle.Text = drinkMode
                ? T("请选择饮品分类", "Choose a drink category")
                : T("请选择分类", "Choose a category");
            for (var index = 0; index < menu.Categories.Count; index++)
            {
                var categoryName = menu.Categories[index];
                if (ParentCategory(categoryName) != null || Categories.IsDrink(categoryName) != drinkMode) continue;
                menuGrid.Controls.Add(CreateCategoryTile(categoryName, index));
            }
        }
        else if (Categories.IsModifier(activeCategory))
        {
            // Add-ons and "no / less" share one page, in the order of their categories.
            var items = menu.Items.Where(i => Categories.IsModifier(i.Category)).OrderBy(i => menu.Categories.IndexOf(i.Category)).ToList();
            categoryTitle.Text = T($"加 / 免  ·  {items.Count} 项", $"Add-ons / No / Less  ·  {items.Count} items");
            foreach (var item in items)
                menuGrid.Controls.Add(CreateItemTile(item));
        }
        else
        {
            var items = menu.Items.Where(i => i.Category == activeCategory).ToList();
            var count = CountItems(activeCategory);
            categoryTitle.Text = $"{CategoryLabel(activeCategory)}  ·  " + T($"{count} 项", $"{count} items");
            var key = Categories.Key(activeCategory);
            for (var index = 0; index < menu.Categories.Count; index++)
            {
                if (Categories.Parent(menu.Categories[index]) == key)
                    menuGrid.Controls.Add(CreateCategoryTile(menu.Categories[index], index));
            }
            foreach (var item in items)
                menuGrid.Controls.Add(CreateItemTile(item));
        }

        LayoutTiles();
        menuGrid.ResumeLayout();
        // Without a pass after resuming, the scrollbar stays off when a fitted page came before.
        menuGrid.PerformLayout();
    }

    private string? ParentCategory(string category) =>
        Categories.Parent(category) is { } parent
            ? menu.Categories.FirstOrDefault(c => Categories.Key(c) == parent)
            : null;

    private string CategoryLabel(string category)
    {
        var name = Categories.Name(category, showEnglish);
        return ParentCategory(category) is { } parent ? $"{Categories.Name(parent, showEnglish)} › {name}" : name;
    }

    private int CountItems(string category)
    {
        var key = Categories.Key(category);
        return menu.Items.Count(i => i.Category == category || Categories.Parent(i.Category) == key);
    }

    private FitButton CreateCategoryTile(string categoryName, int index)
    {
        var count = CountItems(categoryName);
        var tile = new FitButton(Categories.Name(categoryName, showEnglish))
        {
            Dock = DockStyle.None,
            TextSize = 19,
            Subtitle = T($"{count} 项", count == 1 ? "1 item" : $"{count} items"),
            Stripe = CategoryStripes[index % CategoryStripes.Length]
        };
        // Deferred: changing category disposes the tile that raised this event.
        tile.Click += (_, _) => BeginInvoke(() => ShowCategory(categoryName));
        return tile;
    }

    private FitButton CreateItemTile(MenuItem item)
    {
        var priced = item.Price > 0;
        var modifier = Categories.IsModifier(item.Category);
        var price = priced ? $"£{item.Price:0.00}" : modifier ? "" : T("未定价", "No price");
        // Many English names of these lack the "add" or "no", so the Chinese name stays with them.
        var tile = new FitButton(modifier && showEnglish ? item.FullName : ItemName(item))
        {
            Dock = DockStyle.None,
            Tag = item,
            TextSize = 17,
            SubtitleSize = 15,
            Subtitle = string.Join("  ·  ", new[] { item.Code.Trim(), price }.Where(part => part.Length > 0)),
            SubtitleColor = priced ? Theme.Primary : Theme.Warning
        };
        tile.Click += (_, _) => AddToCart(item);
        tile.MouseUp += (_, e) =>
        {
            // Deferred: saving re-renders the grid, which disposes this tile.
            if (e.Button == MouseButtons.Right) BeginInvoke(() => ShowItemDialog(item));
        };
        return tile;
    }

    /// <summary>Fills the grid width with equal columns; each row is as tall as its longest caption.</summary>
    private void LayoutTiles()
    {
        var tiles = menuGrid.Controls.OfType<FitButton>().ToArray();
        if (tiles.Length == 0) return;
        var searching = search.Text.Trim().Length > 0;
        var categories = tiles[0].Tag == null;
        var gap = Theme.S(4);
        var available = menuGrid.Width - SystemInformation.VerticalScrollBarWidth - 1;
        var columns = Math.Max(1, available / (Theme.S(categories ? 150 : 180) + gap * 2));
        var width = Math.Max(1, available / columns - gap * 2);
        var minimumHeight = Theme.S(categories ? 92 : 104);
        // Beyond this an exceptionally long name shrinks instead of stretching its whole row.
        var maximumHeight = Theme.S(180);

        var rows = tiles.Chunk(columns)
            .Select(row => (Tiles: row, Height: Math.Clamp(row.Max(tile => tile.HeightFor(width)), minimumHeight, maximumHeight)))
            .ToArray();
        var overflows = rows.Sum(row => row.Height + gap * 2) > menuGrid.Height;
        // Ordering needs no scrolling: a long category list or category gets smaller tiles.
        if (!searching && overflows)
        {
            FitTilesToPage(tiles);
            return;
        }

        // Turned off for a short page, or the scrollbar of the previous page stays on it.
        menuGrid.AutoScroll = overflows;
        menuGrid.SuspendLayout();
        foreach (var (row, height) in rows)
        {
            foreach (var tile in row)
            {
                tile.Margin = new Padding(gap);
                tile.Size = new Size(width, height);
            }
        }
        menuGrid.ResumeLayout(true);
        // A second pass clears a scrollbar left over from the previous tile sizes.
        menuGrid.PerformLayout();
    }

    /// <summary>Sizes the tiles so that all of them are on screen without scrolling.</summary>
    private void FitTilesToPage(FitButton[] tiles)
    {
        var gap = Theme.S(1);
        // The grid shape that gives the roomiest tiles, favouring wide ones because dish names are long.
        var (across, down) = Enumerable.Range(1, tiles.Length)
            .Select(count => (Across: count, Down: (tiles.Length + count - 1) / count))
            .MaxBy(shape => Math.Min(menuGrid.Width / shape.Across, menuGrid.Height / shape.Down * 5 / 2));
        var size = new Size(Math.Max(1, menuGrid.Width / across - gap * 2), Math.Max(1, menuGrid.Height / down - gap * 2));

        // A scrollbar left from the previous page would narrow this one and push the last tile off it.
        menuGrid.AutoScroll = false;
        menuGrid.SuspendLayout();
        foreach (var tile in tiles)
        {
            tile.Margin = new Padding(gap);
            tile.Size = size;
            tile.Dense = true;
        }
        menuGrid.ResumeLayout(true);
        menuGrid.PerformLayout();
    }

    private void SetTakeaway(bool value)
    {
        takeaway = value;
        dineInButton.Kind = value ? ButtonKind.Plain : ButtonKind.Selected;
        takeawayButton.Kind = value ? ButtonKind.Selected : ButtonKind.Plain;
        tableButton.Visible = !value;
        takeawayFields.Visible = value;
        if (value) customerName.Focus();
    }

    private void SelectTable(int table)
    {
        selectedTable = Math.Clamp(table, 1, TableCount);
        ApplyLanguage();
    }

    private static bool IsDish(CartLine line) =>
        !Categories.IsDrink(line.Item.Category) && !Categories.IsModifier(line.Item.Category);

    private void AddToCart(MenuItem item)
    {
        // With no dish to attach to, an add-on is ordered on its own line.
        var dish = !Categories.IsModifier(item.Category) ? null
            : lastDish != null && cart.Contains(lastDish) ? lastDish
            : cart.LastOrDefault(IsDish);
        var lines = dish?.Extras ?? cart;

        // A line with a hand-typed price or with add-ons is left alone, so tapping the dish again adds a plain one.
        var line = lines.FirstOrDefault(x => x.PriceOverride == null && x.Extras.Count == 0 && x.Item == item);
        if (line == null) lines.Add(line = new CartLine { Item = item, Quantity = 1 });
        else line.Quantity++;
        if (IsDish(line)) lastDish = line;
        RenderCart();
        cartGrid.ScrollControlIntoView(cartGrid.Controls.Cast<Control>().First(row => row.Tag == line));
    }

    private void ChangeQuantity(List<CartLine> lines, CartLine line, int change)
    {
        line.Quantity += change;
        if (line.Quantity <= 0) lines.Remove(line);
        // Deferred: rebuilding the cart disposes the button that raised this event.
        BeginInvoke(RenderCart);
    }

    private void RenderCart()
    {
        cartWidth = cartGrid.Width;
        var scroll = cartGrid.AutoScrollPosition;
        cartGrid.SuspendLayout();
        DisposeChildren(cartGrid);
        cartGrid.AutoScrollPosition = Point.Empty;
        var width = Math.Max(Theme.S(300), cartGrid.Width - SystemInformation.VerticalScrollBarWidth - 1);

        if (cart.Count == 0)
        {
            cartGrid.Controls.Add(new FitLabel
            {
                Dock = DockStyle.None,
                Size = new Size(width, Theme.S(72)),
                Text = T("暂无菜品\n点击左侧菜品添加", "No items yet\nTap a dish to add it"),
                Align = StringAlignment.Center,
                ForeColor = Theme.Muted
            });
        }
        foreach (var line in cart)
        {
            cartGrid.Controls.Add(CreateCartRow(line, width));
            foreach (var extra in line.Extras)
                cartGrid.Controls.Add(CreateCartRow(extra, width, line));
        }

        cartGrid.ResumeLayout();
        cartGrid.AutoScrollPosition = new Point(0, -scroll.Y);
        UpdateTotal();
    }

    /// <summary>One line of the order; <paramref name="dish"/> is given for an add-on shown under it.</summary>
    private Panel CreateCartRow(CartLine line, int width, CartLine? dish = null)
    {
        var button = Theme.S(38);
        var quantityWidth = Theme.S(34);
        var priceWidth = Theme.S(78);
        var controlsWidth = button * 3 + quantityWidth + priceWidth + Theme.S(12);
        var nameWidth = width - controlsWidth - Theme.S(4);

        var indent = dish == null ? 0 : Theme.S(18);
        var textWidth = nameWidth - indent;
        var portions = dish?.Quantity ?? 1;
        var modifier = Categories.IsModifier(line.Item.Category);
        var name = dish != null ? "↳ " + line.Item.FullName : modifier ? line.Item.FullName : ItemName(line.Item);
        var font = Theme.Font(dish == null ? 15 : 14, true);
        var nameHeight = Theme.TextHeight(name, font, textWidth);
        var unitHeight = Theme.S(20);
        var height = Math.Max(Theme.S(dish == null ? 56 : 46), nameHeight + unitHeight + Theme.S(dish == null ? 14 : 6));

        // The line under the name shows the price and invites a tap; it turns amber when the price
        // was typed in for this order or has not been set yet.
        var edited = line.PriceOverride != null;
        // Most add-ons and "no / less" requests are free, which is not a missing price.
        var free = modifier && line.UnitPrice == 0 && !edited;
        var unpriced = !modifier && line.UnitPrice == 0;
        var each = portions > 1 ? $" × {portions}" : "";
        var unitText = free
            ? T("免费 · 点击改价", "No charge · tap to edit")
            : edited
            ? T($"£{line.UnitPrice:0.00} · 菜单价 £{line.Item.Price:0.00}", $"£{line.UnitPrice:0.00} · menu £{line.Item.Price:0.00}")
            : unpriced
                ? T("未定价 · 点击输入价格", "No price · tap to set")
                : T($"£{line.UnitPrice:0.00}{each} · 点击改价", $"£{line.UnitPrice:0.00}{each} · tap to edit");
        var unitColor = edited || unpriced ? Theme.Warning : Theme.Muted;
        var unitFont = Theme.FitFont(unitText, new Size(textWidth, unitHeight), 13, false);

        var row = new Panel { Size = new Size(width, height), Margin = Padding.Empty, Cursor = Cursors.Hand, Tag = line };
        row.Paint += (_, e) =>
        {
            var top = (height - nameHeight - unitHeight) / 2;
            Theme.DrawText(e.Graphics, name, font, Theme.Ink, new Rectangle(indent, top, textWidth, nameHeight), StringAlignment.Near);
            Theme.DrawText(e.Graphics, unitText, unitFont, unitColor, new Rectangle(indent, top + nameHeight, textWidth, unitHeight), StringAlignment.Near);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, height - 1, width, height - 1);
        };
        // Deferred: saving a new price rebuilds the cart, which disposes the row that raised this event.
        void EditPrice() => BeginInvoke(() => ShowCartPriceDialog(line));
        row.Click += (_, _) => EditPrice();

        var x = width - controlsWidth;
        Control Place(Control control, int controlWidth, int gap = 0)
        {
            control.Dock = DockStyle.None;
            control.Margin = Padding.Empty;
            control.SetBounds(x, (height - button) / 2, controlWidth, button);
            row.Controls.Add(control);
            x += controlWidth + gap;
            return control;
        }

        var lines = dish?.Extras ?? cart;
        Place(new FitButton("−") { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(lines, line, -1);
        Place(new FitLabel { Text = line.Quantity.ToString(), Bold = true, TextSize = 17, Align = StringAlignment.Center }, quantityWidth);
        Place(new FitButton("+") { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(lines, line, 1);
        var lineTotal = Place(new FitLabel { Text = free ? "" : $"£{line.UnitPrice * line.Quantity * portions:0.00}", Bold = true, Align = StringAlignment.Far, ForeColor = edited ? Theme.Warning : Theme.Ink, Cursor = Cursors.Hand }, priceWidth, Theme.S(12));
        lineTotal.Click += (_, _) => EditPrice();
        Place(new FitButton("×", ButtonKind.Danger) { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(lines, line, -line.Quantity);
        return row;
    }

    private Bill CurrentBill() => Bill.For(cart, discount.Percent, service.Percent);

    private void UpdateTotal()
    {
        var bill = CurrentBill();
        var count = cart.Sum(x => x.Quantity);
        var items = count == 1 ? "item" : "items";
        cartTitle.Text = editing == null
            ? T($"当前订单 · {count} 件", $"Order · {count} {items}")
            : T($"修改订单 #{editing.Id} · {count} 件", $"Changing #{editing.Id} · {count} {items}");
        subtotalLabel.Text = T($"小计 £{bill.Subtotal:0.00}", $"Subtotal £{bill.Subtotal:0.00}");
        // Each amount sits beside the control that sets it.
        discount.Caption.Text = T("优惠", "Discount") + (bill.Discount > 0 ? $"\n-£{bill.Discount:0.00}" : "");
        service.Caption.Text = T("服务费", "Service") + (bill.ServiceCharge > 0 ? $"\n+£{bill.ServiceCharge:0.00}" : "");
        // Explains why the discount looks smaller than the percentage of the whole bill.
        drinksNote.Text = discount.Percent > 0 && bill.Drinks > 0
            ? T($"饮品不参与优惠 £{bill.Drinks:0.00}", $"Drinks not discounted £{bill.Drinks:0.00}")
            : "";
        totalLabel.Text = $"£{bill.Total:0.00}";
    }

    private void ClearOrder()
    {
        editing = null;
        ShowOrderMode();
        cart.Clear();
        discount.Reset();
        service.Reset();
        compactPrinter1Receipt = false;
        UpdateCompactReceiptButton();
        note.Clear();
        customerName.Clear();
        phoneNumber.Clear();
        selectedTable = 1;
        RefreshTableButton();
        RenderCart();
    }

    private void LoadOpenOrders() =>
        openOrders.AddRange(orders.Load(DateTime.Now.AddDays(-OpenBillDays)).Orders.Where(o => o.Unpaid));

    private List<SavedOrder> OpenOrders(int table) => openOrders.Where(o => o.TableNumber == table).ToList();

    /// <summary>Shows the selected table on the order panel, in red while it still has an unpaid bill.</summary>
    private void RefreshTableButton()
    {
        var busy = OpenOrders(selectedTable).Count > 0;
        tableButton.Kind = busy ? ButtonKind.Danger : ButtonKind.Plain;
        tableButton.Text = busy
            ? T($"桌号 {selectedTable}（占用）　·　点击更换", $"Table {selectedTable} (busy)  ·  Change")
            : T($"桌号 {selectedTable}　·　点击更换", $"Table {selectedTable}  ·  Change");
    }

    /// <summary>Marks every open bill on the table as paid, which frees the table.</summary>
    private bool MarkTablePaid(IWin32Window owner, int table)
    {
        if (editing?.TableNumber == table && !LeaveEditing(owner)) return false;
        var paidAt = DateTime.Now;
        foreach (var order in OpenOrders(table))
        {
            order.Unpaid = false;
            order.PaidAt = paidAt;
            try
            {
                orders.Save(order);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                order.Unpaid = true;
                order.PaidAt = null;
                MessageBox.Show(owner, $"无法保存订单 #{order.Id}，该桌仍为占用。\nOrder #{order.Id} could not be saved, so the table is still busy.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshTableButton();
                return false;
            }
            openOrders.Remove(order);
        }
        RefreshTableButton();
        return true;
    }

    private string? PickPrinter(string current)
    {
        using var dialog = new PrintDialog();
        if (current.Length > 0) dialog.PrinterSettings.PrinterName = current;
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.PrinterSettings.PrinterName : null;
    }

    private void ChoosePrinter()
    {
        if (PickPrinter(receiptPrinter) is not { } name) return;
        SetPrinter(name);
        SavePrinters();
        PrintTestPage(name);
    }

    private void ChooseSecondPrinter()
    {
        if (secondPrinter.Length > 0)
        {
            var answer = MessageBox.Show(this, $"打印机 2: {secondPrinter}\n\n是 = 更换　否 = 关闭打印机 2\nYes = change it, No = turn printer 2 off", "打印机 2 / Printer 2", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.No)
            {
                SetSecondPrinter("");
                return;
            }
        }
        if (PickPrinter(secondPrinter) is not { } name) return;
        SetSecondPrinter(name);
        PrintTestPage(name);
    }

    private void SetPrinter(string name)
    {
        receiptPrinter = name;
        ShowPrinterNames();
    }

    private void SetSecondPrinter(string name)
    {
        secondPrinter = name;
        ShowPrinterNames();
        SavePrinters();
    }

    private void ShowPrinterNames()
    {
        printerButton.Subtitle = receiptPrinter.Length > 0 ? receiptPrinter : T("未选择", "Not selected");
        secondPrinterButton.Subtitle = secondPrinter.Length > 0 ? secondPrinter : T("未启用", "Off");
    }

    private void LoadPrinters()
    {
        var saved = Array.Empty<string>();
        try
        {
            if (File.Exists(printersPath))
                saved = JsonSerializer.Deserialize<string[]>(File.ReadAllText(printersPath)) ?? saved;
        }
        catch (JsonException)
        {
            status.Text = T("请重新选择打印机", "Please select the printers again");
        }

        // Printer 2 keeps its saved name even if missing, so printing reports it instead of skipping it.
        secondPrinter = saved.ElementAtOrDefault(1) ?? "";
        ShowPrinterNames();
        var first = saved.ElementAtOrDefault(0) ?? "";
        if (PrinterSettings.InstalledPrinters.Cast<string>().Contains(first)) SetPrinter(first);
        else SelectInstalledPrinter();
    }

    private void SavePrinters() =>
        File.WriteAllText(printersPath, JsonSerializer.Serialize(new[] { receiptPrinter, secondPrinter }));

    private void SelectInstalledPrinter()
    {
        var printers = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
        string? Find(params string[] words) =>
            printers.FirstOrDefault(name => words.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)));

        var selected = Find("Epson") ?? Find("POS", "Receipt", "Thermal");
        if (selected == null)
        {
            var fallback = new PrinterSettings().PrinterName;
            if (printers.Contains(fallback) && !new[] { "PDF", "XPS", "OneNote", "Fax" }.Any(word => fallback.Contains(word, StringComparison.OrdinalIgnoreCase)))
                selected = fallback;
        }
        if (selected != null) SetPrinter(selected);
    }

    private bool EnsurePrinter(IWin32Window? owner = null)
    {
        if (receiptPrinter.Length == 0) SelectInstalledPrinter();
        if (receiptPrinter.Length > 0) return true;
        MessageBox.Show(owner ?? this, "未找到可用打印机，请先连接并选择打印机。\nNo printer found. Connect and select a printer first.", "打印机 / Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private void PrintTableReceipt(IWin32Window owner, int table)
    {
        if (editing?.TableNumber == table && HasChanges())
        {
            MessageBox.Show(owner, T("请先保存或放弃修改。", "Save or discard your changes first."), "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!EnsurePrinter(owner)) return;
        var open = OpenOrders(table);
        if (open.Count == 0)
        {
            MessageBox.Show(owner, T("此桌没有未结订单。", "This table has no unpaid orders."), "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Receipt.ForOpenTable(open).Print(receiptPrinter, $"NewERA POS Table {table} Customer Receipt", compact: true);
            status.Text = T($"桌号 {table} 顾客小票已发送", $"Table {table} customer receipt sent");
            MessageBox.Show(owner, T("顾客小票已发送至打印机 1。", "Customer receipt sent to printer 1."), "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, $"无法打印到 {receiptPrinter}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void PrintTestPage(string printer)
    {
        try
        {
            Receipt.TestPage(printer).Print(printer, "NewERA POS Printer Test");
            status.Text = T("已发送打印测试", "Printer test sent");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打印到 {printer}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Printer 1 gets the staff slip and the customer receipt; printer 2 gets two copies of the kitchen slip.
    /// </summary>
    private List<string> PrintToAll(SavedOrder order, string documentName, bool compactPrinter1)
    {
        var failures = new List<string>();
        if (receiptPrinter.Length > 0)
        {
            Attempt(failures, receiptPrinter, () => Receipt.ForStaff(order).Print(receiptPrinter, documentName + " Staff", compactPrinter1));
            Attempt(failures, receiptPrinter, () => Receipt.ForCustomer(order).Print(receiptPrinter, documentName + " Customer", compactPrinter1));
        }

        if (secondPrinter.Length > 0 && Receipt.ForKitchen(order) is { } kitchenReceipt)
            Attempt(failures, secondPrinter, () => kitchenReceipt.Print(secondPrinter, documentName + " Kitchen", copies: 2));
        return failures;
    }

    private static void Attempt(List<string> failures, string printer, Action print)
    {
        try
        {
            print();
        }
        catch (Exception ex)
        {
            failures.Add($"{printer}: {ex.Message}");
        }
    }

    private void PlaceOrder()
    {
        if (editing != null)
        {
            SaveChanges();
            return;
        }
        if (cart.Count == 0)
        {
            MessageBox.Show(this, "请先添加菜品。\nAdd at least one item.", "没有菜品 / No items", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (takeaway && string.IsNullOrWhiteSpace(customerName.Text))
        {
            MessageBox.Show(this, "外卖订单请输入顾客姓名。\nEnter a customer name for the takeaway order.", "顾客姓名 / Customer name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            customerName.Focus();
            return;
        }
        // A table has one order: more dishes are added to it rather than placed separately.
        if (!takeaway && OpenOrders(selectedTable).Count > 0)
        {
            if (MessageBox.Show(this,
                    $"桌号 {selectedTable} 已有订单。打开原订单并加上这些菜？\nTable {selectedTable} already has an order. Open it with these dishes added?",
                    "占用 / Table busy", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                StartEditing(selectedTable);
            return;
        }
        // Checked before saving so that pressing the button again cannot save a duplicate order.
        if (!EnsurePrinter()) return;

        var bill = CurrentBill();
        var order = new SavedOrder
        {
            Id = orders.NextId(),
            CreatedAt = DateTime.Now,
            OrderType = takeaway ? "Takeaway" : "Restaurant",
            CustomerName = takeaway ? customerName.Text.Trim() : "",
            PhoneNumber = takeaway ? phoneNumber.Text.Trim() : "",
            TableNumber = takeaway ? null : selectedTable,
            Subtotal = bill.Subtotal,
            DiscountPercent = discount.Percent,
            Discount = bill.Discount,
            ServicePercent = service.Percent,
            ServiceCharge = bill.ServiceCharge,
            Total = bill.Total,
            // A table stays busy until its bill is marked as paid.
            Unpaid = !takeaway,
            Note = note.Text,
            Lines = Copy(cart)
        };
        try
        {
            orders.Save(order);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"订单无法保存，未下单。\nThe order could not be saved, so it was not placed.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (order.Unpaid) openOrders.Add(order);

        var failures = PrintToAll(order, $"NewERA POS Receipt {order.Id}", compactPrinter1Receipt);
        if (failures.Count == 0)
            status.Text = T($"已发送小票 #{order.Id}", $"Receipt #{order.Id} sent");
        else
            MessageBox.Show(this, "订单已保存，但打印失败。\nOrder saved, but printing failed:\n" + string.Join("\n", failures), "打印失败 / Print failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        ClearOrder();
    }

    /// <summary>Totals the day's orders and takeaways and prints them on printer 1.</summary>
    private void PrintEndOfDay()
    {
        var today = DateTime.Now.Date;
        var loaded = orders.Load(today);
        var report = EndOfDay.For(today, loaded.Orders.Where(o => o.CreatedAt.Date == today).ToList(), openOrders, loaded.Unreadable.Count);

        var summary = T(
            $"堂食：{report.DineInCount} 单　£{report.DineInTotal:0.00}\n外卖：{report.TakeawayCount} 单　£{report.TakeawayTotal:0.00}\n\n合计：{report.Count} 单　£{report.Total:0.00}",
            $"Restaurant: {Receipt.Orders(report.DineInCount)}  £{report.DineInTotal:0.00}\nTakeaway: {Receipt.Orders(report.TakeawayCount)}  £{report.TakeawayTotal:0.00}\n\nTotal: {Receipt.Orders(report.Count)}  £{report.Total:0.00}");
        if (report.UnpaidCount > 0)
            summary += "\n\n" + T($"未结账桌台 {report.UnpaidTables}：£{report.UnpaidTotal:0.00}", $"Not yet paid, tables {report.UnpaidTables}: £{report.UnpaidTotal:0.00}");
        if (report.Unreadable > 0)
            summary += "\n\n" + T($"警告：{report.Unreadable} 个订单文件无法读取，未计入。", $"Warning: {report.Unreadable} order file(s) could not be read and are not included.");

        if (MessageBox.Show(this, summary + "\n\n" + T("打印日结小票？", "Print the end-of-day receipt?"), T($"日结 {today:yyyy-MM-dd}", $"End of day {today:yyyy-MM-dd}"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;
        if (!EnsurePrinter()) return;
        try
        {
            Receipt.ForEndOfDay(report).Print(receiptPrinter, $"NewERA POS End of day {today:yyyy-MM-dd}");
            status.Text = T("已发送日结小票", "End-of-day receipt sent");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打印到 {receiptPrinter}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
