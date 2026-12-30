using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CarrierDeckTrainer
{
    // State carries stable keys and arguments. Only presentation resolves a language.
    internal static partial class Texts
    {
        static readonly Dictionary<string,string> zh = new Dictionary<string,string>();
        static readonly Dictionary<string,string> en = new Dictionary<string,string>();
        static readonly Dictionary<string,Dictionary<string,string>> resources =
            new Dictionary<string,Dictionary<string,string>> { {"zh-CN",zh}, {"en-US",en} };
        static volatile string current = "zh-CN";
        internal static string Language {
            get {return current;}
            set {current = value!=null && resources.ContainsKey(value) ? value : "zh-CN";}
        }
        internal static IEnumerable<string> Keys {get{return zh.Keys;}}
        static void Add(string id,string chinese,string english) {
            zh.Add(id,chinese); en.Add(id,english);
        }
        internal static string Get(string key,params object[] args) {
            return Format(Language,key,args);
        }
        static string Format(string language,string key,object[] args) {
            if (String.IsNullOrEmpty(key)) return key;
            string value;
            if ((!resources[language].TryGetValue(key,out value) || String.IsNullOrEmpty(value))
                && !zh.TryGetValue(key,out value)) return "—";
            return args==null || args.Length==0 ? value : String.Format(CultureInfo.GetCultureInfo(language),value,args);
        }
        // Only internal counters, validated key names and numeric error codes are arguments.
        internal static string Msg(string id,params object[] args) {
            return id+'\u001f'+String.Join("\u001f",args);
        }
        internal static string Resolve(string message) {return Resolve(message,Language);}
        internal static string Resolve(string message,string language) {
            if(String.IsNullOrEmpty(message))return message;
            int suffix=message.IndexOf('\u001e');
            if(suffix>=0)return Resolve(message.Substring(0,suffix),language)+" "+Resolve(message.Substring(suffix+1),language);
            int k=message.IndexOf('\u001f');
            if(k<0)return Format(language,message,null);
            return Format(language,message.Substring(0,k),message.Substring(k+1).Split('\u001f'));
        }
        internal static string Error(Exception ex,bool connect) {
            var tag=ex.Data["Trainer.Message"] as string;
            if(tag!=null && zh.ContainsKey(tag))return tag;
            var os=ex as System.ComponentModel.Win32Exception;
            if(os!=null)return Msg("Error.Win",os.NativeErrorCode);
            if(ex is UnauthorizedAccessException)return "Error.Permission";
            if(connect)return "Error.Connect";
            return ex is IOException ? "Error.Transient" : "Error.Verify";
        }
        static Texts() {
            Add("Game.None","游戏未运行","Game Not Running");
            Add("Game.Running","游戏运行中","Game Running");
            Add("Game.Detected","已检测到游戏","Game Detected");
            Add("Game.Multiple","检测到多个进程","Multiple Instances");
            Add("Conn.Wait","等待连接","Waiting for Connection");
            Add("Conn.Ready","已连接","Connected");
            Add("Conn.End","结算中","Results");
            Add("Conn.System","系统暂停","System Pause");
            Add("Conn.Pause","已暂停","Paused");
            Add("Conn.Switch","切换中","Switching");
            Add("Mode.Load","加载中","Loading");
            Add("Mode.Menu","主菜单","Main Menu");
            Add("Mode.Campaign","战役任务","Campaign");
            Add("Mode.Survival","生存模式","Survival");
            Add("Mode.Quick","快速游戏","Quick Game");
            Add("Hint.Start","请从 Steam 启动 Carrier Deck。","Start Carrier Deck from Steam.");
            Add("Hint.Multiple","仅支持一个 Carrier Deck 实例，已停止连接。","Only one instance of Carrier Deck can be running.");
            Add("Hint.Load","正在等待关卡初始化。","Waiting for the level to load.");
            Add("Hint.Menu","进入战役或生存模式后可操作。","Enter a campaign, quick game or survival level to use the trainer.");
            Add("Hint.Mode","正在确认游戏模式，暂不修改。","Waiting for a supported game mode. Changes are on hold.");
            Add("Hint.End","本局已结束，等待切换关卡。","Level ended. Waiting for the next level.");
            Add("Hint.System","简报或结算期间暂停修改。","Changes are on hold during briefings and results.");
            Add("Hint.Pause","游戏已暂停，所有局部加速均已暂停。","Game paused. All speed boosts are on hold.");
            Add("Hint.Play","黄色表示等待目标，绿色表示已核验。游戏重启后所有功能关闭。","Amber means waiting. Green means verified. Restarting the game turns all options off.");
            Add("Hint.Scene","等待新场景就绪。","Waiting for the new scene.");
            Add("Wait.Next","等待下一局","Waiting for next level");
            Add("Wait.Level","等待进入关卡","Waiting for a level");
            Add("Wait.Resume","等待继续游戏","Waiting to resume");
            Add("Wait.Restore","正在恢复原始伤害","Restoring original damage");
            Add("Hull.On","防护中 · {0} / {0}","Protected · {0} / {0}");
            Add("Hull.Check","正在确认来袭伤害","Checking incoming threats");
            Add("Fleet.On","战斗防护 · {0} 架","Combat protection · {0} aircraft");
            Add("Fleet.Wait","等待舰载机","Waiting for aircraft");
            Add("Fleet.Check","正在核对机队 {0}/{1}","Checking aircraft · {0}/{1}");
            Add("Work.On","整备中 · {0} 项","Servicing · {0}");
            Add("Work.Check","核对作业进度","Checking service progress");
            Add("Work.Wait","等待整备作业","Waiting for servicing");
            Add("Move.On","调动中 · {0} 项","Repositioning · {0}");
            Add("Move.Check","等待有效移动进度","Checking movement");
            Add("Move.Wait","等待调动指令","Waiting for movement orders");
            Add("Ground.Restore","正在恢复地勤原速","Restoring crew speed");
            Add("Ground.On","人员 {0} · 货车 {1}","Crew · {0}    Trucks · {1}");
            Add("Ground.Check","正在核对地勤导航","Checking crew routes");
            Add("Ground.Truck","核对货车行程","Checking truck routes");
            Add("Ground.Wait","等待地勤出发","Waiting for ground support");
            Add("Flight.On","起降中 · {0} 架","Taking off or landing · {0}");
            Add("Flight.Wait","等待起飞或着舰","Waiting for takeoff or landing");
            Add("Flight.Check","核对起降阶段","Checking flight phase");
            Add("Flight.Restore","正在恢复起降原速","Restoring flight speed");
            Add("Repair.On","损管作业中 · {0} 项","Damage control · {0}");
            Add("Repair.Wait","等待甲板维修或灭火","Waiting for repairs or firefighting");
            Add("Repair.Check","确认人员到位和维修进度","Checking repair progress");
            Add("Error.Permission","无法访问游戏，请检查双方运行权限。","Check that the trainer and game have the same access level.");
            Add("Error.Access","连接权限不足","Insufficient permissions");
            Add("Error.Version","不支持的游戏版本，请查看诊断日志。","Unsupported game version. See Diagnostics.");
            Add("Error.Unsafe","检测到多份游戏脚本，已停止连接。","Multiple copies of game scripts detected. Connection stopped.");
            Add("Error.Connect","等待游戏脚本载入或核对版本，详情见诊断日志。","Waiting for scripts or version checks. See Diagnostics for details.");
            Add("Error.Transient","等待游戏数据就绪","Waiting for game data");
            Add("Error.Verify","数据校验失败，请查看诊断日志","Check failed. See Diagnostics.");
            Add("Error.Win","系统错误 {0}，请查看诊断日志","Windows error {0}. See Diagnostics.");
            Add("Error.Duplicate","修改器正在运行，请查看任务栏或系统托盘。","The trainer is already running. Check the taskbar or system tray.");
            Add("Error.App","修改器已停止。请查看诊断日志。","The trainer stopped. See Diagnostics for details.");
            Add("Config.Read","无法读取设置，已使用默认值。","Could not load settings. Using defaults.");
            Add("Config.Write","保存失败，设置仅在本次运行中生效。","Settings could not be saved. Changes apply only to this session.");
            Add("Log.Refresh","刷新日志","Refresh");
            Add("Log.Title","诊断日志 · Carrier Deck 修改器","Diagnostics · Carrier Deck Trainer");
            Add("Log.None","暂无诊断记录。","No diagnostic entries yet.");
            Add("Log.Read","无法读取诊断日志。","Cannot read the diagnostic log.");
            Add("Log.Write","无法写入诊断日志。","Cannot write to the diagnostic log.");
            Add("Key.Count","请设置九个快捷键。","Assign all nine hotkeys.");
            Add("Key.Invalid","第 {0} 个快捷键格式无效。可用 F1 至 F24、字母或数字，前面可加 Ctrl、Alt、Shift。","Hotkey {0} is invalid. Use F1–F24, a letter or a digit with optional Ctrl, Alt or Shift.");
            Add("Key.Repeat","快捷键 {0} 重复，请更换。","Duplicate hotkey {0}. Choose another combination.");
            Add("Key.Closed","窗口已关闭，无法注册快捷键。","Cannot register hotkeys after the window closes.");
            Add("Key.Busy","快捷键 {0} 已被占用。","Hotkey {0} is in use.");
            Add("Key.Fail","快捷键 {0} 注册失败，系统错误 {1}。","Cannot register {0} (Windows error {1}).");
            Add("Key.None","未启用快捷键，请在设置中更换。","Hotkeys disabled. Change them in Hotkey Settings.");
            Add("Key.Retain","已保留原有快捷键。","Previous hotkeys retained.");
            AddUi();
        }
        static partial void AddUi();
    }
}
