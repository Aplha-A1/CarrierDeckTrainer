// Uses the production window, resources and in-memory preference codec with a mock controller.
// No game, global hotkeys, user files, notifications, visible windows or OS inputs are used.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace CarrierDeckTrainer
{
    internal sealed class Controller
    {
        public event Action Changed;
        readonly Preferences prefs;
        string editError;
        public string RegistrationError;
        public Controller(Preferences settings)
        {
            prefs = settings;
            Texts.Language = settings.Language;
        }
        public string Language {
            get { return prefs.Language; }
            set { prefs.Language = Texts.Language = value; Save(); Notify(); }
        }
        public bool Ready, InvalidVersion, Paused, Menu;
        public int Requested;
        public bool IsRequested(int index) { return (Requested & (1 << index)) != 0; }
        public bool CanDisableAll { get { return HotKeys.ScopeFor(Ready, Requested) != HotKeys.Scope.None; } }
        public string Status { get { return Texts.Get(Ready || Menu ? "Game.Running" : InvalidVersion ? "Game.Detected" : "Game.None"); } }
        public string Connection { get { return Texts.Get(!Ready && !Menu ? "Conn.Wait" : Paused ? "Conn.Pause" : "Conn.Ready"); } }
        public string Mode { get { return Menu ? Texts.Get("Mode.Menu") : Ready ? Texts.Get("Mode.Survival") : "—"; } }
        public string Version { get { return Ready || Menu ? "1.1.4" : "—"; } }
        public string Hint { get { return Texts.Get(Menu ? "Hint.Menu" : !Ready ? InvalidVersion ? "Error.Version" : "Hint.Start" : Paused ? "Hint.Pause" : "Hint.Play"); } }
        public bool Sound { get { return prefs.Sound; } set { prefs.Sound = value; } }
        public bool Pin { get { return prefs.Pin; } set { prefs.Pin = value; } }
        public bool Tray { get { return prefs.Tray; } set { prefs.Tray = value; } }
        public bool[] Enabled = new bool[7], Pending = new bool[7];
        public string[] Messages = new string[7];
        public string[] Detail { get { return Messages.Select(message => Texts.Resolve(message)).ToArray(); } }
        public string[] Keys { get { return prefs.Keys; } }
        public int[] Rates { get { return prefs.Rates; } }
        public int Calls, Saves, LogViews, KeyApplies, RateChanges;
        public string[] Saved;
        public void Act(int index)
        {
            ++Calls;
            if (!HotKeys.Allows(HotKeys.ScopeFor(Ready, Requested), index))
                throw new Exception("Unexpected command while inactive");
            Requested = index < 7 ? Requested ^ (1 << index) : index == 7 ? 127 : 0;
            if (index < 7)
            {
                Enabled[index] = IsRequested(index);
                Pending[index] = false;
                Messages[index] = null;
            }
            else for (int i = 0; i < 7; i++)
            {
                Enabled[i] = index == 7;
                Pending[i] = false;
                Messages[i] = null;
            }
            Notify();
        }
        public string KeyEditError { get { return Texts.Resolve(editError); } }
        public string ChangeKeys(string[] keys)
        {
            ++KeyApplies;
            int[] chords;
            editError = HotKeys.Parse(keys, out chords) ?? RegistrationError;
            if (editError == null) { prefs.Keys = keys; Notify(); }
            return KeyEditError;
        }
        public void Save() { Saves++; Saved = prefs.Encode(); }
        public void ShowLog() { LogViews++; }
        public void SetRate(int index, int value) { RateChanges++; Rates[index] = value; Notify(); }
        public void Notify() { Changed(); }
    }

    internal static class DashboardTests
    {
        static int checks;
        static bool preview;
        static Grid root;
        static Border surface;
        static Dashboard window;
        static Controller c;
        static int percent;

        static T Get<T>(string name) where T : FrameworkElement { return (T)root.FindName(name); }
        static T Feature<T>(int index, string name) where T : FrameworkElement
        {
            var row = (ContentControl)Get<StackPanel>("Rows").Children[index];
            return (T)row.Template.FindName(name, row);
        }
        static RadioButton[] Choices(int index)
        {
            return Feature<StackPanel>(index, "Choices").Children.Cast<RadioButton>().ToArray();
        }
        static StackPanel KeyRow(int index)
        {
            return (StackPanel)((Border)Get<StackPanel>("KeyRows").Children[index]).Child;
        }
        static ComboBox MainKey(int index) { return KeyRow(index).Children.OfType<ComboBox>().Single(); }
        static void Check(bool pass, string condition)
        {
            if (!pass) throw new Exception(Texts.Language + " " + percent + "% · " + condition);
            ++checks;
        }

        static void Click(ButtonBase element) { element.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        static void Click(string name) { Click(Get<ButtonBase>(name)); }

        static void Start(Preferences settings, int dpiPercent)
        {
            percent = dpiPercent;
            c = new Controller(settings);
            window = new Dashboard(c);
            surface = (Border)window.Content;
            window.Content = null;
            root = (Grid)((Viewbox)surface.Child).Child;
            double scale = percent / 100.0;
            // Set layout DPI as well as bitmap DPI. Reserve a typical 48 DIP taskbar.
            VisualTreeHelper.SetRootDpi(surface, new DpiScale(scale, scale));
            window.FitWindow(new Size(2560 / scale, 1440 / scale - 48));
            Check(window.Width == 914 && window.Height == 898, "Unscaled at 2560 x 1440");
        }

        static Rect Bounds(FrameworkElement element)
        {
            return element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        }

        static void TextFits(TextBlock text)
        {
            // Get the required size without ellipsis, using the same font, formatting and DPI.
            var probe = new TextBlock {
                FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight,
                TextWrapping = text.TextWrapping, Text = text.Text, UseLayoutRounding = text.UseLayoutRounding
            };
            VisualTreeHelper.SetRootDpi(probe, VisualTreeHelper.GetDpi(text));
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(text));
            probe.Measure(new Size(text.TextWrapping == TextWrapping.Wrap ? text.ActualWidth : double.PositiveInfinity,
                                   double.PositiveInfinity));
            Check(probe.DesiredSize.Width <= text.ActualWidth + 1 && probe.DesiredSize.Height <= text.ActualHeight + 1,
                "Text bounds " + text.Text + " " + probe.DesiredSize + " in " + text.RenderSize);
        }

        static void Layout()
        {
            var size = new Size(window.Width, window.Height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            Check(root.ActualWidth == 912 && root.ActualHeight == 896, "Root size");
            Check(Math.Abs(VisualTreeHelper.GetDpi(root).DpiScaleX * 100 - percent) < .01, "Layout DPI");
            Check(Bounds(Get<TextBlock>("AppTitle")).Right + 48 < Bounds(Get<StackPanel>("WindowTools")).Left, "Title drag region");
            if (window.EditingKeys)
            {
                for (int i = 0; i < 9; i++)
                {
                    var row = KeyRow(i);
                    var name = (TextBlock)row.Children[0];
                    TextFits(name);
                    Check(Bounds(name).Right <= Bounds(row.Children.OfType<CheckBox>().First()).Left + 1,
                          "Modifier clearance " + i);
                    Check(Bounds(MainKey(i)).Right <= Bounds(Get<StackPanel>("KeyRows")).Right + 1, "Main key bounds " + i);
                }
                Check(Bounds(Get<StackPanel>("KeyRows")).Bottom < Bounds(Get<Button>("ApplyEdit")).Top, "Editor actions");
                TextFits(Get<TextBlock>("KeyHint"));
                if (!String.IsNullOrEmpty(Get<TextBlock>("SaveHint").Text)) TextFits(Get<TextBlock>("SaveHint"));
                return;
            }
            foreach (string name in new[] { "Mode", "Version", "Status", "Connection", "Count", "Hint", "AllOnKey", "AllOffKey" })
                TextFits(Get<TextBlock>(name));
            Check(Bounds(Get<TextBlock>("Connection")).Right <= 530, "Connection text clear of carrier art");
            Check(Bounds(Get<TextBlock>("OptionsTitle")).Left + Get<TextBlock>("OptionsTitle").DesiredSize.Width + 12
                  <= Bounds(Get<Button>("EnableAll")).Left, "Bulk labels");
            Check(Bounds(Get<CheckBox>("Tray")).Right + 12 < Bounds(Get<Button>("OpenKeys")).Left, "Footer");
            Check(Bounds(Get<TextBlock>("Hint")).Bottom < Bounds(Get<Button>("OpenKeys")).Top, "Hint clear of footer");
            double left = Bounds(Feature<Border>(2, "Speeds")).Left;
            double toggle = Bounds(Feature<Button>(0, "Toggle")).Left;
            for (int i = 0; i < 7; ++i)
            {
                var name = Feature<TextBlock>(i, "FeatureName");
                var key = Feature<TextBlock>(i, "Shortcut");
                var detail = Feature<TextBlock>(i, "Details");
                var bar = Feature<Border>(i, "Bar");
                TextFits(name); TextFits(key); TextFits(detail);
                Check(Math.Abs(bar.ActualHeight - 78) <= .5, "Full-height row " + i);
                Check(Bounds(detail).Bottom < Bounds(bar).Bottom && Bounds(name).Top > Bounds(bar).Top, "Row height " + i);
                Check(Bounds(name).Right < Bounds(key).Left, "Hotkey clear of title " + i);
                Check(Math.Abs(Bounds(Feature<Button>(i, "Toggle")).Left - toggle) < 1, "Aligned switch " + i);
                if (i < 2) continue;
                var speeds = Bounds(Feature<Border>(i, "Speeds"));
                Check(Math.Abs(speeds.Left - left) < 1 && speeds.Right < toggle, "Aligned multipliers " + i);
                Check(Bounds(key).Right + 8 < left, "Hotkey clear of multipliers " + i);
                Check(Bounds(detail).Right <= left, "Status clear of multipliers " + i);
                Check(Choices(i).Last().ActualWidth >= 100, "Near Instant width");
            }
        }

        static void Render(string state)
        {
            Layout();
            double scale = percent / 100.0;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.Width * scale), (int)Math.Ceiling(window.Height * scale),
                                                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(surface);
            if (!preview) return;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            string file = "mock-" + c.Language + "-" + state + "-" + percent + ".png";
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file))) png.Save(stream);
        }

        static void Language(bool english)
        {
            Check(c.Language == (english ? "en-US" : "zh-CN") && c.Language == Texts.Language, "Language code");
            Check(window.Title == (english ? "Carrier Deck Trainer" : "Carrier Deck 修改器")
                && Get<TextBlock>("AppTitle").Text == window.Title, "Window title");
            Check(Get<RadioButton>("English").IsChecked == english && Get<RadioButton>("Chinese").IsChecked == !english, "Selection");
            Check(Get<TextBlock>("OptionsTitle").Text == (english ? "Trainer Options" : "功能控制"), "Options heading");
            Check(Get<TextBlock>("LogLabel").Text == (english ? "Diagnostics" : "诊断日志"), "Diagnostics");
            Check(Get<TextBlock>("EditorTitle").Text == (english ? "Hotkey Settings" : "快捷键设置"), "Editor title");
            Check(Get<TextBlock>("Status").Text == c.Status && Get<TextBlock>("Connection").Text == c.Connection &&
                  Get<TextBlock>("Hint").Text == c.Hint && Get<TextBlock>("Mode").Text == c.Mode, "Translated game state");
            string[] labels = english
                ? new[] { "Unlimited Carrier Health", "Unlimited Aircraft Health", "Fast Servicing", "Fast Repositioning",
                          "Fast Ground Support", "Fast Takeoff & Landing", "Fast Deck Repair", "Enable All", "Disable All" }
                : new[] { "航母无限生命", "舰载机无限生命", "快速整备", "快速调动", "快速地勤", "快速起降", "快速甲板维修", "全部开启", "全部关闭" };
            Check(Get<TextBlock>("AllOnLabel").Text == labels[7] && Get<TextBlock>("AllOffLabel").Text == labels[8], "Group labels");
            Check(Get<CheckBox>("Sound").Content.Equals(english ? "Sound Effects" : "提示音"), "Sound setting");
            Check(Get<CheckBox>("Tray").Content.Equals(english ? "Minimize to Tray" : "最小化到托盘"), "Tray setting");
            Check(AutomationProperties.GetName(Get<Button>("CloseApp")) == (english ? "Close Trainer" : "关闭修改器"), "Accessible close button");
            for (int i = 0; i < labels.Length; i++)
            {
                Check(((TextBlock)KeyRow(i).Children[0]).Text == labels[i] && AutomationProperties.GetName(MainKey(i)).Contains(labels[i]), "Key row " + i);
                if (i >= 7) continue;
                Check(Feature<TextBlock>(i, "FeatureName").Text == labels[i], "Feature name " + i);
                Check(AutomationProperties.GetName(Feature<Button>(i, "Toggle")).Contains(labels[i]), "Accessible switch " + i);
                if (i < 2) continue;
                var choices = Choices(i);
                Check(choices.Length == 6 && choices.Last().Content.Equals(english ? "Near Instant" : "近乎瞬间"), "Rate labels " + i);
                Check(choices.All(b => b.ToolTip.ToString().Contains(labels[i])), "Rate tooltips " + i);
            }
            var menu = window.TrayMenu.Items;
            Check(menu[0].Text == (english ? "Show Trainer" : "显示修改器") && menu[1].Text == labels[8] &&
                menu[2] is Forms.ToolStripSeparator && menu[3].Text == (english ? "Exit Trainer" : "退出修改器"), "Tray menu");
            Check(window.TraySummary.Contains(window.Title) && window.TraySummary.Contains(english ? "enabled" : "已开启") &&
                  window.TraySummary.Length <= 63, "Tray icon tooltip");
            Check(menu[1].Enabled == (c.CanDisableAll && !window.EditingKeys), "Tray action availability");
        }

        static void Switch(bool english)
        {
            int calls = c.Calls, applies = c.KeyApplies, rates = c.RateChanges, saves = c.Saves, mask = c.Requested;
            var size = new Size(window.Width, window.Height);
            var keys = c.Keys.ToArray(); var selected = c.Rates.ToArray();
            var enabled = c.Enabled.ToArray(); var pending = c.Pending.ToArray();
            bool ready = c.Ready;
            Click(english ? "English" : "Chinese");
            Language(english);
            Check(c.Saves == saves + 1 && Preferences.Decode(c.Saved).Language == c.Language, "Language encoded");
            Check(c.Ready == ready && c.Calls == calls && c.KeyApplies == applies && c.RateChanges == rates && c.Requested == mask,
                  "Switch has no command side effects");
            Check(c.Keys.SequenceEqual(keys) && c.Rates.SequenceEqual(selected) && c.Enabled.SequenceEqual(enabled) &&
                  c.Pending.SequenceEqual(pending), "State preserved");
            Check(size == new Size(window.Width, window.Height), "Stable size");
            Click(english ? "English" : "Chinese");
            Check(c.Saves == saves + 1, "Selected language is idempotent");
        }

        static void CheckCancelAndRestore()
        {
            foreach (int i in new[] { 0, 1, 4, 5 })
            {
                c.Pending[i] = true;
                c.Messages[i] = i < 2 ? "Wait.Restore" : i == 4 ? "Ground.Restore" : "Flight.Restore";
            }
            c.Notify();
            foreach (int i in new[] { 0, 1, 4, 5 })
                Check(Feature<Button>(i, "Toggle").ToolTip.ToString().StartsWith("Re-enable "), "Restore action " + i);
            Switch(false);
            Check(AutomationProperties.GetName(Feature<Button>(5, "Toggle")) == "重新开启快速起降", "Localized re-enable action");
            Click(Feature<Button>(5, "Toggle"));
            Check(c.Requested == (1 << 5) && c.Enabled[5], "Restoring switch requests re-enable");
            Click("DisableAll");

            c.Ready = false; c.Menu = true; c.Requested = 1 << 5;
            c.Messages[5] = "Wait.Next"; c.Notify();
            int before = c.Calls;
            Click("EnableAll"); Click(Feature<Button>(5, "Toggle"));
            Check(c.Calls == before && !Get<Button>("EnableAll").IsEnabled && !Feature<Button>(5, "Toggle").IsEnabled,
                  "Only cancellation allowed between levels");
            Check(Get<Button>("DisableAll").IsEnabled && window.TrayMenu.Items[1].Enabled, "Cancellation available");
            Switch(true);
            Check(Get<Button>("DisableAll").ToolTip.Equals("Cancel all pending requests"), "Cancellation tooltip");
            Click("DisableAll");
            Check(c.Requested == 0 && !Get<Button>("DisableAll").IsEnabled && !window.TrayMenu.Items[1].Enabled,
                  "Bulk cancellation clears last request");
            c.Requested = 127; c.Notify();
            window.TrayMenu.Items[1].PerformClick();
            Check(c.Requested == 0 && !window.TrayMenu.Items[1].Enabled, "Tray cancels between levels");
            c.Menu = false; c.Ready = true; c.Notify();
        }

        static void Run()
        {
            Language(false);
            Check(Get<StackPanel>("Rows").Children.Count == 7 && Get<StackPanel>("KeyRows").Children.Count == 9, "Seven features, nine actions");
            Check(Get<TextBlock>("AllOnKey").Text == "F8" && Get<TextBlock>("AllOffKey").Text == "F9", "Group hotkeys");
            Check(Enumerable.Range(0, 7).Select(i => Feature<System.Windows.Shapes.Path>(i, "Symbol").Data.ToString()).Distinct().Count() == 7,
                "Seven distinct symbols");
            Check(Get<TextBlock>("Count").Text == "0 / 7", "Offline count");
            Check(!Get<Button>("EnableAll").IsEnabled && !Get<Button>("DisableAll").IsEnabled, "No bulk commands offline");
            for (int i = 0; i < 7; i++)
            {
                var toggle = Feature<Button>(i, "Toggle");
                Check(Feature<TextBlock>(i, "Shortcut").Text == "F" + (i+1), "Default key " + i);
                Check(!toggle.IsEnabled && (string)toggle.Tag == "off", "Disabled offline");
                Click(toggle);
            }
            Click("EnableAll");
            Check(c.Calls == 0, "Offline commands rejected");
            Render("offline"); Switch(true); Render("offline");
            c.InvalidVersion = true; c.Notify();
            Check(Get<Button>("DisableAll").ToolTip.Equals(Texts.Get("Error.Version")), "Unsupported game tooltip");
            Switch(false);
            Check(Get<TextBlock>("Hint").Text.Contains("不支持"), "Unsupported game hint");
            c.InvalidVersion = false; c.Ready = true; c.Notify();
            for (int mask = 0; mask < 128; mask++)
            {
                for (int i = 0; i < 7; i++)
                {
                    bool desired = ((mask >> i) & 1) != 0;
                    if (c.Enabled[i] != desired) Click(Feature<Button>(i, "Toggle"));
                    Check((string)Feature<Button>(i, "Toggle").Tag == (desired ? "on" : "off"), "Feature feedback " + mask);
                }
                Check(Get<TextBlock>("Count").Text == c.Enabled.Count(x => x) + " / 7", "Counter");
            }
            Click("DisableAll");
            Check(c.Enabled.All(x => !x), "Bulk disable");
            Click("EnableAll");
            Check(c.Enabled.All(x => x), "Bulk enable");
            c.Messages = new[] { Texts.Msg("Hull.On", 10), Texts.Msg("Fleet.On", 18), Texts.Msg("Work.On", 2),
                                 Texts.Msg("Move.On", 1), Texts.Msg("Ground.On", 3, 1), Texts.Msg("Flight.On", 2), Texts.Msg("Repair.On", 1) };
            c.Notify();
            Render("enabled"); Switch(true); Render("enabled");
            Check(Get<TextBlock>("Count").Text == "7 / 7" && window.TraySummary.Contains("7 / 7"), "Enabled count after language switch");
            Check(Feature<TextBlock>(6, "Details").Text == Texts.Get("Repair.On", 1), "Active localized detail");
            c.Enabled[1] = false; c.Messages[1] = null; c.Requested &= ~(1 << 1);
            c.Enabled[2] = c.Enabled[5] = c.Enabled[6] = false;
            c.Pending[2] = c.Pending[5] = c.Pending[6] = true;
            c.Messages[2] = "Work.Wait"; c.Messages[5] = "Flight.Wait"; c.Messages[6] = "Repair.Wait";
            c.Notify();
            Check(Get<TextBlock>("Count").Text == "3 / 7", "Pending is not active");
            Check((string)Feature<Button>(5, "Toggle").Tag == "wait", "Flight pending marker");
            Check(Feature<Button>(5, "Toggle").ToolTip.ToString().StartsWith("Cancel pending"), "Waiting switch cancels request");
            Render("mixed"); Switch(false); Render("mixed");
            Check(Feature<TextBlock>(6, "Details").Text == Texts.Get("Repair.Wait") && (string)Feature<Button>(6, "Toggle").Tag == "wait", "Repair pending detail");
            c.Paused = true; c.Notify();
            Switch(true);
            Check(Get<TextBlock>("Connection").Text == "Paused", "Paused");
            c.Paused = false; c.Notify();
            window.TrayMenu.Items[1].PerformClick();
            Check(c.Pending.All(x => !x) && c.Enabled.All(x => !x), "Tray cancels pending options");
            CheckCancelAndRestore();
            Click("EnableAll");
            var values = new[] { 2, 5, 10, 20, 50, 100 };
            for (int i = 0; i < 5; i++)
            {
                var choices = Choices(i+2);
                Check(choices[2].IsChecked == true, "10x default");
                int[] expected = (int[])c.Rates.Clone();
                for (int j = 0; j < values.Length; j++)
                {
                    Click(choices[j]);
                    expected[i] = values[j];
                    Check(c.Rates.SequenceEqual(expected), "Independent rate");
                    Check(choices[j].IsChecked == true && choices.Count(x => x.IsChecked == true) == 1, "One selection");
                }
                Click(choices[i]);
            }
            Switch(false);
            for (int i = 0; i < 5; ++i) Check(Choices(i+2)[i].IsChecked == true, "Distinct rates after switch " + i);
            Click("OpenKeys");
            Check(window.EditingKeys, "Editing mode");
            Render("keys"); Switch(true); Render("keys");
            Check(MainKey(5).SelectedItem.Equals("F6") && MainKey(6).SelectedItem.Equals("F7"), "F6 and F7 in editor");
            MainKey(5).SelectedItem = "F24";
            foreach (var box in KeyRow(5).Children.OfType<CheckBox>()) box.IsChecked = true;
            int before = c.Calls;
            Click("EnableAll");
            Check(before == c.Calls, "No actions while editing");
            Switch(false);
            Check(window.EditingKeys && MainKey(5).SelectedItem.Equals("F24") && KeyRow(5).Children.OfType<CheckBox>().All(b => b.IsChecked == true),
                  "Unsaved draft preserved");
            Click("ApplyEdit");
            Check(!window.EditingKeys && c.Keys[5] == "Ctrl+Alt+Shift+F24" && Feature<TextBlock>(5, "Shortcut").Text == c.Keys[5],
                  "Modifier round trip");
            Click("OpenKeys");
            MainKey(6).SelectedItem = "F9";
            Click("ApplyEdit");
            Check(window.EditingKeys && Get<TextBlock>("SaveHint").Text.Contains("重复") && c.Keys[6] == "F7", "Duplicate warning");
            Render("conflict");
            Switch(true);
            Check(Get<TextBlock>("SaveHint").Text.Contains("Duplicate") && MainKey(6).SelectedItem.Equals("F9"), "Localized duplicate warning");
            Render("conflict");
            MainKey(6).SelectedItem = "F23";
            foreach (var box in KeyRow(6).Children.OfType<CheckBox>()) box.IsChecked = true;
            c.RegistrationError = Texts.Msg("Key.Fail", "Ctrl+Alt+Shift+F23", 87) + "\u001eKey.Retain";
            Click("ApplyEdit");
            Check(Get<TextBlock>("SaveHint").Text.Contains("Windows error 87") &&
                  Get<TextBlock>("SaveHint").Text.Contains("Previous hotkeys retained."), "Registration warning");
            Layout();
            Switch(false);
            Check(Get<TextBlock>("SaveHint").Text.Contains("系统错误 87") &&
                  Get<TextBlock>("SaveHint").Text.Contains("已保留原有快捷键") && c.Keys[6] == "F7", "Retained keys warning");
            Layout();
            Switch(true);
            c.RegistrationError = null;
            Click("Defaults"); Click("CancelEdit");
            Check(c.Keys[5] == "Ctrl+Alt+Shift+F24", "Cancel edits");
            Click("OpenKeys"); Click("Defaults"); Click("ApplyEdit");
            Check(c.Keys.SequenceEqual(new Preferences().Keys), "Restore defaults");
            int saves = c.Saves;
            Click("Pin");
            Check(window.Topmost && c.Pin, "Pin");
            Click("Pin");
            Check(!window.Topmost && !c.Pin, "Unpin");
            foreach (string name in new[] { "Tray", "Sound" })
            {
                var box = Get<CheckBox>(name);
                box.IsChecked = false;
                Click(box);
            }
            Click("Log");
            Check(!c.Sound && !c.Tray && c.Saves == saves + 4 && c.LogViews == 1, "Local preferences and log");
            Check(Get<Button>("Minimize").ToolTip.Equals("Minimize"), "Minimize tooltip after tray preference change");
            for (int i = 0; i < 9; ++i) c.Keys[i] = " Ctrl + Alt + Shift + F" + (24-i);
            c.Notify();
            Render("long-keys");
            Switch(false);
            Render("long-keys");
            window.FitWindow(new Size(1366, 720));
            Check(window.Height <= 708 && window.Width <= 1354, "Short work area fit");
            Layout();
            c.Ready = false; c.Requested = 0; c.Notify();
            Check(Get<TextBlock>("Count").Text == "0 / 7" && !Get<Button>("DisableAll").IsEnabled, "Detached after active state");
            Switch(true);
        }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                preview = args.Contains("--preview");
                var actions = Enumerable.Range(0, 9);
                for (int mask = 0; mask < 128; ++mask)
                {
                    var ready = HotKeys.ScopeFor(true, mask);
                    var inactive = HotKeys.ScopeFor(false, mask);
                    Check(actions.All(i => HotKeys.Allows(ready, i)), "All actions ready " + mask);
                    Check(actions.Where(i => HotKeys.Allows(inactive, i)).SequenceEqual(mask == 0 ? new int[0] : new[] { 8 }),
                          "Only configured Disable All chord survives " + mask);
                }
                foreach (int scale in new[] { 100, 125, 150 })
                {
                    Start(Preferences.Decode(new[] { "Keys=F1,F2,F3,F4,F5,F8,F9", "Rates=10,10,10" }), scale);
                    Run();
                    var restart = Preferences.Decode(c.Saved);
                    window.Close();
                    Start(restart, scale);
                    Language(true);
                    Check(Get<TextBlock>("Count").Text == "0 / 7" && !c.Sound && !c.Tray && c.Rates.SequenceEqual(new[] { 2,5,10,20,50 }),
                          "English restart preserves preferences only");
                    window.Close();
                }
                Console.WriteLine("Dashboard: {0} checks passed (offscreen mock, zh-CN and en-US, 100/125/150% DPI).", checks);
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}

