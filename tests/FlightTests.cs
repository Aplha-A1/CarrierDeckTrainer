// TestFlight.ps1 builds Flight.cs against this local object graph. No DLLs,
// game sessions, real memory addresses, window controls or user settings.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CarrierDeckTrainer
{
    internal sealed partial class Game
    {
        readonly Dictionary<long,Dictionary<string,object>> fields=new Dictionary<long,Dictionary<string,object>>();
        readonly Dictionary<long,long> ptr=new Dictionary<long,long>();
        readonly Dictionary<long,int> number=new Dictionary<long,int>();
        readonly Dictionary<long,float> single=new Dictionary<long,float>();
        readonly Dictionary<long,string> names=new Dictionary<long,string>();
        long alloc=0x100000;
        long New(string type) {
            long id=alloc;alloc+=4096;
            fields[id]=new Dictionary<string,object>{{"type",type}};
            ptr[id+16]=1;
            return id;
        }
        internal object this[long id,string field] {
            get {return fields[id][field];}
            set {fields[id][field]=value;}
        }
        long Relative(long slot){long id=New("local");ptr[slot]=id-slot;return id;}
        const int ClassName=0x50;
        internal readonly long Scene,Timer,Units,Jobs,Task,Pre,Mission,Site,Destination,Parking;
        internal readonly List<long> Planes=new List<long>();
        internal int VerifiedWrites,TimerWrites,StunWrites;
        internal bool LostTimerReply,LostSpeedReply,LostRestore,LostController,Unlinked;
        internal long ThrowId;
        internal float Racing;
        internal readonly Dictionary<long,long> Drives=new Dictionary<long,long>();
        internal Game(int kind) {
            Scene=New("LevelManager");Timer=New("GameTimer");Units=New("UnitManager");Jobs=New("MissionManager");
            Site=New(FlightOps.Vertical(kind)?"HelicopterBay":"Catapult");
            Destination=New(FlightOps.Vertical(kind)?"HelicopterBay":"LandingStrip");
            Parking=New("ParkingBay");Mission=New("Mission");Task=New("GameTimer");Pre=New("GameTimer");
            this[Site,"_launchProcess"]=0L;
            this[Scene,"_isGamePaused"]=false;this[Timer,"_elapsedTime"]=12f;
            this[Units,"_units"]=Planes;
            this[Jobs,"_inboundMissionQueue"]=new List<long>();
            this[Jobs,"_outboundMissionQueue"]=new List<long>{Mission};
            this[Mission,"_assignedUnits"]=Planes;this[Mission,"_currentMissionState"]=1;
            this[Mission,"_prelaunchTimer"]=Pre;this[Mission,"_currentTimer"]=Task;
            this[Mission,"_requiredUnitType"]=kind;
            foreach(long t in new[]{Pre,Task}) {
                this[t,"_started"]=false;this[t,"_paused"]=false;this[t,"_useUnscaledTime"]=false;
                this[t,"_elapsedTime"]=0f;this[t,"_duration"]=t==Task?30f:kind==5 || kind==10?18f:FlightOps.Vertical(kind)?13f:10f;
            }
        }
        internal sealed class Plane
        {
            internal readonly long Unit,Damage,Controller,Move,Wrapper,Drive,Native;
            readonly long[] current=new long[2],nodes=new long[2];
            readonly Game g;
            internal Plane(Game game,int type) {
                g=game;
                Unit=g.New("Unit");Damage=g.New("UnitDestructionController");Move=g.New("PathedMovementAction");
                Controller=g.New("UnitAnimationController");
                g.Planes.Add(Unit);
                g[Unit,"_unitType"]=type;g[Unit,"_mission"]=g.Mission;g[Unit,"_isGrounded"]=true;
                g[Unit,"_currentRegion"]=g.Site;g[Unit,"_lastRegion"]=g.Site;g[Unit,"_isBeingDestroyed"]=false;
                g[Unit,"_unitAnimationController"]=Controller;g[Unit,"_unitDestructionController"]=Damage;
                g[Unit,"_movementAction"]=Move;
                foreach(long id in new[]{Damage,Controller,Move})g[id,"_unit"]=Unit;
                g[Move,"_isMoving"]=false;g[Move,"_movementRoutine"]=0L;g[Move,"_stunTimer"]=0f;
                g[Damage,"_canCrash"]=false;
                g[Controller,"_waitForWarmup"]=type==7 || type==9;g[Controller,"_turbulenceRoutine"]=0L;
                Wrapper=g.New("Animator");g[Controller,"_animator"]=Wrapper;
                long table=g.New("table"),klass=g.New("class");
                g.ptr[Wrapper]=table;g.ptr[table]=klass;
                g.ptr[klass+ClassName]=klass+1000;g.names[klass+1000]="Animator";
                g.ptr[klass+0x58]=klass+1200;g.names[klass+1200]="UnityEngine";
                Native=g.New("native");g.ptr[Wrapper+16]=Native;g.ptr[Native+40]=Wrapper;
                foreach(long offset in new long[]{8,0xdc,0xc8,0x2a9})g.number[Native+offset]=1;
                g.number[Native+0x3e8]=0;g.single[Native+0x2a4]=1;
                long graph=g.New("graph"),state=g.New("state");
                Drive=g.New("drive");g.Drives[Drive]=Unit;
                g.ptr[Native+0x418]=graph;g.ptr[graph+0xf0]=Drive;g.ptr[graph+0xf8]=state;
                g.number[state+44]=0;g.single[Drive]=1;
                g.ptr[Native+0xb8]=1;g.ptr[Native+0x2c0]=1;
                long arr=g.New("array"),ctrl=g.New("ctrl"),def=g.New("definition"),live=g.New("live");
                g.ptr[Native+0x2b0]=arr;g.ptr[arr]=ctrl;
                g.ptr[ctrl+0xe8]=def;g.ptr[ctrl+0xf8]=live;
                g.number[def]=g.number[live]=3;
                long layers=g.Relative(def+8),machines=g.Relative(def+24),states=g.Relative(live+8);
                for(int i=0;i<2;i++) {
                    g.number[g.Relative(layers+8*i)]=i;
                    long machine=g.Relative(machines+8*i);
                    g.number[machine]=6;current[i]=g.Relative(states+8*i);
                    g.number[current[i]+16]=0;
                    nodes[i]=g.Relative(g.Relative(machine+8));
                    ClipAt(i,Idle,-697499044,0,1);
                }
            }
            internal float Speed {get{return g.single[Drive];} set{g.single[Drive]=value;}}
            internal void ClipAt(int layer,int key,int path,float progress,float length) {
                g.number[nodes[layer]+0x30]=key;
                g.number[nodes[layer]+0x34]=g.number[nodes[layer]+0x38]=path;
                g.single[current[layer]+0x2c]=progress;g.single[current[layer]+0x3c]=length;
            }
            internal void Progress(float progress){g.single[current[1]+0x2c]=progress;}
            internal void Depart(bool warm=false) {
                g[Unit,"_isGrounded"]=false;g[Unit,"_currentRegion"]=0L;
                g[g.Mission,"_currentMissionState"]=2;g[g.Pre,"_started"]=true;
                g[g.Jobs,"_inboundMissionQueue"]=new List<long>{g.Mission};
                g[g.Jobs,"_outboundMissionQueue"]=new List<long>();
                if(warm)ClipAt(0,WarmUp,1130222415,.01f,3);
                else {g[Controller,"_turbulenceRoutine"]=1L;ClipAt(1,Launch,2099838080,.01f,22.917f);}
            }
            internal void Reserve() {
                g[Unit,"_currentRegion"]=g.Destination;g[Unit,"_lastRegion"]=g.Destination;
                g[Unit,"_isGrounded"]=false;g[Unit,"_mission"]=0L;
                g[Controller,"_turbulenceRoutine"]=0L;
            }
            internal void Land() {
                Reserve();
                g[Damage,"_canCrash"]=true;g[Controller,"_turbulenceRoutine"]=1L;
                ClipAt(1,Landing,186833713,.02f,7);
            }
            internal void Touch() {
                g[Unit,"_isGrounded"]=true;g[Controller,"_turbulenceRoutine"]=0L;
                g[Move,"_stunTimer"]=3f;Progress(.8f);
            }
        }

        internal string Type(long id){return fields.ContainsKey(id)?(string)this[id,"type"]:"";}
        internal bool Is(long id,string type){return Type(id)==type;}
        internal long Instance(string type){return type=="UnitManager"?Units:Jobs;}
        internal bool Current(){return true;}
        internal long Link(long id,string field){return LostController && field=="_unitAnimationController"?0L:(long)this[id,field];}
        internal int Number(long id,string field){return (int)this[id,field];}
        internal float Value(long id,string field){return (float)this[id,field];}
        internal bool Flag(long id,string field){return (bool)this[id,field];}
        internal long[] Items(long id,string field){return ((List<long>)this[id,field]).ToArray();}
        internal long Ptr(long p){
            long v;
            if(!ptr.TryGetValue(p,out v))return 0;
            if(dropGraph!=0 && dropGraph==v){dropGraph=0;return 0;}
            return v;
        }
        int Int(long p){if(p==ThrowId)throw new System.IO.IOException();return number[p];}
        string Name(long p){return names[p];}
        float Single(long p){return single[p];}
        internal byte[] Bytes(long p,int n){return LostController && !Unlinked?null:BitConverter.GetBytes(Unlinked?0:Ptr(p));}
        internal bool UpdateValue(long id,string type,string field,float old,float next) {
            if(id!=Pre || type!="GameTimer" || field!="_elapsedTime" || old!=Value(id,field) ||
                !(next>old && next<Value(id,"_duration")))throw new Exception("Invalid prelaunch write");
            this[id,field]=next;TimerWrites++;return !LostTimerReply;
        }
        bool Change(long id,string type,string field,byte[] before,byte[] after) {
            float next=BitConverter.ToSingle(after,0);
            if(!Is(id,type) || type!="PathedMovementAction" || field!="_stunTimer" ||
                BitConverter.ToSingle(before,0)!=Value(id,field) || !(next>0 && next<Value(id,field)))throw new Exception("Invalid input lock write");
            this[id,field]=next;StunWrites++;return true;
        }
        static class Process {internal static bool HasExited{get{return false;}}}
        const int reader=1,writer=2;
        struct Region {internal int Protect,State,Type;internal long Start,Length;}
        int VirtualQueryEx(int token,long p,out Region info,int n) {
            if(Racing>0){single[p]=Racing;Racing=0;}
            info=new Region{Protect=4,Type=0x20000,State=0x1000,Start=p,Length=4096};
            if(LostRestore)return 0;
            return n;
        }
        bool WriteProcessMemory(int token,long p,byte[] data,int n,out long written) {
            float target=BitConverter.ToSingle(data,0);
            if(token!=writer || !Drives.ContainsKey(p) || n!=4 || target<1 || target>20)throw new Exception("Invalid local playback write");
            single[p]=target;written=n;
            if(LostSpeedReply){LostSpeedReply=false;LostRestore=true;dropGraph=p;}
            return true;
        }
        long dropGraph;
    }
    internal static class FlightTests
    {
        static int checks;
        static void Expect(bool ok,string why) {checks++;if(!ok)throw new Exception(why);}
        static void Cycle(int type,int rate) {
            var g=new Game(type);var p=new Game.Plane(g,type);var op=new FlightOps(g);
            var lines=new List<string>();var probe=new FlightProbe(g,lines.Add);
            probe.Sample(0);
            Expect(op.Update(rate,false)==0 && p.Speed==1,"ground idle");
            if(type==7 || type==9) {
                p.Depart(true);probe.Sample(.01);
                Expect(op.Update(rate,false)==1 && p.Speed==FlightOps.Speed(rate,false),"authorized warmup");
                p.ClipAt(0,1928777519,-1391115551,0,1);
            }
            p.Depart();probe.Sample(.02);
            Expect(op.Update(rate,false)==1 && op.Count==1 && p.Speed==FlightOps.Speed(rate,false),"launch");
            g[g.Pre,"_elapsedTime"]=.02f;op.Update(rate,false);
            Expect(g.TimerWrites==0,"frozen pose");
            p.Progress(.03f);g[g.Pre,"_elapsedTime"]=.04f;
            op.Update(rate,false);
            Expect(g.TimerWrites==1 && g.Value(g.Pre,"_elapsedTime")>.04f && g.Value(g.Pre,"_elapsedTime")<=.44f,"clock synchronized with clip");
            g[g.Pre,"_started"]=false;g[g.Task,"_started"]=true;
            probe.Sample(1);
            Expect(op.Update(rate,false)==0 && p.Speed==1 && op.Count==0,"air task takes over");
            g[g.Task,"_started"]=false;g[g.Mission,"_currentMissionState"]=3;
            probe.Sample(30);
            Expect(op.Update(rate,false)==0,"awaiting clearance");
            p.Reserve();probe.Sample(31);
            Expect(op.Update(rate,false)==0,"vertical queue delay");
            p.Land();probe.Sample(32);
            Expect(op.Update(rate,false)>0 && p.Speed==FlightOps.Speed(rate,true),"landing clip");
            p.Touch();probe.Sample(33);
            Expect(op.Update(rate,false)>0 && g.StunWrites==0,"touchdown cannot release lock");
            g[p.Damage,"_canCrash"]=false;p.Progress(.98f);probe.Sample(34);
            Expect(op.Update(rate,false)==0 && p.Speed==1 && op.Count==0,"original speed at EndUnitLanding");
            g[p.Move,"_stunTimer"]=2.98f;
            Expect(op.Update(rate,false)>0 && g.StunWrites==1 && g.Value(p.Move,"_stunTimer")>0,"settling lock");
            g[p.Move,"_movementRoutine"]=1L;g[p.Move,"_stunTimer"]=2.1f;
            Expect(op.Update(rate,false)==0 && g.StunWrites==1,"F4 handoff");
            g[p.Move,"_stunTimer"]=0f;probe.Sample(34.3);
            g[p.Move,"_isMoving"]=true;probe.Sample(34.5);
            g[p.Unit,"_currentRegion"]=g.Parking;probe.Sample(35);
            Expect(probe.Launches==1 && probe.AirTasks==1 && probe.Landings==1 && probe.Touchdowns==1 &&
                probe.Completed==1 && probe.Unlocked==1 && probe.Released==1,"observer edge counts");
            Expect(lines.Any(s=>s.Contains("event=landing_end landing_s=3.000")) &&
                lines.Any(s=>s.Contains("event=site_left")) && !lines.Any(s=>s.Contains("missed_sample")),"timing evidence");
            Expect(g.Value(g.Task,"_elapsedTime")==0 && g.Value(g.Timer,"_elapsedTime")==12 && op.Moving==0,"unrelated clocks");
        }
        static void Restore() {
            var g=new Game(1);var p=new Game.Plane(g,1);var op=new FlightOps(g);
            p.Depart();op.Update(10,false);op.Update(50,false);
            Expect(p.Speed==17 && op.Count==1,"live rate switch");
            g.LostController=true;op.Reset();
            Expect(op.Count==1 && p.Speed==17,"temporary read failure retains restore");
            g.LostController=false;g.LostRestore=true;op.Reset();
            Expect(op.Count==1 && p.Speed==17,"temporary page failure retains restore");
            g.LostRestore=false;op.Reset();
            Expect(op.Count==0 && p.Speed==1,"successful retry");
            g.Racing=10;op.Update(10,false);op.Reset();
            Expect(op.Count==0 && p.Speed==10,"foreign matching speed is not ours");
            p.Speed=1;g.LostSpeedReply=true;op.Update(10,false);
            Expect(op.Count==1 && p.Speed==10,"lost readback after a submitted write");
            g.LostRestore=false;op.Reset();
            Expect(op.Count==0 && p.Speed==1,"lost readback recovery");
            op.Update(10,false);p.Speed=4;op.Reset();
            Expect(p.Speed==4 && op.Count==0,"foreign value preserved");
            p.Speed=1;op.Update(10,false);op.Update(10,true);
            Expect(p.Speed==1 && op.Count==0,"pause");
            op.Update(10,false);op.Update(7,false);
            Expect(p.Speed==1 && op.Count==0,"unsupported rate");
            op.Update(10,false);g.LostController=true;g.Unlinked=true;op.Reset();
            Expect(op.Count==0 && p.Speed==10,"destroyed wrapper never reused");
        }
        static void Clocks() {
            var g=new Game(2);var a=new Game.Plane(g,2);var b=new Game.Plane(g,2);var op=new FlightOps(g);
            a.Depart();b.Depart();op.Update(10,false);
            g[g.Pre,"_elapsedTime"]=.02f;a.Progress(.02f);b.Progress(.02f);g.LostTimerReply=true;
            op.Update(10,false);
            Expect(g.TimerWrites==1,"one prelaunch write per shared mission");
            g.LostTimerReply=false;a.Progress(.03f);b.Progress(.03f);op.Update(10,false);
            Expect(g.TimerWrites==1,"discard unverified timer sample");
            g[g.Pre,"_elapsedTime"]=.22f;a.Progress(.04f);op.Update(10,false);
            Expect(g.TimerWrites==2,"fresh sample after lost reply");
            g[g.Pre,"_elapsedTime"]=9.999f;a.Progress(.05f);op.Update(10,false);
            Expect(g.TimerWrites==2,"no jump after sample gap");
            g[g.Pre,"_elapsedTime"]=9.9994f;a.Progress(.06f);op.Update(100,false);
            Expect(g.Value(g.Pre,"_elapsedTime")<10,"terminal tick left to game");
            g[g.Pre,"_paused"]=true;int n=g.TimerWrites;op.Update(10,false);
            Expect(g.TimerWrites==n,"paused timer");
            a.Progress(1.02f);b.Progress(1.02f);op.Update(10,false);
            Expect(a.Speed==1 && b.Speed==1 && op.Count==0,"release after full clip");
        }
        static void Boundaries() {
            foreach(int type in new[]{0,8,12,999}) {
                Expect(!FlightOps.LaunchSite(type,"Catapult") && !FlightOps.LaunchSite(type,"HelicopterBay") &&
                    !FlightOps.LandingSite(type,"HelicopterBay") && !FlightOps.LandingSite(type,"LandingStrip"),"unsupported unit");
            }
            Expect(FlightOps.LaunchSite(10,"Catapult") && FlightOps.LaunchSite(10,"HelicopterBay") &&
                !FlightOps.LandingSite(10,"LandingStrip"),"Harrier permissions");
            var g=new Game(1);var p=new Game.Plane(g,1);var op=new FlightOps(g);
            p.Depart();g[p.Unit,"_lastRegion"]=0L;
            Expect(op.Update(10,false)==0,"incoming reinforcement");
            g[p.Unit,"_lastRegion"]=g.Site;g[p.Move,"_isMoving"]=true;
            Expect(op.Update(10,false)==0,"taxi");
            g[p.Move,"_isMoving"]=false;g[p.Unit,"_isBeingDestroyed"]=true;
            Expect(op.Update(10,false)==0,"destroyed");
            g[p.Unit,"_isBeingDestroyed"]=false;
            p.ClipAt(1,Game.Launch,123,.2f,10);
            Expect(op.Update(10,false)==0,"wrong clip path");
            p.Land();p.ClipAt(1,Game.Miss,1895608691,.1f,7);
            Expect(op.Update(10,false)==0,"missed wire");
            p.ClipAt(1,503502064,2131389064,.1f,7);
            Expect(op.Update(10,false)==0,"crash");
            p.Land();g[p.Unit,"_currentRegion"]=g.Parking;
            Expect(op.Update(10,false)==0,"parking area");
        }
        static void Gaps() {
            var g=new Game(2);var a=new Game.Plane(g,2);var b=new Game.Plane(g,2);var op=new FlightOps(g);
            a.Depart();b.Depart();op.Update(100,false);
            g.ThrowId=a.Native+8;op.Reset();
            Expect(a.Speed==20 && b.Speed==1 && op.Count==1,"one transient failure cannot block another recovery");
            g.ThrowId=0;op.Reset();
            Expect(a.Speed==1 && op.Count==0,"transient recovery retried");
            op.Update(100,false);
            g[g.Timer,"_elapsedTime"]=12.07f;op.Update(100,false);
            Expect(a.Speed==4 && b.Speed==4,"long sample");
            g[g.Timer,"_elapsedTime"]=12.18f;op.Update(100,false);
            Expect(a.Speed==2 && b.Speed==2,"extended sample");
            g[g.Timer,"_elapsedTime"]=12.4f;op.Update(100,false);
            Expect(a.Speed==1 && b.Speed==1 && op.Count==0,"native fast forward");
            op.Update(100,false);
            Expect(a.Speed==1 && b.Speed==1,"retain limit within same frame");
            g[g.Timer,"_elapsedTime"]=12.42f;op.Update(100,false);
            Expect(a.Speed==20 && b.Speed==20,"normal polling restored");
            op.Reset();
        }
        static void FirstLaunch() {
            var g=new Game(1);var p=new Game.Plane(g,1);
            var lines=new List<string>();var probe=new FlightProbe(g,lines.Add);
            g[p.Unit,"_mission"]=0L;g[g.Jobs,"_outboundMissionQueue"]=new List<long>();
            probe.Sample(0);
            g[p.Unit,"_mission"]=g.Mission;p.Depart();probe.Sample(1);
            g[g.Pre,"_started"]=false;g[g.Task,"_started"]=true;probe.Sample(2);
            Expect(probe.Launches==1 && probe.AirTasks==1 && lines.Any(s=>s.Contains("pre_s=1.000")),
                "first observed mission at actual departure");
        }
        static int Main() {
            try {
                foreach(int type in new[]{1,2,3,4,5,6,7,9,10,11})
                    foreach(int rate in new[]{2,5,10,20,50,100})Cycle(type,rate);
                Restore();Clocks();Boundaries();Gaps();FirstLaunch();
                Console.WriteLine("F6 offline PASS | 10 aircraft profiles x 6 rates | {0} assertions",checks);
                return 0;
            } catch(Exception ex) {Console.WriteLine("F6 offline failed at assertion {0}: {1}",checks,ex);return 1;}
        }
    }
}
