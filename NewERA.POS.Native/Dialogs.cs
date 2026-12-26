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

    private void ShowTableDialog()
    {
        using var dialog = CreateDialog(T("选择桌号", "Select table"));
        dialog.ClientSize = FitToScreen(560, 520);
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 5, Padding = new Padding(Theme.S(10)) };
        for (var i = 0; i < 5; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        }
        for (var table = 1; table <= TableCount; table++)
        {
            var number = table;
            var button = new FitButton(number.ToString(), number == selectedTable ? ButtonKind.Selected : ButtonKind.Plain) { TextSize = 26 };
            button.Click += (_, _) =>
            {
                SelectTable(number);
                dialog.Close();
            };
            grid.Controls.Add(button, (number - 1) % 5, (number - 1) / 5);
        }
        dialog.Controls.Add(grid);
        dialog.ShowDialog(this);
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
        var price = new NumericUpDown { DecimalPlaces = 2, Maximum = 100000, Value = item?.Price ?? 0 };
        layout.RowCount = 0;
        AddField(T("编号", "Code"), code);
        AddField(T("中文名称", "Chinese name"), nameZh);
        AddField(T("英文名称", "English name"), nameEn);
        AddField(T("类别", "Category"), categorySelect);
        AddField(T("价格 £", "Price £"), price);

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

        if (item != null)
        {
            AddButton(T("删除", "Delete"), ButtonKind.Danger).Click += (_, _) =>
            {
                var displayName = ItemName(item);
                if (MessageBox.Show(dialog, $"确定删除 {displayName} 吗？\nDelete {displayName}?", "删除菜品 / Delete Item", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                menu.Items.Remove(item);
                SaveMenu();
                RenderMenu();
                dialog.Close();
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
            var categoryName = categorySelect.Text.Trim();
            if (categoryName.Length > 0 && !menu.Categories.Contains(categoryName))
                menu.Categories.Add(categoryName);
            var target = item;
            if (target == null) menu.Items.Add(target = new MenuItem());
            target.Code = code.Text.Trim();
            target.NameZh = nameZh.Text.Trim();
            target.NameEn = nameEn.Text.Trim();
            target.Category = categoryName;
            target.Price = price.Value;
            SaveMenu();
            RenderMenu();
            RenderCart();
            dialog.Close();
        };
        dialog.Controls.Add(layout);
        dialog.ShowDialog(this);
    }

    private void ShowManageMenuDialog()
    {
        using var dialog = CreateDialog(T("管理菜单", "Manage menu"));
        dialog.ClientSize = FitToScreen(860, 600);

        var searchBox = new TextBox { PlaceholderText = T("搜索中文、英文或编号", "Search by name or code") };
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
            $"{Categories.Name(item.Category, showEnglish)}   £{item.Price:0.00}";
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
            var top = list.TopIndex;
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(menu.Items.Where(i =>
                i.NameZh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.Code.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray<object>());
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
        dialog.ShowDialog(this);
    }
}
