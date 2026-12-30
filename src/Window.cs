using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Forms = System.Windows.Forms;

namespace CarrierDeckTrainer
{
    internal sealed class Dashboard : Window
    {
        // Stable action order matches Preferences.Keys. Display strings never drive commands.
        private static readonly string[] ActionKeys = {
            "Ui.Carrier", "Ui.Aircraft", "Ui.Service", "Ui.Move", "Ui.Ground",
            "Ui.Flight", "Ui.Repair", "Ui.EnableAll", "Ui.DisableAll"
        };
        private static readonly int[] Multipliers = { 2, 5, 10, 20, 50, 100 };
        private static readonly string[] Symbols = {
            "M2,13 L22,13 18,18 6,18 Z M7,13 V9 H16 V13 M10,9 V5 H14 V9 M12,5 V2 M2,21 Q4.5,19 7,21 T12,21 T17,21 T22,21",
            "M11,3 Q12,0 13,3 L14,9 22,14 22,16 14,14 13.5,18 17,21 17,22 12,21 7,22 7,21 10.5,18 10,14 2,16 2,14 10,9 Z",
            "M14,2 A6.3,6.3 0 0 0 8,10 L2.5,16.4 Q1,18.4 3.5,20.5 Q5.5,22.5 7.4,21 L13.8,14 A6.4,6.4 0 0 0 22,7 L17.5,11.1 13,7 17.2,2.3 Q16,2 14,2 Z M5,18 L5.5,17.5",
            "M3,7 H21 M16,2 L21,7 16,12 M21,17 H3 M8,12 L3,17 8,22",
            "M2,17 V5 H14 V17 M2,17 H4 M9,17 H15 M20,17 H22 V12 L19,8 H14 M14,12 H22 M9,17 A2.5,2.5 0 1 1 4,17 A2.5,2.5 0 1 1 9,17 M20,17 A2.5,2.5 0 1 1 15,17 A2.5,2.5 0 1 1 20,17 M5,9 H10 M5,12 H8",
            // Aircraft climbing above a runway, then a deck section with a repair cross.
            "M2,21 H22 M2,10 L4,9 8,11 12,9 7,4 10,3 17,7 20,5.8 Q22,5 22.5,7 Q23,8.5 21,9.4 L8,16 Q6,17 5,15 Z",
            "M2,13 L9,9 22,13 15,17 Z M2,13 V17 L15,21 22,17 V13 M15,17 V21 M17,2 V9 M13.5,5.5 H20.5"
        };

        private const int EnableAll = Preferences.FeatureCount;
        private const int DisableAll = EnableAll + 1;
        private readonly Controller controller;
        private readonly Grid root;
        private readonly FeatureRow[] features = new FeatureRow[Preferences.FeatureCount];
        private readonly KeyRow[] editors = new KeyRow[Preferences.KeyCount];
        private Forms.NotifyIcon notification;
        private System.Drawing.Icon trayIcon;
        private Forms.ContextMenuStrip trayMenu;
        private Forms.ToolStripItem trayShow, trayOff, trayExit;
        private string displayLanguage;
        private bool editFailed;
        internal string TraySummary { get; private set; }
        public bool EditingKeys { get; private set; }

