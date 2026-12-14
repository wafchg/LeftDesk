using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LeftDesk
{
    internal static class NativeMethods
    {
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const uint WM_COMMAND = 0x0111;
        public const int TOGGLE_DESKTOP_ICONS_CMD = 0x7402;

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int VK_LBUTTON = 0x01;

        public const uint SHGFI_ICON = 0x000000100;
        public const uint SHGFI_LARGEICON = 0x000000000;
        public const uint SHGFI_SYSICONINDEX = 0x000004000;
        public const int SHIL_EXTRALARGE = 0x2;
        public const int ILD_TRANSPARENT = 0x00000001;

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        public const uint FO_DELETE = 0x0003;
        public const ushort FOF_ALLOWUNDO = 0x0040;

        private static readonly Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpszProgressTitle;
        }

        [ComImport]
        [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            int SetOverlayImage(int iImage, int iOverlay);
            int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            int Draw(IntPtr pimldp);
            int Remove(int i);
            int GetIcon(int i, int flags, ref IntPtr picon);
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", EntryPoint = "#727")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        public static void SetToolWindowStyle(Window window, bool noActivate)
        {
            WindowInteropHelper helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.Handle;
            if (hwnd == IntPtr.Zero) return;

            int extra = WS_EX_TOOLWINDOW | (noActivate ? WS_EX_NOACTIVATE : 0);
            if (IntPtr.Size == 8)
            {
                long style = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(style | (uint)extra));
            }
            else
            {
                int style = GetWindowLong32(hwnd, GWL_EXSTYLE);
                SetWindowLong32(hwnd, GWL_EXSTYLE, style | extra);
            }
        }

        public static void TryEnableRoundedCorners(Window window)
        {
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(window);
                IntPtr hwnd = helper.Handle;
                if (hwnd == IntPtr.Zero) return;
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch
            {
                // Ignore on Windows 10 where attribute 33 is unsupported
            }
        }

        /// <summary>
        /// Locates SHELLDLL_DefView and SysListView32 (desktop icon layer only; never touches taskbar).
        /// </summary>
        private static void FindDesktopHandles(out IntPtr defView, out IntPtr listView)
        {
            defView = IntPtr.Zero;
            listView = IntPtr.Zero;

            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            }

            if (defView == IntPtr.Zero)
            {
                IntPtr foundDefView = IntPtr.Zero;
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    IntPtr child = FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (child != IntPtr.Zero)
                    {
                        foundDefView = child;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                defView = foundDefView;
            }

            if (defView != IntPtr.Zero)
            {
                listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", "FolderView");
                if (listView == IntPtr.Zero)
                {
                    listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                }
            }
        }

        public static bool AreDesktopIconsVisible()
        {
            IntPtr defView;
            IntPtr listView;
            FindDesktopHandles(out defView, out listView);
            if (listView == IntPtr.Zero) return true;
            return IsWindowVisible(listView);
        }

        public static bool SetDesktopIconsVisible(bool visible)
        {
            IntPtr defView;
            IntPtr listView;
            FindDesktopHandles(out defView, out listView);
            if (defView == IntPtr.Zero || listView == IntPtr.Zero) return false;

            bool current = IsWindowVisible(listView);
            if (current == visible) return true;

            SendMessage(defView, WM_COMMAND, new IntPtr(TOGGLE_DESKTOP_ICONS_CMD), IntPtr.Zero);

            if (IsWindowVisible(listView) != visible)
            {
                ShowWindow(listView, visible ? SW_SHOW : SW_HIDE);
            }
            return IsWindowVisible(listView) == visible;
        }

        /// <summary>
        /// Extracts crisp 48x48 (SHIL_EXTRALARGE) native shell icon with fallback to 32x32.
        /// Returned BitmapSource is frozen for safe cross-thread usage.
        /// </summary>
        public static ImageSource GetFileIcon(string path)
        {
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                SHFILEINFO shinfo = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(
                    path,
                    0,
                    ref shinfo,
                    (uint)Marshal.SizeOf(shinfo),
                    SHGFI_SYSICONINDEX);

                if (res != IntPtr.Zero)
                {
                    Guid iid = IID_IImageList;
                    IImageList imgList;
                    if (SHGetImageList(SHIL_EXTRALARGE, ref iid, out imgList) == 0 && imgList != null)
                    {
                        try
                        {
                            imgList.GetIcon(shinfo.iIcon, ILD_TRANSPARENT, ref hIcon);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(imgList);
                        }
                    }
                }
            }
            catch
            {
                hIcon = IntPtr.Zero;
            }

            if (hIcon == IntPtr.Zero)
            {
                SHFILEINFO fallback = new SHFILEINFO();
                IntPtr result = SHGetFileInfo(
                    path,
                    0,
                    ref fallback,
                    (uint)Marshal.SizeOf(fallback),
                    SHGFI_ICON | SHGFI_LARGEICON);
                if (result != IntPtr.Zero)
                {
                    hIcon = fallback.hIcon;
                }
            }

            if (hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                    hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch
            {
                return null;
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        public static bool MoveToRecycleBin(string path)
        {
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
            op.wFunc = FO_DELETE;
            op.pFrom = path + "\0\0";
            op.fFlags = FOF_ALLOWUNDO;
            int res = SHFileOperation(ref op);
            return res == 0 && !op.fAnyOperationsAborted;
        }

        public static bool IsLeftMouseButtonDown()
        {
            return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        }
    }
}
