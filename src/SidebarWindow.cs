using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace LeftDesk
{
    /// <summary>
    /// Feather-light monochrome minimalist rotary semi-circular radial wheel.
    /// Supports Left / Right / Both edges, damped mouse-wheel rotation, and drag-to-scroll reassignment.
    /// </summary>
    internal sealed class SidebarWindow : Window
    {
        private const double CanvasWidth = 178.0;
        private const double CanvasHeight = 332.0;
        private const double CenterY = 166.0;
        private const double HubRadius = 46.0;
        private const double InnerRadius = 52.0;
        private const double OuterRadius = 148.0;
        private const double ContentRadius = 100.0;

        private const double SlotPitchDeg = 40.0;
        private const double SectorHalfDeg = 18.2;
        private const double ScrollDamping = 0.20;

        private sealed class SectorVisual
        {
            public int Index;
            public string CategoryId;
            public Brush HoverFill;
            public Brush HoverBorder;
            public Brush ActiveFill;
            public Brush ActiveBorder;
            public Path WedgePath;
            public RotateTransform WedgeRotate;
            public TranslateTransform WedgeTranslate;
            public StackPanel ContentPanel;
            public Path IconPath;
            public TextBlock LabelText;
            public double CurrentVisDeg;
            public double CurrentRelDeg;
            public double PopAmount;
            public bool IsVisibleOnArc;
        }

        // Refined Monochrome Obsidian & Matte-White Palette
        private static readonly Brush SectorFillNormal = FreezeBrush(Color.FromArgb(0xC8, 0x0B, 0x0C, 0x0F));
        private static readonly Brush SectorBorderNormal = FreezeBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        private static readonly Brush HubFillHidden = FreezeBrush(Color.FromArgb(0xD4, 0x0F, 0x10, 0x14));
        private static readonly Brush HubFillHover = FreezeBrush(Color.FromArgb(0xE8, 0x22, 0x24, 0x2A));
        private static readonly Brush HubFillShown = FreezeBrush(Color.FromArgb(0xEE, 0xF5, 0xF5, 0xF7));
        private static readonly Brush HitBackdropBrush = FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00));
        private static readonly Brush TextNormal = FreezeBrush(Color.FromRgb(0xD4, 0xD4, 0xD8));
        private static readonly Brush TextWhite = FreezeBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
        private static readonly Brush TextMuted = FreezeBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
        private static readonly Brush InkBlack = FreezeBrush(Color.FromRgb(0x0B, 0x0C, 0x0F));
        private static readonly PathGeometry SharedWedgeGeometry = CreateCenteredWedgeGeometry(InnerRadius, OuterRadius, SectorHalfDeg);
        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        private readonly ConfigStore _configStore;
        private readonly CategoryWindow _categoryWindow;
        private readonly Action _toggleDesktopAction;
        private readonly Func<bool> _isDesktopVisibleFunc;
        private readonly Action<string, string> _onMoveItemToCategory;
        private readonly DispatcherTimer _edgeTimer;
        private readonly Canvas _wheelCanvas;
        private readonly ScaleTransform _wheelScale;
        private readonly List<SectorVisual> _sectors;

        private Path _hitBackdrop;
        private Path _hubPath;
        private Path _hubIcon;
        private TextBlock _hubLabel;

        private DockSide _dockMode;
        private DockSide _activeSide;
        private bool _isWheelShown;
        private bool _isHiding;
        private int _hoveredIndex = -2;
        private int _dragTargetIndex = -2;
        private bool _isDragOverWheel;
        private double _dragScrollVelocity;
        private string _activeCategoryId;
        private DateTime _edgeHoverStartUtc;
        private DateTime _leaveStartUtc;
        private DockSide _pendingTriggerSide;

        private double _currentScrollAngle = 60.0;
        private double _targetScrollAngle = 60.0;

        private static SolidColorBrush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public SidebarWindow(
            ConfigStore configStore,
            CategoryWindow categoryWindow,
            Action toggleDesktopAction,
            Func<bool> isDesktopVisibleFunc,
            Action<string, string> onMoveItemToCategory)
        {
            _configStore = configStore;
            _categoryWindow = categoryWindow;
            _toggleDesktopAction = toggleDesktopAction;
            _isDesktopVisibleFunc = isDesktopVisibleFunc;
            _onMoveItemToCategory = onMoveItemToCategory;

            _dockMode = _configStore.GetDockSide();
            _activeSide = (_dockMode == DockSide.Right) ? DockSide.Right : DockSide.Left;
            _pendingTriggerSide = _activeSide;
            _sectors = new List<SectorVisual>();
            _edgeHoverStartUtc = DateTime.MinValue;
            _leaveStartUtc = DateTime.MinValue;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            AllowDrop = true;
            Width = CanvasWidth;
            Height = CanvasHeight;

            _wheelScale = new ScaleTransform(0.76, 0.76, GetCenterX(), CenterY);
            _wheelCanvas = new Canvas
            {
                Width = CanvasWidth,
                Height = CanvasHeight,
                Background = Brushes.Transparent,
                AllowDrop = true,
                RenderTransform = _wheelScale
            };

            BuildWheelVisuals();
            Content = _wheelCanvas;

            MouseLeftButtonDown += OnWheelClick;
            PreviewMouseWheel += OnWheelScroll;
            DragOver += OnWheelDragOver;
            DragLeave += OnWheelDragLeave;
            Drop += OnWheelDrop;

            SourceInitialized += delegate
            {
                NativeMethods.SetToolWindowStyle(this, true);
            };

            _categoryWindow.WindowHidden += delegate
            {
                _activeCategoryId = null;
                UpdateSectorColors();
            };

            UpdateDesktopToggleVisual();

            _edgeTimer = new DispatcherTimer();
            _edgeTimer.Interval = TimeSpan.FromMilliseconds(16);
            _edgeTimer.Tick += OnEdgeTimerTick;
            _edgeTimer.Start();
        }

        private double GetCenterX()
        {
            return _activeSide == DockSide.Left ? 0.0 : CanvasWidth;
        }

        public void ReloadCategories()
        {
            _hoveredIndex = -2;
            _dragTargetIndex = -2;
            ResetScrollCenter();
            BuildWheelVisuals();
            UpdateDesktopToggleVisual();
            if (_categoryWindow.IsVisiblyOpen)
            {
                _categoryWindow.RefreshIfVisible();
            }
        }

        private void ResetScrollCenter()
        {
            int count = _configStore.GetCategories().Count;
            double centerOffset = count <= 4 ? ((count - 1) * SlotPitchDeg / 2.0) : 60.0;
            _currentScrollAngle = centerOffset;
            _targetScrollAngle = centerOffset;
        }

        public void SetDockMode(DockSide mode)
        {
            if (_dockMode == mode) return;

            if (_categoryWindow.IsVisiblyOpen)
            {
                _categoryWindow.HideAnimated();
            }
            if (IsVisible)
            {
                _isWheelShown = false;
                _isHiding = false;
                Hide();
            }

            _dockMode = mode;
            _hoveredIndex = -2;
            _dragTargetIndex = -2;
            _activeCategoryId = null;
            _edgeHoverStartUtc = DateTime.MinValue;
            _leaveStartUtc = DateTime.MinValue;

            DockSide nextPhysical = (mode == DockSide.Right) ? DockSide.Right : DockSide.Left;
            EnsureActiveSide(nextPhysical);
        }

        private void EnsureActiveSide(DockSide physicalSide)
        {
            if (_activeSide == physicalSide && _sectors.Count > 0) return;
            _activeSide = physicalSide;
            _wheelScale.CenterX = GetCenterX();
            _wheelScale.CenterY = CenterY;
            BuildWheelVisuals();
            UpdateDesktopToggleVisual();
        }

        private void BuildWheelVisuals()
        {
            _wheelCanvas.Children.Clear();
            _sectors.Clear();

            double cx = GetCenterX();
            bool faceRight = (_activeSide == DockSide.Left);

            _hitBackdrop = new Path
            {
                Data = CreateSemiCircleGeometry(cx, CenterY, OuterRadius + 10.0, faceRight),
                Fill = HitBackdropBrush
            };
            _wheelCanvas.Children.Add(_hitBackdrop);

            List<CategoryDefinition> defs = _configStore.GetCategories();
            if (defs.Count <= 4)
            {
                double centerOffset = (defs.Count - 1) * SlotPitchDeg / 2.0;
                _currentScrollAngle = centerOffset;
                _targetScrollAngle = centerOffset;
            }

            for (int i = 0; i < defs.Count; i++)
            {
                CategoryDefinition d = defs[i];
                AddSector(i, d.Id, d.Name, d.GetColor(), IconLibrary.GetPathData(d.IconKey));
            }

            _hubPath = new Path
            {
                Data = CreateSemiCircleGeometry(cx, CenterY, HubRadius, faceRight),
                Fill = HubFillHidden,
                Stroke = SectorBorderNormal,
                StrokeThickness = 0.85,
                Cursor = Cursors.Hand
            };
            _wheelCanvas.Children.Add(_hubPath);

            StackPanel hubContent = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Width = 30
            };

            Viewbox hubVb = new Viewbox
            {
                Width = 17,
                Height = 17,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _hubIcon = new Path
            {
                Width = 24,
                Height = 24,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse("M3,4 H21 V16 H3 Z M9,20 H15 M12,16 V20")
            };
            hubVb.Child = _hubIcon;
            hubContent.Children.Add(hubVb);

            _hubLabel = new TextBlock
            {
                Text = "桌面",
                FontFamily = UiFont,
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            hubContent.Children.Add(_hubLabel);

            double hubContentLeft = faceRight ? 6.0 : (CanvasWidth - 36.0);
            Canvas.SetLeft(hubContent, hubContentLeft);
            Canvas.SetTop(hubContent, CenterY - 16.5);
            _wheelCanvas.Children.Add(hubContent);

            UpdateRotaryLayout();
        }

        private void AddSector(int index, string categoryId, string label, Color accent, string iconData)
        {
            RotateTransform rot = new RotateTransform(0);
            TranslateTransform trans = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(rot);
            tg.Children.Add(trans);

            Path wedge = new Path
            {
                Data = SharedWedgeGeometry,
                Fill = SectorFillNormal,
                Stroke = SectorBorderNormal,
                StrokeThickness = 0.85,
                Cursor = Cursors.Hand,
                RenderTransform = tg
            };
            _wheelCanvas.Children.Add(wedge);

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Width = 52
            };

            Viewbox vb = new Viewbox
            {
                Width = 22,
                Height = 22,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Path iconPath = new Path
            {
                Width = 24,
                Height = 24,
                Stroke = TextNormal,
                StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse(iconData)
            };
            vb.Child = iconPath;
            content.Children.Add(vb);

            TextBlock text = new TextBlock
            {
                Text = label,
                FontFamily = UiFont,
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = TextNormal,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            };
            content.Children.Add(text);

            _wheelCanvas.Children.Add(content);

            // Restrained monochrome glass hover + crisp matte-white active ceramic flip
            _sectors.Add(new SectorVisual
            {
                Index = index,
                CategoryId = categoryId,
                HoverFill = FreezeBrush(Color.FromArgb(0x28, accent.R, accent.G, accent.B)),
                HoverBorder = FreezeBrush(Color.FromArgb(0x78, accent.R, accent.G, accent.B)),
                ActiveFill = FreezeBrush(Color.FromArgb(0xEE, accent.R, accent.G, accent.B)),
                ActiveBorder = FreezeBrush(Color.FromArgb(0xFF, accent.R, accent.G, accent.B)),
                WedgePath = wedge,
                WedgeRotate = rot,
                WedgeTranslate = trans,
                ContentPanel = content,
                IconPath = iconPath,
                LabelText = text,
                PopAmount = 0.0,
                IsVisibleOnArc = false
            });
        }

        private static PathGeometry CreateCenteredWedgeGeometry(double rIn, double rOut, double halfDeg)
        {
            double sRad = -halfDeg * Math.PI / 180.0;
            double eRad = halfDeg * Math.PI / 180.0;

            Point p1 = new Point(rIn * Math.Cos(sRad), rIn * Math.Sin(sRad));
            Point p2 = new Point(rOut * Math.Cos(sRad), rOut * Math.Sin(sRad));
            Point p3 = new Point(rOut * Math.Cos(eRad), rOut * Math.Sin(eRad));
            Point p4 = new Point(rIn * Math.Cos(eRad), rIn * Math.Sin(eRad));

            PathFigure fig = new PathFigure();
            fig.StartPoint = p1;
            fig.IsClosed = true;
            fig.Segments.Add(new LineSegment(p2, true));
            fig.Segments.Add(new ArcSegment(p3, new Size(rOut, rOut), 0, false, SweepDirection.Clockwise, true));
            fig.Segments.Add(new LineSegment(p4, true));
            fig.Segments.Add(new ArcSegment(p1, new Size(rIn, rIn), 0, false, SweepDirection.Counterclockwise, true));

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(fig);
            geom.Freeze();
            return geom;
        }

        private static PathGeometry CreateSemiCircleGeometry(double cx, double cy, double radius, bool faceRight)
        {
            Point top = new Point(cx, cy - radius);
            Point bottom = new Point(cx, cy + radius);

            PathFigure fig = new PathFigure();
            if (faceRight)
            {
                fig.StartPoint = top;
                fig.IsClosed = true;
                fig.Segments.Add(new ArcSegment(bottom, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
                fig.Segments.Add(new LineSegment(top, true));
            }
            else
            {
                fig.StartPoint = bottom;
                fig.IsClosed = true;
                fig.Segments.Add(new ArcSegment(top, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
                fig.Segments.Add(new LineSegment(bottom, true));
            }

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(fig);
            geom.Freeze();
            return geom;
        }

        private void OnWheelScroll(object sender, MouseWheelEventArgs e)
        {
            if (!_isWheelShown || e.Delta == 0 || _sectors.Count <= 4) return;
            double steps = -Math.Sign(e.Delta);
            _targetScrollAngle += steps * SlotPitchDeg;
            e.Handled = true;
        }

        private void OnWheelDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent("LeftDeskItemPath"))
            {
                e.Effects = DragDropEffects.None;
                return;
            }

            _isDragOverWheel = true;
            Point p = e.GetPosition(_wheelCanvas);

            if (_sectors.Count > 4)
            {
                double dy = p.Y - CenterY;
                if (dy < -76.0)
                {
                    _dragScrollVelocity = -1.6 - Math.Min(1.8, (-dy - 76.0) / 42.0);
                }
                else if (dy > 76.0)
                {
                    _dragScrollVelocity = 1.6 + Math.Min(1.8, (dy - 76.0) / 42.0);
                }
                else
                {
                    _dragScrollVelocity = 0.0;
                }
            }
            else
            {
                _dragScrollVelocity = 0.0;
            }

            int hit = HitTestWheel(p.X, p.Y);
            if (hit != _dragTargetIndex)
            {
                _dragTargetIndex = hit;
                UpdateSectorColors();
            }

            e.Effects = (hit >= 0) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnWheelDragLeave(object sender, DragEventArgs e)
        {
            _isDragOverWheel = false;
            _dragScrollVelocity = 0.0;
            if (_dragTargetIndex != -2)
            {
                _dragTargetIndex = -2;
                UpdateSectorColors();
            }
        }

        private void OnWheelDrop(object sender, DragEventArgs e)
        {
            _isDragOverWheel = false;
            _dragScrollVelocity = 0.0;
            _dragTargetIndex = -2;
            UpdateSectorColors();

            if (!e.Data.GetDataPresent("LeftDeskItemPath")) return;
            string sourcePath = e.Data.GetData("LeftDeskItemPath") as string;
            if (string.IsNullOrEmpty(sourcePath)) return;

            Point p = e.GetPosition(_wheelCanvas);
            int hit = HitTestWheel(p.X, p.Y);
            if (hit >= 0 && hit < _sectors.Count && _onMoveItemToCategory != null)
            {
                string targetCatId = _sectors[hit].CategoryId;
                if (!string.Equals(targetCatId, _categoryWindow.CurrentCategoryId, StringComparison.OrdinalIgnoreCase))
                {
                    _onMoveItemToCategory(sourcePath, targetCatId);
                }
                e.Handled = true;
            }
        }

        private void OnWheelClick(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(_wheelCanvas);
            int hit = HitTestWheel(p.X, p.Y);

            if (hit == -1)
            {
                if (_toggleDesktopAction != null)
                {
                    _toggleDesktopAction();
                    UpdateDesktopToggleVisual();
                }
                return;
            }

            if (hit >= 0 && hit < _sectors.Count)
            {
                string catId = _sectors[hit].CategoryId;
                if (_categoryWindow.IsVisiblyOpen &&
                    string.Equals(_categoryWindow.CurrentCategoryId, catId, StringComparison.OrdinalIgnoreCase))
                {
                    _categoryWindow.HideAnimated();
                    _activeCategoryId = null;
                }
                else
                {
                    _activeCategoryId = catId;
                    double catLeft;
                    bool slideFromRight;
                    if (_activeSide == DockSide.Left)
                    {
                        catLeft = Left + OuterRadius + 14.0;
                        slideFromRight = false;
                    }
                    else
                    {
                        double wheelLeftEdge = Left + (CanvasWidth - OuterRadius);
                        catLeft = wheelLeftEdge - _categoryWindow.Width - 14.0;
                        slideFromRight = true;
                    }
                    _categoryWindow.ShowCategory(catId, catLeft, Top + CenterY, slideFromRight);
                }
                UpdateSectorColors();
            }
        }

        private int HitTestWheel(double localX, double localY)
        {
            double cx = GetCenterX();
            double dx = localX - cx;
            double dy = localY - CenterY;

            if (_activeSide == DockSide.Left && dx < 0) return -2;
            if (_activeSide == DockSide.Right && dx > 0) return -2;

            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist <= HubRadius)
            {
                return -1;
            }
            if (dist >= InnerRadius - 4 && dist <= OuterRadius + 14)
            {
                double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                if (_activeSide == DockSide.Right && deg < 0)
                {
                    deg += 360.0;
                }

                int bestIdx = -2;
                double bestDiff = SectorHalfDeg + 1.8;
                for (int i = 0; i < _sectors.Count; i++)
                {
                    SectorVisual sv = _sectors[i];
                    if (!sv.IsVisibleOnArc) continue;
                    double diff = Math.Abs(deg - sv.CurrentVisDeg);
                    if (diff <= bestDiff)
                    {
                        bestDiff = diff;
                        bestIdx = i;
                    }
                }
                return bestIdx;
            }
            return -2;
        }

        public void UpdateDesktopToggleVisual()
        {
            bool visible = _isDesktopVisibleFunc != null && _isDesktopVisibleFunc();
            if (visible)
            {
                _hubPath.Fill = HubFillShown;
                _hubIcon.Stroke = InkBlack;
                _hubLabel.Foreground = InkBlack;
            }
            else
            {
                _hubPath.Fill = (_hoveredIndex == -1) ? HubFillHover : HubFillHidden;
                _hubIcon.Stroke = (_hoveredIndex == -1) ? TextWhite : TextMuted;
                _hubLabel.Foreground = (_hoveredIndex == -1) ? TextWhite : TextMuted;
            }
            _hubPath.ToolTip = visible
                ? "原桌面图标：已显示（点击隐藏）"
                : "原桌面图标：已隐藏（点击显示）";
        }

        private void UpdateSectorColors()
        {
            UpdateDesktopToggleVisual();

            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorVisual sv = _sectors[i];
                bool isHighlighted = (_hoveredIndex == i) || (_dragTargetIndex == i);
                bool isActive = !string.IsNullOrEmpty(_activeCategoryId) &&
                                string.Equals(_activeCategoryId, sv.CategoryId, StringComparison.OrdinalIgnoreCase);

                if (isActive)
                {
                    // High-contrast inverted monochrome ceramic highlight
                    sv.WedgePath.Fill = sv.ActiveFill;
                    sv.WedgePath.Stroke = sv.ActiveBorder;
                    sv.IconPath.Stroke = InkBlack;
                    sv.LabelText.Foreground = InkBlack;
                }
                else if (isHighlighted)
                {
                    sv.WedgePath.Fill = sv.HoverFill;
                    sv.WedgePath.Stroke = sv.HoverBorder;
                    sv.IconPath.Stroke = TextWhite;
                    sv.LabelText.Foreground = TextWhite;
                }
                else
                {
                    sv.WedgePath.Fill = SectorFillNormal;
                    sv.WedgePath.Stroke = SectorBorderNormal;
                    sv.IconPath.Stroke = TextNormal;
                    sv.LabelText.Foreground = TextNormal;
                }
            }
        }

        private void UpdateRotaryLayout()
        {
            double cx = GetCenterX();
            int count = _sectors.Count;
            if (count == 0) return;

            bool useRingWrap = count > 4;
            double ringSpan = count * SlotPitchDeg;
            double halfRing = ringSpan / 2.0;

            for (int i = 0; i < count; i++)
            {
                SectorVisual sv = _sectors[i];
                double rel = (i * SlotPitchDeg) - _currentScrollAngle;
                if (useRingWrap)
                {
                    rel = ((rel + halfRing) % ringSpan + ringSpan) % ringSpan - halfRing;
                }

                sv.CurrentRelDeg = rel;
                double absRel = Math.Abs(rel);

                if (absRel >= 96.0)
                {
                    sv.IsVisibleOnArc = false;
                    if (sv.WedgePath.Visibility != Visibility.Collapsed)
                    {
                        sv.WedgePath.Visibility = Visibility.Collapsed;
                        sv.ContentPanel.Visibility = Visibility.Collapsed;
                    }
                    continue;
                }

                sv.IsVisibleOnArc = true;
                if (sv.WedgePath.Visibility != Visibility.Visible)
                {
                    sv.WedgePath.Visibility = Visibility.Visible;
                    sv.ContentPanel.Visibility = Visibility.Visible;
                }

                double opacity = 1.0;
                if (absRel > 68.0)
                {
                    opacity = 1.0 - (absRel - 68.0) / 27.0;
                    if (opacity < 0.0) opacity = 0.0;
                }
                sv.WedgePath.Opacity = opacity;
                sv.ContentPanel.Opacity = opacity;

                bool popped = (_hoveredIndex == i) || (_dragTargetIndex == i);
                double targetPop = popped ? 6.0 : 0.0;
                sv.PopAmount += (targetPop - sv.PopAmount) * 0.28;
                if (Math.Abs(targetPop - sv.PopAmount) < 0.05) sv.PopAmount = targetPop;

                double visDeg = (_activeSide == DockSide.Left) ? rel : (180.0 - rel);
                sv.CurrentVisDeg = visDeg;

                double visRad = visDeg * Math.PI / 180.0;
                double popX = Math.Cos(visRad) * sv.PopAmount;
                double popY = Math.Sin(visRad) * sv.PopAmount;

                sv.WedgeRotate.Angle = visDeg;
                sv.WedgeTranslate.X = cx + popX;
                sv.WedgeTranslate.Y = CenterY + popY;

                double rContent = ContentRadius + sv.PopAmount;
                double itemX = cx + rContent * Math.Cos(visRad);
                double itemY = CenterY + rContent * Math.Sin(visRad);
                Canvas.SetLeft(sv.ContentPanel, itemX - 26.0);
                Canvas.SetTop(sv.ContentPanel, itemY - 20.0);
            }
        }

        private void OnEdgeTimerTick(object sender, EventArgs e)
        {
            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dpiScaleX = 1.0;
            double dpiScaleY = 1.0;
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiScaleX = source.CompositionTarget.TransformToDevice.M11;
                dpiScaleY = source.CompositionTarget.TransformToDevice.M22;
            }
            else
            {
                int physW = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
                int physH = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height;
                if (SystemParameters.PrimaryScreenWidth > 0) dpiScaleX = physW / SystemParameters.PrimaryScreenWidth;
                if (SystemParameters.PrimaryScreenHeight > 0) dpiScaleY = physH / SystemParameters.PrimaryScreenHeight;
            }

            double dipX = pt.X / dpiScaleX;
            double dipY = pt.Y / dpiScaleY;
            Rect workArea = SystemParameters.WorkArea;
            double screenRight = SystemParameters.PrimaryScreenWidth;

            if (!_isWheelShown)
            {
                bool verticalValid = dipY >= workArea.Top + 24 && dipY <= workArea.Bottom - 24;
                bool hitLeft = (_dockMode == DockSide.Left || _dockMode == DockSide.Both) && dipX <= 2.0;
                bool hitRight = (_dockMode == DockSide.Right || _dockMode == DockSide.Both) && dipX >= screenRight - 2.5;

                if ((hitLeft || hitRight) && verticalValid && !NativeMethods.IsLeftMouseButtonDown())
                {
                    DockSide side = hitLeft ? DockSide.Left : DockSide.Right;
                    if (_edgeHoverStartUtc == DateTime.MinValue || _pendingTriggerSide != side)
                    {
                        _pendingTriggerSide = side;
                        _edgeHoverStartUtc = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - _edgeHoverStartUtc).TotalMilliseconds >= 45)
                    {
                        _edgeHoverStartUtc = DateTime.MinValue;
                        ShowWheelAt(side, dipY, workArea, screenRight);
                    }
                }
                else
                {
                    _edgeHoverStartUtc = DateTime.MinValue;
                }
                return;
            }

            if (!_categoryWindow.IsDragging)
            {
                _isDragOverWheel = false;
                _dragScrollVelocity = 0.0;
            }
            else if (_isDragOverWheel && _dragScrollVelocity != 0.0 && _sectors.Count > 4)
            {
                _targetScrollAngle += _dragScrollVelocity;
            }

            double angleDiff = _targetScrollAngle - _currentScrollAngle;
            if (Math.Abs(angleDiff) > 0.05)
            {
                _currentScrollAngle += angleDiff * ScrollDamping;
            }
            else
            {
                _currentScrollAngle = _targetScrollAngle;
            }

            double localX = dipX - Left;
            double localY = dipY - Top;
            int hit = HitTestWheel(localX, localY);
            if (_isDragOverWheel)
            {
                if (hit != _dragTargetIndex)
                {
                    _dragTargetIndex = hit;
                    UpdateSectorColors();
                }
            }
            else if (hit != _hoveredIndex)
            {
                _hoveredIndex = hit;
                UpdateSectorColors();
            }

            UpdateRotaryLayout();

            if (_categoryWindow.IsDragging || _categoryWindow.IsContextMenuOpen)
            {
                _leaveStartUtc = DateTime.MinValue;
                return;
            }

            double cx = GetCenterX();
            double dx = localX - cx;
            double dy = localY - CenterY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            bool sideValid = (_activeSide == DockSide.Left) ? (dx >= -2) : (dx <= 2);
            bool inWheel = sideValid && dist <= OuterRadius + 14;

            bool inCategoryOrBridge = false;
            if (_categoryWindow.IsVisiblyOpen)
            {
                double cLeft = _categoryWindow.Left;
                double cRight = cLeft + _categoryWindow.Width;
                double cTop = _categoryWindow.Top;
                double cBottom = cTop + _categoryWindow.Height;

                bool inCategory = dipX >= cLeft - 8 && dipX <= cRight + 8 &&
                                  dipY >= cTop - 8 && dipY <= cBottom + 8;

                bool inBridge;
                if (_activeSide == DockSide.Left)
                {
                    inBridge = dipX >= Left + InnerRadius && dipX <= cLeft + 4 &&
                               dipY >= Math.Min(Top, cTop) && dipY <= Math.Max(Top + Height, cBottom);
                }
                else
                {
                    double wheelInnerX = Left + (CanvasWidth - InnerRadius);
                    inBridge = dipX >= cRight - 4 && dipX <= wheelInnerX &&
                               dipY >= Math.Min(Top, cTop) && dipY <= Math.Max(Top + Height, cBottom);
                }
                inCategoryOrBridge = inCategory || inBridge;
            }

            if (inWheel || inCategoryOrBridge)
            {
                _leaveStartUtc = DateTime.MinValue;
            }
            else
            {
                if (_leaveStartUtc == DateTime.MinValue)
                {
                    _leaveStartUtc = DateTime.UtcNow;
                }
                else if ((DateTime.UtcNow - _leaveStartUtc).TotalMilliseconds >= 35)
                {
                    _leaveStartUtc = DateTime.MinValue;
                    if (_categoryWindow.IsVisiblyOpen)
                    {
                        _categoryWindow.HideAnimated();
                    }
                    HideWheel();
                }
            }
        }

        private void ShowWheelAt(DockSide side, double triggerDipY, Rect workArea, double screenRight)
        {
            EnsureActiveSide(side);

            Left = (side == DockSide.Left) ? 0.0 : (screenRight - CanvasWidth);
            double targetTop = triggerDipY - CenterY;
            if (targetTop < workArea.Top + 8) targetTop = workArea.Top + 8;
            if (targetTop + Height > workArea.Bottom - 8) targetTop = workArea.Bottom - Height - 8;
            Top = targetTop;

            UpdateDesktopToggleVisual();
            _isWheelShown = true;
            _isHiding = false;
            _hoveredIndex = -2;
            _dragTargetIndex = -2;
            UpdateSectorColors();
            UpdateRotaryLayout();

            BeginAnimation(OpacityProperty, null);
            _wheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _wheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            Opacity = 0;
            _wheelScale.ScaleX = 0.74;
            _wheelScale.ScaleY = 0.74;

            if (!IsVisible)
            {
                Show();
            }

            CubicEase easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            Duration dur = TimeSpan.FromMilliseconds(115);

            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(95)) { EasingFunction = easeOut });
            _wheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.74, 1.0, dur) { EasingFunction = easeOut });
            _wheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.74, 1.0, dur) { EasingFunction = easeOut });
        }

        private void HideWheel()
        {
            if (!_isWheelShown || _isHiding) return;
            _isWheelShown = false;
            _isHiding = true;
            _hoveredIndex = -2;
            _dragTargetIndex = -2;
            _isDragOverWheel = false;
            _dragScrollVelocity = 0.0;
            _activeCategoryId = null;
            UpdateSectorColors();

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            Duration dur = TimeSpan.FromMilliseconds(85);

            DoubleAnimation fadeOut = new DoubleAnimation(Opacity, 0, dur) { EasingFunction = ease };
            fadeOut.Completed += delegate
            {
                if (_isHiding && !_isWheelShown)
                {
                    Hide();
                    _isHiding = false;
                }
            };

            BeginAnimation(OpacityProperty, fadeOut);
            _wheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.76, dur) { EasingFunction = ease });
            _wheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.76, dur) { EasingFunction = ease });
        }

        public void StopTimer()
        {
            _edgeTimer.Stop();
        }
    }
}
