using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LeftDesk
{
    internal sealed class SettingsWindow : Window
    {
        private static readonly Brush BgDark = new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x0F));
        private static readonly Brush BgCard = new SolidColorBrush(Color.FromRgb(0x13, 0x14, 0x18));
        private static readonly Brush BgInput = new SolidColorBrush(Color.FromRgb(0x0D, 0x0E, 0x12));
        private static readonly Brush BorderSubtle = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        private static readonly Brush TextPrimary = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7));
        private static readonly Brush TextMuted = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
        private static readonly Brush PureWhite = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7));
        private static readonly Brush InkBlack = new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x0F));
        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        private readonly ConfigStore _configStore;
        private readonly Action _onSavedCallback;
        private readonly ListBox _catListBox;
        private readonly TextBox _nameBox;
        private readonly TextBox _extBox;
        private readonly TextBox _kwBox;
        private readonly CheckBox _foldersCheck;
        private readonly CheckBox _fallbackCheck;
        private readonly WrapPanel _colorPanel;
        private readonly WrapPanel _iconPanel;

        private List<CategoryDefinition> _workingList;
        private bool _isLoadingItem;

        public SettingsWindow(ConfigStore configStore, Action onSavedCallback)
        {
            _configStore = configStore;
            _onSavedCallback = onSavedCallback;
            _workingList = _configStore.GetCategories();

            Title = "LeftDesk 轮盘配置";
            Width = 680;
            Height = 520;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgDark;
            Foreground = TextPrimary;
            FontFamily = UiFont;

            Grid root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });

            TextBlock header = new TextBlock
            {
                Text = "轮盘标签与分类规则",
                FontSize = 16,
                FontWeight = FontWeights.Medium,
                Foreground = TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            Grid body = new Grid { Margin = new Thickness(0, 10, 0, 14) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            // Left column: monochrome list + clean flat buttons
            Border leftCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10)
            };
            Grid leftGrid = new Grid();
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _catListBox = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextPrimary,
                ItemContainerStyle = CreateMinimalListBoxItemStyle()
            };
            _catListBox.SelectionChanged += OnSelectionChanged;
            Grid.SetRow(_catListBox, 0);
            leftGrid.Children.Add(_catListBox);

            WrapPanel leftBtns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            leftBtns.Children.Add(CreateSmallButton("+ 新增", OnAddCategory));
            leftBtns.Children.Add(CreateSmallButton("上移", delegate { MoveSelected(-1); }));
            leftBtns.Children.Add(CreateSmallButton("下移", delegate { MoveSelected(1); }));
            leftBtns.Children.Add(CreateSmallButton("删除", OnDeleteCategory));
            leftBtns.Children.Add(CreateSmallButton("恢复默认", OnResetDefaults));
            Grid.SetRow(leftBtns, 1);
            leftGrid.Children.Add(leftBtns);

            leftCard.Child = leftGrid;
            Grid.SetColumn(leftCard, 0);
            body.Children.Add(leftCard);

            // Right column: selected category editor
            Border rightCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0.85),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16)
            };
            ScrollViewer rightScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            StackPanel editor = new StackPanel();

            editor.Children.Add(CreateFieldLabel("标签名称"));
            _nameBox = CreateTextBox();
            _nameBox.TextChanged += delegate
            {
                if (_isLoadingItem) return;
                CategoryDefinition cur = GetSelectedCategory();
                if (cur != null)
                {
                    cur.Name = _nameBox.Text.Trim();
                    RefreshListBoxKeepSelection();
                }
            };
            editor.Children.Add(_nameBox);

            editor.Children.Add(CreateFieldLabel("极简灰阶色板"));
            _colorPanel = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
            editor.Children.Add(_colorPanel);

            editor.Children.Add(CreateFieldLabel("图标样式"));
            _iconPanel = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
            editor.Children.Add(_iconPanel);

            editor.Children.Add(CreateFieldLabel("匹配后缀（逗号分隔，如 .mp4,.mkv）"));
            _extBox = CreateTextBox();
            _extBox.TextChanged += delegate
            {
                if (_isLoadingItem) return;
                CategoryDefinition cur = GetSelectedCategory();
                if (cur != null) cur.Extensions = _extBox.Text.Trim();
            };
            editor.Children.Add(_extBox);

            editor.Children.Add(CreateFieldLabel("匹配关键词（匹配文件名/快捷方式名，逗号分隔）"));
            _kwBox = CreateTextBox();
            _kwBox.Height = 52;
            _kwBox.TextWrapping = TextWrapping.Wrap;
            _kwBox.AcceptsReturn = false;
            _kwBox.TextChanged += delegate
            {
                if (_isLoadingItem) return;
                CategoryDefinition cur = GetSelectedCategory();
                if (cur != null) cur.Keywords = _kwBox.Text.Trim();
            };
            editor.Children.Add(_kwBox);

            _foldersCheck = new CheckBox
            {
                Content = "默认收纳桌面上的普通文件夹",
                Foreground = TextPrimary,
                Margin = new Thickness(0, 10, 0, 5)
            };
            _foldersCheck.Checked += delegate { UpdateFolderCheck(true); };
            _foldersCheck.Unchecked += delegate { UpdateFolderCheck(false); };
            editor.Children.Add(_foldersCheck);

            _fallbackCheck = new CheckBox
            {
                Content = "设为兜底分类（收纳其他未匹配文件，防止遗漏）",
                Foreground = TextPrimary,
                Margin = new Thickness(0, 4, 0, 4)
            };
            _fallbackCheck.Checked += delegate { UpdateFallbackCheck(true); };
            _fallbackCheck.Unchecked += delegate { UpdateFallbackCheck(false); };
            editor.Children.Add(_fallbackCheck);

            rightScroll.Content = editor;
            rightCard.Child = rightScroll;
            Grid.SetColumn(rightCard, 2);
            body.Children.Add(rightCard);

            // Bottom inverted monochrome action bar
            StackPanel bottomBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            Button cancelBtn = CreateRoundedButton("取消", 84, 34, BgCard, TextPrimary, BorderSubtle, 0.85, delegate { Close(); });
            cancelBtn.Margin = new Thickness(0, 0, 10, 0);
            bottomBar.Children.Add(cancelBtn);

            Button saveBtn = CreateRoundedButton("保存并生效", 112, 34, PureWhite, InkBlack, Brushes.Transparent, 0, OnSaveClicked);
            saveBtn.FontWeight = FontWeights.SemiBold;
            bottomBar.Children.Add(saveBtn);

            Grid.SetRow(bottomBar, 2);
            root.Children.Add(bottomBar);

            Content = root;

            SourceInitialized += delegate
            {
                NativeMethods.TryEnableRoundedCorners(this);
            };

            RebuildListBox(0);
        }

        private static Style CreateMinimalListBoxItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(ForegroundProperty, TextPrimary));
            style.Setters.Add(new Setter(CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 1, 0, 1)));

            ControlTemplate tpl = new ControlTemplate(typeof(ListBoxItem));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.PaddingProperty, new Thickness(8, 6, 8, 6));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(presenter);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)), "bd"));
            tpl.Triggers.Add(hover);

            Trigger selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), "bd"));
            tpl.Triggers.Add(selected);

            style.Setters.Add(new Setter(TemplateProperty, tpl));
            return style;
        }

        private static TextBlock CreateFieldLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = TextMuted,
                Margin = new Thickness(0, 4, 0, 4)
            };
        }

        private static TextBox CreateTextBox()
        {
            return new TextBox
            {
                Height = 32,
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 0, 8),
                Background = BgInput,
                Foreground = TextPrimary,
                CaretBrush = TextPrimary,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0.85),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static Button CreateRoundedButton(string text, double width, double height, Brush bg, Brush fg, Brush border, double borderThick, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Background = bg,
                Foreground = fg,
                BorderBrush = border,
                BorderThickness = new Thickness(borderThick),
                FontSize = 12,
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86, "bd"));
            tpl.Triggers.Add(hover);

            btn.Template = tpl;
            btn.Click += onClick;
            return btn;
        }

        private static Button CreateSmallButton(string text, RoutedEventHandler onClick)
        {
            Button btn = CreateRoundedButton(text, double.NaN, 26, BgInput, TextPrimary, BorderSubtle, 0.8, onClick);
            btn.Padding = new Thickness(8, 0, 8, 0);
            btn.Margin = new Thickness(0, 4, 5, 0);
            btn.FontSize = 11;
            return btn;
        }

        private CategoryDefinition GetSelectedCategory()
        {
            int idx = _catListBox.SelectedIndex;
            if (idx >= 0 && idx < _workingList.Count)
            {
                return _workingList[idx];
            }
            return null;
        }

        private static string FormatListDisplayName(CategoryDefinition c)
        {
            string baseName = string.IsNullOrEmpty(c.Name) ? "未命名" : c.Name;
            return c.IsFallback ? (baseName + " [兜底]") : baseName;
        }

        private void RebuildListBox(int selectIndex)
        {
            _isLoadingItem = true;
            _catListBox.Items.Clear();
            for (int i = 0; i < _workingList.Count; i++)
            {
                CategoryDefinition c = _workingList[i];
                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                row.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(c.GetColor()),
                    Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock
                {
                    Text = FormatListDisplayName(c),
                    Foreground = TextPrimary,
                    FontSize = 12.5,
                    VerticalAlignment = VerticalAlignment.Center
                });
                _catListBox.Items.Add(row);
            }
            if (_workingList.Count > 0)
            {
                if (selectIndex < 0) selectIndex = 0;
                if (selectIndex >= _workingList.Count) selectIndex = _workingList.Count - 1;
                _catListBox.SelectedIndex = selectIndex;
            }
            _isLoadingItem = false;
            LoadEditorFromSelected();
        }

        private void RefreshListBoxKeepSelection()
        {
            int idx = _catListBox.SelectedIndex;
            if (idx < 0 || idx >= _workingList.Count) return;
            StackPanel row = _catListBox.Items[idx] as StackPanel;
            if (row != null && row.Children.Count >= 2)
            {
                Border dot = row.Children[0] as Border;
                TextBlock txt = row.Children[1] as TextBlock;
                if (dot != null) dot.Background = new SolidColorBrush(_workingList[idx].GetColor());
                if (txt != null) txt.Text = FormatListDisplayName(_workingList[idx]);
            }
        }

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingItem) return;
            LoadEditorFromSelected();
        }

        private void LoadEditorFromSelected()
        {
            CategoryDefinition cur = GetSelectedCategory();
            if (cur == null) return;

            _isLoadingItem = true;
            _nameBox.Text = cur.Name ?? "";
            _extBox.Text = cur.Extensions ?? "";
            _kwBox.Text = cur.Keywords ?? "";
            _foldersCheck.IsChecked = cur.IncludeFolders;
            _fallbackCheck.IsChecked = cur.IsFallback;
            _fallbackCheck.IsEnabled = !cur.IsFallback;
            _fallbackCheck.Content = cur.IsFallback
                ? "当前为兜底分类（收纳未匹配文件；更换请到其他标签勾选）"
                : "设为兜底分类（收纳其他未匹配文件，防止遗漏）";
            RebuildColorSwatches(cur);
            RebuildIconPicker(cur);
            _isLoadingItem = false;
        }

        private void RebuildColorSwatches(CategoryDefinition cur)
        {
            _colorPanel.Children.Clear();
            for (int i = 0; i < IconLibrary.Palette.Length; i++)
            {
                string hex = IconLibrary.Palette[i];
                bool selected = string.Equals(cur.ColorHex, hex, StringComparison.OrdinalIgnoreCase);
                Color col = (Color)ColorConverter.ConvertFromString(hex);

                Border swatch = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Margin = new Thickness(0, 0, 8, 6),
                    Background = new SolidColorBrush(col),
                    BorderBrush = selected ? PureWhite : BorderSubtle,
                    BorderThickness = new Thickness(selected ? 2.0 : 0.8),
                    Cursor = Cursors.Hand
                };
                swatch.MouseLeftButtonDown += delegate
                {
                    cur.ColorHex = hex;
                    RebuildColorSwatches(cur);
                    RefreshListBoxKeepSelection();
                };
                _colorPanel.Children.Add(swatch);
            }
        }

        private void RebuildIconPicker(CategoryDefinition cur)
        {
            _iconPanel.Children.Clear();
            for (int i = 0; i < IconLibrary.Keys.Length; i++)
            {
                string key = IconLibrary.Keys[i];
                bool selected = string.Equals(cur.IconKey, key, StringComparison.OrdinalIgnoreCase);

                Border cell = new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(0, 0, 6, 6),
                    Background = selected ? PureWhite : BgInput,
                    BorderBrush = selected ? PureWhite : BorderSubtle,
                    BorderThickness = new Thickness(0.85),
                    Cursor = Cursors.Hand
                };

                Viewbox vb = new Viewbox { Width = 17, Height = 17 };
                Path p = new Path
                {
                    Width = 24,
                    Height = 24,
                    Stroke = selected ? InkBlack : TextPrimary,
                    StrokeThickness = 1.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Data = Geometry.Parse(IconLibrary.GetPathData(key))
                };
                vb.Child = p;
                cell.Child = vb;

                cell.MouseLeftButtonDown += delegate
                {
                    cur.IconKey = key;
                    RebuildIconPicker(cur);
                };
                _iconPanel.Children.Add(cell);
            }
        }

        private void UpdateFolderCheck(bool val)
        {
            if (_isLoadingItem) return;
            CategoryDefinition cur = GetSelectedCategory();
            if (cur != null) cur.IncludeFolders = val;
        }

        private void UpdateFallbackCheck(bool val)
        {
            if (_isLoadingItem) return;
            CategoryDefinition cur = GetSelectedCategory();
            if (cur == null) return;
            if (val)
            {
                for (int i = 0; i < _workingList.Count; i++)
                {
                    _workingList[i].IsFallback = false;
                }
                cur.IsFallback = true;
                RebuildListBox(_catListBox.SelectedIndex);
            }
        }

        private void OnAddCategory(object sender, RoutedEventArgs e)
        {
            int nextNum = _workingList.Count + 1;
            CategoryDefinition added = new CategoryDefinition
            {
                Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Name = "自定义" + nextNum,
                ColorHex = "#F5F5F7",
                IconKey = "star",
                Extensions = "",
                Keywords = "",
                IncludeFolders = false,
                IsFallback = false
            };
            _workingList.Add(added);
            RebuildListBox(_workingList.Count - 1);
        }

        private void MoveSelected(int delta)
        {
            int idx = _catListBox.SelectedIndex;
            int target = idx + delta;
            if (idx < 0 || target < 0 || target >= _workingList.Count) return;

            CategoryDefinition item = _workingList[idx];
            _workingList.RemoveAt(idx);
            _workingList.Insert(target, item);
            RebuildListBox(target);
        }

        private void OnDeleteCategory(object sender, RoutedEventArgs e)
        {
            if (_workingList.Count <= 1)
            {
                MessageBox.Show("至少保留 1 个轮盘标签。", "LeftDesk", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            int idx = _catListBox.SelectedIndex;
            if (idx < 0 || idx >= _workingList.Count) return;

            bool wasFallback = _workingList[idx].IsFallback;
            _workingList.RemoveAt(idx);
            int nextIdx = Math.Min(idx, _workingList.Count - 1);
            if (wasFallback && _workingList.Count > 0)
            {
                _workingList[nextIdx].IsFallback = true;
            }
            RebuildListBox(nextIdx);
        }

        private void OnResetDefaults(object sender, RoutedEventArgs e)
        {
            _workingList = ConfigStore.CreateDefaultCategories();
            RebuildListBox(0);
        }

        private void OnSaveClicked(object sender, RoutedEventArgs e)
        {
            _configStore.SetCategories(_workingList);
            if (_onSavedCallback != null)
            {
                _onSavedCallback();
            }
            Close();
        }
    }
}
