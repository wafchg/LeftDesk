using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace LeftDesk
{
    internal static class Program
    {
        private static Mutex _singleInstanceMutex;
        private static EventWaitHandle _gracefulExitEvent;
        private static RegisteredWaitHandle _gracefulExitWait;
        private static DesktopManager _desktopManager;
        private static ConfigStore _configStore;
        private static CategoryWindow _categoryWindow;
        private static SidebarWindow _sidebarWindow;
        private static SettingsWindow _settingsWindow;
        private static Forms.NotifyIcon _trayIcon;
        private static Forms.ToolStripMenuItem _toggleDesktopMenuItem;
        private static Forms.ToolStripMenuItem _dockLeftMenuItem;
        private static Forms.ToolStripMenuItem _dockRightMenuItem;
        private static Forms.ToolStripMenuItem _dockBothMenuItem;
        private static Forms.ToolStripMenuItem _autoStartMenuItem;
        private static bool _isExiting;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\LeftDesk_SingleInstance_Mutex_v1", out createdNew);
            if (!createdNew)
            {
                return;
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            AppDomain.CurrentDomain.UnhandledException += delegate { RestoreDesktopOnExit(); };
            SystemEvents.SessionEnding += delegate { RestoreDesktopOnExit(); };

            _gracefulExitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LeftDesk_GracefulExit_v1");
            _gracefulExitWait = ThreadPool.RegisterWaitForSingleObject(
                _gracefulExitEvent,
                delegate(object state, bool timedOut)
                {
                    if (!_isExiting && app.Dispatcher != null)
                    {
                        app.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _isExiting = true;
                            RestoreDesktopOnExit();
                            app.Shutdown();
                        }));
                    }
                },
                null,
                Timeout.Infinite,
                true);

            _configStore = new ConfigStore();
            _desktopManager = new DesktopManager(_configStore);

            NativeMethods.SetDesktopIconsVisible(false);

            _categoryWindow = new CategoryWindow(_desktopManager, _configStore);
            _sidebarWindow = new SidebarWindow(
                _configStore,
                _categoryWindow,
                ToggleDesktopIcons,
                delegate { return NativeMethods.AreDesktopIconsVisible(); },
                OnMoveItemToCategory);

            _desktopManager.DesktopChanged += delegate
            {
                if (app.Dispatcher != null && !_isExiting)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_categoryWindow != null)
                        {
                            _categoryWindow.RefreshIfVisible();
                        }
                    }));
                }
            };

            InitTrayIcon(app);

            try
            {
                app.Run();
            }
            finally
            {
                Cleanup();
            }
        }

        private static void OnMoveItemToCategory(string filePath, string targetCategoryId)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(targetCategoryId)) return;
            _configStore.SetCategoryOverride(filePath, targetCategoryId);
            _desktopManager.RebuildCacheSync();
            if (_categoryWindow != null)
            {
                _categoryWindow.RefreshIfVisible();
            }
        }

        private static void OpenSettingsWindow()
        {
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(_configStore, delegate
            {
                _desktopManager.TriggerBackgroundRefresh();
                if (_sidebarWindow != null)
                {
                    _sidebarWindow.ReloadCategories();
                }
            });
            _settingsWindow.Closed += delegate { _settingsWindow = null; };
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        private static void InitTrayIcon(Application app)
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Text = "LeftDesk - 极简侧边轮盘桌面管理";
            _trayIcon.Icon = CreateTrayIconBitmap();
            _trayIcon.Visible = true;

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();

            Forms.ToolStripMenuItem configMenuItem = new Forms.ToolStripMenuItem("轮盘配置...");
            configMenuItem.Font = new Font(configMenuItem.Font, System.Drawing.FontStyle.Bold);
            configMenuItem.Click += delegate { OpenSettingsWindow(); };
            menu.Items.Add(configMenuItem);

            menu.Items.Add(new Forms.ToolStripSeparator());

            _toggleDesktopMenuItem = new Forms.ToolStripMenuItem("显示原桌面图标");
            _toggleDesktopMenuItem.CheckOnClick = false;
            _toggleDesktopMenuItem.Click += delegate { ToggleDesktopIcons(); };
            menu.Items.Add(_toggleDesktopMenuItem);

            menu.Items.Add(new Forms.ToolStripSeparator());

            _dockLeftMenuItem = new Forms.ToolStripMenuItem("轮盘位置：屏幕左侧");
            _dockLeftMenuItem.Click += delegate { SwitchDockSide(DockSide.Left); };
            menu.Items.Add(_dockLeftMenuItem);

            _dockRightMenuItem = new Forms.ToolStripMenuItem("轮盘位置：屏幕右侧");
            _dockRightMenuItem.Click += delegate { SwitchDockSide(DockSide.Right); };
            menu.Items.Add(_dockRightMenuItem);

            _dockBothMenuItem = new Forms.ToolStripMenuItem("轮盘位置：左右双侧");
            _dockBothMenuItem.Click += delegate { SwitchDockSide(DockSide.Both); };
            menu.Items.Add(_dockBothMenuItem);

            menu.Items.Add(new Forms.ToolStripSeparator());

            _autoStartMenuItem = new Forms.ToolStripMenuItem("开机自动启动");
            _autoStartMenuItem.Checked = ConfigStore.IsAutoStartEnabled();
            _autoStartMenuItem.Click += delegate
            {
                bool target = !_autoStartMenuItem.Checked;
                if (ConfigStore.SetAutoStart(target))
                {
                    _autoStartMenuItem.Checked = target;
                }
            };
            menu.Items.Add(_autoStartMenuItem);

            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem openConfigItem = new Forms.ToolStripMenuItem("打开配置目录");
            openConfigItem.Click += delegate
            {
                try
                {
                    if (!System.IO.Directory.Exists(_configStore.ConfigDirectory))
                    {
                        System.IO.Directory.CreateDirectory(_configStore.ConfigDirectory);
                    }
                    Process.Start("explorer.exe", _configStore.ConfigDirectory);
                }
                catch { }
            };
            menu.Items.Add(openConfigItem);

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("退出（恢复桌面图标）");
            exitItem.Click += delegate
            {
                _isExiting = true;
                RestoreDesktopOnExit();
                app.Shutdown();
            };
            menu.Items.Add(exitItem);

            menu.Opening += delegate
            {
                UpdateTrayState();
            };

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate { OpenSettingsWindow(); };

            UpdateTrayState();
        }

        private static void ToggleDesktopIcons()
        {
            bool currentlyVisible = NativeMethods.AreDesktopIconsVisible();
            NativeMethods.SetDesktopIconsVisible(!currentlyVisible);
            UpdateTrayState();
            if (_sidebarWindow != null)
            {
                _sidebarWindow.UpdateDesktopToggleVisual();
            }
        }

        private static void SwitchDockSide(DockSide side)
        {
            _configStore.SetDockSide(side);
            if (_sidebarWindow != null)
            {
                _sidebarWindow.SetDockMode(side);
            }
            UpdateTrayState();
        }

        private static void UpdateTrayState()
        {
            if (_toggleDesktopMenuItem != null)
            {
                bool visible = NativeMethods.AreDesktopIconsVisible();
                _toggleDesktopMenuItem.Checked = visible;
            }
            if (_dockLeftMenuItem != null && _dockRightMenuItem != null && _dockBothMenuItem != null && _configStore != null)
            {
                DockSide side = _configStore.GetDockSide();
                _dockLeftMenuItem.Checked = (side == DockSide.Left);
                _dockRightMenuItem.Checked = (side == DockSide.Right);
                _dockBothMenuItem.Checked = (side == DockSide.Both);
            }
            if (_autoStartMenuItem != null)
            {
                _autoStartMenuItem.Checked = ConfigStore.IsAutoStartEnabled();
            }
        }

        private static void RestoreDesktopOnExit()
        {
            NativeMethods.SetDesktopIconsVisible(true);
        }

        private static void Cleanup()
        {
            _isExiting = true;
            RestoreDesktopOnExit();

            if (_sidebarWindow != null)
            {
                _sidebarWindow.StopTimer();
            }
            if (_desktopManager != null)
            {
                _desktopManager.Dispose();
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_gracefulExitWait != null)
            {
                try { _gracefulExitWait.Unregister(null); } catch { }
                _gracefulExitWait = null;
            }
            if (_gracefulExitEvent != null)
            {
                try { _gracefulExitEvent.Dispose(); } catch { }
                _gracefulExitEvent = null;
            }
            if (_singleInstanceMutex != null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }
        }

        private static Icon CreateTrayIconBitmap()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 14, 15, 18)))
                {
                    g.FillRectangle(bg, 2, 2, 28, 28);
                }
                using (Pen border = new Pen(Color.FromArgb(95, 255, 255, 255), 1.2f))
                {
                    g.DrawRectangle(border, 2, 2, 27, 27);
                }
                using (SolidBrush accent = new SolidBrush(Color.FromArgb(245, 245, 245, 247)))
                {
                    g.FillRectangle(accent, 5, 6, 4, 20);
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(175, 212, 212, 216)))
                {
                    g.FillRectangle(dot, 13, 7, 5, 5);
                    g.FillRectangle(dot, 21, 7, 5, 5);
                    g.FillRectangle(dot, 13, 15, 5, 5);
                    g.FillRectangle(dot, 21, 15, 5, 5);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tmp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }
    }
}
