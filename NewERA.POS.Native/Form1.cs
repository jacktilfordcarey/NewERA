using System.Drawing.Printing;
using System.Text.Json;

namespace NewERA.POS.Native;

public partial class Form1 : Form
{
    private const int TableCount = 25;
    private const int SearchLimit = 100;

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
    private readonly string ordersDirectory = Path.Combine(AppContext.BaseDirectory, "orders");
    private readonly string printersPath = Path.Combine(AppContext.BaseDirectory, "printers.json");
    private MenuData menu = new();
    private readonly List<CartLine> cart = [];
    private string? activeCategory;
    private bool showEnglish;
    private bool drinkMode;
    private bool takeaway;
    private int selectedTable = 1;
    private string receiptPrinter = "";
    private string secondPrinter = "";
    private int cartWidth;

    private readonly FitButton chineseButton = new("中文", ButtonKind.HeaderSelected);
    private readonly FitButton englishButton = new("EN", ButtonKind.Header);
    private readonly FitButton addButton = new("", ButtonKind.Header);
    private readonly FitButton manageButton = new("", ButtonKind.Header);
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
    private readonly FitLabel discountLabel = new() { TextSize = 16, Align = StringAlignment.Far };
    private readonly NumericUpDown discount = new() { DecimalPlaces = 1, Minimum = 0, Maximum = 100 };
    private readonly FitLabel discountCaption = new() { TextSize = 16 };
    private readonly (decimal Percent, FitButton Button)[] quickDiscounts =
        [(10, new("10%")), (15, new("15%")), (20, new("20%"))];
    private readonly FitLabel totalCaption = new() { TextSize = 20, Bold = true };
    private readonly FitLabel totalLabel = new() { TextSize = 38, Bold = true, Align = StringAlignment.Far, ForeColor = Theme.Primary };
    private readonly TextBox note = new();
    private readonly FitButton placeButton = new("", ButtonKind.Success) { TextSize = 22 };
    private readonly FitLabel status = new() { TextSize = 13, ForeColor = Theme.Muted, Align = StringAlignment.Center };

    public Form1()
    {
        Directory.CreateDirectory(ordersDirectory);
        LoadMenu();
        BuildInterface();
        ApplyLanguage();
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
        var header = Columns((brand, 0), (chineseButton, 72), (englishButton, 72), (addButton, 140), (manageButton, 160), (printerButton, 210), (secondPrinterButton, 210));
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

        AddRow(right, Columns((cartTitle, 0), (clearButton, 110)), 40);
        AddRow(right, cartGrid, 0);
        AddRow(right, Columns((subtotalLabel, 0), (discountLabel, 0)), 30);
        AddRow(right, Columns(
            [(discountCaption, 64),
            .. quickDiscounts.Select(quick => ((Control)quick.Button, 0)),
            (new InputBox(discount), 108),
            (new FitLabel { Text = "%", TextSize = 18, Bold = true }, 30)]), 46);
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
        printerButton.Click += (_, _) => ChoosePrinter();
        secondPrinterButton.Click += (_, _) => ChooseSecondPrinter();
        foodButton.Click += (_, _) => SetDrinkMode(false);
        drinksButton.Click += (_, _) => SetDrinkMode(true);
        backButton.Click += (_, _) => ShowCategory(null);
        search.TextChanged += (_, _) => RenderMenu();
        menuGrid.SizeChanged += (_, _) => LayoutTiles();
        dineInButton.Click += (_, _) => SetTakeaway(false);
        takeawayButton.Click += (_, _) => SetTakeaway(true);
        tableButton.Click += (_, _) => ShowTableDialog();
        clearButton.Click += (_, _) =>
        {
            if (cart.Count == 0) return;
            if (MessageBox.Show(this, "清除当前订单？\nClear current order?", "确认 / Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                ClearOrder();
        };
        cartGrid.SizeChanged += (_, _) =>
        {
            if (cartGrid.Width != cartWidth) RenderCart();
        };
        discount.TextChanged += (_, _) => UpdateTotal(); // Also fires while typing.
        foreach (var (percent, button) in quickDiscounts)
            button.Click += (_, _) => discount.Value = DiscountPercent == percent ? 0 : percent;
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
        printerButton.Text = T("打印机 1", "Printer 1");
        secondPrinterButton.Text = T("打印机 2", "Printer 2");
        ShowPrinterNames();
        foodButton.Text = T("菜单", "Food");
        drinksButton.Text = T("饮品", "Drinks");
        search.PlaceholderText = T("搜索名称或编号", "Search name or code");
        backButton.Text = T("← 返回", "← Back");
        dineInButton.Text = T("堂食", "Dine in");
        takeawayButton.Text = T("外卖", "Takeaway");
        tableButton.Text = T($"桌号 {selectedTable}　·　点击更换", $"Table {selectedTable}  ·  Change");
        customerName.PlaceholderText = T("顾客姓名", "Customer name");
        phoneNumber.PlaceholderText = T("电话（选填）", "Phone (optional)");
        clearButton.Text = T("清除订单", "Clear");
        discountCaption.Text = T("优惠", "Disc.");
        totalCaption.Text = T("合计", "TOTAL");
        note.PlaceholderText = T("订单备注", "Order note");
        placeButton.Text = T("下单并打印", "Place & Print");
        status.Text = T("就绪", "Ready");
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
                if (Categories.IsDrink(categoryName) != drinkMode) continue;
                var count = menu.Items.Count(i => i.Category == categoryName);
                var tile = new FitButton(Categories.Name(categoryName, showEnglish))
                {
                    Dock = DockStyle.None,
                    TextSize = 19,
                    Subtitle = T($"{count} 项", count == 1 ? "1 item" : $"{count} items"),
                    Stripe = CategoryStripes[index % CategoryStripes.Length]
                };
                // Deferred: changing category disposes the tile that raised this event.
                tile.Click += (_, _) => BeginInvoke(() => ShowCategory(categoryName));
                menuGrid.Controls.Add(tile);
            }
        }
        else
        {
            var items = menu.Items.Where(i => i.Category == activeCategory).ToList();
            categoryTitle.Text = $"{Categories.Name(activeCategory, showEnglish)}  ·  " + T($"{items.Count} 项", $"{items.Count} items");
            foreach (var item in items)
                menuGrid.Controls.Add(CreateItemTile(item));
        }

        LayoutTiles();
        menuGrid.ResumeLayout();
    }

