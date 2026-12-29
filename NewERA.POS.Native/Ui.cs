using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NewERA.POS.Native;

internal static partial class Theme
{
    public static readonly Color Background = Color.FromArgb(241, 243, 246);
    public static readonly Color Surface = Color.White;
    public static readonly Color Header = Color.FromArgb(15, 40, 48);
    public static readonly Color Ink = Color.FromArgb(24, 32, 44);
    public static readonly Color Muted = Color.FromArgb(96, 106, 120);
    public static readonly Color Primary = Color.FromArgb(13, 110, 104);
    public static readonly Color PrimarySoft = Color.FromArgb(228, 243, 241);
    public static readonly Color Success = Color.FromArgb(22, 128, 61);
    public static readonly Color Danger = Color.FromArgb(185, 28, 28);
    public static readonly Color Warning = Color.FromArgb(173, 87, 0);
    public static readonly Color Border = Color.FromArgb(216, 221, 228);

    // One factor drives every size and font, so proportions hold on any screen or DPI.
    public static float Scale { get; set; } = 1F;

    public static void Initialize(Rectangle workingArea, float dpiScale)
    {
        var fit = Math.Min(workingArea.Width / 1280F, workingArea.Height / 700F);
        Scale = Math.Clamp(fit, 0.75F, Math.Max(dpiScale, 1.25F));
    }

    public static int S(int value) => (int)Math.Round(value * Scale);

    private static readonly Dictionary<(float, bool), Font> Fonts = [];
    private static readonly Graphics Measurer = CreateMeasurer();

    private static Graphics CreateMeasurer()
    {
        var graphics = Graphics.FromImage(new Bitmap(1, 1));
        graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        return graphics;
    }

    public static Font Font(float size, bool bold = false)
    {
        var pixels = MathF.Round(size * Scale);
        if (!Fonts.TryGetValue((pixels, bold), out var font))
            Fonts[(pixels, bold)] = font = new Font("Microsoft YaHei UI", pixels, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return font;
    }

    public static int TextHeight(string text, Font font, int width) =>
        (int)Math.Ceiling(Measurer.MeasureString(text, font, Math.Max(1, width)).Height);

    [GeneratedRegex(@"[^\s⺀-￿]+")]
    private static partial Regex LatinWord();

    private static bool Fits(string text, Font font, Size box) =>
        TextHeight(text, font, box.Width) <= box.Height &&
        LatinWord().Matches(text).All(word => Measurer.MeasureString(word.Value, font).Width <= box.Width);

    /// <summary>Largest font, up to <paramref name="size"/>, that shows all of the text inside the box.</summary>
    public static Font FitFont(string text, Size box, float size, bool bold)
    {
        var font = Font(size, bold);
        while (size > 6 && !Fits(text, font, box))
            font = Font(--size, bold);
        return font;
    }

    public static void DrawText(Graphics graphics, string text, Font font, Color color, Rectangle area,
        StringAlignment horizontal = StringAlignment.Center, StringAlignment vertical = StringAlignment.Center)
    {
        graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = horizontal, LineAlignment = vertical };
        format.FormatFlags |= StringFormatFlags.NoClip;
        graphics.DrawString(text, font, brush, area, format);
    }

    public static void DrawRounded(Graphics graphics, Rectangle area, Color fill, Color border, int borderWidth = 1)
    {
        var diameter = Math.Max(2, Math.Min(S(16), Math.Min(area.Width, area.Height) - 1));
        using var path = new GraphicsPath();
        path.AddArc(area.Left, area.Top, diameter, diameter, 180, 90);
        path.AddArc(area.Right - diameter - 1, area.Top, diameter, diameter, 270, 90);
        path.AddArc(area.Right - diameter - 1, area.Bottom - diameter - 1, diameter, diameter, 0, 90);
        path.AddArc(area.Left, area.Bottom - diameter - 1, diameter, diameter, 90, 90);
        path.CloseFigure();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(fill);
        graphics.FillPath(brush, path);
        using var pen = new Pen(border, borderWidth);
        graphics.DrawPath(pen, path);
        graphics.SmoothingMode = SmoothingMode.Default;
    }
}

internal enum ButtonKind { Plain, Selected, Success, Danger, Header, HeaderSelected }

/// <summary>A touch button whose caption wraps and shrinks so it is never cut off.</summary>
internal sealed class FitButton : Button
{
    private ButtonKind kind;
    private string subtitle = "";
    private bool hovered;
    private bool pressed;

