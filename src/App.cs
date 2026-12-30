using System;
using System.Diagnostics;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;

[assembly: AssemblyTitle("Carrier Deck 修改器")]
[assembly: AssemblyProduct("Carrier Deck 修改器")]
[assembly: AssemblyVersion("0.9.2.0")]
namespace CarrierDeckTrainer
{
    internal sealed class Controller : IDisposable
    {
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly Preferences preferences=Preferences.Load();
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly object gate=new object();
        volatile bool stopping;
        Thread worker;
        Snapshot snapshot=new Snapshot();
        HotKeys hot;
        HotKeys.Scope hotScope;
        Dashboard window;
        string keyError,editError;
        string[] localized = new string[Snapshot.FeatureCount];
        public Controller(){Texts.Language=preferences.Language;}
        public string Language {
            get{return preferences.Language;}
            set {
                if(value==preferences.Language || (value!="en-US" && value!="zh-CN"))return;
                preferences.Language=Texts.Language=value;
                preferences.Save();
                Journal.Write("界面语言 "+value);
                if(Journal.Translate!=null)Journal.Translate();
                Refresh();
            }
        }
        public string KeyEditError {get{return Texts.Resolve(editError);}}
        int requested, revision;
        public event Action Changed;
        public string Status {get{return Texts.Resolve(snapshot.Status);}}
        public string Connection {get{return Texts.Resolve(snapshot.Connection);}}
        public string Version {get{return snapshot.Version;}}
        public string Mode {get{return Texts.Resolve(snapshot.Mode)??"—";}}
        public string Hint {get{return Texts.Resolve(keyError??preferences.Notice??snapshot.Hint);}}
        internal bool ManuallyPaused {get{return snapshot.Ready && snapshot.Connection=="Conn.Pause";}}
        internal bool PausedAtFullHealth {get{return ManuallyPaused && snapshot.FullHealth;}}
        public bool Ready {get{return snapshot.Ready;}}
        HotKeys.Scope CurrentScope {get{lock(gate)return HotKeys.ScopeFor(Ready,requested);}}
        public bool CanDisableAll {get{return CurrentScope!=HotKeys.Scope.None;}}
        public bool IsRequested(int index) {return (snapshot.Requested & (1<<index))!=0;}
        public bool[] Enabled {get{return snapshot.Enabled;}}
        public bool[] Pending {get{return snapshot.Pending;}}
        public string[] Detail {get{return localized;}}
        public int[] Rates {get{return preferences.Rates;}}
        public string[] Keys {get{return preferences.Keys;}}
        public bool Sound {get{return preferences.Sound;} set{preferences.Sound=value;}}
        public bool Pin {get{return preferences.Pin;} set{preferences.Pin=value;}}
        public bool Tray {get{return preferences.Tray;} set{preferences.Tray=value;}}
        public void ShowLog(){Journal.Show();}
        public void Save(){string previous=preferences.Notice;preferences.Save();if(previous!=preferences.Notice)Refresh();}
        void Refresh(){
            for(int i=0;i<localized.Length;i++)localized[i]=Texts.Resolve(snapshot.Detail[i]);
            if(Changed!=null)Changed();
        }
        public void Act(int index){
            if(stopping)return;
            bool adding;
            lock(gate){
                if(!HotKeys.Allows(HotKeys.ScopeFor(Ready,requested),index))return;
                int old=requested;
                requested=Snapshot.Toggle(old,index);
                adding=(requested & ~old)!=0;
                revision++;
                Journal.Write("请求 "+Keys[index]+" · 功能位 "+Convert.ToString(requested,2).PadLeft(Preferences.FeatureCount,'0'));
            }
            wake.Set();
            if(!Ready){UpdateHotKeys();Refresh();}
            if(Sound)try{(adding?SystemSounds.Asterisk:SystemSounds.Beep).Play();}catch{}
        }
        public void SetRate(int index,int multiplier){
            if(!Pacing.ValidRate(multiplier) || index<0 || index>=Rates.Length)return;
            lock(gate){Rates[index]=multiplier;revision++;}
            Save();wake.Set();Refresh();
            Journal.Write(("F"+(index+3))+"倍率 "+(multiplier==100?"近瞬":multiplier+"×"));
        }
        public string ChangeKeys(string[] keys){
            var test=hot??MakeKeys();
            string error;
            try{error=test.Set(keys,CurrentScope,true);}finally{if(hot==null)test.Dispose();}
            if(error==null){preferences.Keys=(string[])keys.Clone();keyError=null;Save();Refresh();}
            editError=error;
            return KeyEditError;
        }
        HotKeys MakeKeys() { return new HotKeys(window,delegate(int i){if(!window.EditingKeys)Act(i);}); }
        void UpdateHotKeys(){
            var scope=CurrentScope;
            if(scope==hotScope)return;
            hotScope=scope;
            if(scope==HotKeys.Scope.None){
                if(hot!=null)hot.Dispose();
                hot=null;keyError=null;
                return;
            }
            if(hot==null)hot=MakeKeys();
            keyError=hot.Set(Keys,scope);
            Journal.Write(Texts.Resolve(keyError,"zh-CN")??(scope==HotKeys.Scope.DisableOnly
                ?"仅保留全部关闭快捷键 "+Keys[Preferences.KeyCount-1]:"已注册快捷键 "+string.Join("、",Keys)));
        }
        public void Start(Dashboard owner) {
            window=owner;
            if(!String.IsNullOrEmpty(preferences.MigrationNotice))Journal.Write(preferences.MigrationNotice);
            Journal.Write("启动修改器 · 所有功能默认关闭");
            worker=new Thread(Watch){IsBackground=true,Name="CarrierDeck"};
            worker.Start();
        }
        void Present(Snapshot next) {
            if(stopping || ui.HasShutdownStarted)return;
            ui.BeginInvoke(new Action(delegate{
                if(stopping)return;
                snapshot=next;
                UpdateHotKeys();
                Refresh();
            }));
        }
        void Reset(){lock(gate){requested=0;revision++;}}
        void Watch(){
            Session session=null;
            string prior=null,problem=null;
            int faults=0;
            try {
                while(!stopping) {
                    int interval=850;
                    var next=new Snapshot();
                    try {
                        if(session!=null && session.Game.Process.HasExited) {
                            Reset();session.Dispose();session=null;Journal.Write("游戏已退出，清除本次连接。");
                        }
                        if(session==null) {
                            var games=Process.GetProcessesByName("CD");
                            if(games.Length==1) {
                                Reset();
                                try{session=new Session(games[0],Journal.Write,delegate{return stopping;});}
                                catch{games[0].Dispose();throw;}
                            }else if(games.Length>1) {
                                foreach(var game in games)game.Dispose();
                                next.Status="Game.Multiple";next.Hint="Hint.Multiple";
                            }
                        }
                        if(session!=null){
                            int mask,a,b,c,f,d,seq;
                            lock(gate){mask=requested;a=Rates[0];b=Rates[1];c=Rates[2];f=Rates[3];d=Rates[4];seq=revision;}
                            next=session.Poll(mask,a,b,c,f,d);
                            lock(gate){if(seq==revision)requested=next.Requested;}
                            bool active=session.Ops!=null && (session.Ops.Moving>0 || session.Ops.Working>0 || session.Trucks.Moving>0 || session.Crew.Count>0 || session.Flights.Moving>0 || session.Flights.Count>0 || session.Deck.Working>0);
                            interval=!next.Ready?400:mask==0&&!active?260:next.Connection=="Conn.Pause"?115:active?12:45;
                            faults=0;problem=null;
                        }
                    }catch(Exception e) {
                        next=new Snapshot{Status="Game.Detected",Connection="Conn.Wait",Hint=Texts.Error(e,true)};
                        if(e.Message!=problem){Journal.Write("连接提示 · "+e.Message);problem=e.Message;}
                        if(session!=null && (++faults>=3 || session.Game.Process.HasExited)) {
                            Reset();try{session.Dispose();}catch{}session=null;
                        }
                        interval=session==null?4000:200;
                    }
                    // A transient read failure can preserve requests until the session
                    // is discarded. Publish that change even if the error text repeats.
                    if(!next.Ready)lock(gate)next.Requested=requested;
                    string key=next.Key;
                    if(key!=prior) {
                        Journal.Write((Texts.Resolve(next.Mode,"zh-CN")??"—")+" · "+Texts.Resolve(next.Connection,"zh-CN")+" · "+string.Join(" / ",Array.ConvertAll(next.Detail,m=>Texts.Resolve(m,"zh-CN"))));
                        Present(next);prior=key;
                    }
                    wake.WaitOne(interval);
                }
            }finally{if(session!=null)try{session.Dispose();}catch(Exception e){Journal.Write("断开 · "+e.Message);}}
        }
        public void Dispose(){
            if(stopping)return;
            stopping=true;
            if(hot!=null)hot.Dispose();
            wake.Set();
            if(worker!=null)worker.Join();
            wake.Dispose();
            Journal.Write("修改器已关闭");
        }
    }
    internal static class Program
    {
        [STAThread] static void Main(){
            bool first;
            using(var guard=new Mutex(true,@"Local\CarrierDeckTrainer-580720",out first)){
                if(!first){Texts.Language=Preferences.Load().Language;MessageBox.Show(Texts.Get("Error.Duplicate"),Texts.Get("Ui.Title"));return;}
                try{
                    var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                    using(var c=new Controller()){
                        var window=new Dashboard(c);
                        window.SourceInitialized+=delegate{c.Start(window);};
                        app.Run(window);
                    }
                }catch(Exception e){
                    Journal.Write("程序已停止 · "+e.Message);
                    MessageBox.Show(Texts.Get("Error.App"),Texts.Get("Ui.Title"));
                }
            }
        }
    }
}
