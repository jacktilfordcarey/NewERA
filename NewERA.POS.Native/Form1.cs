using System.Drawing.Printing;
using System.Text;
using System.Text.Json;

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
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public string Note { get; set; } = "";
    public List<CartLine> Lines { get; set; } = [];
}

public partial class Form1 : Form
{
    private static readonly Color Background = Color.FromArgb(247, 244, 239);
    private static readonly Color Surface = Color.White;
    private static readonly Color TextDark = Color.FromArgb(31, 41, 55);
    private static readonly Color TextMuted = Color.FromArgb(107, 114, 128);
    private static readonly Color Primary = Color.FromArgb(15, 118, 110);
    private static readonly Color Accent = Color.FromArgb(245, 158, 11);
    private static readonly Color Success = Color.FromArgb(21, 128, 61);
    private static readonly Color Danger = Color.FromArgb(185, 28, 28);
    private static readonly Color Border = Color.FromArgb(229, 225, 218);

    private const int MinimumTable = 1;
    private const int MaximumTable = 25;
    private readonly string dataDirectory = AppContext.BaseDirectory;
    private readonly string menuPath;
    private readonly string ordersDirectory;
    private MenuData menu = new();
    private readonly List<CartLine> cart = [];
    private string activeCategory = "All";
    private bool showEnglish;
    private bool drinkMode;
    private string orderMode = "Restaurant";
    private OrderReceipt? receiptToPrint;