        public Dashboard(Controller c)
        {
            controller = c;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            {
                if (stream == null) throw new InvalidOperationException(Texts.Get("Ui.NoWindow"));
                root = (Grid)XamlReader.Load(stream);
            }

            Background = root.Background;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });
            FitWindow(SystemParameters.WorkArea.Size);
            SourceInitialized += delegate { FitMonitor(); };
            DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(FitMonitor)); };
            Content = new Border {
                BorderBrush = new SolidColorBrush(Color.FromRgb(39, 64, 89)),
                BorderThickness = new Thickness(1),
                Child = new Viewbox { Child = root, Stretch = Stretch.Uniform }
            };

            Find<Grid>("TitleStrip").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (!Find<StackPanel>("WindowTools").IsMouseOver && e.LeftButton == MouseButtonState.Pressed)
                    DragMove();
            };
            Find<RadioButton>("Chinese").Click += delegate { if (c.Language != "zh-CN") c.Language = "zh-CN"; };
            Find<RadioButton>("English").Click += delegate { if (c.Language != "en-US") c.Language = "en-US"; };
            Find<Button>("CloseApp").Click += delegate { Close(); };
            Find<Button>("Minimize").Click += delegate { WindowState = WindowState.Minimized; };
            Find<Button>("Pin").Click += delegate { c.Pin = !c.Pin; Refresh(); c.Save(); };
            Find<CheckBox>("Tray").Click += delegate { c.Tray = Find<CheckBox>("Tray").IsChecked == true; Refresh(); c.Save(); };
            Find<CheckBox>("Sound").Click += delegate { c.Sound = Find<CheckBox>("Sound").IsChecked == true; c.Save(); };
            Find<Button>("EnableAll").Click += delegate { Command(EnableAll); };
            Find<Button>("DisableAll").Click += delegate { Command(DisableAll); };
            Find<Button>("Log").Click += delegate { c.ShowLog(); };
            Find<Button>("OpenKeys").Click += delegate { SetEditing(true); };
            Find<Button>("CancelEdit").Click += delegate { SetEditing(false); };
            Find<Button>("Defaults").Click += delegate { LoadKeys(new Preferences().Keys); };
            Find<Button>("ApplyEdit").Click += delegate { ApplyKeys(); };
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (EditingKeys && e.Key == Key.Escape) { SetEditing(false); e.Handled = true; }
            };

            for (int i = 0; i < features.Length; i++) features[i] = new FeatureRow(this, i);
            for (int i = 0; i < editors.Length; i++) editors[i] = new KeyRow(this, i);
            StateChanged += OnWindowStateChanged;
            Closed += delegate {
                c.Changed -= Refresh;
                DisposeTray();
            };
            c.Changed += Refresh;
            Refresh();
        }

        // Work-area sizes are in DIPs. Reserve a 1 DIP frame and 6 DIPs of desktop per edge.
        internal void FitWindow(Size area)
        {
            double fit = Math.Min(1, Math.Min(Math.Max(1, area.Width - 14) / root.Width,
                                              Math.Max(1, area.Height - 14) / root.Height));
            Width = root.Width * fit + 2;
            Height = root.Height * fit + 2;
        }

        private void FitMonitor()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var area = Forms.Screen.FromHandle(handle).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            FitWindow(new Size(area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY));
        }

        private T Find<T>(string name) where T : FrameworkElement { return (T)root.FindName(name); }
        private Brush ColorFor(string name) { return (Brush)root.FindResource(name); }
        private void Command(int index)
        {
            if (!EditingKeys && (index == DisableAll ? controller.CanDisableAll : controller.Ready))
                controller.Act(index);
        }

        private static void Label(TextBlock field, string text)
        {
            text = String.IsNullOrWhiteSpace(text) ? "—" : text;
            field.Text = text;
            field.ToolTip = text;
        }

        private void Describe(string control, string key)
        {
            var element = Find<FrameworkElement>(control);
            string text = Texts.Get(key);
            element.ToolTip = text;
            AutomationProperties.SetName(element, text);
        }

        private void Localize()
        {
            displayLanguage = controller.Language;
            Title = Find<TextBlock>("AppTitle").Text = Texts.Get("Ui.Title");
            Find<RadioButton>("Chinese").IsChecked = displayLanguage == "zh-CN";
            Find<RadioButton>("English").IsChecked = displayLanguage == "en-US";
            Describe("Chinese", "Ui.Chinese");
            Describe("English", "Ui.English");
            Describe("CloseApp", "Ui.Close");
            Find<TextBlock>("VersionCaption").Text = Texts.Get("Ui.Version");
            Find<TextBlock>("ModeCaption").Text = Texts.Get("Ui.Mode");
            Find<TextBlock>("CountCaption").Text = Texts.Get("Ui.Enabled");
            Find<TextBlock>("OptionsTitle").Text = Texts.Get("Ui.Options");
            Find<TextBlock>("AllOnLabel").Text = Texts.Get(ActionKeys[EnableAll]);
            Find<TextBlock>("AllOffLabel").Text = Texts.Get(ActionKeys[DisableAll]);
            AutomationProperties.SetName(Find<Button>("EnableAll"), Texts.Get(ActionKeys[EnableAll]));
            AutomationProperties.SetName(Find<Button>("DisableAll"), Texts.Get(ActionKeys[DisableAll]));
            Find<CheckBox>("Sound").Content = Texts.Get("Ui.Sound");
            Find<CheckBox>("Tray").Content = Texts.Get("Ui.Tray");
            Find<TextBlock>("OpenKeysLabel").Text = Find<TextBlock>("EditorTitle").Text = Texts.Get("Ui.Hotkeys");
            Find<TextBlock>("LogLabel").Text = Texts.Get("Ui.Diagnostics");
            Describe("OpenKeys", "Ui.Hotkeys");
            Describe("Log", "Ui.Diagnostics");
            Find<TextBlock>("KeyHint").Text = Texts.Get("Ui.KeyHint");
            Find<TextBlock>("ActionCaption").Text = Texts.Get("Ui.Action");
            Find<TextBlock>("ModifierCaption").Text = Texts.Get("Ui.Modifiers");
            Find<TextBlock>("MainKeyCaption").Text = Texts.Get("Ui.MainKey");
            Find<Button>("Defaults").Content = Texts.Get("Ui.Defaults");
            Find<Button>("CancelEdit").Content = Texts.Get("Ui.Cancel");
            Find<Button>("ApplyEdit").Content = Texts.Get("Ui.Save");
            for (int i = 0; i < editors.Length; i++)
            {
                string label = Texts.Get(ActionKeys[i]);
                editors[i].Localize(label);
                if (i < features.Length) features[i].Localize(label);
            }
            // Keep the current draft. Re-translating an error must not register keys again.
            if (EditingKeys && editFailed) Find<TextBlock>("SaveHint").Text = controller.KeyEditError;
        }

        private void Refresh()
        {
            var c = controller;
            if (displayLanguage != c.Language) Localize();
            Label(Find<TextBlock>("Status"), c.Status);
            Label(Find<TextBlock>("Connection"), c.Connection);
            Label(Find<TextBlock>("Version"), c.Version);
            Label(Find<TextBlock>("Mode"), c.Mode);
            Label(Find<TextBlock>("Hint"), String.IsNullOrWhiteSpace(c.Hint)
                ? Texts.Get("Ui.ResetHint") : c.Hint);
            Find<Ellipse>("StateDot").Fill = ColorFor(c.Ready ? "Live" : "Rest");
            Find<TextBlock>("Connection").Foreground = ColorFor(c.Ready ? "Live" : "Muted");
            int count = 0;
            string[] detail = c.Detail;
            for (int i = 0; i < features.Length; i++)
            {
                if (features[i].Update(this, i, detail[i])) count++;
            }
            var total = Find<TextBlock>("Count");
            total.Text = count + " / " + features.Length;
            total.Foreground = count > 0 ? ColorFor("Live") : Brushes.White;
            Find<TextBlock>("AllOnKey").Text = CompactKey(c.Keys[EnableAll]);
            Find<TextBlock>("AllOffKey").Text = CompactKey(c.Keys[DisableAll]);
            Find<Button>("EnableAll").IsEnabled = c.Ready;
            Find<Button>("EnableAll").ToolTip = c.Ready ? null : c.Hint;
            bool canDisable = c.CanDisableAll;
            Find<Button>("DisableAll").IsEnabled = canDisable;
            Find<Button>("DisableAll").ToolTip = c.Ready ? null : canDisable ? Texts.Get("Ui.CancelAll") : c.Hint;
            Find<CheckBox>("Tray").IsChecked = c.Tray;
            Find<CheckBox>("Sound").IsChecked = c.Sound;
            var pin = Find<Button>("Pin");
            Topmost = c.Pin;
            pin.Foreground = ColorFor(c.Pin ? "Blue" : "Muted");
            Describe("Pin", c.Pin ? "Ui.Unpin" : "Ui.Pin");
            Describe("Minimize", c.Tray ? "Ui.Tray" : "Ui.Minimize");
            TraySummary = Texts.Get("Ui.Summary", Title, count, features.Length);
            if (notification != null && notification.Text != TraySummary) notification.Text = TraySummary;
            if (trayMenu != null)
            {
                trayShow.Text = Texts.Get("Ui.Show");
                trayOff.Text = Texts.Get(ActionKeys[DisableAll]);
                trayExit.Text = Texts.Get("Ui.Exit");
                trayOff.Enabled = canDisable && !EditingKeys;
            }
        }

        private static string CompactKey(string chord)
        {
            // Normal bindings already have compact labels. Older INIs may include spaces.
            foreach (char c in chord)
                if (Char.IsWhiteSpace(c))
                    return String.Join("+", Array.ConvertAll(chord.Split('+'), part => part.Trim()));
            return chord;
        }

        // Green and the right-hand switch position are reserved for confirmed results.
        // A click only requests a state change. Nothing here predicts what the game did.
        private sealed class FeatureRow
        {
            private readonly ContentControl row;
            private readonly RadioButton[] choices;
            private T Get<T>(string name) where T : FrameworkElement { return (T)row.Template.FindName(name, row); }

            public FeatureRow(Dashboard window, int index)
            {
                row = new ContentControl { Focusable = false, Template = (ControlTemplate)window.root.FindResource("Feature") };
                window.Find<StackPanel>("Rows").Children.Add(row);
                row.ApplyTemplate();
                if (index == 0) Get<Border>("Bar").BorderThickness = new Thickness(0);
                Get<Path>("Symbol").Data = Geometry.Parse(Symbols[index]);
                Get<Button>("Toggle").Click += delegate { window.Command(index); };

                if (index < 2) return;
                Get<Border>("Speeds").Visibility = Visibility.Visible;
                choices = new RadioButton[Multipliers.Length];
                for (int i = 0; i < choices.Length; i++)
                {
                    int multiplier = Multipliers[i];
                    bool instant = multiplier == 100;
                    var choice = new RadioButton {
                        Style = (Style)window.root.FindResource("Rate"),
                        Width = instant ? 102 : 41
                    };
                    choice.Click += delegate {
                        window.controller.SetRate(index - 2, multiplier);
                    };
                    choices[i] = choice;
                    Get<StackPanel>("Choices").Children.Add(choice);
                }
            }

            public void Localize(string label)
            {
                Get<TextBlock>("FeatureName").Text = label;
                if (choices == null) return;
                for (int i = 0; i < choices.Length; i++)
                {
                    bool instant = Multipliers[i] == 100;
                    var choice = choices[i];
                    choice.Content = instant ? Texts.Get("Ui.Instant") : Multipliers[i] + "×";
                    choice.ToolTip = instant ? Texts.Get("Ui.InstantTip", label) : Texts.Get("Ui.Rate", label, Multipliers[i]);
                    AutomationProperties.SetName(choice, (string)choice.ToolTip);
                }
            }

            public bool Update(Dashboard window, int index, string detail)
            {
                var c = window.controller;
                bool pending = c.Pending[index] && c.Ready;
                bool on = c.Ready && c.Enabled[index] && !pending;
                if (String.IsNullOrWhiteSpace(detail))
                    detail = !c.Ready ? c.Connection : Texts.Get(pending ? "Ui.Pending" : on ? "Ui.Enabled" : "Ui.Disabled");
                Get<TextBlock>("Shortcut").Text = CompactKey(c.Keys[index]);
                var state = Get<TextBlock>("Details");
                Label(state, detail);
                state.Foreground = window.ColorFor(pending ? "Wait" : on ? "Live" : "Muted");
                Get<Ellipse>("Lamp").Fill = window.ColorFor(pending ? "Wait" : on ? "Live" : "Rest");
                var button = Get<Button>("Toggle");
                button.IsEnabled = c.Ready;
                button.Tag = pending ? "wait" : on ? "on" : "off";
                // A yellow lamp can also mean restoration is still in progress
                // after the request was cleared. Clicking then turns it back on.
                string actionKey = pending ? (c.IsRequested(index) ? "Ui.CancelPending" : "Ui.ReEnable")
                                           : on ? "Ui.Disable" : "Ui.Enable";
                string action = Texts.Get(actionKey, Get<TextBlock>("FeatureName").Text);
                button.ToolTip = c.Ready ? action : detail;
                AutomationProperties.SetName(button, action);
                AutomationProperties.SetHelpText(button, detail ?? "");
                if (choices != null)
                    for (int i = 0; i < choices.Length; i++) choices[i].IsChecked = c.Rates[index - 2] == Multipliers[i];
                return on;
            }
        }

        // Choosing from lists also lets the user swap bindings already registered by this process.
        private sealed class KeyRow
        {
            private static readonly string[] Mods = { "Ctrl", "Alt", "Shift" };
            private readonly CheckBox[] modifiers = new CheckBox[Mods.Length];
            private readonly TextBlock caption;
            public readonly ComboBox MainKey;
            public KeyRow(Dashboard window, int index)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 59 };
                caption = new TextBlock { FontSize = 15, Width = 260, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(caption);
                for (int i = 0; i < Mods.Length; i++)
                {
                    var box = new CheckBox { Content = Mods[i], Width = 142, VerticalAlignment = VerticalAlignment.Center };
                    row.Children.Add(box);
                    modifiers[i] = box;
                }
                MainKey = new ComboBox { Style = (Style)window.root.FindResource("MainKey") };
                for (int i = 1; i <= 24; i++) MainKey.Items.Add("F" + i);
                for (char letter = 'A'; letter <= 'Z'; letter++) MainKey.Items.Add(letter.ToString());
                for (int i = 0; i < 10; i++) MainKey.Items.Add(i.ToString());
                row.Children.Add(MainKey);
                window.Find<StackPanel>("KeyRows").Children.Add(new Border {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(37, 60, 84)),
                    BorderThickness = new Thickness(0, 1, 0, 0), Child = row
                });
            }

            public void Localize(string label)
            {
                caption.Text = label;
                for (int i = 0; i < modifiers.Length; i++)
                    AutomationProperties.SetName(modifiers[i], Texts.Get("Ui.KeyPart", label, Mods[i]));
                AutomationProperties.SetName(MainKey, Texts.Get("Ui.KeyPart", label, Texts.Get("Ui.MainKey")));
            }

            public string Chord
            {
                get
                {
                    var result = new List<string>();
                    for (int i = 0; i < Mods.Length; i++)
                        if (modifiers[i].IsChecked == true) result.Add(Mods[i]);
                    result.Add(MainKey.SelectedItem as string);
                    return String.Join("+", result);
                }
                set
                {
                    string[] parts = CompactKey(value).ToUpperInvariant().Split('+');
                    for (int i = 0; i < Mods.Length; i++)
                        modifiers[i].IsChecked = Array.IndexOf(parts, Mods[i].ToUpperInvariant()) >= 0;
                    MainKey.SelectedItem = parts[parts.Length - 1];
                }
            }
        }

        private void LoadKeys(string[] keys)
        {
            editFailed = false;
            for (int i = 0; i < editors.Length; i++) editors[i].Chord = keys[i];
            Find<TextBlock>("SaveHint").Text = "";
        }

        private void SetEditing(bool edit)
        {
            EditingKeys = edit;
            Find<Grid>("Console").Visibility = edit ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("KeyEditor").Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
            if (edit)
            {
                LoadKeys(controller.Keys);
                editors[0].MainKey.Focus();
            }
            else Find<Button>("OpenKeys").Focus();
            Refresh();
        }

        private void ApplyKeys()
        {
            string[] keys = Array.ConvertAll(editors, delegate(KeyRow row) { return row.Chord; });
            string error = controller.ChangeKeys(keys);
            if (!String.IsNullOrEmpty(error))
            {
                editFailed = true;
                Find<TextBlock>("SaveHint").Text = error;
                return;
            }
            SetEditing(false);
        }

        // The menu can be localized and tested without publishing a shell notification.
        internal Forms.ContextMenuStrip TrayMenu
        {
            get
            {
                if (trayMenu != null) return trayMenu;
                trayMenu = new Forms.ContextMenuStrip();
                var items = trayMenu.Items;
                trayShow = items.Add("", null, delegate { RestoreFromTray(); });
                trayOff = items.Add("", null, delegate { Command(DisableAll); });
                items.Add(new Forms.ToolStripSeparator());
                trayExit = items.Add("", null, delegate { Close(); });
                Refresh();
                return trayMenu;
            }
        }

        private void OnWindowStateChanged(object sender, EventArgs args)
        {
            if (WindowState != WindowState.Minimized)
            {
                if (notification != null) notification.Visible = false;
                return;
            }
            if (!controller.Tray) return;
            try
            {
                if (notification == null)
                {
                    trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                    if (trayIcon == null) throw new InvalidOperationException(Texts.Get("Ui.NoIcon"));
                    notification = new Forms.NotifyIcon { Icon = trayIcon, ContextMenuStrip = TrayMenu };
                    notification.MouseClick += delegate(object source, Forms.MouseEventArgs e) {
                        if (e.Button == Forms.MouseButtons.Left) RestoreFromTray();
                    };
                }
                Refresh();
                notification.Visible = true;
                Hide();
            }
            catch (Exception ex)
            {
                DisposeTray();
                Journal.Write(Texts.Get("Ui.TrayFailed") + " " + ex.Message);
            }
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void DisposeTray()
        {
            if (notification != null)
            {
                notification.Visible = false;
                notification.Dispose();
                notification = null;
            }
            if (trayMenu != null) { trayMenu.Dispose(); trayMenu = null; }
            if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; }
        }
    }
}
