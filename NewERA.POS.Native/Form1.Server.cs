using System.Text.Json;

namespace NewERA.POS.Native;

// The connection to the server that holds the menu and the orders.
public partial class Form1
{
    private const string DefaultServer = "http://localhost:5080";
    private const int DefaultPort = 5080;

    private sealed record Settings(string Server);

    private readonly string settingsPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private readonly System.Windows.Forms.Timer syncTimer = new() { Interval = 1000 };
    private string serverAddress = DefaultServer;
    private PosClient server = null!;
    private string menuStamp = "", ordersStamp = "";
    private bool connected, syncing;
    // Answers can arrive out of order; an older one must not replace a newer one.
    private int syncsSent, syncsApplied;

    /// <summary>Raised when the menu or the open tables change, so that an open window can redraw.</summary>
    private event Action? DataChanged;

    private void SetUpServer()
    {
        try
        {
            if (File.Exists(settingsPath) &&
                NormaliseAddress(JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath))?.Server) is { } saved)
                serverAddress = saved;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // The address is asked for again if the default does not answer.
        }
        server = new PosClient(serverAddress);
        syncTimer.Tick += async (_, _) => await SyncAsync();
        Disposed += (_, _) =>
        {
            syncTimer.Dispose();
            server.Dispose();
        };
    }

    /// <summary>Accepts "192.168.1.10" as well as a full address. Null if it is not an address.</summary>
    private static string? NormaliseAddress(string? text)
    {
        text = text?.Trim().TrimEnd('/') ?? "";
        if (text.Length == 0) return null;
        if (!text.Contains("://")) text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            return null;
        var hasPort = text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..].Contains(':');
        return new UriBuilder(uri.Scheme, uri.Host, hasPort ? uri.Port : DefaultPort).Uri.ToString().TrimEnd('/');
    }

    private void ConnectAtStart()
    {
        if (!RefreshNow()) ShowServerDialog();
        syncTimer.Start();
    }

    private async Task SyncAsync()
    {
        if (syncing) return;
        syncing = true;
        var client = server;
        var number = ++syncsSent;
        try
        {
            var response = await client.Sync(menuStamp, ordersStamp);
            if (IsDisposed || client != server) return;
            SetConnected(true);
            Apply(number, response);
            // An earlier send that was never confirmed, with nothing left on screen to send again.
            if (pending != null && !submitting && editing == null && cart.Count == 0 && CanFocus)
                ResolvePending();
        }
        catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException or ObjectDisposedException)
        {
            if (!IsDisposed && client == server) SetConnected(false);
        }
        finally
        {
            syncing = false;
        }
    }

    /// <summary>Fetches whatever has changed now rather than at the next tick. False if the server cannot be reached.</summary>
    private bool RefreshNow(IWin32Window? owner = null)
    {
        var number = ++syncsSent;
        try
        {
            var response = Ask(() => server.Sync(menuStamp, ordersStamp), owner);
            SetConnected(true);
            Apply(number, response);
            return true;
        }
        catch (Exception ex) when (ex is PosUnavailableException or PosRejectedException)
        {
            SetConnected(false);
            return false;
        }
    }

    private void Apply(int number, SyncResponse response)
    {
        if (number < syncsApplied) return;
        syncsApplied = number;
        if (response.OpenOrders != null)
        {
            ordersStamp = response.OrdersStamp;
            openOrders.Clear();
            openOrders.AddRange(response.OpenOrders);
            RefreshTableButton();
        }
        if (response.Menu != null)
        {
            menuStamp = response.MenuStamp;
            ApplyMenu(response.Menu);
        }
        if (response.OpenOrders != null || response.Menu != null) DataChanged?.Invoke();
    }

    private void ApplyMenu(MenuData latest)
    {
        var byId = latest.Items.ToDictionary(item => item.Id);
        // Dishes not yet sent follow the menu. Lines of a placed order have no id and keep what was ordered.
        foreach (var line in cart.SelectMany(line => line.Extras.Prepend(line)))
            if (line.Item.Id != 0 && byId.TryGetValue(line.Item.Id, out var current))
                line.Item = current;
        menu = latest;
        RenderMenu();
        RenderCart();
    }

    private void SetConnected(bool value)
    {
        if (connected == value) return;
        connected = value;
        ShowConnection();
    }

    private void ShowConnection()
    {
        status.ForeColor = connected ? Theme.Muted : Theme.Danger;
        status.Text = connected
            ? T("就绪", "Ready")
            : T("连接不到服务器 · 点此设置", "Cannot reach the server · tap to set it up");
    }

    /// <summary>
    /// Runs one request while a small window keeps the screen from being tapped. The window only becomes
    /// visible if the server is slow.
    /// </summary>
    private TResult Ask<TResult>(Func<Task<TResult>> request, IWin32Window? owner = null)
    {
        using var dialog = CreateDialog("NewERA POS");
        dialog.ClientSize = new Size(Theme.S(360), Theme.S(90));
        dialog.ControlBox = false;
        dialog.Opacity = 0;
        dialog.Controls.Add(new FitLabel { Text = T("正在连接服务器…", "Talking to the server…"), Dock = DockStyle.Fill, Align = StringAlignment.Center });
        using var reveal = new System.Windows.Forms.Timer { Interval = 400 };
        reveal.Tick += (_, _) => dialog.Opacity = 1;
        Task<TResult>? task = null;
        dialog.Shown += async (_, _) =>
        {
            reveal.Start();
            task = request();
            await Task.WhenAny(task);
            dialog.DialogResult = DialogResult.OK;
        };
        dialog.FormClosing += (_, e) => e.Cancel = task is not { IsCompleted: true };
        dialog.ShowDialog(owner ?? this);
        return task!.GetAwaiter().GetResult();
    }

    private void ShowServerDialog()
    {
        using var dialog = CreateDialog(T("服务器设置", "Server settings"));
        dialog.ClientSize = FitToScreen(560, 270);
        var address = new TextBox { Text = serverAddress };
        var help = new FitLabel
        {
            Text = T("主机上填 localhost；另一台收银机填主机的固定 IP，例如 192.168.1.10",
                "On the host PC use localhost. On the other till use the host's fixed IP, for example 192.168.1.10"),
            TextSize = 13,
            ForeColor = Theme.Muted,
            Align = StringAlignment.Center
        };
        var state = new FitLabel { TextSize = 15, Align = StringAlignment.Center };
        void ShowState()
        {
            state.ForeColor = connected ? Theme.Primary : Theme.Danger;
            state.Text = connected ? T("已连接", "Connected") : T("未连接", "Not connected");
        }
        ShowState();
        var save = new FitButton(T("保存并连接", "Save and connect"), ButtonKind.Selected);
        var close = new FitButton(T("关闭", "Close")) { DialogResult = DialogResult.Cancel };
        dialog.AcceptButton = save;
        dialog.CancelButton = close;
        save.Click += (_, _) =>
        {
            if (NormaliseAddress(address.Text) is not { } normalised)
            {
                MessageBox.Show(dialog, "请输入有效的地址。\nEnter a valid address.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                File.WriteAllText(settingsPath, JsonSerializer.Serialize(new Settings(normalised)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(dialog, $"无法保存设置。\nThe setting could not be saved.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            address.Text = serverAddress = normalised;
            var previous = server;
            server = new PosClient(serverAddress);
            previous.Dispose();
            menuStamp = ordersStamp = "";
            connected = false;
            if (RefreshNow(dialog)) dialog.Close();
            else
            {
                ShowConnection();
                ShowState();
            }
        };

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(14));
        AddRow(layout, new InputBox(address, 20), 60);
        AddRow(layout, help, 50);
        AddRow(layout, state, 0);
        AddRow(layout, Columns((close, 160), (save, 0)), 62);
        dialog.Controls.Add(layout);
        dialog.ShowDialog(this);
    }
}
