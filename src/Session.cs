using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;

namespace CarrierDeckTrainer
{
    internal sealed class Snapshot
    {
        internal const int FeatureCount=7, All=(1<<FeatureCount)-1;
        internal string Status="Game.None", Connection="Conn.Wait", Version="—", Mode=null, Hint="Hint.Start";
        internal bool Ready,FullHealth;
        internal bool[] Enabled=new bool[FeatureCount],Pending=new bool[FeatureCount];
        internal string[] Detail=new string[FeatureCount];
        internal int Requested;
        internal static int Toggle(int current,int index) {
            if(index<0 || index>FeatureCount+1)return current;
            return index<FeatureCount ? current^(1<<index) : index==FeatureCount ? All : 0;
        }
        internal string Key {get{return String.Join("|",Status,Connection,Version,Mode,Hint,Ready,FullHealth,Requested,
            String.Join(",",Detail),String.Join(",",Enabled),String.Join(",",Pending));}}
        internal void Show(int i,bool ok,string message) {Enabled[i]=ok;Pending[i]=!ok;Detail[i]=message;}
    }

    internal sealed class Session : IDisposable
    {
        internal readonly Game Game;
        internal Operations Ops,Trucks;
        internal GroundCrew Crew;
        internal FlightOps Flights;
        internal DeckRepairOps Deck;
        Protection hull,fleet;
        readonly Action<string> log;
        string mode;
        readonly string[] errors=new string[Snapshot.FeatureCount];
        internal int HullCount {get{return hull==null?0:hull.Count;}}
        internal int FleetCount {get{return fleet==null?0:fleet.Count;}}
        internal Session(Process process,Action<string> write,Func<bool> cancel=null) {
            log=write;
            Game=new Game(process);
            if(cancel!=null)Game.Cancelled=cancel;
            try {Game.Bind();}catch {Game.Dispose();throw;}
            log("连接 CD.exe · 1.1.4 · 已验证运行时脚本与磁盘指纹");
        }
        void Finish() {
            if(Ops==null)return;
            log(String.Format("结束跟踪 · 舰载机回血 {0} 次，整备推进 {1} 次，地面推进 {2} 次，升降推进 {3} 次，地勤调速 {4} 次，货车推进 {5} 次，起降调速 {6} 次，损管推进 {7} 次",Ops.Healed,Ops.Accelerated,Ops.Advanced,Ops.LiftSteps,Crew.Applied,Trucks.Advanced,Flights.Advanced,Deck.Advanced));
            Game.ForgetPages();
            Ops=Trucks=null;Crew=null;Flights=null;Deck=null;hull=null;fleet=null;Game.Scene=Game.Timer=0;
            Array.Clear(errors,0,errors.Length);
        }
        long[] Threats() {
            var manager=Game.Instance("MissionManager");
            if(manager==0)throw new IOException("等待任务队列就绪");
            return Game.Items(manager,"_enemyMissionQueue");
        }
        internal Snapshot Poll(int mask,int prepare,int move,int ground,int flight=10,int deck=10) {
            var g=Game;
            if(!g.Bound)throw new IOException("脚本已卸载，等待重新连接");
            var view=new Snapshot{Status="Game.Running",Connection="Conn.Ready",Version="1.1.4",Mode="Mode.Load",Hint="Hint.Load",Requested=mask};
            long level=g.Instance("LevelManager");
            long timer=level==0?0:g.Link(level,"_levelTimer");
            if(Ops!=null && (level!=g.Scene || timer!=g.Timer)) {
                if(g.Current())throw new IOException("场景状态读取中");
                Finish();
            }
            if(level==0 || !g.Is(timer,"GameTimer")) {
                if(g.Instance("MenuScreenManager")!=0) {view.Mode="Mode.Menu";view.Hint="Hint.Menu";}
                for(int i=0;i<Snapshot.FeatureCount;i++)view.Detail[i]=(mask&(1<<i))!=0?"Wait.Next":"Wait.Level";
                return view;
            }
            if(Ops==null) {
                g.IndexTypes();
                long template=g.Link(level,"_levelTemplate"),quick=g.Link(level,"_quickGameModeTemplate");
                if(template!=0 && quick==0 && g.Is(template,"CampaignLevelTemplate"))mode="Mode.Campaign";
                else if(template==0 && g.Is(quick,"QuickGameModeTemplate"))mode=g.Flag(quick,"_endless")?"Mode.Survival":"Mode.Quick";
                else {view.Hint="Hint.Mode";return view;}
                if(g.Instance("UnitManager")==0||g.Instance("MissionManager")==0||g.Instance("CrewManager")==0)return view;
                g.Scene=level;g.Timer=timer;
                Ops=new Operations(g);Trucks=new Operations(g,true);Crew=new GroundCrew(g);
                Flights=new FlightOps(g); Deck=new DeckRepairOps(g);
                hull=new Protection(g,true);fleet=new Protection(g,false);
                log("已识别 "+mode+" · 飞机 "+Ops.Aircraft().Count+" 架 · 航母上限 "+g.Number(level,"_maxCarrierHealth"));
            }
            bool paused=g.Flag(level,"_isGamePaused");
            int hp=g.Number(level,"_carrierHealth"),max=g.Number(level,"_maxCarrierHealth");
            view.FullHealth=(max==10 || max==20) && hp==max;
            bool expired=hp<=0;
            bool systemPause=paused && g.Number(level,"_currentPauseType")==0;
            bool ended=expired || systemPause;
            view.Mode=mode;
            view.Connection=expired?"Conn.End":systemPause?"Conn.System":paused?"Conn.Pause":"Conn.Ready";
            view.Ready=!ended;
            view.Hint=expired?"Hint.End":systemPause?"Hint.System":paused?"Hint.Pause":"Hint.Play";
            int requested=ended?0:mask;
            if(requested!=0) {
                try{g.Prepare();}catch(Exception e){
                    log("连接权限 · "+e.Message);view.Hint="Error.Permission";view.Requested=0;
                    for(int i=0;i<Snapshot.FeatureCount;i++)view.Detail[i]="Error.Access";
                    return view;
                }
            }
            long[] queue=null;
            HashSet<long> planes=null;
            for(int i=0;i<Snapshot.FeatureCount;i++) {
                int bit=1<<i;
                bool on=(requested&bit)!=0;
                try {
                    if(i<2) {
                        var guard=i==0?hull:fleet;
                        if(!on && guard.Count==0){view.Detail[i]=errors[i];continue;}
                        if(on && i==0 && ((max!=10 && max!=20) || hp>max))throw new InvalidDataException("不支持的航母上限");
                        if(queue==null)queue=Threats();
                        if(i==1 && on && (g.Field("FloatRange","_min")!=16||g.Field("FloatRange","_max")!=20))
                            throw new InvalidDataException("交战参数不匹配");
                        if(!on) {
                            guard.Release(queue,log);
                            if(guard.Count>0)view.Show(i,false,"Wait.Restore");
                            else view.Detail[i]=errors[i];
                            continue;
                        }
                        if(i==1)planes=Ops.Aircraft();
                        int verified=guard.Apply(queue,true);
                        if(i==0) {
                            if(hp<max)g.RestoreHP(hp,max);
                            bool ready=g.Number(level,"_carrierHealth")==max && verified==queue.Length;
                            view.Show(0,ready,ready?Texts.Msg("Hull.On",max):"Hull.Check");
                        } else {
                            int count=Ops.Fleet(planes,paused);
                            bool ready=count>0 && count==planes.Count && verified==queue.Length;
                            view.Show(1,ready,ready?Texts.Msg("Fleet.On",count):planes.Count==0?"Fleet.Wait":Texts.Msg("Fleet.Check",count,planes.Count));
                        }
                    } else if(i==2) {
                        if(!on){Ops.ResetService();view.Detail[i]=errors[i];continue;}
                        int active=Ops.Service(prepare,paused);
                        view.Show(2,active>0,paused?"Wait.Resume":active>0?Texts.Msg("Work.On",active):Ops.Working>0?"Work.Check":"Work.Wait");
                    } else if(i==3) {
                        if(!on){Ops.ResetMove();view.Detail[i]=errors[i];continue;}
                        if(planes==null)planes=Ops.Aircraft();
                        int active=Ops.Movement(planes,move,paused);
                        view.Show(3,active>0,paused?"Wait.Resume":active>0?Texts.Msg("Move.On",active):Ops.Moving>0?"Move.Check":"Move.Wait");
                    } else if(i==4) {
                        if(!on || paused) {
                            Trucks.ResetMove();
                            if(on && paused)Crew.Ready();
                            if(!on && Crew.Count!=0)Crew.Release();
                            if(on)view.Show(4,false,"Wait.Resume");
                            else if(Crew.Count!=0)view.Show(4,false,"Ground.Restore");
                            else view.Detail[4]=errors[i];
                            continue;
                        }
                        int persons=Crew.Update(ground);
                        int cars=Trucks.Movement(Trucks.Units(true),ground,false);
                        bool active=persons+cars>0;
                        string status=active?Texts.Msg("Ground.On",persons,cars):Crew.Waiting?"Ground.Check":
                            Trucks.Moving>0?"Ground.Truck":"Ground.Wait";
                        view.Show(4,active,status);
                    } else if(i==5) {
                        if(!on) {
                            Flights.Reset();
                            if(Flights.Count>0)view.Show(i,false,"Flight.Restore");
                            else view.Detail[i]=errors[i];
                            continue;
                        }
                        int active=Flights.Update(flight,paused);
                        view.Show(i,active>0,paused?"Wait.Resume":active>0?Texts.Msg("Flight.On",active):
                            Flights.Moving>0?"Flight.Check":"Flight.Wait");
                    } else {
                        if(!on){Deck.Reset();view.Detail[i]=errors[i];continue;}
                        int active=Deck.Update(deck,paused);
                        view.Show(i,active>0,paused?"Wait.Resume":active>0?Texts.Msg("Repair.On",active):
                            Deck.Working>0?"Repair.Check":"Repair.Wait");
                    }
                    if(on)errors[i]=null;
                } catch(Exception ex) {
                    string message=Texts.Error(ex,false);
                    if(errors[i]!=message)log("功能 "+(i+1)+" · "+ex.Message);
                    errors[i]=message;
                    view.Enabled[i]=false;view.Pending[i]=on;view.Detail[i]=message;
                    if(ex is InvalidDataException || ex is System.ComponentModel.Win32Exception) {
                        view.Requested&=~bit;view.Pending[i]=false;
                    }
                }
            }
            if(!g.Current())return new Snapshot{Status="Game.Running",Connection="Conn.Switch",Hint="Hint.Scene",Requested=mask};
            return view;
        }
        public void Dispose() {
            try {
                for(int i=0;i<5 && Flights!=null && Flights.Count>0 && !Game.Process.HasExited && Game.Current();i++) {
                    try{Flights.Reset();}catch(Exception ex){log("起降恢复暂缓 · "+ex.Message);}
                    if(Flights.Count>0)Thread.Sleep(15);
                }
                if(Flights!=null && Flights.Count>0)log("起降原速未核实 "+Flights.Count+" 项");
                for(int i=0;i<=35 && Crew!=null && Crew.Count>0 && !Game.Process.HasExited && Game.Current();i++) {
                    try{Crew.Release(i==35);}catch(Exception ex){log("地勤恢复暂缓 · "+ex.Message);}
                    if(Crew.Count>0)Thread.Sleep(20);
                }
                if(Crew!=null && Crew.Count>0)log("地勤原速未核实 "+Crew.Count+" 项");
                for(int i=0;i<4 && Ops!=null && HullCount+FleetCount>0 && !Game.Process.HasExited;i++) {
                    if(!Game.Current())break;
                    try {var queue=Threats(); hull.Release(queue,log);fleet.Release(queue,log);}
                    catch(Exception e){log("恢复时队列变化 · "+e.Message);}
                    if(HullCount+FleetCount>0)Thread.Sleep(20);
                }
                if(HullCount+FleetCount>0)log("无法核实的原任务字段数 "+(HullCount+FleetCount)+"，停止访问失效对象。");
                Finish();
            }finally{Game.Dispose();}
        }
    }
}