    public float TextSize { get; set; } = 16;
    public float SubtitleSize { get; set; } = 13;
    public Color? SubtitleColor { get; set; }
    public Color? Stripe { get; set; }
    public bool Dense { get; set; }

    public ButtonKind Kind
    {
        get => kind;
        set { kind = value; Invalidate(); }
    }

    public string Subtitle
    {
        get => subtitle;
        set { subtitle = value; Invalidate(); }
    }

    public FitButton(string text = "", ButtonKind kind = ButtonKind.Plain)
    {
        Text = text;
        this.kind = kind;
        Dock = DockStyle.Fill;
        Margin = new Padding(Theme.S(3));
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
    }

    /// <summary>Height needed to show the caption at full size in the given width.</summary>
    public int HeightFor(int width)
    {
        var inner = Math.Max(1, width - Theme.S(20));
        var height = Theme.TextHeight(Text, Theme.Font(TextSize, true), inner) + Theme.S(20);
        if (subtitle.Length > 0)
            height += Theme.TextHeight(subtitle, Theme.Font(SubtitleSize), inner) + Theme.S(4);
        return height;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (fill, ink, border) = kind switch
        {
            ButtonKind.Selected => (Theme.Primary, Color.White, Theme.Primary),
            ButtonKind.Success => (Theme.Success, Color.White, Theme.Success),
            ButtonKind.Danger => (Theme.Surface, Theme.Danger, Theme.Danger),
            ButtonKind.Header => (Color.FromArgb(32, 62, 72), Color.White, Color.FromArgb(70, 100, 110)),
            ButtonKind.HeaderSelected => (Color.White, Theme.Header, Color.White),
            _ => (Theme.Surface, Theme.Ink, Theme.Border)
        };
        if (pressed) fill = ControlPaint.Dark(fill, 0.02F);
        else if (hovered) fill = fill == Theme.Surface ? Theme.PrimarySoft : ControlPaint.Light(fill, 0.15F);

        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        Theme.DrawRounded(g, ClientRectangle, fill, border);
        if (Focused && ShowFocusCues)
            Theme.DrawRounded(g, Rectangle.Inflate(ClientRectangle, -Theme.S(3), -Theme.S(3)), Color.Transparent, ink);
        if (Stripe is { } stripe)
        {
            using var brush = new SolidBrush(stripe);
            g.FillRectangle(brush, Theme.S(12), Height - Theme.S(6), Width - Theme.S(24), Theme.S(4));
        }

        // A small menu tile keeps as much of its height as it can for the name.
        var compact = Dense && Height < Theme.S(70);
        var area = Rectangle.Inflate(ClientRectangle, -Theme.S(compact ? 3 : 6), -Theme.S(compact ? 1 : 4));
        if (compact && Stripe != null) area.Height -= Theme.S(6);
        var subtitleHeight = 0;
        Font? subtitleFont = null;
        if (subtitle.Length > 0)
        {
            subtitleFont = Theme.FitFont(subtitle, new Size(area.Width, area.Height / (compact ? 3 : 2)), SubtitleSize, false);
            subtitleHeight = Theme.TextHeight(subtitle, subtitleFont, area.Width);
        }
        var font = Theme.FitFont(Text, new Size(area.Width, area.Height - subtitleHeight), TextSize, true);
        var titleHeight = Theme.TextHeight(Text, font, area.Width);
        var top = area.Top + Math.Max(0, (area.Height - titleHeight - subtitleHeight) / 2);
        Theme.DrawText(g, Text, font, ink, new Rectangle(area.Left, top, area.Width, titleHeight));
        if (subtitleFont != null)
        {
            var color = ink == Theme.Ink ? SubtitleColor ?? Theme.Muted : ink;
            Theme.DrawText(g, subtitle, subtitleFont, color, new Rectangle(area.Left, top + titleHeight, area.Width, subtitleHeight));
        }
    }
}

/// <summary>A label that wraps and shrinks its text to stay inside its bounds.</summary>
internal sealed class FitLabel : Control
{
    public float TextSize { get; set; } = 15;
    public bool Bold { get; set; }
    public StringAlignment Align { get; set; } = StringAlignment.Near;

    public FitLabel()
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(Theme.S(3), 0, Theme.S(3), 0);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e) =>
        Theme.DrawText(e.Graphics, Text, Theme.FitFont(Text, ClientSize, TextSize, Bold), ForeColor, ClientRectangle, Align);
}

/// <summary>
/// Quick percent buttons plus a manual entry box. The discount and the service charge both use it,
/// so they always behave the same way.
/// </summary>
internal sealed class PercentRow
{
    private static readonly decimal[] Presets = [10, 15, 20];

