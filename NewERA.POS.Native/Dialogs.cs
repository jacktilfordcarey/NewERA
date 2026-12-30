namespace NewERA.POS.Native;

public partial class Form1
{
    private static Form CreateDialog(string title) => new()
    {
        Text = title,
        AutoScaleMode = AutoScaleMode.None,
        StartPosition = FormStartPosition.CenterParent,
        FormBorderStyle = FormBorderStyle.FixedDialog,
        MaximizeBox = false,
        MinimizeBox = false,
        ShowInTaskbar = false,
        BackColor = Theme.Surface,
        Font = Theme.Font(16)
    };

    private Size FitToScreen(int width, int height)
    {
        var screen = Screen.FromControl(this).WorkingArea;
        return new Size(Math.Min(Theme.S(width), screen.Width - 40), Math.Min(Theme.S(height), screen.Height - 80));
    }

    private enum BusyTableChoice { Cancel, EditOrder, Paid }

    private const decimal MaximumPrice = 100000m;

    private void ShowTableDialog()
    {
        using var dialog = CreateDialog(T("选择桌号", "Select table"));
        dialog.ClientSize = FitToScreen(560, 600);

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 5, Padding = new Padding(Theme.S(10)) };
        for (var i = 0; i < 5; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        }

        // Selected is teal, busy is red with what is owed, free is plain.
        void Style(FitButton button, int number)
        {
            var open = OpenOrders(number);
            button.Kind = number == selectedTable ? ButtonKind.Selected : open.Count > 0 ? ButtonKind.Danger : ButtonKind.Plain;
            button.Subtitle = open.Count > 0 ? $"£{open.Sum(o => o.Total):0.00}" : "";
            button.Invalidate();
        }

        var buttons = new List<(FitButton Button, int Number)>();
        for (var table = 1; table <= TableCount; table++)
        {
            var number = table;
            var button = new FitButton(number.ToString()) { TextSize = 26, SubtitleSize = 13 };
            buttons.Add((button, number));
            Style(button, number);
            button.Click += (_, _) =>
            {
                if (OpenOrders(number).Count == 0)
                {
                    if (!LeaveEditing(dialog)) return;
                    SelectTable(number);
                    dialog.Close();
                    return;
                }
                switch (AskBusyTable(dialog, number))
                {
                    case BusyTableChoice.EditOrder:
                        if (editing?.TableNumber != number)
                        {
                            if (!LeaveEditing(dialog)) break;
                            StartEditing(number);
                        }
                        dialog.Close();
                        break;
                    case BusyTableChoice.Paid:
                        Style(button, number);
                        break;
                }
            };
            grid.Controls.Add(button, (number - 1) % 5, (number - 1) / 5);
        }

