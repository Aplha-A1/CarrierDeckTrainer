namespace CarrierDeckTrainer
{
    internal static partial class Texts
    {
        static partial void AddUi()
        {
            Add("Ui.Title", "Carrier Deck 修改器", "Carrier Deck Trainer");
            Add("Ui.Chinese", "简体中文", "Simplified Chinese");
            Add("Ui.English", "英文", "English");
            Add("Ui.Pin", "窗口置顶", "Always on Top");
            Add("Ui.Unpin", "取消窗口置顶", "Turn Off Always on Top");
            Add("Ui.Minimize", "最小化", "Minimize");
            Add("Ui.Close", "关闭修改器", "Close Trainer");
            Add("Ui.Version", "游戏版本", "Game Version");
            Add("Ui.Mode", "当前模式", "Game Mode");
            Add("Ui.Enabled", "已开启", "Enabled");
            Add("Ui.Disabled", "已关闭", "Disabled");
            Add("Ui.Pending", "等待目标", "Waiting for Target");
            Add("Ui.Options", "功能控制", "Trainer Options");
            Add("Ui.Carrier", "航母无限生命", "Unlimited Carrier Health");
            Add("Ui.Aircraft", "舰载机无限生命", "Unlimited Aircraft Health");
            Add("Ui.Service", "快速整备", "Fast Servicing");
            Add("Ui.Move", "快速调动", "Fast Repositioning");
            Add("Ui.Ground", "快速地勤", "Fast Ground Support");
            Add("Ui.Flight", "快速起降", "Fast Takeoff & Landing");
            Add("Ui.Repair", "快速甲板维修", "Fast Deck Repair");
            Add("Ui.EnableAll", "全部开启", "Enable All");
            Add("Ui.DisableAll", "全部关闭", "Disable All");
            Add("Ui.CancelAll", "取消所有等待中的请求", "Cancel all pending requests");
            Add("Ui.CancelPending", "取消等待 · {0}", "Cancel pending request for {0}");
            Add("Ui.ReEnable", "重新开启{0}", "Re-enable {0}");
            Add("Ui.Enable", "开启{0}", "Enable {0}");
            Add("Ui.Disable", "关闭{0}", "Disable {0}");
            Add("Ui.Rate", "{0} · {1} 倍", "{0} · {1}×");
            Add("Ui.Instant", "近乎瞬间", "Near Instant");
            Add("Ui.InstantTip", "{0} · 近乎瞬间，仍保留必要处理时间", "{0} · Near Instant allows time for required game events.");
            Add("Ui.ResetHint", "游戏重新启动后，所有功能默认关闭。", "All options turn off when you restart the game.");
            Add("Ui.Sound", "提示音", "Sound Effects");
            Add("Ui.Tray", "最小化到托盘", "Minimize to Tray");
            Add("Ui.Diagnostics", "诊断日志", "Diagnostics");
            Add("Ui.Hotkeys", "快捷键设置", "Hotkey Settings");
            Add("Ui.KeyHint", "快捷键在其他窗口也能生效。建议为字母和数字搭配修饰键。",
                "Hotkeys work in other apps too. Use a modifier with letters and numbers.");
            Add("Ui.Action", "功能", "Action");
            Add("Ui.Modifiers", "修饰键", "Modifiers");
            Add("Ui.MainKey", "主键", "Main Key");
            Add("Ui.KeyPart", "{0} · {1}", "{0} · {1}");
            Add("Ui.Defaults", "恢复默认快捷键", "Restore Defaults");
            Add("Ui.Cancel", "取消", "Cancel");
            Add("Ui.Save", "保存快捷键", "Save Hotkeys");
            Add("Ui.Show", "显示修改器", "Show Trainer");
            Add("Ui.Exit", "退出修改器", "Exit Trainer");
            Add("Ui.Summary", "{0}  ·  已开启 {1} / {2}", "{0}  ·  {1} / {2} enabled");
            Add("Ui.NoWindow", "缺少界面资源 Window.xaml。", "The Window.xaml resource is missing.");
            Add("Ui.NoIcon", "缺少托盘图标。", "The tray icon is missing.");
            Add("Ui.TrayFailed", "无法最小化到托盘，已保留任务栏窗口。", "Could not minimize to the tray. The window is still on the taskbar.");
        }
    }
}
