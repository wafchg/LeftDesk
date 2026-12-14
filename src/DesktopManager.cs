using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Media;

namespace LeftDesk
{
    internal sealed class DesktopItem
    {
        public string FullPath { get; set; }
        public string DisplayName { get; set; }
        public string Extension { get; set; }
        public bool IsDirectory { get; set; }
        public DateTime LastWriteTime { get; set; }
        public string CategoryId { get; set; }
        public ImageSource Icon { get; set; }
    }

    internal sealed class DesktopManager : IDisposable
    {
        private static readonly HashSet<string> GenericAppExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".lnk", ".url", ".exe", ".appref-ms"
        };

        private static readonly HashSet<string> IgnoredFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "desktop.ini", "thumbs.db", ".ds_store"
        };

        private sealed class CompiledRule
        {
            public string Id;
            public HashSet<string> Extensions;
            public string[] Keywords;
            public bool IncludeFolders;
            public bool IsFallback;
        }

        private sealed class IconCacheEntry
        {
            public DateTime Timestamp { get; set; }
            public ImageSource Icon { get; set; }
        }

        private readonly ConfigStore _configStore;
        private readonly List<string> _desktopDirs;
        private readonly List<FileSystemWatcher> _watchers;
        private readonly Dictionary<string, IconCacheEntry> _iconCache;
        private readonly object _syncLock = new object();
        private readonly Timer _debounceTimer;

        private Dictionary<string, List<DesktopItem>> _cachedByCategory;
        private int _refreshVersion;
        private bool _disposed;

        public event EventHandler DesktopChanged;

        public DesktopManager(ConfigStore configStore)
            : this(configStore, GetDefaultDesktopDirs())
        {
        }

        internal DesktopManager(ConfigStore configStore, string[] targetDirs)
        {
            _configStore = configStore;
            _desktopDirs = new List<string>();
            _watchers = new List<FileSystemWatcher>();
            _iconCache = new Dictionary<string, IconCacheEntry>(StringComparer.OrdinalIgnoreCase);
            _cachedByCategory = new Dictionary<string, List<DesktopItem>>(StringComparer.OrdinalIgnoreCase);
            _debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);

            if (targetDirs != null)
            {
                HashSet<string> unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < targetDirs.Length; i++)
                {
                    if (!string.IsNullOrEmpty(targetDirs[i]) && unique.Add(targetDirs[i]))
                    {
                        AddDesktopDir(targetDirs[i]);
                    }
                }
            }

            TriggerBackgroundRefresh();
        }

        private static string[] GetDefaultDesktopDirs()
        {
            return new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
        }

        private void AddDesktopDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            _desktopDirs.Add(dir);

            try
            {
                FileSystemWatcher watcher = new FileSystemWatcher(dir);
                watcher.IncludeSubdirectories = false;
                watcher.InternalBufferSize = 32768;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                watcher.Created += OnWatcherEvent;
                watcher.Deleted += OnWatcherEvent;
                watcher.Renamed += OnWatcherRenamed;
                watcher.Changed += OnWatcherEvent;
                watcher.Error += OnWatcherError;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch { }
        }

        private void OnWatcherEvent(object sender, FileSystemEventArgs e)
        {
            ScheduleBackgroundRefresh();
        }

        private void OnWatcherRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleBackgroundRefresh();
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            FileSystemWatcher w = sender as FileSystemWatcher;
            if (w != null && !_disposed)
            {
                try
                {
                    w.EnableRaisingEvents = false;
                    w.EnableRaisingEvents = true;
                }
                catch { }
            }
            ScheduleBackgroundRefresh();
        }

        private void ScheduleBackgroundRefresh()
        {
            if (_disposed) return;
            try
            {
                _debounceTimer.Change(120, Timeout.Infinite);
            }
            catch { }
        }

        private void OnDebounceElapsed(object state)
        {
            TriggerBackgroundRefresh();
        }

        public void TriggerBackgroundRefresh()
        {
            if (_disposed) return;
            int version = Interlocked.Increment(ref _refreshVersion);
            ThreadPool.QueueUserWorkItem(delegate
            {
                RebuildCache(version);
            });
        }

        internal void RebuildCacheSync()
        {
            int version = Interlocked.Increment(ref _refreshVersion);
            RebuildCache(version);
        }

        internal int CachedIconCount
        {
            get
            {
                lock (_syncLock)
                {
                    return _iconCache.Count;
                }
            }
        }

        private static List<CompiledRule> CompileRules(List<CategoryDefinition> defs)
        {
            List<CompiledRule> rules = new List<CompiledRule>(defs.Count);
            for (int i = 0; i < defs.Count; i++)
            {
                CategoryDefinition d = defs[i];
                HashSet<string> exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(d.Extensions))
                {
                    string[] parts = d.Extensions.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int k = 0; k < parts.Length; k++)
                    {
                        string ext = parts[k].Trim();
                        if (ext.Length == 0) continue;
                        if (!ext.StartsWith(".")) ext = "." + ext;
                        exts.Add(ext);
                    }
                }

                List<string> kws = new List<string>();
                if (!string.IsNullOrWhiteSpace(d.Keywords))
                {
                    string[] parts = d.Keywords.Split(new char[] { ',', ';', '，', '；' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int k = 0; k < parts.Length; k++)
                    {
                        string kw = parts[k].Trim().ToLowerInvariant();
                        if (kw.Length > 0) kws.Add(kw);
                    }
                }

                rules.Add(new CompiledRule
                {
                    Id = d.Id,
                    Extensions = exts,
                    Keywords = kws.ToArray(),
                    IncludeFolders = d.IncludeFolders,
                    IsFallback = d.IsFallback
                });
            }
            return rules;
        }

        private static string ResolveFallbackId(List<CompiledRule> rules)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].IsFallback) return rules[i].Id;
            }
            return rules.Count > 0 ? rules[rules.Count - 1].Id : "document";
        }

        private static string ClassifyDirectory(string name, List<CompiledRule> rules, string fallbackId)
        {
            string lower = (name ?? "").ToLowerInvariant();
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].IncludeFolders) return rules[i].Id;
            }
            for (int i = 0; i < rules.Count; i++)
            {
                string[] kws = rules[i].Keywords;
                for (int k = 0; k < kws.Length; k++)
                {
                    if (lower.IndexOf(kws[k], StringComparison.Ordinal) >= 0) return rules[i].Id;
                }
            }
            return fallbackId;
        }

        private static string ClassifyFile(string displayName, string extension, List<CompiledRule> rules, string fallbackId)
        {
            string ext = extension ?? "";
            string lowerName = (displayName ?? "").ToLowerInvariant();

            // Pass 1: Specific non-shortcut extensions (.zip, .png, .pdf, .bat, custom user extensions)
            if (!string.IsNullOrEmpty(ext) && !GenericAppExtensions.Contains(ext))
            {
                for (int i = 0; i < rules.Count; i++)
                {
                    if (rules[i].Extensions.Contains(ext))
                    {
                        return rules[i].Id;
                    }
                }
            }

            // Pass 2: Filename keywords (matches Game / AI / Tool / custom user keywords)
            for (int i = 0; i < rules.Count; i++)
            {
                string[] kws = rules[i].Keywords;
                for (int k = 0; k < kws.Length; k++)
                {
                    if (lowerName.IndexOf(kws[k], StringComparison.Ordinal) >= 0)
                    {
                        return rules[i].Id;
                    }
                }
            }

            // Pass 3: Generic app/shortcut extensions (.lnk, .url, .exe, .appref-ms)
            if (!string.IsNullOrEmpty(ext))
            {
                for (int i = 0; i < rules.Count; i++)
                {
                    if (rules[i].Extensions.Contains(ext))
                    {
                        return rules[i].Id;
                    }
                }
            }

            // Pass 4: Fallback category so no desktop file is ever lost
            return fallbackId;
        }

        private void RebuildCache(int version)
        {
            if (_disposed) return;

            List<CategoryDefinition> defs = _configStore != null
                ? _configStore.GetCategories()
                : ConfigStore.CreateDefaultCategories();
            List<CompiledRule> rules = CompileRules(defs);
            string fallbackId = ResolveFallbackId(rules);

            Dictionary<string, List<DesktopItem>> nextMap = new Dictionary<string, List<DesktopItem>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> validIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rules.Count; i++)
            {
                nextMap[rules[i].Id] = new List<DesktopItem>();
                validIds.Add(rules[i].Id);
            }

            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int d = 0; d < _desktopDirs.Count; d++)
            {
                string dir = _desktopDirs[d];
                if (!Directory.Exists(dir)) continue;

                // Directories on Desktop
                try
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        if (version != Volatile.Read(ref _refreshVersion)) return;

                        string fullPath = subDirs[i];
                        if (!seenPaths.Add(fullPath)) continue;

                        DirectoryInfo di = new DirectoryInfo(fullPath);
                        if ((di.Attributes & FileAttributes.Hidden) != 0 ||
                            (di.Attributes & FileAttributes.System) != 0)
                        {
                            continue;
                        }

                        string catId = null;
                        string overrideId;
                        if (_configStore != null &&
                            _configStore.TryGetCategoryOverride(fullPath, out overrideId) &&
                            validIds.Contains(overrideId))
                        {
                            catId = overrideId;
                        }
                        else
                        {
                            catId = ClassifyDirectory(di.Name, rules, fallbackId);
                        }

                        List<DesktopItem> bucket;
                        if (nextMap.TryGetValue(catId, out bucket))
                        {
                            bucket.Add(new DesktopItem
                            {
                                FullPath = fullPath,
                                DisplayName = di.Name,
                                Extension = "",
                                IsDirectory = true,
                                LastWriteTime = di.LastWriteTime,
                                CategoryId = catId,
                                Icon = GetCachedIcon(fullPath, di.LastWriteTime)
                            });
                        }
                    }
                }
                catch { }

                // Files on Desktop
                try
                {
                    string[] files = Directory.GetFiles(dir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (version != Volatile.Read(ref _refreshVersion)) return;

                        string fullPath = files[i];
                        if (!seenPaths.Add(fullPath)) continue;

                        FileInfo fi = new FileInfo(fullPath);
                        if (IgnoredFileNames.Contains(fi.Name)) continue;
                        if ((fi.Attributes & FileAttributes.Hidden) != 0 ||
                            (fi.Attributes & FileAttributes.System) != 0)
                        {
                            continue;
                        }

                        string displayName = fi.Name;
                        if (string.Equals(fi.Extension, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(fi.Extension, ".url", StringComparison.OrdinalIgnoreCase))
                        {
                            displayName = Path.GetFileNameWithoutExtension(fi.Name);
                        }

                        string catId = null;
                        string overrideId;
                        if (_configStore != null &&
                            _configStore.TryGetCategoryOverride(fullPath, out overrideId) &&
                            validIds.Contains(overrideId))
                        {
                            catId = overrideId;
                        }
                        else
                        {
                            catId = ClassifyFile(displayName, fi.Extension, rules, fallbackId);
                        }

                        List<DesktopItem> bucket;
                        if (nextMap.TryGetValue(catId, out bucket))
                        {
                            bucket.Add(new DesktopItem
                            {
                                FullPath = fullPath,
                                DisplayName = displayName,
                                Extension = fi.Extension ?? "",
                                IsDirectory = false,
                                LastWriteTime = fi.LastWriteTime,
                                CategoryId = catId,
                                Icon = GetCachedIcon(fullPath, fi.LastWriteTime)
                            });
                        }
                    }
                }
                catch { }
            }

            if (version != Volatile.Read(ref _refreshVersion)) return;

            lock (_syncLock)
            {
                _cachedByCategory = nextMap;

                if (_iconCache.Count > seenPaths.Count)
                {
                    List<string> toRemove = new List<string>();
                    foreach (string key in _iconCache.Keys)
                    {
                        if (!seenPaths.Contains(key))
                        {
                            toRemove.Add(key);
                        }
                    }
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        _iconCache.Remove(toRemove[i]);
                    }
                }
            }

            EventHandler handler = DesktopChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public List<DesktopItem> GetItems(string categoryId, SortMode sortMode, List<string> customOrder)
        {
            List<DesktopItem> items;
            lock (_syncLock)
            {
                List<DesktopItem> cached;
                if (!string.IsNullOrEmpty(categoryId) && _cachedByCategory.TryGetValue(categoryId, out cached))
                {
                    items = new List<DesktopItem>(cached);
                }
                else
                {
                    items = new List<DesktopItem>();
                }
            }

            ApplySort(items, sortMode, customOrder);
            return items;
        }

        private ImageSource GetCachedIcon(string path, DateTime timestamp)
        {
            lock (_syncLock)
            {
                IconCacheEntry entry;
                if (_iconCache.TryGetValue(path, out entry) && entry.Timestamp == timestamp && entry.Icon != null)
                {
                    return entry.Icon;
                }
            }

            ImageSource icon = NativeMethods.GetFileIcon(path);
            if (icon != null)
            {
                lock (_syncLock)
                {
                    _iconCache[path] = new IconCacheEntry { Timestamp = timestamp, Icon = icon };
                }
            }
            return icon;
        }

        private static void ApplySort(List<DesktopItem> items, SortMode sortMode, List<string> customOrder)
        {
            if (sortMode == SortMode.Name)
            {
                items.Sort(delegate(DesktopItem a, DesktopItem b)
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            else if (sortMode == SortMode.Modified)
            {
                items.Sort(delegate(DesktopItem a, DesktopItem b)
                {
                    int cmp = DateTime.Compare(b.LastWriteTime, a.LastWriteTime);
                    if (cmp != 0) return cmp;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            else if (sortMode == SortMode.Extension)
            {
                items.Sort(delegate(DesktopItem a, DesktopItem b)
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    int cmp = string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase);
                    if (cmp != 0) return cmp;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            else if (sortMode == SortMode.Custom)
            {
                Dictionary<string, int> rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (customOrder != null)
                {
                    for (int i = 0; i < customOrder.Count; i++)
                    {
                        if (!rank.ContainsKey(customOrder[i]))
                        {
                            rank[customOrder[i]] = i;
                        }
                    }
                }

                items.Sort(delegate(DesktopItem a, DesktopItem b)
                {
                    int ra, rb;
                    bool hasA = rank.TryGetValue(a.FullPath, out ra);
                    bool hasB = rank.TryGetValue(b.FullPath, out rb);
                    if (hasA && hasB) return ra.CompareTo(rb);
                    if (hasA) return -1;
                    if (hasB) return 1;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                });
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _debounceTimer.Dispose(); } catch { }
            for (int i = 0; i < _watchers.Count; i++)
            {
                try
                {
                    _watchers[i].EnableRaisingEvents = false;
                    _watchers[i].Dispose();
                }
                catch { }
            }
            _watchers.Clear();
        }
    }
}