    private readonly NumericUpDown input = new() { DecimalPlaces = 1, Minimum = 0, Maximum = 100 };
    private readonly (decimal Percent, FitButton Button)[] quick;

    public FitLabel Caption { get; } = new() { TextSize = 16 };
    public FitButton ClearButton { get; } = new("Clear", ButtonKind.Danger) { TextSize = 12 };

    /// <summary>Raised whenever the percentage changes, including while it is being typed.</summary>
    public event Action? Changed;

    public PercentRow()
    {
        quick = Presets.Select(percent => (percent, new FitButton($"{percent}%"))).ToArray();
        input.TextChanged += (_, _) =>
        {
            foreach (var (percent, button) in quick)
                button.Kind = Percent == percent ? ButtonKind.Selected : ButtonKind.Plain;
            Changed?.Invoke();
        };
        // Tapping the selected percentage again switches it off.
        foreach (var (percent, button) in quick)
            button.Click += (_, _) => input.Value = Percent == percent ? 0 : percent;
        ClearButton.Click += (_, _) => input.Value = 0;
    }

    // Read from the text, because reading Value while someone is typing would reformat the box.
    public decimal Percent =>
        decimal.TryParse(input.Text, out var percent) ? Math.Clamp(Math.Round(percent, 1), 0, 100) : 0;

    public void Reset() => input.Value = 0;

    public void Set(decimal percent) => input.Value = Math.Clamp(percent, 0, 100);

    /// <summary>The cells of the row, left to right, for <c>Form1.Columns</c>.</summary>
    public (Control Control, int Width)[] Cells() =>
    [
        (Caption, 104),
        .. quick.Select(item => ((Control)item.Button, 0)),
        (new InputBox(input), 108),
        (new FitLabel { Text = "%", TextSize = 18, Bold = true }, 30),
        (ClearButton, 62)
    ];
}

/// <summary>A bordered frame that keeps a text or number field vertically centred.</summary>
internal sealed class InputBox : Panel
{
    private readonly Control field;

    public InputBox(Control field, float size = 16)
    {
        this.field = field;
        field.Font = Theme.Font(size);
        field.BackColor = Theme.Surface;
        if (field is TextBox text) text.BorderStyle = BorderStyle.None;
        if (field is UpDownBase number) number.BorderStyle = BorderStyle.None;
        Dock = DockStyle.Fill;
        Margin = new Padding(Theme.S(3));
        Cursor = Cursors.IBeam;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Controls.Add(field);
        Click += (_, _) => field.Focus();
        field.Enter += (_, _) => Invalidate();
        field.Leave += (_, _) => Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var pad = Theme.S(10);
        var height = field is TextBox { Multiline: true } ? Height - pad : field.PreferredSize.Height;
        field.SetBounds(pad, Math.Max(1, (Height - height) / 2), Math.Max(1, Width - pad * 2), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Surface);
        var focused = field.ContainsFocus;
        Theme.DrawRounded(e.Graphics, ClientRectangle, Theme.Surface, focused ? Theme.Primary : Theme.Border, focused ? 2 : 1);
    }
}

// Scrolls a panel when a finger or the mouse drags across it, including over its buttons.
internal sealed class DragScroll(params ScrollableControl[] areas) : IMessageFilter
{
    private const int MouseMove = 0x200, LeftDown = 0x201, LeftUp = 0x202;

    private ScrollableControl? area;
    private Point start;
    private int startScroll;
    private bool dragging;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == LeftDown)
        {
            dragging = false;
            area = null;
            for (var control = Control.FromHandle(m.HWnd); control != null; control = control.Parent)
            {
                if (control is not ScrollableControl panel || !areas.Contains(panel) || !panel.VerticalScroll.Visible) continue;
                area = panel;
                start = Cursor.Position;
                startScroll = -panel.AutoScrollPosition.Y;
            }
        }
        else if (m.Msg == MouseMove && area != null && ((long)m.WParam & 1) != 0)
        {
            var moved = Cursor.Position.Y - start.Y;
            if (!dragging && Math.Abs(moved) > Theme.S(10))
            {
                dragging = true;
                // Releasing outside the pressed button ends the press without clicking it.
                SendMessage(m.HWnd, LeftUp, IntPtr.Zero, -1);
                area.Capture = true;
            }
            if (dragging) area.AutoScrollPosition = new Point(0, startScroll - moved);
        }
        else if (m.Msg == LeftUp && area != null)
        {
            var wasDragging = dragging;
            if (wasDragging) area.Capture = false;
            area = null;
            dragging = false;
            return wasDragging;
        }
        return false;
    }
}
