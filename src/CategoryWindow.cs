using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LeftDesk
{
    internal sealed class CategoryWindow : Window
    {
        private static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        // Gallery-grade Monochrome Minimalist Palette
        private static readonly Brush GlassBg = FreezeBrush(Color.FromArgb(0xDC, 0x0B, 0x0C, 0x0F));
        private static readonly Brush HairlineBorder = FreezeBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        private static readonly Brush HairlineDivider = FreezeBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBgNormal = FreezeBrush(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBgHover = FreezeBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBorderHover = FreezeBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBgDrop = FreezeBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBorderDrop = FreezeBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
        private static readonly Brush PillActiveBg = FreezeBrush(Color.FromArgb(0xF0, 0xF5, 0xF5, 0xF7));
        private static readonly Brush PillActiveFg = FreezeBrush(Color.FromRgb(0x0B, 0x0C, 0x0F));
        private static readonly Brush PillNormalFg = FreezeBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
        private static readonly Brush TextPrimary = FreezeBrush(Color.FromRgb(0xF5, 0xF5, 0xF7));
        private static readonly Brush TextMuted = FreezeBrush(Color.FromRgb(0x7C, 0x7C, 0x84));
        private static readonly Brush TextWhisper = FreezeBrush(Color.FromRgb(0x52, 0x52, 0x5B));
        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        private readonly DesktopManager _desktopManager;
        private readonly ConfigStore _configStore;
        private readonly TextBlock _titleText;
        private readonly TextBlock _countText;
        private readonly WrapPanel _itemsPanel;
        private readonly TextBlock _emptyText;
        private readonly TranslateTransform _slideTransform;
        private readonly Dictionary<SortMode, Button> _sortButtons;

        private string _currentCategoryId;
        private List<DesktopItem> _currentItems;
        private Point _dragStartPoint;
        private string _draggedPath;
        private bool _isDragging;
        private bool _isContextMenuOpen;
        private bool _isHiding;
        private bool _slideFromRight;

        public event EventHandler WindowHidden;

        public CategoryWindow(DesktopManager desktopManager, ConfigStore configStore)
        {
            _desktopManager = desktopManager;
            _configStore = configStore;
            _currentItems = new List<DesktopItem>();
            _sortButtons = new Dictionary<SortMode, Button>();

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 616;
            Height = 476;

            _slideTransform = new TranslateTransform(0, 0);

            Border rootBorder = new Border
            {
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(18),
                Background = GlassBg,
                BorderBrush = HairlineBorder,
                BorderThickness = new Thickness(0.85),
                RenderTransform = _slideTransform
            };

            Grid mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

            // Minimalist Header
            Border headerBorder = new Border
            {
                BorderBrush = HairlineDivider,
                BorderThickness = new Thickness(0, 0, 0, 0.8),
                Padding = new Thickness(22, 0, 16, 0)
            };

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titlePanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _titleText = new TextBlock
            {
                FontFamily = UiFont,
                FontSize = 15.5,
                FontWeight = FontWeights.Medium,
                Foreground = TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            titlePanel.Children.Add(_titleText);

            _countText = new TextBlock
            {
                FontFamily = UiFont,
                FontSize = 12,
                Foreground = TextMuted,
                Margin = new Thickness(9, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            titlePanel.Children.Add(_countText);

            headerGrid.Children.Add(titlePanel);

            // Segmented Monochrome Sort Controls + Close
            StackPanel rightHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(rightHeader, 1);

            Border sortSegment = new Border
            {
                Background = FreezeBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(2)
            };
            StackPanel sortInner = new StackPanel { Orientation = Orientation.Horizontal };
            sortInner.Children.Add(CreateSortButton("名称", SortMode.Name));
            sortInner.Children.Add(CreateSortButton("时间", SortMode.Modified));
            sortInner.Children.Add(CreateSortButton("类型", SortMode.Extension));
            sortInner.Children.Add(CreateSortButton("自定义", SortMode.Custom));
            sortSegment.Child = sortInner;
            rightHeader.Children.Add(sortSegment);

            Button closeBtn = new Button
            {
                Content = "×",
                Width = 28,
                Height = 28,
                Margin = new Thickness(10, 0, 0, 0),
                FontSize = 16,
                Foreground = TextMuted,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "关闭 (Esc)"
            };
            closeBtn.Template = CreateFlatButtonTemplate(7);
            closeBtn.Click += delegate { HideAnimated(); };
            rightHeader.Children.Add(closeBtn);

            headerGrid.Children.Add(rightHeader);
            headerBorder.Child = headerGrid;
            Grid.SetRow(headerBorder, 0);
            mainGrid.Children.Add(headerBorder);

            // Content Area with Ultra-Thin Custom ScrollBar
            Grid contentGrid = new Grid();
            ScrollViewer scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(16, 14, 12, 8)
            };
            scrollViewer.Resources.Add(typeof(ScrollBar), CreateMinimalScrollBarStyle());

            _itemsPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal
            };
            scrollViewer.Content = _itemsPanel;
            contentGrid.Children.Add(scrollViewer);

            _emptyText = new TextBlock
            {
                Text = "暂无此类桌面文件",
                FontFamily = UiFont,
                FontSize = 13,
                Foreground = TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            contentGrid.Children.Add(_emptyText);

            Grid.SetRow(contentGrid, 1);
            mainGrid.Children.Add(contentGrid);

            // Quiet Minimalist Footer
            Border footerBorder = new Border
            {
                Padding = new Thickness(22, 0, 22, 4)
            };
            TextBlock hintText = new TextBlock
            {
                Text = "双击打开 · 拖到轮盘可改分类（靠上下边自动滚动）· 框内拖拽可排序",
                FontFamily = UiFont,
                FontSize = 10.5,
                Foreground = TextWhisper,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerBorder.Child = hintText;
            Grid.SetRow(footerBorder, 2);
            mainGrid.Children.Add(footerBorder);

            rootBorder.Child = mainGrid;
            Content = rootBorder;

            SourceInitialized += delegate
            {
                NativeMethods.SetToolWindowStyle(this, false);
                NativeMethods.TryEnableRoundedCorners(this);
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    HideAnimated();
                }
            };
        }

        private static Style CreateMinimalScrollBarStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                "  <Setter Property='Width' Value='5'/>" +
                "  <Setter Property='MinWidth' Value='5'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Track Name='PART_Track' IsDirectionReversed='True'>" +
                "          <Track.Thumb>" +
                "            <Thumb>" +
                "              <Thumb.Template>" +
                "                <ControlTemplate TargetType='Thumb'>" +
                "                  <Border Background='#45FFFFFF' CornerRadius='2.5'/>" +
                "                </ControlTemplate>" +
                "              </Thumb.Template>" +
                "            </Thumb>" +
                "          </Track.Thumb>" +
                "        </Track>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        public string CurrentCategoryId
        {
            get { return _currentCategoryId; }
        }

        public bool IsDragging
        {
            get { return _isDragging; }
        }

        public bool IsContextMenuOpen
        {
            get { return _isContextMenuOpen; }
        }

        public bool IsVisiblyOpen
        {
            get { return IsVisible && !_isHiding; }
        }

        public void ShowCategory(string categoryId, double leftPos, double centerY, bool slideFromRight)
        {
            bool switching = IsVisible && !_isHiding;
            _currentCategoryId = categoryId;
            _isHiding = false;
            _slideFromRight = slideFromRight;

            Rect workArea = SystemParameters.WorkArea;
            if (leftPos < workArea.Left + 8) leftPos = workArea.Left + 8;
            if (leftPos + Width > workArea.Right - 8) leftPos = workArea.Right - Width - 8;
            Left = leftPos;

            double desiredTop = centerY - Height / 2.0;
            if (desiredTop < workArea.Top + 12) desiredTop = workArea.Top + 12;
            if (desiredTop + Height > workArea.Bottom - 12) desiredTop = workArea.Bottom - Height - 12;
            Top = desiredTop;

            RefreshItems();

            if (!switching)
            {
                double startX = _slideFromRight ? 10.0 : -10.0;
                BeginAnimation(OpacityProperty, null);
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                Opacity = 0;
                _slideTransform.X = startX;

                if (!IsVisible)
                {
                    Show();
                }
                Activate();

                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(105)) { EasingFunction = ease });
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(115)) { EasingFunction = ease });
            }
            else
            {
                BeginAnimation(OpacityProperty, null);
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                Opacity = 1;
                _slideTransform.X = 0;
                Activate();
            }
        }

        public void RefreshIfVisible()
        {
            if (IsVisiblyOpen)
            {
                RefreshItems();
            }
        }

        public void HideAnimated()
        {
            if (!IsVisible || _isHiding) return;
            _isHiding = true;

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(85))
            {
                EasingFunction = ease
            };
            fade.Completed += delegate
            {
                if (_isHiding)
                {
                    Hide();
                    _isHiding = false;
                    EventHandler handler = WindowHidden;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            };
            BeginAnimation(OpacityProperty, fade);
            double exitX = _slideFromRight ? 8.0 : -8.0;
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, exitX, TimeSpan.FromMilliseconds(85)) { EasingFunction = ease });
        }

        private void RefreshItems()
        {
            CategoryDefinition catDef = _configStore.GetCategoryById(_currentCategoryId);
            if (catDef == null) return;
            _currentCategoryId = catDef.Id;

            SortMode sortMode = _configStore.GetSortMode(_currentCategoryId);
            List<string> customOrder = _configStore.GetCustomOrder(_currentCategoryId);

            _currentItems = _desktopManager.GetItems(_currentCategoryId, sortMode, customOrder);
            _titleText.Text = catDef.Name;
            _countText.Text = _currentItems.Count.ToString();

            UpdateSortButtonStyles(sortMode);

            _itemsPanel.Children.Clear();
            if (_currentItems.Count == 0)
            {
                _emptyText.Visibility = Visibility.Visible;
                return;
            }

            _emptyText.Visibility = Visibility.Collapsed;
            List<CategoryDefinition> allCats = _configStore.GetCategories();
            for (int i = 0; i < _currentItems.Count; i++)
            {
                _itemsPanel.Children.Add(CreateItemCard(_currentItems[i], allCats));
            }
        }

        private Button CreateSortButton(string text, SortMode mode)
        {
            Button btn = new Button
            {
                Content = text,
                Height = 23,
                Padding = new Thickness(9, 0, 9, 0),
                FontFamily = UiFont,
                FontSize = 11,
                Foreground = PillNormalFg,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = CreateFlatButtonTemplate(6);
            btn.Click += delegate
            {
                _configStore.SetSortMode(_currentCategoryId, mode);
                RefreshItems();
            };
            _sortButtons[mode] = btn;
            return btn;
        }

        private void UpdateSortButtonStyles(SortMode activeMode)
        {
            foreach (KeyValuePair<SortMode, Button> kv in _sortButtons)
            {
                bool active = kv.Key == activeMode;
                kv.Value.Background = active ? PillActiveBg : Brushes.Transparent;
                kv.Value.Foreground = active ? PillActiveFg : PillNormalFg;
                kv.Value.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private Border CreateItemCard(DesktopItem item, List<CategoryDefinition> allCats)
        {
            Border card = new Border
            {
                Width = 108,
                Height = 112,
                Margin = new Thickness(4),
                Padding = new Thickness(6, 9, 6, 6),
                CornerRadius = new CornerRadius(12),
                Background = CardBgNormal,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0.8),
                Cursor = Cursors.Hand,
                AllowDrop = true,
                Tag = item,
                ToolTip = string.Format("{0}\n修改时间: {1:yyyy-MM-dd HH:mm}", item.DisplayName, item.LastWriteTime)
            };

            StackPanel stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };

            Image img = new Image
            {
                Source = item.Icon,
                Width = 48,
                Height = 48,
                Margin = new Thickness(0, 2, 0, 7),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            stack.Children.Add(img);

            TextBlock label = new TextBlock
            {
                Text = item.DisplayName,
                FontFamily = UiFont,
                FontSize = 11.5,
                Foreground = TextPrimary,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 33,
                LineHeight = 16,
                Width = 94
            };
            stack.Children.Add(label);

            card.Child = stack;

            card.MouseEnter += delegate
            {
                if (!_isDragging)
                {
                    card.Background = CardBgHover;
                    card.BorderBrush = CardBorderHover;
                }
            };
            card.MouseLeave += delegate
            {
                if (!_isDragging)
                {
                    card.Background = CardBgNormal;
                    card.BorderBrush = Brushes.Transparent;
                }
            };

            card.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    OpenItem(item);
                    e.Handled = true;
                    return;
                }
                _dragStartPoint = e.GetPosition(this);
                _draggedPath = item.FullPath;
            };

            card.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed || string.IsNullOrEmpty(_draggedPath) || _isDragging)
                {
                    return;
                }

                Point pos = e.GetPosition(this);
                if (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6)
                {
                    _isDragging = true;
                    try
                    {
                        DragDrop.DoDragDrop(card, new DataObject("LeftDeskItemPath", _draggedPath), DragDropEffects.Move);
                    }
                    finally
                    {
                        _isDragging = false;
                        _draggedPath = null;
                    }
                }
            };

            card.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent("LeftDeskItemPath"))
                {
                    card.Background = CardBgDrop;
                    card.BorderBrush = CardBorderDrop;
                    e.Effects = DragDropEffects.Move;
                    e.Handled = true;
                }
            };

            card.DragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent("LeftDeskItemPath"))
                {
                    e.Effects = DragDropEffects.Move;
                    e.Handled = true;
                }
            };

            card.DragLeave += delegate
            {
                card.Background = CardBgNormal;
                card.BorderBrush = Brushes.Transparent;
            };

            card.Drop += delegate(object s, DragEventArgs e)
            {
                card.Background = CardBgNormal;
                card.BorderBrush = Brushes.Transparent;

                if (!e.Data.GetDataPresent("LeftDeskItemPath")) return;
                string sourcePath = e.Data.GetData("LeftDeskItemPath") as string;
                if (string.IsNullOrEmpty(sourcePath)) return;

                ReorderItems(sourcePath, item.FullPath);
                e.Handled = true;
            };

            ContextMenu menu = new ContextMenu();
            menu.Opened += delegate { _isContextMenuOpen = true; };
            menu.Closed += delegate { _isContextMenuOpen = false; };

            MenuItem miOpen = new MenuItem { Header = "打开" };
            miOpen.Click += delegate { OpenItem(item); };
            menu.Items.Add(miOpen);

            MenuItem miLocate = new MenuItem { Header = "打开所在位置" };
            miLocate.Click += delegate { RevealInExplorer(item); };
            menu.Items.Add(miLocate);

            MenuItem miMoveCat = new MenuItem { Header = "归类到" };
            for (int c = 0; c < allCats.Count; c++)
            {
                CategoryDefinition targetCat = allCats[c];
                MenuItem sub = new MenuItem
                {
                    Header = targetCat.Name,
                    IsChecked = string.Equals(targetCat.Id, item.CategoryId, StringComparison.OrdinalIgnoreCase)
                };
                sub.Click += delegate
                {
                    _configStore.SetCategoryOverride(item.FullPath, targetCat.Id);
                    _desktopManager.TriggerBackgroundRefresh();
                };
                miMoveCat.Items.Add(sub);
            }
            menu.Items.Add(miMoveCat);

            MenuItem miDelete = new MenuItem { Header = "移至回收站" };
            miDelete.Click += delegate { DeleteItem(item); };
            menu.Items.Add(miDelete);

            menu.Items.Add(new Separator());

            MenuItem miRefresh = new MenuItem { Header = "刷新" };
            miRefresh.Click += delegate
            {
                _desktopManager.TriggerBackgroundRefresh();
                RefreshItems();
            };
            menu.Items.Add(miRefresh);

            card.ContextMenu = menu;
            return card;
        }

        private void ReorderItems(string sourcePath, string targetPath)
        {
            if (string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase)) return;

            int srcIdx = -1;
            int dstIdx = -1;
            for (int i = 0; i < _currentItems.Count; i++)
            {
                if (string.Equals(_currentItems[i].FullPath, sourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    srcIdx = i;
                }
                if (string.Equals(_currentItems[i].FullPath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    dstIdx = i;
                }
            }

            if (srcIdx < 0 || dstIdx < 0) return;

            DesktopItem moved = _currentItems[srcIdx];
            _currentItems.RemoveAt(srcIdx);
            _currentItems.Insert(dstIdx, moved);

            List<string> orderedPaths = new List<string>(_currentItems.Count);
            for (int i = 0; i < _currentItems.Count; i++)
            {
                orderedPaths.Add(_currentItems[i].FullPath);
            }

            _configStore.SetCustomOrder(_currentCategoryId, orderedPaths);
            RefreshItems();
        }

        private void OpenItem(DesktopItem item)
        {
            if (item == null || (!System.IO.File.Exists(item.FullPath) && !System.IO.Directory.Exists(item.FullPath)))
            {
                _desktopManager.TriggerBackgroundRefresh();
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(item.FullPath);
                psi.UseShellExecute = true;
                Process.Start(psi);
                HideAnimated();
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开文件：\n" + ex.Message, "LeftDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RevealInExplorer(DesktopItem item)
        {
            if (item == null || (!System.IO.File.Exists(item.FullPath) && !System.IO.Directory.Exists(item.FullPath)))
            {
                _desktopManager.TriggerBackgroundRefresh();
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "/select,\"" + item.FullPath + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                HideAnimated();
            }
            catch { }
        }

        private void DeleteItem(DesktopItem item)
        {
            if (item == null || (!System.IO.File.Exists(item.FullPath) && !System.IO.Directory.Exists(item.FullPath)))
            {
                _desktopManager.TriggerBackgroundRefresh();
                return;
            }
            _isContextMenuOpen = true;
            try
            {
                if (NativeMethods.MoveToRecycleBin(item.FullPath))
                {
                    _desktopManager.TriggerBackgroundRefresh();
                }
            }
            finally
            {
                _isContextMenuOpen = false;
            }
        }

        private static ControlTemplate CreateFlatButtonTemplate(double radius)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            template.VisualTree = border;

            Trigger hoverTrigger = new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, FreezeBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)), "bd"));
            template.Triggers.Add(hoverTrigger);

            return template;
        }
    }
}
