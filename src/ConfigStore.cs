using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Media;
using Microsoft.Win32;

namespace LeftDesk
{
    internal enum SortMode
    {
        Name = 0,
        Modified = 1,
        Extension = 2,
        Custom = 3
    }

    internal enum DockSide
    {
        Left = 0,
        Right = 1,
        Both = 2
    }

    internal sealed class CategoryDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ColorHex { get; set; }
        public string IconKey { get; set; }
        public string Extensions { get; set; }
        public string Keywords { get; set; }
        public bool IncludeFolders { get; set; }
        public bool IsFallback { get; set; }

        public CategoryDefinition Clone()
        {
            return new CategoryDefinition
            {
                Id = Id,
                Name = Name,
                ColorHex = ColorHex,
                IconKey = IconKey,
                Extensions = Extensions,
                Keywords = Keywords,
                IncludeFolders = IncludeFolders,
                IsFallback = IsFallback
            };
        }

        public Color GetColor()
        {
            try
            {
                object obj = ColorConverter.ConvertFromString(ColorHex);
                if (obj is Color) return (Color)obj;
            }
            catch { }
            return Color.FromRgb(0x38, 0xBD, 0xF8);
        }
    }

    internal static class IconLibrary
    {
        public static readonly string[] Keys = new string[]
        {
            "grid", "gamepad", "sparkle", "wrench", "archive", "doc",
            "image", "folder", "star", "code", "music", "heart"
        };

        public static readonly string[] Palette = new string[]
        {
            "#F5F5F7", "#D4D4D8", "#A1A1AA", "#E4E4E7",
            "#CBD5E1", "#94A3B8", "#E7E0D2", "#B8C0CC",
            "#71717A", "#FFFFFF"
        };

        public static string GetPathData(string key)
        {
            if (string.IsNullOrEmpty(key)) return GetPathData("grid");
            switch (key.ToLowerInvariant())
            {
                case "grid":
                    return "M3,3 H9 V9 H3 Z M13,3 H19 V9 H13 Z M3,13 H9 V19 H3 Z M13,13 H19 V19 H13 Z";
                case "gamepad":
                    return "M6,9 H18 A4,4 0 0 1 21,14 L20,17 A2,2 0 0 1 17,18 L15,16 H9 L7,18 A2,2 0 0 1 4,17 L3,14 A4,4 0 0 1 6,9 Z M8,12 V14 M7,13 H9 M15.5,12.5 H15.6 M17.5,13.5 H17.6";
                case "sparkle":
                    return "M12,3 L14,9 L20,11 L14,13 L12,19 L10,13 L4,11 L10,9 Z M18.5,4 L19.2,6 L21,6.7 L19.2,7.4 L18.5,9.4 L17.8,7.4 L16,6.7 L17.8,6 Z";
                case "wrench":
                    return "M14.7,6.3 A4,4 0 0 0 9.5,11.5 L4.5,16.5 A1.5,1.5 0 0 0 6.6,18.6 L11.6,13.6 A4,4 0 0 0 16.8,8.4 L14.5,10.7 L12.4,8.6 Z";
                case "archive":
                    return "M4,4 H20 V8 H4 Z M5,8 H19 V20 H5 Z M10,11 H14 V13 H10 Z";
                case "doc":
                    return "M5,3 H14 L19,8 V21 H5 Z M14,3 V8 H19 M8,12 H16 M8,16 H14";
                case "image":
                    return "M3,5 H21 V19 H3 Z M8,10 A1.5,1.5 0 1 1 8,9.99 Z M4,17 L9,12 L13,16 L16,13 L20,17";
                case "folder":
                    return "M3,6 H9 L11,8 H21 V19 H3 Z";
                case "star":
                    return "M12,3 L14.8,8.6 L21,9.5 L16.5,13.9 L17.6,20 L12,17.1 L6.4,20 L7.5,13.9 L3,9.5 L9.2,8.6 Z";
                case "code":
                    return "M8,8 L3,12 L8,16 M16,8 L21,12 L16,16 M13,5 L11,19";
                case "music":
                    return "M9,18 A2.5,2.5 0 1 1 9,17.99 Z M18,16 A2.5,2.5 0 1 1 18,15.99 Z M11.5,18 V6 L20.5,4 V16";
                case "heart":
                    return "M12,20 C12,20 4,14.5 4,9 A4.5,4.5 0 0 1 12,6.2 A4.5,4.5 0 0 1 20,9 C20,14.5 12,20 12,20 Z";
                default:
                    return "M3,3 H9 V9 H3 Z M13,3 H19 V9 H13 Z M3,13 H9 V19 H3 Z M13,13 H19 V19 H13 Z";
            }
        }
    }

    internal sealed class ConfigStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegName = "LeftDesk";

        private readonly string _configDir;
        private readonly string _configPath;
        private readonly Dictionary<string, SortMode> _sortModes;
        private readonly Dictionary<string, List<string>> _customOrders;
        private readonly Dictionary<string, string> _categoryOverrides;
        private readonly object _syncLock = new object();

        private List<CategoryDefinition> _categories;
        private DockSide _dockSide;

        public ConfigStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LeftDesk"))
        {
        }

        internal ConfigStore(string configDir)
        {
            _configDir = configDir;
            _configPath = Path.Combine(_configDir, "config.txt");
            _dockSide = DockSide.Left;

            _categories = CreateDefaultCategories();
            _sortModes = new Dictionary<string, SortMode>(StringComparer.OrdinalIgnoreCase);
            _customOrders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            _categoryOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            Load();
        }

        public static List<CategoryDefinition> CreateDefaultCategories()
        {
            return new List<CategoryDefinition>
            {
                new CategoryDefinition
                {
                    Id = "app",
                    Name = "应用",
                    ColorHex = "#F5F5F7",
                    IconKey = "grid",
                    Extensions = ".lnk,.url,.exe,.appref-ms",
                    Keywords = "",
                    IncludeFolders = false,
                    IsFallback = false
                },
                new CategoryDefinition
                {
                    Id = "game",
                    Name = "游戏",
                    ColorHex = "#F5F5F7",
                    IconKey = "gamepad",
                    Extensions = "",
                    Keywords = "steam,wegame,epic,battle.net,riot,ubisoft,origin,gog,xbox,minecraft,genshin,原神,崩坏,星穹铁道,绝区零,鸣潮,英雄联盟,league of legends,valorant,无畏契约,cs2,csgo,pubg,apex,dota,wukong,黑神话,游戏,game,uu加速,雷神加速,小黑盒,mumu,雷电模拟器",
                    IncludeFolders = false,
                    IsFallback = false
                },
                new CategoryDefinition
                {
                    Id = "ai",
                    Name = "AI",
                    ColorHex = "#F5F5F7",
                    IconKey = "sparkle",
                    Extensions = "",
                    Keywords = "chatgpt,claude,gemini,deepseek,kimi,doubao,豆包,yuanbao,元宝,qwen,通义,千问,copilot,cursor,antigravity,ollama,lm studio,comfyui,stable diffusion,midjourney,perplexity,trae,windsurf,workbuddy,manus,openclaw,dify,coze,扣子,cherry studio,chatbox,openai",
                    IncludeFolders = false,
                    IsFallback = false
                },
                new CategoryDefinition
                {
                    Id = "tool",
                    Name = "工具",
                    ColorHex = "#F5F5F7",
                    IconKey = "wrench",
                    Extensions = ".bat,.cmd,.ps1,.reg,.msc",
                    Keywords = "tool,工具,7-zip,winrar,bandizip,everything,snipaste,pixpin,obs,potplayer,vlc,notepad,vs code,visual studio,git,docker,postman,terminal,powershell,powertoys,listary,utools,ditto,geek,ccleaner,cpu-z,gpu-z,hwinfo,aida64,crystaldisk,watt toolkit,clash,v2ray,fiddler,wireshark,xshell,finalshell,tabby,mobaxterm,navicat,dbeaver,easyeda,立创,嘉立创,keil,cubemx,matlab,python,conda,idm,motrix,qbittorrent,fdm,迅雷,网盘,向日葵,todesk,anydesk,rustdesk,teamviewer,scrcpy,rufus,ventoy,diskgenius,剪映,capcut,photoshop,premiere,blender,ffmpeg,格式工厂,leftdesk",
                    IncludeFolders = false,
                    IsFallback = false
                },
                new CategoryDefinition
                {
                    Id = "archive",
                    Name = "压缩包",
                    ColorHex = "#F5F5F7",
                    IconKey = "archive",
                    Extensions = ".zip,.rar,.7z,.tar,.gz,.bz2,.xz,.tgz,.iso,.cab",
                    Keywords = "",
                    IncludeFolders = false,
                    IsFallback = false
                },
                new CategoryDefinition
                {
                    Id = "document",
                    Name = "文件文档",
                    ColorHex = "#F5F5F7",
                    IconKey = "doc",
                    Extensions = ".doc,.docx,.pdf,.xls,.xlsx,.ppt,.pptx,.txt,.md,.csv,.rtf,.wps,.et,.dps",
                    Keywords = "",
                    IncludeFolders = true,
                    IsFallback = true
                },
                new CategoryDefinition
                {
                    Id = "image",
                    Name = "图片",
                    ColorHex = "#F5F5F7",
                    IconKey = "image",
                    Extensions = ".png,.jpg,.jpeg,.gif,.bmp,.webp,.svg,.ico,.tif,.tiff,.heic,.psd",
                    Keywords = "",
                    IncludeFolders = false,
                    IsFallback = false
                }
            };
        }

        public string ConfigDirectory
        {
            get { return _configDir; }
        }

        public List<CategoryDefinition> GetCategories()
        {
            lock (_syncLock)
            {
                List<CategoryDefinition> copy = new List<CategoryDefinition>(_categories.Count);
                for (int i = 0; i < _categories.Count; i++)
                {
                    copy.Add(_categories[i].Clone());
                }
                return copy;
            }
        }

        public CategoryDefinition GetCategoryById(string id)
        {
            lock (_syncLock)
            {
                for (int i = 0; i < _categories.Count; i++)
                {
                    if (string.Equals(_categories[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        return _categories[i].Clone();
                    }
                }
                return _categories.Count > 0 ? _categories[0].Clone() : null;
            }
        }

        public void SetCategories(List<CategoryDefinition> newCategories)
        {
            if (newCategories == null || newCategories.Count == 0) return;
            lock (_syncLock)
            {
                List<CategoryDefinition> cleaned = new List<CategoryDefinition>();
                HashSet<string> usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < newCategories.Count; i++)
                {
                    CategoryDefinition c = newCategories[i].Clone();
                    if (string.IsNullOrWhiteSpace(c.Id))
                    {
                        c.Id = "cat_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    }
                    while (!usedIds.Add(c.Id))
                    {
                        c.Id = c.Id + "_" + i;
                    }
                    if (string.IsNullOrWhiteSpace(c.Name)) c.Name = "未命名";
                    if (string.IsNullOrWhiteSpace(c.ColorHex)) c.ColorHex = "#38BDF8";
                    if (string.IsNullOrWhiteSpace(c.IconKey)) c.IconKey = "grid";
                    cleaned.Add(c);
                }
                EnsureSingleFallback(cleaned);
                _categories = cleaned;
            }
            Save();
        }

        private static void EnsureSingleFallback(List<CategoryDefinition> list)
        {
            if (list == null || list.Count == 0) return;

            int fallbackIdx = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsFallback)
                {
                    if (fallbackIdx < 0) fallbackIdx = i;
                    else list[i].IsFallback = false;
                }
            }

            if (fallbackIdx < 0)
            {
                // Prefer "document" if present, otherwise last category
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i].Id, "document", StringComparison.OrdinalIgnoreCase))
                    {
                        fallbackIdx = i;
                        break;
                    }
                }
                if (fallbackIdx < 0) fallbackIdx = list.Count - 1;
                list[fallbackIdx].IsFallback = true;
            }
        }

        public DockSide GetDockSide()
        {
            lock (_syncLock)
            {
                return _dockSide;
            }
        }

        public void SetDockSide(DockSide side)
        {
            lock (_syncLock)
            {
                _dockSide = side;
            }
            Save();
        }

        public SortMode GetSortMode(string categoryId)
        {
            if (string.IsNullOrEmpty(categoryId)) return SortMode.Name;
            lock (_syncLock)
            {
                SortMode mode;
                if (_sortModes.TryGetValue(categoryId, out mode))
                {
                    return mode;
                }
                return SortMode.Name;
            }
        }

        public void SetSortMode(string categoryId, SortMode mode)
        {
            if (string.IsNullOrEmpty(categoryId)) return;
            lock (_syncLock)
            {
                _sortModes[categoryId] = mode;
            }
            Save();
        }

        public List<string> GetCustomOrder(string categoryId)
        {
            if (string.IsNullOrEmpty(categoryId)) return new List<string>();
            lock (_syncLock)
            {
                List<string> list;
                if (_customOrders.TryGetValue(categoryId, out list))
                {
                    return new List<string>(list);
                }
                return new List<string>();
            }
        }

        public void SetCustomOrder(string categoryId, List<string> orderedPaths)
        {
            if (string.IsNullOrEmpty(categoryId)) return;
            lock (_syncLock)
            {
                List<string> pruned = new List<string>();
                if (orderedPaths != null)
                {
                    for (int i = 0; i < orderedPaths.Count; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(orderedPaths[i]))
                        {
                            pruned.Add(orderedPaths[i]);
                        }
                    }
                }
                _customOrders[categoryId] = pruned;
                _sortModes[categoryId] = SortMode.Custom;
            }
            Save();
        }

        public bool TryGetCategoryOverride(string fullPath, out string categoryId)
        {
            lock (_syncLock)
            {
                return _categoryOverrides.TryGetValue(fullPath, out categoryId);
            }
        }

        public void SetCategoryOverride(string fullPath, string categoryId)
        {
            if (string.IsNullOrEmpty(fullPath) || string.IsNullOrEmpty(categoryId)) return;
            lock (_syncLock)
            {
                _categoryOverrides[fullPath] = categoryId;
            }
            Save();
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppRegName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        key.SetValue(AppRegName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(AppRegName) != null)
                        {
                            key.DeleteValue(AppRegName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string EscapeField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("|", " ").Replace("\r", "").Replace("\n", "");
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_configPath)) return;
                string[] lines = File.ReadAllLines(_configPath, Encoding.UTF8);
                List<CategoryDefinition> loadedCats = new List<CategoryDefinition>();

                lock (_syncLock)
                {
                    foreach (string raw in lines)
                    {
                        if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#")) continue;
                        int eq = raw.IndexOf('=');
                        if (eq <= 0) continue;

                        string key = raw.Substring(0, eq).Trim();
                        string val = raw.Substring(eq + 1);

                        if (string.Equals(key, "DockSide", StringComparison.OrdinalIgnoreCase))
                        {
                            DockSide side;
                            if (Enum.TryParse(val.Trim(), true, out side))
                            {
                                _dockSide = side;
                            }
                        }
                        else if (string.Equals(key, "CategoryDef", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] parts = val.Split('|');
                            if (parts.Length >= 8 && !string.IsNullOrWhiteSpace(parts[0]))
                            {
                                loadedCats.Add(new CategoryDefinition
                                {
                                    Id = parts[0].Trim(),
                                    Name = parts[1].Trim(),
                                    ColorHex = parts[2].Trim(),
                                    IconKey = parts[3].Trim(),
                                    Extensions = parts[4].Trim(),
                                    Keywords = parts[5].Trim(),
                                    IncludeFolders = string.Equals(parts[6].Trim(), "1", StringComparison.Ordinal),
                                    IsFallback = string.Equals(parts[7].Trim(), "1", StringComparison.Ordinal)
                                });
                            }
                        }
                        else if (key.StartsWith("Sort."))
                        {
                            string catId = key.Substring(5).Trim().ToLowerInvariant();
                            SortMode mode;
                            if (!string.IsNullOrEmpty(catId) && Enum.TryParse(val.Trim(), true, out mode))
                            {
                                _sortModes[catId] = mode;
                            }
                        }
                        else if (key.StartsWith("Order."))
                        {
                            string catId = key.Substring(6).Trim().ToLowerInvariant();
                            string path = val.Trim();
                            if (!string.IsNullOrEmpty(catId) && !string.IsNullOrEmpty(path))
                            {
                                List<string> list;
                                if (!_customOrders.TryGetValue(catId, out list))
                                {
                                    list = new List<string>();
                                    _customOrders[catId] = list;
                                }
                                list.Add(path);
                            }
                        }
                        else if (key.StartsWith("Cat."))
                        {
                            string catId = key.Substring(4).Trim().ToLowerInvariant();
                            string path = val.Trim();
                            if (!string.IsNullOrEmpty(catId) && !string.IsNullOrEmpty(path))
                            {
                                _categoryOverrides[path] = catId;
                            }
                        }
                    }

                    if (loadedCats.Count > 0)
                    {
                        EnsureSingleFallback(loadedCats);
                        _categories = loadedCats;
                    }
                }
            }
            catch
            {
                // Ignore corrupted config; defaults remain active
            }
        }

        private void Save()
        {
            try
            {
                if (!Directory.Exists(_configDir))
                {
                    Directory.CreateDirectory(_configDir);
                }

                StringBuilder sb = new StringBuilder();
                lock (_syncLock)
                {
                    sb.AppendLine("# LeftDesk Configuration");
                    sb.AppendLine(string.Format("DockSide={0}", _dockSide));

                    for (int i = 0; i < _categories.Count; i++)
                    {
                        CategoryDefinition c = _categories[i];
                        sb.AppendLine(string.Format("CategoryDef={0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
                            EscapeField(c.Id),
                            EscapeField(c.Name),
                            EscapeField(c.ColorHex),
                            EscapeField(c.IconKey),
                            EscapeField(c.Extensions),
                            EscapeField(c.Keywords),
                            c.IncludeFolders ? "1" : "0",
                            c.IsFallback ? "1" : "0"));
                    }

                    foreach (KeyValuePair<string, SortMode> kv in _sortModes)
                    {
                        sb.AppendLine(string.Format("Sort.{0}={1}", kv.Key, kv.Value));
                    }
                    foreach (KeyValuePair<string, List<string>> kv in _customOrders)
                    {
                        for (int i = 0; i < kv.Value.Count; i++)
                        {
                            sb.AppendLine(string.Format("Order.{0}={1}", kv.Key, kv.Value[i]));
                        }
                    }
                    foreach (KeyValuePair<string, string> kv in _categoryOverrides)
                    {
                        sb.AppendLine(string.Format("Cat.{0}={1}", kv.Value, kv.Key));
                    }
                }

                string tmpPath = _configPath + ".tmp";
                File.WriteAllText(tmpPath, sb.ToString(), Encoding.UTF8);
                if (File.Exists(_configPath))
                {
                    File.Copy(tmpPath, _configPath, true);
                    File.Delete(tmpPath);
                }
                else
                {
                    File.Move(tmpPath, _configPath);
                }
            }
            catch
            {
                // Ignore write errors
            }
        }
    }
}