    private readonly TextBox search = new() { Dock = DockStyle.Fill };
    private readonly ComboBox category = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly FlowLayoutPanel menuGrid = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Background, Padding = new Padding(10) };
    private readonly Panel menuView = new() { Dock = DockStyle.Fill, BackColor = Background };
    private readonly Label categoryTitle = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Microsoft YaHei", 24, FontStyle.Bold), Padding = new Padding(20, 0, 0, 0), BackColor = Primary, ForeColor = Color.White };
    private readonly Button categoryBack = CreateSecondaryButton("返回分类 / Back");
    private readonly FlowLayoutPanel cartGrid = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        BackColor = Color.White,
        Padding = new Padding(2),
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false
    };
    private readonly NumericUpDown discount = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 100000, Dock = DockStyle.Fill };
    private readonly Label totalLabel = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 22, FontStyle.Bold) };
    private readonly Label subtotalLabel = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 18, FontStyle.Bold) };
    private readonly TextBox note = new() { Dock = DockStyle.Fill, Multiline = true, Height = 55 };
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label headerPrinterStatus = new()
    {
        Dock = DockStyle.Bottom,
        Height = 24,
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Segoe UI", 12, FontStyle.Bold),
        ForeColor = Color.White,
        BackColor = Primary
    };
    private readonly TextBox customerName = new() { Dock = DockStyle.Fill, PlaceholderText = "姓名 / Name", Visible = false };
    private readonly TextBox phoneNumber = new() { Dock = DockStyle.Fill, PlaceholderText = "电话 / Phone (optional)", Visible = false };
    private readonly Label selectedTableLabel = new()
    {
        Text = "桌号 / Table: 1",
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Microsoft YaHei", 16, FontStyle.Bold),
        ForeColor = Primary
    };
    private int selectedTable = 1;

    public Form1()
    {
        menuPath = Path.Combine(dataDirectory, "menu.json");
        ordersDirectory = Path.Combine(dataDirectory, "orders");
        Directory.CreateDirectory(ordersDirectory);
        InitializeComponent();
        InitializeMenuData();
        BuildInterface();
        Load += (_, _) => RenderMenu();
    }

    private void InitializeMenuData()
    {
        if (!File.Exists(menuPath))
        {
            menu = new MenuData
            {
                Categories = ["Restaurant", "Takeaway", "Drinks"]
            };
            SaveMenu();
        }
        else
        {
            try
            {
                menu = JsonSerializer.Deserialize<MenuData>(File.ReadAllText(menuPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MenuData();
            }
            catch
            {
                menu = new MenuData();
            }
        }
        if (menu.Categories.Count == 0) menu.Categories = ["Restaurant", "Takeaway", "Drinks"];
    }

    private void SaveMenu()
    {
        File.WriteAllText(menuPath, JsonSerializer.Serialize(menu, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void BuildInterface()
    {
        Text = "NewERA POS";
        MinimumSize = new Size(1366, 768);
        Size = new Size(1600, 950);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;
        Font = new Font("Segoe UI", 18F);
        ForeColor = TextDark;
        Padding = new Padding(12);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, BackColor = Surface, Margin = new Padding(0, 0, 10, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(left, 0, 0);

        var title = new Label { Text = "NEWERA POS", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Microsoft YaHei", 24, FontStyle.Bold), Padding = new Padding(18, 0, 0, 0), BackColor = Primary, ForeColor = Color.White };
        var printerPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, Margin = new Padding(2) };
        printerPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 68));
        printerPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 32));
        var printerButton = CreateSecondaryButton("打印机\nPrinter");
        printerPanel.Controls.Add(printerButton, 0, 0);
        printerPanel.Controls.Add(headerPrinterStatus, 0, 1);
        var languagePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(4) };
        languagePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        languagePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var chineseButton = CreatePrimaryButton("中文");
        var englishButton = CreateSecondaryButton("EN");
        chineseButton.Margin = new Padding(0, 4, 2, 4);
        englishButton.Margin = new Padding(2, 4, 0, 4);
        languagePanel.Controls.Add(chineseButton, 0, 0);
        languagePanel.Controls.Add(englishButton, 1, 0);
        var drinksButton = CreateSecondaryButton("饮品\nDrinks");
        var addButton = CreateSecondaryButton("添加菜品\nAdd item");
        var manageButton = CreateSecondaryButton("管理菜单\nManage");
        var leftHeader = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 6, Padding = new Padding(8), BackColor = Primary };
        leftHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        leftHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        for (var column = 0; column < 6; column++)
            leftHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
        leftHeader.Controls.Add(title, 0, 0);
        leftHeader.SetColumnSpan(title, 6);
        leftHeader.Controls.Add(printerPanel, 0, 1);
        leftHeader.Controls.Add(languagePanel, 1, 1);
        leftHeader.Controls.Add(manageButton, 2, 1);
        leftHeader.Controls.Add(addButton, 3, 1);
        leftHeader.Controls.Add(drinksButton, 4, 1);
        left.Controls.Add(leftHeader, 0, 0);

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(18, 10, 18, 10), BackColor = Color.FromArgb(255, 255, 255) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        search.PlaceholderText = "搜索菜品 / Search";
        StyleField(search);
        search.Font = new Font("Microsoft YaHei", 22, FontStyle.Bold);
        search.MinimumSize = new Size(200, 60);
        toolbar.Controls.Add(search, 0, 0);
        left.Controls.Add(toolbar, 0, 1);
        var menuHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 100,
            ColumnCount = 2,
            BackColor = Color.White,
            Padding = new Padding(12)
        };
        menuHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        menuHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        menuHeader.Controls.Add(categoryTitle, 0, 0);
        menuHeader.Controls.Add(categoryBack, 1, 0);
        categoryBack.Dock = DockStyle.Fill;
        categoryBack.Margin = new Padding(6);
        categoryBack.Font = new Font("Microsoft YaHei", 11, FontStyle.Bold);
        categoryBack.Visible = false;
        categoryBack.Click += (_, _) =>
        {
            activeCategory = "All";
            categoryTitle.Text = drinkMode
                ? showEnglish ? "Select a Drink Category" : "请选择饮品分类"
                : showEnglish ? "Select a Category" : "请选择分类";
            categoryBack.Visible = false;
            RenderMenu();
        };
        menuView.Controls.Add(menuGrid);
        menuView.Controls.Add(menuHeader);
        left.Controls.Add(menuView, 0, 2);

        search.TextChanged += (_, _) => RenderMenu();

        addButton.Click += (_, _) => ShowAddItemDialog();
        manageButton.Click += (_, _) => ShowManageMenuDialog();
        drinksButton.Click += (_, _) =>
        {
            drinkMode = !drinkMode;
            activeCategory = "All";
            search.Clear();
            drinksButton.BackColor = drinkMode ? Primary : Primary;
            drinksButton.Text = drinkMode ? "返回菜单 / Menu" : "饮品 / Drinks";
            categoryTitle.Text = drinkMode
                ? showEnglish ? "Select a Drink Category" : "请选择饮品分类"
                : showEnglish ? "Select a Category" : "请选择分类";
            categoryBack.Visible = false;
            RenderMenu();
        };
        void SetLanguage(bool english)
        {
            showEnglish = english;
            chineseButton.BackColor = english ? Surface : Primary;
            chineseButton.ForeColor = english ? TextDark : Color.White;
            englishButton.BackColor = english ? Primary : Surface;
            englishButton.ForeColor = english ? Color.White : TextDark;
            search.PlaceholderText = showEnglish ? "Search menu" : "搜索菜品";
            RenderMenu();
            RenderCart();
        }
        chineseButton.Click += (_, _) => SetLanguage(false);
        englishButton.Click += (_, _) => SetLanguage(true);
        printerButton.Click += (_, _) =>
        {
            using var dialog = new PrintDialog();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                receiptPrinter = dialog.PrinterSettings.PrinterName;
                status.Text = "Printer / 打印机: " + receiptPrinter;
                PrintTestPage();
            }
        };
        Load += (_, _) =>
        {
            SelectInstalledPrinter();
            RenderMenu();
        };

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 7, BackColor = Color.White, Margin = new Padding(0), Padding = new Padding(16) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 376));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        root.Controls.Add(right, 1, 0);

        var modePanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2, BackColor = Color.White };
        modePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        modePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 300));
        modePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var restaurantButton = CreatePrimaryButton("堂食\nRestaurant");
        var takeawayButton = CreateSecondaryButton("外卖\nTakeaway");
        restaurantButton.Margin = new Padding(0, 0, 4, 4);
        takeawayButton.Margin = new Padding(4, 0, 0, 4);
        modePanel.Controls.Add(restaurantButton, 0, 0);
        modePanel.Controls.Add(takeawayButton, 1, 0);

        var tablePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        tablePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        tablePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tablePanel.Controls.Add(selectedTableLabel, 0, 0);
        var tableGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 5 };
        for (var column = 0; column < 5; column++)
            tableGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        for (var row = 0; row < 5; row++)
            tableGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        for (var table = MinimumTable; table <= MaximumTable; table++)
            tableGrid.Controls.Add(CreateTableButton(table), (table - 1) % 5, (table - 1) / 5);
        tablePanel.Controls.Add(tableGrid, 0, 1);
        modePanel.Controls.Add(tablePanel, 0, 1);
        modePanel.SetColumnSpan(tablePanel, 2);

        var takeawayPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        takeawayPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        takeawayPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        customerName.Font = new Font("Microsoft YaHei", 14, FontStyle.Bold);
        phoneNumber.Font = new Font("Microsoft YaHei", 14);
        customerName.Height = 76;
        phoneNumber.Height = 76;
        customerName.Visible = true;
        phoneNumber.Visible = true;
        customerName.Margin = new Padding(4);
        phoneNumber.Margin = new Padding(4);
        StyleField(customerName);
        StyleField(phoneNumber);
        takeawayPanel.Controls.Add(customerName, 0, 0);
        takeawayPanel.Controls.Add(phoneNumber, 0, 1);
        modePanel.Controls.Add(takeawayPanel, 0, 1);
        modePanel.SetColumnSpan(takeawayPanel, 2);
        takeawayPanel.Visible = false;

        restaurantButton.Click += (_, _) =>
        {
            orderMode = "Restaurant";
            restaurantButton.BackColor = Primary;
            restaurantButton.ForeColor = Color.White;
            takeawayButton.BackColor = Color.White;
            takeawayButton.ForeColor = TextDark;
            tablePanel.Visible = true;
            takeawayPanel.Visible = false;
            customerName.Visible = false;
            phoneNumber.Visible = false;
        };
        takeawayButton.Click += (_, _) =>
        {
            orderMode = "Takeaway";
            takeawayButton.BackColor = Primary;
            takeawayButton.ForeColor = Color.White;
            restaurantButton.BackColor = Color.White;
            restaurantButton.ForeColor = TextDark;
            tablePanel.Visible = false;
            takeawayPanel.Visible = true;
            customerName.Visible = true;
            phoneNumber.Visible = true;
            customerName.Focus();
        };

        right.Controls.Add(modePanel, 0, 0);

        right.Controls.Add(cartGrid, 0, 1);

        var discountRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4 };
        discountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        discountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        discountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24));
        discountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        discountRow.Controls.Add(subtotalLabel, 0, 0);
        discountRow.Controls.Add(new Label { Text = "优惠", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 18, FontStyle.Bold) }, 1, 0);
        discountRow.Controls.Add(discount, 2, 0);
        var clear = CreateSecondaryButton("清除\nClear");
        clear.Dock = DockStyle.Fill;
        clear.BackColor = Surface;
        clear.ForeColor = Danger;
        clear.FlatAppearance.BorderColor = Danger;
        clear.Click += (_, _) =>
        {
            if (cart.Count == 0) return;
            if (MessageBox.Show(this, "清除当前订单？\nClear current order?", "确认 / Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                ClearOrder();
        };
        discountRow.Controls.Add(clear, 3, 0);
        discount.Font = new Font("Segoe UI", 18, FontStyle.Bold);
        discount.BorderStyle = BorderStyle.FixedSingle;
        discount.ValueChanged += (_, _) => UpdateTotal();
        right.Controls.Add(discountRow, 0, 2);

        var totalsRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        totalsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        totalsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        totalsRow.Controls.Add(new Label { Text = "合计 / TOTAL", Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei", 20, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        totalsRow.Controls.Add(totalLabel, 1, 0);
        totalsRow.BackColor = Color.FromArgb(236, 246, 244);
        totalLabel.ForeColor = TextDark;
        totalLabel.Font = new Font("Segoe UI", 36, FontStyle.Bold);
        totalLabel.TextAlign = ContentAlignment.MiddleRight;
        totalLabel.AutoSize = false;
        right.Controls.Add(totalsRow, 0, 3);

        note.PlaceholderText = "Order note / 备注";
        StyleField(note);
        right.Controls.Add(note, 0, 4);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0, 4, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var place = CreatePrimaryButton("下单并打印\nPlace & Print");
        place.Dock = DockStyle.Fill;
        place.BackColor = Success;
        place.Margin = new Padding(0);
        place.Font = new Font("Microsoft YaHei", 20, FontStyle.Bold);
        place.Click += (_, _) => PlaceOrder();
        bottom.Controls.Add(place, 0, 0);
        right.Controls.Add(bottom, 0, 5);

        status.Text = "Ready / 就绪";
        status.ForeColor = Primary;
        status.Font = new Font("Segoe UI", 14, FontStyle.Bold);
        right.Controls.Add(status, 0, 6);
        UpdateTotal();
    }

    private string receiptPrinter = "";

    private void SelectInstalledPrinter()
    {
        var printerNames = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
        var selected = printerNames.FirstOrDefault(name =>
            name.Contains("Epson", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("EPSON", StringComparison.OrdinalIgnoreCase));
        selected ??= printerNames.FirstOrDefault(name =>
            name.Contains("POS", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Receipt", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Thermal", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(selected))
        {
            var defaultPrinter = new PrinterSettings();
            if (!string.IsNullOrWhiteSpace(defaultPrinter.PrinterName) &&
                !defaultPrinter.PrinterName.Contains("PDF", StringComparison.OrdinalIgnoreCase) &&
                !defaultPrinter.PrinterName.Contains("XPS", StringComparison.OrdinalIgnoreCase) &&
                !defaultPrinter.PrinterName.Contains("OneNote", StringComparison.OrdinalIgnoreCase) &&
                !defaultPrinter.PrinterName.Contains("Fax", StringComparison.OrdinalIgnoreCase))
            {
                selected = defaultPrinter.PrinterName;
            }
        }
        if (!string.IsNullOrWhiteSpace(selected))
        {
            receiptPrinter = selected;
            status.Text = "Printer / 打印机: " + receiptPrinter;
            headerPrinterStatus.Text = selected;
        }
    }

    private void PrintTestPage()
    {
        if (string.IsNullOrWhiteSpace(receiptPrinter))
        {
            SelectInstalledPrinter();
        }
        if (string.IsNullOrWhiteSpace(receiptPrinter))
        {
            MessageBox.Show(this, "未找到可用打印机。\nNo usable printer found.", "打印机 / Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var document = new PrintDocument
        {
            DocumentName = "NewERA POS Printer Test"
        };
        document.PrinterSettings.PrinterName = receiptPrinter;
        document.PrintPage += (_, e) =>
        {
            var title = new Font("Microsoft YaHei", 15, FontStyle.Bold);
            var normal = new Font("Microsoft YaHei", 10, FontStyle.Regular);
            float y = e.MarginBounds.Top;
            e.Graphics!.DrawString("NEWERA POS 打印测试", title, Brushes.Black,
                e.MarginBounds, new StringFormat { Alignment = StringAlignment.Center });
            y += 35;
            e.Graphics.DrawString("Printer: " + receiptPrinter, normal, Brushes.Black, e.MarginBounds.Left, y);
            y += 25;
            e.Graphics.DrawString("打印机测试成功 / Printer test", normal, Brushes.Black, e.MarginBounds.Left, y);
        };
        try
        {
            if (string.IsNullOrWhiteSpace(receiptPrinter))
                SelectInstalledPrinter();
            if (string.IsNullOrWhiteSpace(receiptPrinter))
            {
                MessageBox.Show(this, "未找到可用打印机，请先连接并选择打印机。\nNo printer found. Connect and select a printer first.", "打印机 / Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            document.PrinterSettings.PrinterName = receiptPrinter;
            document.Print();
            status.Text = "Printer test sent / 已发送打印测试: " + receiptPrinter;
            headerPrinterStatus.Text = receiptPrinter;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"无法打印到 {receiptPrinter}\n{ex.Message}", "打印失败 / Print Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static Button CreatePrimaryButton(string text)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Primary,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            AutoEllipsis = false,
            MinimumSize = new Size(48, 48),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private static Button CreateSecondaryButton(string text)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Surface,
            ForeColor = TextDark,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            AutoEllipsis = false,
            MinimumSize = new Size(48, 48),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = Border;
        return button;
    }

    private void ShowTableSelectionDialog()
    {
        using var dialog = new Form
        {
            Text = "选择桌号 / Select Table",
            Size = new Size(620, 650),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft YaHei", 12F)
        };
        var title = new Label
        {
            Text = "选择桌号 / Select Table",
            Dock = DockStyle.Top,
            Height = 58,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Microsoft YaHei", 18, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Primary
        };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 5,
            Padding = new Padding(10)
        };
        for (var column = 0; column < 5; column++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        for (var row = 0; row < 5; row++)
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));

        for (var table = MinimumTable; table <= MaximumTable; table++)
        {
            var tableNumber = table;
            var tableButton = new Button
            {
                Text = tableNumber.ToString(),
                Dock = DockStyle.Fill,
                Margin = new Padding(5),
                Size = new Size(100, 100),
                FlatStyle = FlatStyle.Flat,
                BackColor = tableNumber == selectedTable ? Accent : Surface,
                ForeColor = TextDark,
                Font = new Font("Segoe UI", 22, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Tag = tableNumber
            };
            tableButton.FlatAppearance.BorderSize = 2;
            tableButton.FlatAppearance.BorderColor = Border;
            tableButton.Click += (_, _) =>
            {
                selectedTable = Math.Clamp(tableNumber, MinimumTable, MaximumTable);
                selectedTableLabel.Text = $"桌号 / Table: {selectedTable}";
                foreach (var control in grid.Controls)
                {
                    if (control is Button button && button.Tag is int buttonTable)
                    {
                        button.BackColor = buttonTable == selectedTable ? Accent : Surface;
                        button.ForeColor = TextDark;
                    }
                }
                foreach (var control in ControlsRecursive(this))
                {
                    if (control is Button button && button.Tag as string == "TablePicker")
                        button.Text = $"选择桌号 1–25  /  Table {selectedTable}";
                }
                dialog.Close();
            };
            grid.Controls.Add(tableButton, (table - 1) % 5, (table - 1) / 5);
        }
        dialog.Controls.Add(grid);
        dialog.Controls.Add(title);
        dialog.ShowDialog(this);
    }

    private Button CreateTableButton(int table)
    {
        table = Math.Clamp(table, MinimumTable, MaximumTable);
        var button = new Button
        {
            Text = table.ToString(),
            Dock = DockStyle.Fill,
            Margin = new Padding(3),
            FlatStyle = FlatStyle.Flat,
            BackColor = table == selectedTable ? Accent : Surface,
            ForeColor = TextDark,
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Tag = table
        };
        button.FlatAppearance.BorderSize = 2;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 246, 244);
        button.Click += (_, _) =>
        {
            selectedTable = Math.Clamp(table, MinimumTable, MaximumTable);
            selectedTableLabel.Text = $"桌号 / Table: {selectedTable}";
            UpdateTableGridSelection(table);
        };
        return button;
    }

    private void UpdateTableGridSelection(int selected)
    {
        foreach (var control in ControlsRecursive(this))
        {
            if (control is Button tableButton && tableButton.Tag is int table)
            {
                tableButton.BackColor = table == selected ? Accent : Surface;
                tableButton.ForeColor = TextDark;
            }
        }
    }

    private static IEnumerable<Control> ControlsRecursive(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            yield return control;
            foreach (var child in ControlsRecursive(control))
                yield return child;
        }
    }

    private static readonly Dictionary<string, string> CategoryTranslations = new(StringComparer.Ordinal)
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

    private static readonly HashSet<string> DrinkCategories = new(StringComparer.Ordinal)
    {
        "瓶装啤酒",
        "香槟/气泡酒",
        "红葡萄酒",
        "桃红葡萄酒",
        "软饮料",
        "烈酒",
        "茶/咖啡",
        "白葡萄酒",
        "调饮"
    };

    private static bool IsDrinkCategory(string category)
    {
        return DrinkCategories.Contains(category);
    }

    private static string TranslateCategory(string category)
    {
        return CategoryTranslations.TryGetValue(category, out var translated)
            ? translated
            : category;
    }

    private static (string Chinese, string English) SplitCategoryName(string category)
    {
        if (!category.Any(c => c >= 0x3400))
            return (category, category);
        if (category.Contains("(") && category.Contains(")"))
        {
            var open = category.IndexOf('(');
            var chinese = category[..open].Trim();
            var english = category[(open + 1)..category.LastIndexOf(')')].Trim();
            return (chinese, string.IsNullOrWhiteSpace(english) ? "English name unavailable" : english);
        }
        var chineseName = CategoryTranslations.ContainsKey(category) ? category : category;
        var englishName = TranslateCategory(category);
        if (englishName == category)
            englishName = "English name unavailable";
        return (chineseName, englishName);
    }

    private static void StyleField(Control field)
    {
        field.Font = new Font("Segoe UI", 20);
        field.Margin = new Padding(8);
        if (field is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
            textBox.AutoSize = false;
        }
        else if (field is ComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
        }
    }

    private void RenderMenu()
    {
        menuGrid.Controls.Clear();
        var query = search.Text.Trim();

        if (activeCategory == "All")
        {
            categoryTitle.Text = drinkMode
                ? showEnglish ? "Select a Drink Category" : "请选择饮品分类"
                : showEnglish ? "Select a Category" : "请选择分类";
            categoryBack.Visible = false;
            foreach (var categoryName in menu.Categories.Where(c =>
                drinkMode ? IsDrinkCategory(c) : !IsDrinkCategory(c)))
            {
                var categoryCount = menu.Items.Count(i => i.Category == categoryName);
                var tintIndex = Math.Abs(categoryName.GetHashCode()) % 6;
                var tint = new[] {
                    Color.FromArgb(236, 253, 245),
                    Color.FromArgb(239, 246, 255),
                    Color.FromArgb(255, 247, 237),
                    Color.FromArgb(253, 242, 248),
                    Color.FromArgb(245, 243, 255),
                    Color.FromArgb(255, 251, 235)
                }[tintIndex];
                var split = SplitCategoryName(categoryName);
                var button = new Button
                {
                    Width = 280,
                    Height = 160,
                    Margin = new Padding(16),
                    BackColor = Surface,
                    FlatStyle = FlatStyle.Flat,
                    Tag = categoryName,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Microsoft YaHei", 20, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.BorderSize = 2;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 246, 244);
                var displayCategory = showEnglish
                    ? split.English
                    : split.Chinese;
                var label = $"{displayCategory}\r\n{categoryCount} 项";
                button.Text = label;
                button.Click += (_, _) =>
                {
                    activeCategory = categoryName;
                    search.Clear();
                    categoryTitle.Text = showEnglish
                        ? $"{TranslateCategory(categoryName)} - {categoryCount} items"
                        : $"{categoryName} - {categoryCount} 项";
                    categoryBack.Visible = true;
                    RenderMenu();
                };
                menuGrid.Controls.Add(button);
            }
            return;
        }

        categoryBack.Visible = true;
        foreach (var item in menu.Items.Where(i =>
            (activeCategory == "All" || i.Category == activeCategory) &&
            (query.Length == 0 ||
             i.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             i.NameZh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             i.Code.Contains(query, StringComparison.OrdinalIgnoreCase))))
        {
            var button = new Button
            {
                Width = 280,
                Height = 210,
                Margin = new Padding(16),
                BackColor = Surface,
                FlatStyle = FlatStyle.Flat,
                Tag = item,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei", 20, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 246, 244);
            var displayName = showEnglish
                ? (!string.IsNullOrWhiteSpace(item.NameEn) ? item.NameEn : "English name unavailable")
                : (!string.IsNullOrWhiteSpace(item.NameZh) ? item.NameZh : "中文名称未提供");
            var priceText = item.Price == 0
                ? "\r\n£0.00  ⚠ Price needed"
                : $"\r\n£{item.Price:0.00}";
            button.Text = $"{displayName}{priceText}";
            button.Click += (_, _) => AddToCart(item);
            button.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right) ShowEditItemDialog(item);
            };
            menuGrid.Controls.Add(button);
        }
    }

    private void AddToCart(MenuItem item)
    {
        var line = cart.FirstOrDefault(x => x.Item.Code == item.Code && x.Item.NameEn == item.NameEn);
        if (line == null) cart.Add(new CartLine { Item = item, Quantity = 1 });
        else line.Quantity++;
        RenderCart();
    }

    private void RenderCart()
    {
        cartGrid.Controls.Clear();
        if (cart.Count == 0)
        {
            cartGrid.Controls.Add(new Label
            {
                Text = "No items yet / 暂无菜品",
                Dock = DockStyle.Top,
                Height = 80,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei", 16, FontStyle.Bold),
                ForeColor = TextMuted
            });
            UpdateTotal();
            return;
        }
        foreach (var line in cart)
        {
            var itemName = showEnglish
                ? (!string.IsNullOrWhiteSpace(line.Item.NameEn) ? line.Item.NameEn : "English name unavailable")
                : (!string.IsNullOrWhiteSpace(line.Item.NameZh) ? line.Item.NameZh : "中文名称未提供");
            var card = new Panel
            {
                Width = Math.Max(360, cartGrid.ClientSize.Width - 12),
                Height = 92,
                Margin = new Padding(0, 0, 0, 8),
                BackColor = Color.FromArgb(248, 250, 252),
                BorderStyle = BorderStyle.FixedSingle
            };
            var name = new Label
            {
                Text = itemName,
                Location = new Point(10, 8),
                Size = new Size(Math.Max(150, card.Width - 260), 48),
                Font = new Font("Microsoft YaHei", 14, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var price = new Label
            {
                Text = $"£{line.Item.Price * line.Quantity:0.00}",
                Location = new Point(card.Width - 240, 8),
                Size = new Size(80, 34),
                Font = new Font("Segoe UI", 16, FontStyle.Bold),
                ForeColor = Primary,
                TextAlign = ContentAlignment.MiddleRight
            };
            var remove = CreateCartButton("×");
            remove.Location = new Point(card.Width - 60, 8);
            remove.Click += (_, _) =>
            {
                cart.Remove(line);
                RenderCart();
            };
            var minus = CreateCartButton("−");
            minus.Location = new Point(card.Width - 132, 44);
            minus.Click += (_, _) =>
            {
                line.Quantity--;
                if (line.Quantity <= 0) cart.Remove(line);
                RenderCart();
            };
            var quantity = new Label
            {
                Text = line.Quantity.ToString(),
                Location = new Point(card.Width - 84, 44),
                Size = new Size(48, 48),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 16, FontStyle.Bold)
            };
            var plus = CreateCartButton("+");
            plus.Location = new Point(card.Width - 36, 44);
            plus.Click += (_, _) =>
            {
                line.Quantity++;
                RenderCart();
            };
            card.Controls.AddRange([name, price, remove, minus, quantity, plus]);
            cartGrid.Controls.Add(card);
        }
        UpdateTotal();
    }

    private static Button CreateCartButton(string text)
    {
        return new Button
        {
            Size = new Size(48, 48),
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = Surface,
            ForeColor = Primary,
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
    }

    private void UpdateTotal()
    {
        var subtotal = cart.Sum(x => x.Item.Price * x.Quantity);
        var total = Math.Max(0, subtotal - discount.Value);
        subtotalLabel.Text = $"小计 / Subtotal\n£{subtotal:0.00}";
        totalLabel.Text = $"£{total:0.00}";
    }

    private void ClearOrder()
    {
        cart.Clear();
        discount.Value = 0;
        note.Clear();
        customerName.Clear();
        phoneNumber.Clear();
        selectedTable = MinimumTable;
        selectedTableLabel.Text = $"桌号 / Table: {MinimumTable}";
        UpdateTableGridSelection(MinimumTable);
        foreach (var control in ControlsRecursive(this))
        {
            if (control is Button button && button.Tag as string == "TablePicker")
                button.Text = $"选择桌号 1–25  /  Table {MinimumTable}";
        }
        RenderCart();
    }

    private void PlaceOrder()
    {
        if (cart.Count == 0)
        {
            MessageBox.Show(this, "Add at least one item.\n请先添加菜品。", "No items / 没有菜品", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (orderMode == "Takeaway" && string.IsNullOrWhiteSpace(customerName.Text))
        {
            MessageBox.Show(this, "外卖订单请输入顾客姓名。\nEnter a customer name for the takeaway order.", "顾客姓名 / Customer name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var subtotal = cart.Sum(x => x.Item.Price * x.Quantity);
        var order = new SavedOrder
        {
            Id = NextOrderId(),
            CreatedAt = DateTime.Now,
            OrderType = orderMode,
            CustomerName = orderMode == "Takeaway" ? customerName.Text.Trim() : "",
            PhoneNumber = orderMode == "Takeaway" ? phoneNumber.Text.Trim() : "",
            TableNumber = orderMode == "Restaurant"
                ? Math.Clamp(selectedTable, MinimumTable, MaximumTable)
                : null,
            Subtotal = subtotal,
            Discount = discount.Value,
            Total = Math.Max(0, subtotal - discount.Value),
            Note = note.Text,
            Lines = cart.Select(x => new CartLine { Item = x.Item, Quantity = x.Quantity }).ToList()
        };
        var orderPath = Path.Combine(ordersDirectory, $"order-{order.Id:D6}.json");
        File.WriteAllText(orderPath, JsonSerializer.Serialize(order, new JsonSerializerOptions { WriteIndented = true }));

        receiptToPrint = new OrderReceipt(order);
        var document = new PrintDocument();
        document.DocumentName = $"NewERA POS Receipt {order.Id}";
        if (string.IsNullOrWhiteSpace(receiptPrinter))
            SelectInstalledPrinter();
        if (string.IsNullOrWhiteSpace(receiptPrinter))
        {
            MessageBox.Show(this, "未找到可用打印机，请先连接并选择打印机。\nNo printer found. Connect and select a printer first.", "打印机 / Printer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!string.IsNullOrWhiteSpace(receiptPrinter))
            document.PrinterSettings.PrinterName = receiptPrinter;
        document.PrintPage += PrintReceipt;
        try
        {
            document.Print();
            status.Text = $"Receipt sent / 已发送小票 #{order.Id}: " + receiptPrinter;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Order saved, but printing failed:\n" + ex.Message, "Print failed / 打印失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        ClearOrder();
    }

    private void PrintReceipt(object sender, PrintPageEventArgs e)
    {
        if (receiptToPrint == null) return;
        receiptToPrint.Draw(e.Graphics!, e.MarginBounds);
    }

    private int NextOrderId()
    {
        var files = Directory.GetFiles(ordersDirectory, "order-*.json");
        var max = 0;
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file).Replace("order-", "");
            if (int.TryParse(name, out var id)) max = Math.Max(max, id);
        }
        return max + 1;
    }

    private void ShowAddItemDialog()
    {
        using var dialog = new Form
        {
            Text = "Add menu item / 添加菜品",
            Size = new Size(520, 430),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft YaHei", 9F)
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var code = new TextBox();
        var nameZh = new TextBox();
        var nameEn = new TextBox();
        var categorySelect = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
        categorySelect.Items.AddRange(menu.Categories.Cast<object>().ToArray());
        if (categorySelect.Items.Count > 0) categorySelect.SelectedIndex = 0;
        var price = new NumericUpDown { DecimalPlaces = 2, Maximum = 100000, Minimum = 0 };
        layout.RowCount = 7;
        layout.Controls.Add(new Label { Text = "Code / 编号", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        layout.Controls.Add(code, 1, 0);
        layout.Controls.Add(new Label { Text = "Chinese / 中文", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        layout.Controls.Add(nameZh, 1, 1);
        layout.Controls.Add(new Label { Text = "English", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
        layout.Controls.Add(nameEn, 1, 2);
        layout.Controls.Add(new Label { Text = "Category / 类别", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
        layout.Controls.Add(categorySelect, 1, 3);
        layout.Controls.Add(new Label { Text = "Price / 价格", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 4);
        layout.Controls.Add(price, 1, 4);
        var save = new Button { Text = "Save / 保存", Dock = DockStyle.Fill };
        layout.Controls.Add(save, 1, 5);

        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nameZh.Text) && string.IsNullOrWhiteSpace(nameEn.Text))
            {
                MessageBox.Show(dialog, "Enter a Chinese or English name.\n请输入菜品名称。");
                return;
            }
            var categoryName = categorySelect.Text.Trim();
            if (!string.IsNullOrEmpty(categoryName) && !menu.Categories.Contains(categoryName))
                menu.Categories.Add(categoryName);
            menu.Items.Add(new MenuItem
            {
                Code = code.Text.Trim(),
                NameZh = nameZh.Text.Trim(),
                NameEn = nameEn.Text.Trim(),
                Category = categoryName,
                Price = price.Value
            });
            SaveMenu();
            RefreshCategoryList();
            RenderMenu();
            dialog.Close();
        };
        dialog.Controls.Add(layout);
        dialog.ShowDialog(this);
    }

    private void ShowManageMenuDialog()
    {
        using var dialog = new Form
        {
            Text = "管理菜单 / Manage Menu",
            Size = new Size(760, 620),
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Microsoft YaHei", 9F)
        };
        var searchBox = new TextBox { Dock = DockStyle.Top, Height = 36, PlaceholderText = "搜索中文、英文或编号" };
        var list = new ListBox { Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei", 10) };
        list.Items.AddRange(menu.Items.Cast<object>().ToArray());
        list.Format += (_, e) =>
        {
            if (e.ListItem is MenuItem item)
                e.Value = $"{item.NameZh}{(string.IsNullOrWhiteSpace(item.NameEn) ? "" : " / " + item.NameEn)}  [{item.Category}]  £{item.Price:0.00}";
        };
        searchBox.TextChanged += (_, _) =>
        {
            var query = searchBox.Text.Trim();
            list.Items.Clear();
            foreach (var item in menu.Items.Where(i =>
                string.IsNullOrEmpty(query) ||
                i.NameZh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Code.Contains(query, StringComparison.OrdinalIgnoreCase)))
                list.Items.Add(item);
        };
        var editButton = CreatePrimaryButton("修改价格和类别");
        editButton.Dock = DockStyle.Bottom;
        editButton.Height = 48;
        editButton.Click += (_, _) =>
        {
            if (list.SelectedItem is MenuItem item)
                ShowEditItemDialog(item);
        };
        dialog.Controls.Add(list);
        dialog.Controls.Add(editButton);
        dialog.Controls.Add(searchBox);
        dialog.ShowDialog(this);
    }

    private void ShowEditItemDialog(MenuItem item)
    {
        using var dialog = new Form
        {
            Text = "修改菜品 / Edit Item",
            Size = new Size(520, 430),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Microsoft YaHei", 9F)
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowCount = 6;
        var code = new TextBox { Text = item.Code };
        var nameZh = new TextBox { Text = item.NameZh };
        var nameEn = new TextBox { Text = item.NameEn };
        var categorySelect = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Text = item.Category };
        categorySelect.Items.AddRange(menu.Categories.Cast<object>().ToArray());
        var price = new NumericUpDown { DecimalPlaces = 2, Maximum = 100000, Minimum = 0, Value = item.Price };
        layout.Controls.Add(new Label { Text = "编号 / Code", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        layout.Controls.Add(code, 1, 0);
        layout.Controls.Add(new Label { Text = "中文名称", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        layout.Controls.Add(nameZh, 1, 1);
        layout.Controls.Add(new Label { Text = "English name", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
        layout.Controls.Add(nameEn, 1, 2);
        layout.Controls.Add(new Label { Text = "类别 / Category", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
        layout.Controls.Add(categorySelect, 1, 3);
        layout.Controls.Add(new Label { Text = "价格 / Price", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 4);
        layout.Controls.Add(price, 1, 4);
        var save = CreatePrimaryButton("保存");
        layout.Controls.Add(save, 1, 5);
        var deleteButton = new Button
        {
            Text = "删除菜品 / Delete Item",
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(190, 24, 32),
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei", 10, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        deleteButton.FlatAppearance.BorderSize = 0;
        layout.Controls.Add(deleteButton, 1, 6);
        deleteButton.Click += (_, _) =>
        {
            var displayName = !string.IsNullOrWhiteSpace(item.NameZh)
                ? item.NameZh
                : item.NameEn;
            var confirmation = MessageBox.Show(
                dialog,
                $"确定删除 {displayName} 吗？\nDelete {displayName}?",
                "删除菜品 / Delete Item",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirmation != DialogResult.Yes)
                return;

            menu.Items.Remove(item);
            SaveMenu();
            RefreshCategoryList();
            RenderMenu();
            RenderCart();
            dialog.Close();
        };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nameZh.Text) && string.IsNullOrWhiteSpace(nameEn.Text))
            {
                MessageBox.Show(dialog, "请输入菜品名称。", "菜品名称", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var categoryName = categorySelect.Text.Trim();
            if (!string.IsNullOrEmpty(categoryName) && !menu.Categories.Contains(categoryName))
                menu.Categories.Add(categoryName);
            item.Code = code.Text.Trim();
            item.NameZh = nameZh.Text.Trim();
            item.NameEn = nameEn.Text.Trim();
            item.Category = categoryName;
            item.Price = price.Value;
            SaveMenu();
            RefreshCategoryList();
            RenderMenu();
            RenderCart();
            dialog.Close();
        };
        dialog.Controls.Add(layout);
        dialog.ShowDialog(this);
    }

    private void RefreshCategoryList()
    {
        var selected = category.SelectedItem?.ToString();
        category.Items.Clear();
        category.Items.Add("全部");
        category.Items.AddRange(menu.Categories.Cast<object>().ToArray());
        if (selected != null && category.Items.Contains(selected)) category.SelectedItem = selected;
        else category.SelectedIndex = 0;
    }
}

public sealed class OrderReceipt
{
    private readonly SavedOrder order;

    public OrderReceipt(SavedOrder order) => this.order = order;

    public void Draw(Graphics graphics, Rectangle bounds)
    {
        var english = new Font("Segoe UI", 9, FontStyle.Regular);
        var chinese = new Font("Microsoft YaHei", 9, FontStyle.Regular);
        var title = new Font("Microsoft YaHei", 13, FontStyle.Bold);
        float y = bounds.Top;
        graphics.DrawString("NEWERA POS", title, Brushes.Black, bounds, new StringFormat { Alignment = StringAlignment.Center });
        y += 28;
        graphics.DrawString($"Order / 订单 #{order.Id}", chinese, Brushes.Black, bounds.Left, y);
        y += 20;
        graphics.DrawString(order.CreatedAt.ToString("yyyy-MM-dd HH:mm"), english, Brushes.Black, bounds.Left, y);
        y += 20;
        graphics.DrawString(order.OrderType, chinese, Brushes.Black, bounds.Left, y);
        y += 24;
        if (order.OrderType == "Takeaway")
        {
            if (!string.IsNullOrWhiteSpace(order.CustomerName))
            {
                graphics.DrawString($"Name / 姓名: {order.CustomerName}", chinese, Brushes.Black, bounds.Left, y);
                y += 20;
            }
            if (!string.IsNullOrWhiteSpace(order.PhoneNumber))
            {
                graphics.DrawString($"Phone / 电话: {order.PhoneNumber}", chinese, Brushes.Black, bounds.Left, y);
                y += 20;
            }
        }
        else if (order.TableNumber.HasValue)
        {
            graphics.DrawString($"Table / 桌号: {order.TableNumber}", chinese, Brushes.Black, bounds.Left, y);
            y += 20;
        }
        graphics.DrawLine(Pens.Black, bounds.Left, y, bounds.Right, y);
        y += 8;

        foreach (var line in order.Lines)
        {
            var name = $"{line.Item.NameZh} / {line.Item.NameEn}";
            graphics.DrawString(name, chinese, Brushes.Black, bounds.Left, y);
            y += 18;
            graphics.DrawString($"{line.Quantity} x £{line.Item.Price:0.00}", english, Brushes.Black, bounds.Left, y);
            graphics.DrawString($"£{line.Item.Price * line.Quantity:0.00}", english, Brushes.Black, bounds.Right - 70, y);
            y += 22;
        }

        graphics.DrawLine(Pens.Black, bounds.Left, y, bounds.Right, y);
        y += 8;
        graphics.DrawString($"Subtotal / 小计: £{order.Subtotal:0.00}", chinese, Brushes.Black, bounds.Left, y);
        y += 22;
        graphics.DrawString($"Discount / 优惠: £{order.Discount:0.00}", chinese, Brushes.Black, bounds.Left, y);
        y += 22;
        graphics.DrawString($"TOTAL / 合计: £{order.Total:0.00}", title, Brushes.Black, bounds.Left, y);
        y += 30;
        if (!string.IsNullOrWhiteSpace(order.Note))
        {
            graphics.DrawString($"Note / 备注: {order.Note}", chinese, Brushes.Black, bounds.Left, y);
            y += 22;
        }
        graphics.DrawString("Thank you / 谢谢", chinese, Brushes.Black, bounds, new StringFormat { Alignment = StringAlignment.Center });
    }
}
