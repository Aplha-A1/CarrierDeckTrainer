using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace CarrierDeckTrainer
{
    // No process identity, game state, or feature flags belong in this file.
    internal sealed class Preferences
    {
        internal const int FeatureCount = 7;
        internal const int KeyCount = FeatureCount + 2;
        public string[] Keys = { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9" };
        public int[] Rates = { 10, 10, 10, 10, 10 };
        public string Language = "zh-CN";
        internal string Notice;
        internal string MigrationNotice { get; private set; }
        public bool Sound = true, Pin = false, Tray = true;

        internal static string DirectoryName
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (String.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
                    throw new IOException("系统未提供本地应用数据目录。");
                return Path.Combine(root, "CarrierDeckTrainer");
            }
        }

        private static bool ValidRate(int value)
        {
            return value == 2 || value == 5 || value == 10 || value == 20 || value == 50 || value == 100;
        }

        // v0.9.0 and v0.9.1 both place the two group keys last. Preserve all
        // existing chords, reserving free defaults before filling any conflicts.
        private void ReadKeys(string[] keys)
        {
            int oldCount = keys.Length - 2;
            if (oldCount != 4 && oldCount != 5 && oldCount != FeatureCount) return;
            bool legacy = oldCount < FeatureCount;
            if (legacy)
            {
                var expanded = new string[KeyCount];
                Array.Copy(keys, expanded, oldCount);
                Array.Copy(keys, oldCount, expanded, FeatureCount, 2);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string k in keys) used.Add(k.Trim());
                for (int n = oldCount; n < FeatureCount; ++n)
                {
                    string key = "F" + (n + 1);
                    if (used.Add(key)) expanded[n] = key;
                }
                for (int n = oldCount; n < FeatureCount; ++n)
                {
                    if (expanded[n] != null) continue;
                    // F12 is reserved for debugging. Prefer function keys over unmodified letters.
                    for (int v = 5; v <= 24; ++v)
                    {
                        string key = "F" + v;
                        if (v == 12 || !used.Add(key)) continue;
                        expanded[n] = key;
                        break;
                    }
                }
                keys = expanded;
            }
            int[] chords;
            if (HotKeys.Parse(keys, out chords) != null) return;
            Keys = keys;
            MigrationNotice = null;
            if (legacy)
                for (int n = oldCount; n < FeatureCount; ++n)
                    if (keys[n] != "F" + (n + 1))
                        MigrationNotice += " F" + (n + 1) + " → " + keys[n];
        }

        internal static Preferences Decode(string[] lines)
        {
            var p = new Preferences();
            foreach (string line in lines)
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                string field = line.Substring(0, i).Trim();
                string value = line.Substring(i + 1).Trim();
                bool toggle;
                if (field == "Language")
                {
                    p.Language = value == "en-US" ? value : "zh-CN";
                }
                else if (field == "Keys")
                {
                    p.ReadKeys(value.Split(','));
                }
                else if (field == "Rates")
                {
                    string[] rates = value.Split(',');
                    if (rates.Length != 2 && rates.Length != 3 && rates.Length != p.Rates.Length) continue;
                    for (int n = 0; n < rates.Length; n++)
                    {
                        int rate;
                        if (Int32.TryParse(rates[n], NumberStyles.None, CultureInfo.InvariantCulture, out rate)
                            && ValidRate(rate)) p.Rates[n] = rate;
                    }
                }
                else if (Boolean.TryParse(value, out toggle))
                {
                    if (field == "Sound") p.Sound = toggle;
                    if (field == "Pin") p.Pin = toggle;
                    if (field == "Tray") p.Tray = toggle;
                }
            }
            return p;
        }

        internal string[] Encode()
        {
            return new[] {
                "Keys=" + String.Join(",", Keys),
                "Rates=" + String.Join(",", Array.ConvertAll(Rates, n => n.ToString(CultureInfo.InvariantCulture))),
                "Sound=" + Sound, "Pin=" + Pin, "Tray=" + Tray, "Language=" + Language
            };
        }

        public static Preferences Load()
        {
            try
            {
                string file = Path.Combine(DirectoryName, "settings.ini");
                if (!File.Exists(file)) return new Preferences();
                if (new FileInfo(file).Length > 8192) throw new InvalidDataException("配置文件过大。");
                return Decode(File.ReadAllLines(file, Encoding.UTF8));
            }
            catch (Exception e)
            {
                Journal.Write("无法读取设置，使用默认值。" + e.Message);
                return new Preferences { Notice = "Config.Read" };
            }
        }

        public void Save()
        {
            string temp = null;
            try
            {
                string folder = DirectoryName;
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, "settings.ini");
                temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllLines(temp, Encode(), Encoding.UTF8);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
                temp = null;
                Notice = null;
            }
            catch (Exception e) { Notice = "Config.Write"; Journal.Write("设置仅在本次运行中生效，保存失败。" + e.Message); }
            finally { if (temp != null) try { File.Delete(temp); } catch { } }
        }
    }

    internal static class Journal
    {
        private static readonly object Sync = new object();
        private const int MaxBytes = 256 * 1024;
        private static string failure;
        private static Window viewer;
        internal static Action Translate;

        public static void Write(string message)
        {
            lock (Sync)
            {
                try
                {
                    string folder = Preferences.DirectoryName;
                    Directory.CreateDirectory(folder);
                    string file = Path.Combine(folder, "trainer.log");
                    string previous = Path.Combine(folder, "previous.log");
                    message = (message ?? "").Replace('\r', ' ').Replace('\n', ' ');
                    if (message.Length > 2048) message = message.Substring(0, 2048) + "…";
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                                  + "  " + message + Environment.NewLine;
                    if (File.Exists(file) && new FileInfo(file).Length + Encoding.UTF8.GetByteCount(line) > MaxBytes)
                    {
                        if (File.Exists(previous)) File.Replace(file, previous, null);
                        else File.Move(file, previous);
                    }
                    File.AppendAllText(file, line, Encoding.UTF8);
                    failure = null;
                }
                catch (Exception) { failure = "Log.Write"; }
            }
        }

        private static string Read()
        {
            lock (Sync)
            {
                try
                {
                    var data = new StringBuilder();
                    foreach (string name in new[] { "previous.log", "trainer.log" })
                    {
                        string file = Path.Combine(Preferences.DirectoryName, name);
                        if (File.Exists(file) && new FileInfo(file).Length <= MaxBytes + 3)
                            data.Append(File.ReadAllText(file, Encoding.UTF8));
                    }
                    if (failure != null) data.AppendLine(Texts.Get(failure));
                    return data.Length == 0 ? Texts.Get("Log.None") : data.ToString();
                }
                catch (Exception) { return Texts.Get("Log.Read"); }
            }
        }

        // Called on the UI thread. Keep the viewer in-process and refresh on demand.
        public static void Show()
        {
            if (viewer != null)
            {
                if (viewer.WindowState == WindowState.Minimized) viewer.WindowState = WindowState.Normal;
                viewer.Activate();
                return;
            }
            var bg = new SolidColorBrush(Color.FromRgb(12, 26, 45));
            var fg = new SolidColorBrush(Color.FromRgb(216, 232, 249));
            var host = new DockPanel { Margin = new Thickness(18) };
            var body = new TextBox {
                Background = bg, Foreground = fg, IsReadOnly = true, IsUndoEnabled = false,
                Padding = new Thickness(10), BorderBrush = new SolidColorBrush(Color.FromRgb(47, 76, 100)),
                TextWrapping = TextWrapping.Wrap, FontSize = 14, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var refresh = new Button {
                Content = Texts.Get("Log.Refresh"), HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 14, 0, 0)
            };
            DockPanel.SetDock(refresh, Dock.Bottom);
            host.Children.Add(refresh);
            host.Children.Add(body);
            var window = new Window {
                Title = Texts.Get("Log.Title"), Background = bg, Content = host,
                FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 14,
                Width = Math.Min(800, SystemParameters.WorkArea.Width),
                Height = Math.Min(500, SystemParameters.WorkArea.Height),
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            if (Application.Current != null && Application.Current.MainWindow != null &&
                Application.Current.MainWindow.IsVisible) window.Owner = Application.Current.MainWindow;
            RoutedEventHandler reload = delegate { body.Text = Read(); body.ScrollToEnd(); };
            refresh.Click += reload;
            window.Loaded += reload;
            Translate = delegate {
                window.Title = Texts.Get("Log.Title");
                refresh.Content = Texts.Get("Log.Refresh");
                body.Text = Read();
            };
            window.Closed += delegate { viewer = null; Translate = null; };
            window.Show();
            viewer = window;
        }
    }

    internal sealed class HotKeys : IDisposable
    {
        internal enum Scope { None, DisableOnly, All }
        internal static Scope ScopeFor(bool ready, int requested)
        {
            return ready ? Scope.All : requested != 0 ? Scope.DisableOnly : Scope.None;
        }
        internal static bool Allows(Scope scope, int index)
        {
            return index >= 0 && index < Preferences.KeyCount &&
                (scope == Scope.All || (scope == Scope.DisableOnly && index == Preferences.KeyCount - 1));
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        private const int WmHotKey = 0x0312;
        private const uint NoRepeat = 0x4000;
        private readonly IntPtr handle;
        private readonly HwndSource source;
        private readonly Action<int> callback;
        private bool disposed;

        // Each chord encodes modifiers in the low word and the virtual key in the high word.
        // This matches WM_HOTKEY lParam, allowing queued messages from old mappings to be ignored.
        private Dictionary<int, int> registered = new Dictionary<int, int>(); // chord -> OS id
        private int[] layout = new int[0]; // action -> chord

        public HotKeys(Window window, Action<int> callback)
        {
            this.callback = callback;
            handle = new WindowInteropHelper(window).Handle;
            source = HwndSource.FromHwnd(handle);
            source.AddHook(HandleMessage);
        }

        internal static string Parse(string[] keys, out int[] chords)
        {
            chords = new int[Preferences.KeyCount];
            if (keys == null || keys.Length != chords.Length) return "Key.Count";
            for (int i = 0; i < chords.Length; i++)
            {
                string[] parts = (keys[i] ?? "").Trim().ToUpperInvariant().Split('+');
                int mods = 0, vk = 0;
                string problem = Texts.Msg("Key.Invalid",i+1);
                for (int j = 0; j < parts.Length - 1; j++)
                {
                    string part = parts[j].Trim();
                    int flag = part == "ALT" ? 1 : part == "CTRL" ? 2 : part == "SHIFT" ? 4 : 0;
                    if (flag == 0 || (mods & flag) != 0) return problem;
                    mods |= flag;
                }
                string key = parts[parts.Length - 1].Trim();
                if (key.Length == 1 && ((key[0] >= 'A' && key[0] <= 'Z') || (key[0] >= '0' && key[0] <= '9')))
                    vk = key[0];
                else
                {
                    int number;
                    if (key.Length < 2 || key.Length > 3 || key[0] != 'F' || key[1] == '0'
                        || !Int32.TryParse(key.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out number)
                        || number < 1 || number > 24) return problem;
                    vk = 0x6F + number;
                }
                chords[i] = (vk << 16) | mods;
                for (int j = 0; j < i; j++)
                    if (chords[j] == chords[i])
                        return Texts.Msg("Key.Repeat",keys[i]);
            }
            return null;
        }

        public string Set(string[] keys, Scope scope = Scope.All, bool validateAll = false)
        {
            if (disposed) return "Key.Closed";
            int[] proposed;
            string error = Parse(keys, out proposed);
            if (error != null) return error;

            // Reserve only new chords. Existing bindings, including swaps, remain intact on failure.
            var next = new Dictionary<int, int>();
            int id = 0x5300;
            for (int i = 0; i < proposed.Length; i++)
            {
                bool keep = Allows(scope, i);
                if (!keep && !validateAll) continue;
                int chord = proposed[i], existing;
                if (registered.TryGetValue(chord, out existing))
                {
                    if (keep) next.Add(chord, existing);
                    continue;
                }
                while (registered.ContainsValue(id) || next.ContainsValue(id)) id++;
                if (!RegisterHotKey(handle, id, (uint)(chord & 7) | NoRepeat, (uint)(chord >> 16)))
                {
                    int code = Marshal.GetLastWin32Error();
                    foreach (var pair in next)
                        if (!registered.ContainsKey(pair.Key)) UnregisterHotKey(handle, pair.Value);
                    return (code == 1409 ? Texts.Msg("Key.Busy", keys[i]) : Texts.Msg("Key.Fail", keys[i], code))
                         + "\u001e" + (registered.Count == 0 ? "Key.None" : "Key.Retain");
                }
                // During an explicit key edit, check conflicts even for inactive actions.
                // Never keep those temporary reservations between levels.
                if (keep) next.Add(chord, id);
                else UnregisterHotKey(handle, id);
            }
            foreach (var pair in registered)
                if (!next.ContainsKey(pair.Key)) UnregisterHotKey(handle, pair.Value);
            registered = next;
            layout = proposed;
            return null;
        }

        private IntPtr HandleMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmHotKey && !disposed)
            {
                int chord = lParam.ToInt32() & 0x00FF0007;
                int id;
                if (registered.TryGetValue(chord, out id) && id == wParam.ToInt32())
                {
                    int index = Array.IndexOf(layout, chord);
                    handled = true;
                    if (index >= 0) callback(index);
                }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!source.IsDisposed) source.RemoveHook(HandleMessage);
            foreach (var pair in registered) UnregisterHotKey(handle, pair.Value);
            registered.Clear();
        }
    }
}