    private FitButton CreateItemTile(MenuItem item)
    {
        var priced = item.Price > 0;
        var tile = new FitButton(ItemName(item))
        {
            Dock = DockStyle.None,
            Tag = item,
            TextSize = 17,
            SubtitleSize = 15,
            Subtitle = priced ? $"£{item.Price:0.00}" : T("未定价", "No price"),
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
        var categories = tiles[0].Tag == null;
        var gap = Theme.S(4);
        var available = menuGrid.Width - SystemInformation.VerticalScrollBarWidth - 1;
        var columns = Math.Max(1, available / (Theme.S(categories ? 150 : 180) + gap * 2));
        var width = Math.Max(1, available / columns - gap * 2);
        var minimumHeight = Theme.S(categories ? 92 : 104);
        // Beyond this an exceptionally long name shrinks instead of stretching its whole row.
        var maximumHeight = Theme.S(180);

        menuGrid.SuspendLayout();
        foreach (var row in tiles.Chunk(columns))
        {
            var height = Math.Clamp(row.Max(tile => tile.HeightFor(width)), minimumHeight, maximumHeight);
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

    private void AddToCart(MenuItem item)
    {
        var line = cart.FirstOrDefault(x => x.Item.Code == item.Code && x.Item.NameEn == item.NameEn);
        if (line == null) cart.Add(line = new CartLine { Item = item, Quantity = 1 });
        else line.Quantity++;
        RenderCart();
        var row = cartGrid.Controls[cart.IndexOf(line)];
        cartGrid.ScrollControlIntoView(row);
    }

    private void ChangeQuantity(CartLine line, int change)
    {
        line.Quantity += change;
        if (line.Quantity <= 0) cart.Remove(line);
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
            cartGrid.Controls.Add(CreateCartRow(line, width));

        cartGrid.ResumeLayout();
        cartGrid.AutoScrollPosition = new Point(0, -scroll.Y);
        UpdateTotal();
    }

    private Panel CreateCartRow(CartLine line, int width)
    {
        var button = Theme.S(38);
        var quantityWidth = Theme.S(34);
        var priceWidth = Theme.S(78);
        var controlsWidth = button * 3 + quantityWidth + priceWidth + Theme.S(12);
        var nameWidth = width - controlsWidth - Theme.S(4);

        var name = ItemName(line.Item);
        var font = Theme.Font(15, true);
        var nameHeight = Theme.TextHeight(name, font, nameWidth);
        var unitHeight = Theme.S(20);
        var height = Math.Max(Theme.S(56), nameHeight + unitHeight + Theme.S(14));

        var row = new Panel { Size = new Size(width, height), Margin = Padding.Empty };
        row.Paint += (_, e) =>
        {
            var top = (height - nameHeight - unitHeight) / 2;
            Theme.DrawText(e.Graphics, name, font, Theme.Ink, new Rectangle(0, top, nameWidth, nameHeight), StringAlignment.Near);
            Theme.DrawText(e.Graphics, $"£{line.Item.Price:0.00}", Theme.Font(13), Theme.Muted, new Rectangle(0, top + nameHeight, nameWidth, unitHeight), StringAlignment.Near);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, height - 1, width, height - 1);
        };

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

        Place(new FitButton("−") { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(line, -1);
        Place(new FitLabel { Text = line.Quantity.ToString(), Bold = true, TextSize = 17, Align = StringAlignment.Center }, quantityWidth);
        Place(new FitButton("+") { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(line, 1);
        Place(new FitLabel { Text = $"£{line.Item.Price * line.Quantity:0.00}", Bold = true, Align = StringAlignment.Far }, priceWidth, Theme.S(12));
        Place(new FitButton("×", ButtonKind.Danger) { TextSize = 20 }, button).Click += (_, _) => ChangeQuantity(line, -line.Quantity);
        return row;
    }

    private void UpdateTotal()
    {
        var subtotal = cart.Sum(x => x.Item.Price * x.Quantity);
        var count = cart.Sum(x => x.Quantity);
        cartTitle.Text = T($"当前订单 · {count} 件", $"Order · {count} " + (count == 1 ? "item" : "items"));
        subtotalLabel.Text = T($"小计 £{subtotal:0.00}", $"Subtotal £{subtotal:0.00}");
        var off = DiscountAmount(subtotal);
        discountLabel.Text = off > 0 ? T($"优惠 -£{off:0.00}", $"Discount -£{off:0.00}") : "";
        totalLabel.Text = $"£{subtotal - off:0.00}";
        foreach (var (percent, button) in quickDiscounts)
            button.Kind = DiscountPercent == percent ? ButtonKind.Selected : ButtonKind.Plain;
    }

    // Read from the text, because reading Value while someone is typing would reformat the box.
    private decimal DiscountPercent =>
        decimal.TryParse(discount.Text, out var percent) ? Math.Clamp(Math.Round(percent, 1), 0, 100) : 0;

    private decimal DiscountAmount(decimal subtotal) =>
        Math.Round(subtotal * DiscountPercent / 100, 2, MidpointRounding.AwayFromZero);

    private void ClearOrder()
    {
        cart.Clear();
        discount.Value = 0;
        note.Clear();
        customerName.Clear();
        phoneNumber.Clear();
        selectedTable = 1;
        tableButton.Text = T("桌号 1　·　点击更换", "Table 1  ·  Change");
        RenderCart();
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

    private bool EnsurePrinter()
    {
        if (receiptPrinter.Length == 0) SelectInstalledPrinter();
        if (receiptPrinter.Length > 0) return true;
        MessageBox.Show(this, "未找到可用打印机，请先连接并选择打印机。\nNo printer found. Connect and select a printer first.", "打印机 / Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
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

    /// <summary>Prints to every selected printer; one failing does not stop the other.</summary>
    private List<string> PrintToAll(Receipt receipt, string documentName)
    {
        var failures = new List<string>();
        foreach (var printer in new[] { receiptPrinter, secondPrinter }.Where(name => name.Length > 0))
        {
            try
            {
                receipt.Print(printer, documentName);
            }
            catch (Exception ex)
            {
                failures.Add($"{printer}: {ex.Message}");
            }
        }
        return failures;
    }

    private void PlaceOrder()
    {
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
        // Checked before saving so that pressing the button again cannot save a duplicate order.
        if (!EnsurePrinter()) return;

        var subtotal = cart.Sum(x => x.Item.Price * x.Quantity);
        var order = new SavedOrder
        {
            Id = NextOrderId(),
            CreatedAt = DateTime.Now,
            OrderType = takeaway ? "Takeaway" : "Restaurant",
            CustomerName = takeaway ? customerName.Text.Trim() : "",
            PhoneNumber = takeaway ? phoneNumber.Text.Trim() : "",
            TableNumber = takeaway ? null : selectedTable,
            Subtotal = subtotal,
            DiscountPercent = DiscountPercent,
            Discount = DiscountAmount(subtotal),
            Total = subtotal - DiscountAmount(subtotal),
            Note = note.Text,
            Lines = cart.Select(x => new CartLine { Item = x.Item, Quantity = x.Quantity }).ToList()
        };
        var orderPath = Path.Combine(ordersDirectory, $"order-{order.Id:D6}.json");
        File.WriteAllText(orderPath, JsonSerializer.Serialize(order, new JsonSerializerOptions { WriteIndented = true }));

        var failures = PrintToAll(Receipt.ForOrder(order), $"NewERA POS Receipt {order.Id}");
        if (failures.Count == 0)
            status.Text = T($"已发送小票 #{order.Id}", $"Receipt #{order.Id} sent");
        else
            MessageBox.Show(this, "订单已保存，但打印失败。\nOrder saved, but printing failed:\n" + string.Join("\n", failures), "打印失败 / Print failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        ClearOrder();
    }

    private int NextOrderId()
    {
        var max = 0;
        foreach (var file in Directory.GetFiles(ordersDirectory, "order-*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file).Replace("order-", "");
            if (int.TryParse(name, out var id)) max = Math.Max(max, id);
        }
        return max + 1;
    }
}