        var legend = new FitLabel
        {
            Text = T("红色 = 占用中（点击可加单或结账）", "Red = busy (tap to add an order or mark paid)"),
            TextSize = 14,
            ForeColor = Theme.Muted,
            Align = StringAlignment.Center
        };
        var layout = NewGrid();
        AddRow(layout, grid, 0);
        AddRow(layout, legend, 40);
        dialog.Controls.Add(layout);
        // Tables placed or paid on the other till change while this is open.
        void Restyle()
        {
            foreach (var (button, number) in buttons) Style(button, number);
        }
        DataChanged += Restyle;
        try
        {
            dialog.ShowDialog(this);
        }
        finally
        {
            DataChanged -= Restyle;
        }
    }

    /// <summary>Asks what to do with a table that still has an unpaid bill. Paying frees the table.</summary>
    private BusyTableChoice AskBusyTable(IWin32Window owner, int table)
    {
        using var dialog = CreateDialog(T($"桌号 {table}", $"Table {table}"));
        dialog.ClientSize = FitToScreen(520, 410);
        var choice = BusyTableChoice.Cancel;

        var summary = new FitLabel
        {
            TextSize = 20,
            Bold = true,
            Align = StringAlignment.Center
        };
        var change = new FitButton(T("查看 / 修改订单", "View or change the order"), ButtonKind.Selected);
        var print = new FitButton(T("打印顾客小票", "Print customer receipt"));
        var pay = new FitButton("", ButtonKind.Success);
        var cancel = new FitButton(T("取消", "Cancel")) { DialogResult = DialogResult.Cancel };
        dialog.CancelButton = cancel;

        // The bills on screen. "Mark paid" pays exactly these, or is refused if they have changed.
        var shown = new List<SavedOrder>();
        var paying = false;
        void ShowBill()
        {
            if (paying) return;
            shown = OpenOrders(table);
            var total = shown.Sum(o => o.Total);
            summary.Text = shown.Count == 0
                ? T($"桌号 {table} 已在另一台收银机上结账", $"Table {table} was cleared on the other till")
                : T($"桌号 {table} 占用中\n{shown.Count} 单　未结 £{total:0.00}", $"Table {table} is busy\n" + (shown.Count == 1 ? "1 order" : $"{shown.Count} orders") + $"  ·  £{total:0.00} unpaid");
            pay.Text = T($"已结账　£{total:0.00}", $"Mark paid  £{total:0.00}");
            change.Enabled = print.Enabled = pay.Enabled = shown.Count > 0;
            summary.Invalidate();
            pay.Invalidate();
        }
        ShowBill();

        change.Click += (_, _) =>
        {
            choice = BusyTableChoice.EditOrder;
            dialog.Close();
        };
        print.Click += (_, _) => PrintTableReceipt(dialog, table);
        pay.Click += (_, _) =>
        {
            paying = true;
            var paid = MarkTablePaid(dialog, table, shown);
            paying = false;
            if (!paid)
            {
                ShowBill();
                return;
            }
            choice = BusyTableChoice.Paid;
            dialog.Close();
        };

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(14));
        AddRow(layout, summary, 90);
        AddRow(layout, change, 62);
        AddRow(layout, print, 62);
        AddRow(layout, pay, 62);
        AddRow(layout, cancel, 52);
        dialog.Controls.Add(layout);
        DataChanged += ShowBill;
        try
        {
            dialog.ShowDialog(owner);
        }
        finally
        {
            DataChanged -= ShowBill;
        }
        return choice;
    }

    private decimal? ShowPriceEntryDialog(string title, string nameText, string noteText, decimal initialPrice,
        string? resetLabel = null, decimal? resetValue = null, IWin32Window? owner = null)
    {
        using var dialog = CreateDialog(title);
        dialog.ClientSize = FitToScreen(520, 640);
        dialog.KeyPreview = true;

        // The amount is only a display: it is filled from the number pad (or a keyboard), so tapping
        // it never pops up the Windows on-screen keyboard over the dialog.
        var price = new TextBox { Text = initialPrice.ToString("0.00"), TextAlign = HorizontalAlignment.Center, ReadOnly = true, TabStop = false, ForeColor = Theme.Muted };
        var name = new FitLabel { Text = nameText, TextSize = 20, Bold = true, Align = StringAlignment.Center };
        var note = new FitLabel
        {
            Text = noteText,
            TextSize = 14,
            ForeColor = Theme.Muted,
            Align = StringAlignment.Center
        };
        var save = new FitButton(T("确定", "OK"), ButtonKind.Selected);
        var reset = resetLabel != null && resetValue.HasValue ? new FitButton(resetLabel) : null;
        var cancel = new FitButton(T("取消", "Cancel")) { DialogResult = DialogResult.Cancel };
        decimal? result = null;
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;

        // Read as typed. A box that tidies up what it cannot understand would hide a mistake.
        save.Click += (_, _) =>
        {
            var styles = System.Globalization.NumberStyles.Currency;
            if (!decimal.TryParse(price.Text, styles, System.Globalization.CultureInfo.CurrentCulture, out var typed) || typed < 0 || typed > MaximumPrice)
            {
                MessageBox.Show(dialog, "请输入有效的价格。\nEnter a valid price.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            typed = Math.Round(typed, 2, MidpointRounding.AwayFromZero);
            result = typed;
            dialog.Close();
        };
        if (reset != null)
        {
            reset.Click += (_, _) =>
            {
                result = resetValue;
                dialog.Close();
            };
        }

        // The first key replaces the old price; after that keys add to what is shown. The old price is
        // grey until then, as a hint that typing starts afresh.
        var separator = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        var untouched = true;
        void Press(string key)
        {
            var text = untouched && key != "←" ? "" : price.Text;
            untouched = false;
            price.ForeColor = Theme.Ink;
            if (key == "←")
            {
                text = text.Length > 0 ? text[..^1] : text;
            }
            else if (key == separator)
            {
                if (!text.Contains(separator)) text = (text.Length == 0 ? "0" : text) + separator;
            }
            else
            {
                var candidate = text == "0" ? key : text + key;
                var point = candidate.IndexOf(separator, StringComparison.Ordinal);
                var pence = point < 0 ? 0 : candidate.Length - point - 1;
                var withinLimit = decimal.TryParse(candidate, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out var amount) && amount <= MaximumPrice;
                if (pence <= 2 && withinLimit) text = candidate;
            }
            price.Text = text.Length == 0 ? "0" : text;
        }

        var pad = NewGrid();
        pad.ColumnCount = 3;
        for (var column = 0; column < 3; column++) pad.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
        for (var row = 0; row < 4; row++) pad.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
        string[] keys = ["7", "8", "9", "4", "5", "6", "1", "2", "3", separator, "0", "←"];
        for (var index = 0; index < keys.Length; index++)
        {
            var key = keys[index];
            // A full stop is tiny at the same size as the digits, so it is drawn larger.
            var button = new FitButton(key, key == "←" ? ButtonKind.Danger : ButtonKind.Plain) { TextSize = key == separator ? 44 : 28, TabStop = false };
            button.Click += (_, _) => Press(key);
            pad.Controls.Add(button, index % 3, index / 3);
        }

        // A physical keyboard works as well.
        dialog.KeyPress += (_, e) =>
        {
            if (char.IsAsciiDigit(e.KeyChar)) Press(e.KeyChar.ToString());
            else if (e.KeyChar is '.' or ',') Press(separator);
            else if (e.KeyChar == '\b') Press("←");
            else return;
            e.Handled = true;
        };

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(14));
        AddRow(layout, name, 44);
        AddRow(layout, note, 50);
        AddRow(layout, new InputBox(price, 30), 66);
        AddRow(layout, pad, 0);
        AddRow(layout, reset != null ? Columns((reset, 0), (cancel, 0), (save, 0)) : Columns((cancel, 0), (save, 0)), 64);
        dialog.Controls.Add(layout);
        // Enter confirms, because the default button has the focus.
        dialog.Shown += (_, _) => save.Select();
        dialog.ShowDialog(owner ?? this);
        return result;
    }

    /// <summary>Sets the price of one line of the current order. The menu price is never changed.</summary>
    private void ShowCartPriceDialog(CartLine line)
    {
        var result = ShowPriceEntryDialog(
            T("修改本单价格", "Edit price for this order"),
            ItemName(line.Item),
            T($"菜单价 £{line.Item.Price:0.00}\n只改本单，不会更改菜单", $"Menu price £{line.Item.Price:0.00}\nThis order only. The menu is not changed."),
            line.UnitPrice,
            line.PriceOverride != null ? T("恢复菜单价", "Use menu price") : null,
            line.Item.Price);
        if (result is not decimal typed) return;

        // Typing the menu price back in is the same as having no override.
        line.PriceOverride = typed == line.Item.Price ? null : typed;
        RenderCart();
    }

    /// <summary>Adds a new menu item, or edits <paramref name="item"/> when one is given.</summary>
    private void ShowItemDialog(MenuItem? item)
    {
        using var dialog = CreateDialog(item == null ? T("添加菜品", "Add item") : T("修改菜品", "Edit item"));
        dialog.AutoSize = true;
        dialog.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(Theme.S(16)) };

        void AddField(string label, Control field)
        {
            var row = layout.RowCount++;
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.S(14), 0) }, 0, row);
            field.Width = Theme.S(380);
            field.Margin = new Padding(0, Theme.S(6), 0, Theme.S(6));
            layout.Controls.Add(field, 1, row);
        }

        // Two lines high so that long dish names stay visible while editing.
        TextBox NameField(string text)
        {
            var box = new TextBox { Text = text, Multiline = true, ScrollBars = ScrollBars.Vertical, Height = Theme.S(58) };
            box.KeyPress += (_, e) => e.Handled = e.KeyChar is '\r' or '\n';
            return box;
        }

        var code = new TextBox { Text = item?.Code ?? "" };
        var nameZh = NameField(item?.NameZh ?? "");
        var nameEn = NameField(item?.NameEn ?? "");
        var categorySelect = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
        categorySelect.Items.AddRange(menu.Categories.ToArray());
        categorySelect.Text = item?.Category ?? activeCategory ?? menu.Categories.FirstOrDefault() ?? "";
        var menuPrice = item?.Price ?? 0m;
        var price = new FitButton($"£{menuPrice:0.00}") { TextSize = 28, MinimumSize = new Size(0, Theme.S(72)) };
        price.Click += (_, _) =>
        {
            var itemName = string.Join(" / ", new[] { nameZh.Text, nameEn.Text }.Where(name => !string.IsNullOrWhiteSpace(name)));
            if (itemName.Length == 0) itemName = T("新菜品价格", "New menu item price");
            var result = ShowPriceEntryDialog(
                T("修改菜单价格", "Edit menu price"),
                itemName,
                T("此价格会保存到菜单。", "This price will be saved to the menu."),
                menuPrice,
                owner: dialog);
            if (result is decimal typed)
            {
                menuPrice = typed;
                price.Text = $"£{menuPrice:0.00}";
            }
        };
        layout.RowCount = 0;
        AddField(T("编号", "Code"), code);
        AddField(T("中文名称", "Chinese name"), nameZh);
        AddField(T("英文名称", "English name"), nameEn);
        AddField(T("类别", "Category"), categorySelect);
        AddField(T("价格", "Price"), price);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new Padding(0, Theme.S(10), 0, 0) };
        FitButton AddButton(string text, ButtonKind kind)
        {
            var button = new FitButton(text, kind) { Dock = DockStyle.None, Size = new Size(Theme.S(120), Theme.S(52)) };
            buttons.Controls.Add(button);
            return button;
        }
        var save = AddButton(T("保存", "Save"), ButtonKind.Selected);
        var cancel = AddButton(T("取消", "Cancel"), ButtonKind.Plain);
        cancel.DialogResult = DialogResult.Cancel;
        dialog.CancelButton = cancel;
        dialog.AcceptButton = save;

        // Kept for as long as this window is open, so that pressing Save again cannot add the dish twice.
        var requestId = Guid.NewGuid().ToString("N");
        // Set when the other till got there first, to reopen with its version.
        MenuItem? newer = null;

        // Sends a change to the menu and closes the window once the server has saved it.
        void Send<TResult>(Func<Task<TResult>> request)
        {
            try
            {
                Ask(request, dialog);
            }
            catch (PosRejectedException ex) when (ex.Error.Code == ErrorCodes.ItemChanged && item != null)
            {
                RefreshNow(dialog);
                newer = menu.Items.FirstOrDefault(other => other.Id == item.Id);
                MessageBox.Show(dialog, "另一台收银机已修改或删除此菜品，您的修改没有保存。\nThe other till changed or deleted this dish, so your change was not saved.", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dialog.Close();
                return;
            }
            catch (PosRejectedException ex)
            {
                MessageBox.Show(dialog, $"没有保存。\nNot saved.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            catch (PosUnavailableException ex)
            {
                SetConnected(false);
                MessageBox.Show(dialog, $"服务器没有确认，请连接后再试。\nThe server did not confirm the change. Try again when connected.\n\n{ex.Message}", "NewERA POS", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            RefreshNow(dialog);
            dialog.Close();
        }

        if (item != null)
        {
            AddButton(T("删除", "Delete"), ButtonKind.Danger).Click += (_, _) =>
            {
                var displayName = ItemName(item);
                if (MessageBox.Show(dialog, $"确定删除 {displayName} 吗？\nDelete {displayName}?", "删除菜品 / Delete Item", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                Send(() => server.DeleteItem(item.Id, item.Version));
            };
        }
        layout.Controls.Add(buttons, 0, layout.RowCount++);
        layout.SetColumnSpan(buttons, 2);

        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nameZh.Text) && string.IsNullOrWhiteSpace(nameEn.Text))
            {
                MessageBox.Show(dialog, "请输入菜品名称。\nEnter a Chinese or English name.", "菜品名称 / Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var target = new MenuItem
            {
                Id = item?.Id ?? 0,
                Version = item?.Version ?? 0,
                Code = code.Text.Trim(),
                NameZh = nameZh.Text.Trim(),
                NameEn = nameEn.Text.Trim(),
                Category = categorySelect.Text.Trim(),
                Price = menuPrice
            };
            if (item == null) Send(() => server.AddItem(new AddItemRequest(requestId, target)));
            else Send(() => server.UpdateItem(target));
        };
        dialog.Controls.Add(layout);
        dialog.ShowDialog(this);
        if (newer != null) ShowItemDialog(newer);
    }

    private void ShowManageMenuDialog()
    {
        using var dialog = CreateDialog(T("管理菜单", "Manage menu"));
        dialog.ClientSize = FitToScreen(860, 600);

        var searchBox = new TextBox { PlaceholderText = T("搜索中文、英文、编号或价格", "Search by name, code or price") };
        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            DrawMode = DrawMode.OwnerDrawVariable,
            IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle
        };

        string Title(MenuItem item) =>
            string.Join(" / ", new[] { item.NameZh, item.NameEn }.Where(n => !string.IsNullOrWhiteSpace(n)));
        string Details(MenuItem item) =>
            $"{CategoryLabel(item.Category)}   £{item.Price:0.00}";
        int TextWidth() => list.ClientSize.Width - Theme.S(16);

        list.MeasureItem += (_, e) =>
        {
            var item = (MenuItem)list.Items[e.Index];
            var height = Theme.TextHeight(Title(item), Theme.Font(16, true), TextWidth())
                + Theme.TextHeight(Details(item), Theme.Font(13), TextWidth());
            e.ItemHeight = Math.Min(255, height + Theme.S(12));
        };
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var item = (MenuItem)list.Items[e.Index];
            var selected = (e.State & DrawItemState.Selected) != 0;
            using var back = new SolidBrush(selected ? Theme.PrimarySoft : Theme.Surface);
            e.Graphics.FillRectangle(back, e.Bounds);
            var titleHeight = Theme.TextHeight(Title(item), Theme.Font(16, true), TextWidth());
            var area = new Rectangle(e.Bounds.X + Theme.S(8), e.Bounds.Y + Theme.S(6), TextWidth(), titleHeight);
            Theme.DrawText(e.Graphics, Title(item), Theme.Font(16, true), Theme.Ink, area, StringAlignment.Near);
            area = new Rectangle(area.X, area.Bottom, area.Width, e.Bounds.Bottom - area.Bottom);
            Theme.DrawText(e.Graphics, Details(item), Theme.Font(13), Theme.Muted, area, StringAlignment.Near, StringAlignment.Near);
        };

        void Fill()
        {
            var query = searchBox.Text.Trim();
            // Whole pounds get a trailing point, so "8" finds £8.xx but not £80.
            var price = query.TrimStart('£').Trim();
            if (!price.Contains('.')) price += ".";
            var top = list.TopIndex;
            var selectedId = (list.SelectedItem as MenuItem)?.Id;
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(menu.Items.Where(i =>
                i.NameZh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Price.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    .StartsWith(price, StringComparison.Ordinal)).ToArray<object>());
            list.SelectedItem = list.Items.Cast<MenuItem>().FirstOrDefault(i => i.Id == selectedId);
            if (list.Items.Count > 0) list.TopIndex = Math.Clamp(top, 0, list.Items.Count - 1);
            list.EndUpdate();
        }

        void EditSelected()
        {
            if (list.SelectedItem is not MenuItem item) return;
            ShowItemDialog(item);
            Fill();
        }

        searchBox.TextChanged += (_, _) => Fill();
        list.DoubleClick += (_, _) => EditSelected();

        var edit = new FitButton(T("修改所选菜品", "Edit selected item"), ButtonKind.Selected);
        edit.Click += (_, _) => EditSelected();
        var close = new FitButton(T("关闭", "Close")) { DialogResult = DialogResult.Cancel };
        dialog.CancelButton = close;

        var layout = NewGrid();
        layout.Padding = new Padding(Theme.S(10));
        AddRow(layout, new InputBox(searchBox), 52);
        AddRow(layout, list, 0);
        AddRow(layout, Columns((edit, 0), (close, 140)), 60);
        dialog.Controls.Add(layout);
        dialog.Shown += (_, _) => Fill();
        DataChanged += Fill;
        try
        {
            dialog.ShowDialog(this);
        }
        finally
        {
            DataChanged -= Fill;
        }
    }
}
