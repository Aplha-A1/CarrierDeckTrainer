using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    internal sealed partial class Game
    {
        // Unity 2017.4.40f1 x64, Steam 17101646. Names and full paths are the
        // pairs stored by Aircraft_Anim in sharedassets3. No seeking or triggers.
        internal const int WarmUp=317402968, Launch=2115719875, Landing=1781163337,
            Miss=-1698291607, Idle=736477623;
        internal sealed class Clip {
            internal long State;
            internal int Name,Path;
            internal float Progress,Length;
            internal bool Is(int hash,int path) {return Name==hash && Path==path;}
        }
        internal sealed class Engine {
            internal long Unit,Controller,Wrapper,Native,Graph,Drive,State;
            internal int Id;
            internal float Speed;
            internal bool Same(Engine b) {
                return b!=null && Unit==b.Unit && Controller==b.Controller && Wrapper==b.Wrapper &&
                    Native==b.Native && Graph==b.Graph && Drive==b.Drive && State==b.State && Id==b.Id;
            }
        }
        // Mirrors Animator.GetCurrentAnimatorStateInfo, layer 0 (WingTips)
        // or 1 (Base Layer). Only follow the current state of the known layout.
        long OffsetPointer(long p) {
            long delta=Ptr(p);
            return delta!=0 && (delta&7)==0 ? p+delta : 0;
        }
        internal Clip FlightLayer(Engine e,int layer) {
            if(e==null || layer<0 || layer>1 || Ptr(e.Native+0xb8)==0 || Ptr(e.Native+0x2c0)!=1)return null;
            long controller=Ptr(Ptr(e.Native+0x2b0)),def=Ptr(controller+0xe8),live=Ptr(controller+0xf8);
            if(def==0 || live==0 || Int(def)!=3 || Int(live)!=3)return null;
            long index=OffsetPointer(OffsetPointer(def+8)+8*layer);
            if(index==0 || Int(index)!=layer)return null;
            long machine=OffsetPointer(OffsetPointer(def+24)+8*layer);
            long current=OffsetPointer(OffsetPointer(live+8)+8*layer);
            if(machine==0 || current==0 || Int(machine)!=6)return null;
            int id=Int(current+16);
            if(id<0 || id>=6)return null;
            long node=OffsetPointer(OffsetPointer(machine+8)+8*id);
            if(node==0)return null;
            var c=new Clip {State=current,Name=Int(node+0x30),Path=Int(node+0x38),
                Progress=Single(current+0x2c),Length=Single(current+0x3c)};
            return Int(current+16)==id && Int(node+0x34)==c.Path && c.Progress>=0 && c.Length>0 && c.Length<=60 ? c : null;
        }
        internal Engine FlightEngine(long u) {
            if(!Is(u,"Unit") || Ptr(u+16)==0)return null;
            long c=Link(u,"_unitAnimationController");
            if(!Is(c,"UnitAnimationController") || Ptr(c+16)==0 || Link(c,"_unit")!=u)return null;
            long a=Link(c,"_animator"),k=Ptr(Ptr(a)),n=Ptr(a+16);
            if(n==0 || Ptr(n+0x28)!=a || k==0 || Name(Ptr(k+ClassName))!="Animator" ||
                Name(Ptr(k+0x58))!="UnityEngine" || Int(n+8)==0 || Int(n+0xdc)==0 ||
                (Int(n+0xc8)&255)!=1 || (Int(n+0x2a9)&255)!=1 || Int(n+0x3e8)!=0 || Single(n+0x2a4)!=1)return null;
            long graph=Ptr(n+0x418),drive=Ptr(graph+0xf0),state=Ptr(graph+0xf8);
            if(graph==0 || state==0 || drive==0 || drive==state || (drive&3)!=0 || (Int(state+44)&255)!=0)return null;
            return new Engine {Unit=u,Controller=c,Wrapper=a,Native=n,Id=Int(n+8),Graph=graph,
                Drive=drive,State=state,Speed=Single(drive)};
        }
        internal bool FlightSpeed(Engine e,float speed,FlightOps.Phase phase,out bool submitted) {
            submitted=false;
            if(!(speed>=1 && speed<=20 && e.Speed>=1 && e.Speed<=20) || e.Speed==speed || !Current())return false;
            Engine now=FlightEngine(e.Unit);
            if(!e.Same(now) || now.Speed!=e.Speed)return false;
            if(speed!=1 && (Flag(Scene,"_isGamePaused") || phase==FlightOps.Phase.None ||
                FlightOps.ReadPhase(this,now)!=phase || !FlightOps.Animated(phase)))return false;
            // Animator.set_speed propagates speed to this live graph input.
            // Leave the serialized component value and all state/event data intact.
            long p=e.Drive;
            Region r;
            if(VirtualQueryEx(reader,p,out r,48)!=48 || r.State!=0x1000 || r.Type!=0x20000 ||
                r.Protect!=4 || p+4>r.Start+r.Length || Process.HasExited ||
                Ptr(e.Wrapper+16)!=e.Native || Ptr(e.Native+0x418)!=e.Graph ||
                Ptr(e.Graph+0xf0)!=p || Ptr(e.Graph+0xf8)!=e.State || Single(p)!=e.Speed)return false;
            long written;
            if(!WriteProcessMemory(writer,p,BitConverter.GetBytes(speed),4,out written) || written!=4)
                throw new InvalidDataException("起降动画调速失败");
            submitted=true;
            if(Ptr(e.Graph+0xf0)!=p || Single(p)!=speed)return false;
            VerifiedWrites++;
            return true;
        }
        internal bool FlightRecovery(Engine e,long move,float before,float after) {
            return before<=3 && after>0 && after<before && !Flag(Scene,"_isGamePaused") &&
                e.Same(FlightEngine(e.Unit)) && Link(e.Unit,"_movementAction")==move &&
                FlightOps.ReadPhase(this,e)==FlightOps.Phase.Recovery &&
                Change(move,"PathedMovementAction","_stunTimer",BitConverter.GetBytes(before),BitConverter.GetBytes(after));
        }
    }

    internal sealed class FlightOps
    {
        internal enum Phase { None, Warm, Depart, Approach, Recovery }
        internal static bool Animated(Phase phase) {
            return phase==Phase.Warm || phase==Phase.Depart || phase==Phase.Approach;
        }
        internal static bool Vertical(int type) {return type==5 || type==7 || type==9 || type==10;}
        internal static bool FixedWing(int type) {return type==1 || type==2 || type==3 || type==4 || type==6 || type==11;}
        internal static bool LaunchSite(int type,string region) {
            return region=="Catapult" && (FixedWing(type) || type==10) || region=="HelicopterBay" && Vertical(type);
        }
        internal static bool LandingSite(int type,string region) {
            return region=="LandingStrip" && FixedWing(type) || region=="HelicopterBay" && Vertical(type);
        }
        internal static Phase CheckClip(Game.Clip c,bool takingOff,bool warm,bool turbine,bool grounded,bool crash,float stun) {
            if(c==null)return Phase.None;
            if(takingOff) {
                if(grounded || crash || c.Progress>=1)return Phase.None;
                if(warm && !turbine && c.Is(Game.WarmUp,1130222415))return Phase.Warm;
                if(turbine && c.Is(Game.Launch,2099838080))return Phase.Depart;
                return Phase.None;
            }
            if(crash && c.Is(Game.Landing,186833713) && c.Progress<1 &&
                ((!grounded && turbine) || (grounded && stun>0 && stun<=3)))return Phase.Approach;
            if(!crash && !turbine && grounded && stun>0 && stun<=3 &&
                (c.Is(Game.Landing,186833713) || c.Is(Game.Idle,-697499044)))return Phase.Recovery;
            return Phase.None;
        }
        internal static Phase ReadPhase(Game g,Game.Engine e) {
            long u=e.Unit;
            if(g.Flag(u,"_isBeingDestroyed"))return Phase.None;
            int type=g.Number(u,"_unitType");
            bool ground=g.Flag(u,"_isGrounded");
            long area=g.Link(u,"_currentRegion");
            bool launch=area==0;
            if(launch && ground)return Phase.None;
            if(launch) {
                // The launch clip can continue as an airborne pose after the
                // actual mission clock has started. Leave that tail alone.
                long job=g.Link(u,"_mission");
                if(job!=0) {
                    if(!g.Is(job,"Mission"))return Phase.None;
                    int state=g.Number(job,"_currentMissionState");
                    if(state==3)return Phase.None;
                    if(state==2) {
                        long task=g.Link(job,"_currentTimer");
                        if(!g.Is(task,"GameTimer") || g.Flag(task,"_started"))return Phase.None;
                    }
                }
            }
            long site=launch?g.Link(u,"_lastRegion"):area;
            if(site==0 || g.Ptr(site+16)==0 || !(launch?LaunchSite(type,g.Type(site)):LandingSite(type,g.Type(site))))return Phase.None;
            long move=g.Link(u,"_movementAction"),d=g.Link(u,"_unitDestructionController");
            if(!g.Is(move,"PathedMovementAction") || g.Link(move,"_unit")!=u || g.Flag(move,"_isMoving") ||
                !g.Is(d,"UnitDestructionController") || g.Link(d,"_unit")!=u)return Phase.None;
            bool turbine=g.Link(e.Controller,"_turbulenceRoutine")!=0,crash=g.Flag(d,"_canCrash");
            bool warm=launch && !turbine && g.Flag(e.Controller,"_waitForWarmup");
            if(!crash && ground && g.Link(move,"_movementRoutine")!=0)return Phase.None;
            return CheckClip(g.FlightLayer(e,warm?0:1),launch,warm,turbine,ground,crash,g.Value(move,"_stunTimer"));
        }

        sealed class Tick {internal long Owner,Unit; internal float Last,Duration; internal Game.Clip Clip;}
        readonly Game g;
        readonly Dictionary<long,Game.Engine> changes=new Dictionary<long,Game.Engine>();
        readonly Dictionary<long,Tick> ticks=new Dictionary<long,Tick>();
        internal FlightOps(Game game){g=game;}
        float lastGame=-1;
        int limit=20;
        internal int Moving,Advanced;
        internal int Count {get{return changes.Count;}}
        internal static int Speed(int rate,bool landing) {
            if(!Pacing.ValidRate(rate))return 1;
            if(landing)return rate<=5?rate:rate==10?8:rate==20?10:rate==50?11:12;
            return rate<=10?rate:rate==20?14:rate==50?17:20;
        }
        internal static bool Forget(Game.Engine saved,Game.Engine now,byte[] native) {
            // A missing sample (including component deactivation) is not proof
            // of destruction. Only forget a confirmed replacement or lost value.
            return now==null ? native!=null && native.Length==8 && BitConverter.ToInt64(native,0)!=saved.Native :
                !saved.Same(now) || now.Speed!=saved.Speed;
        }
        void Release(long u) {
            try {
                Game.Engine saved=changes[u],now=g.FlightEngine(u);
                bool submitted;
                if(Forget(saved,now,now==null?g.Bytes(saved.Wrapper+16,8):null) ||
                    (now!=null && g.FlightSpeed(now,1,Phase.None,out submitted)))changes.Remove(u);
            } catch(IOException) {
                // A transient miss for one aircraft must not prevent other restores.
            }
        }
        internal void Reset() {
            Moving=0;
            lastGame=-1;limit=20;
            ticks.Clear();
            foreach(long u in changes.Keys.ToArray())Release(u);
        }
        bool Animate(Game.Engine e,Phase phase,int rate) {
            long u=e.Unit;
            Game.Engine prior;
            if(changes.TryGetValue(u,out prior) && (!prior.Same(e) || prior.Speed!=e.Speed)) {
                changes.Remove(u);
                prior=null;
            }
            if(prior==null && e.Speed!=1)return false;
            int target=Math.Min(limit,Speed(rate,phase==Phase.Approach));
            if(target<=1)return false;
            if(e.Speed==target)return prior!=null;
            // A successful system write owns the value, even if the subsequent
            // read failed. A matching value alone is never evidence of ownership.
            bool submitted=false;
            try {
                if(g.FlightSpeed(e,target,phase,out submitted)) {
                    Advanced++;
                    return true;
                }
            } finally {
                if(submitted) {e.Speed=target;changes[u]=e;}
            }
            return false;
        }
        internal static float LaunchStep(float last,float current,float duration,int rate,Game.Clip before,Game.Clip after) {
            if(after==null || before==null || (after.Name!=Game.WarmUp && after.Name!=Game.Launch))return current;
            float next=Pacing.Step(last,current,duration,rate,.4f);
            if(after.Name==Game.Launch && after.Progress>=1)return next;
            if(after.Name!=before.Name || before.State!=after.State || before.Length!=after.Length)return current;
            // Do not advance a mission ahead of the additional local launch
            // animation time actually observed. A stalled Animator earns nothing.
            float played=(after.Progress-before.Progress)*after.Length;
            if(!(played>0 && played<=5))return current;
            return Math.Max(current,Math.Min(next,last+played));
        }
        bool Advance(Game.Engine e,Phase phase,int rate,HashSet<long> seen) {
            bool recovery=phase==Phase.Recovery;
            long u=e.Unit,owner=recovery?u:g.Link(u,"_mission"),timer;
            if(recovery)timer=g.Link(u,"_movementAction");
            else {
                if(!g.Is(owner,"Mission") || g.Number(owner,"_currentMissionState")!=2)return false;
                timer=g.Link(owner,"_prelaunchTimer");
                long missionClock=g.Link(owner,"_currentTimer");
                if(!g.Is(timer,"GameTimer") || !g.Is(missionClock,"GameTimer") || timer==missionClock || timer==g.Timer ||
                    g.Flag(missionClock,"_started") || !g.Flag(timer,"_started") || g.Flag(timer,"_paused") ||
                    g.Flag(timer,"_useUnscaledTime") || !g.Items(owner,"_assignedUnits").Contains(u))return false;
            }
            float duration=recovery?3:g.Value(timer,"_duration");
            if(!recovery && duration!=10 && duration!=13 && duration!=16 && duration!=18 && duration!=21)return false;
            if(!seen.Add(timer))return false;
            float raw=g.Value(timer,recovery?"_stunTimer":"_elapsedTime"),current=recovery?3-raw:raw;
            Game.Clip clip=recovery?null:g.FlightLayer(e,phase==Phase.Warm?0:1);
            Tick t;
            if(!ticks.TryGetValue(timer,out t) || t.Owner!=owner || t.Unit!=u || t.Duration!=duration) {
                ticks[timer]=new Tick{Owner=owner,Unit=u,Duration=duration,Last=current,Clip=clip};
                return false;
            }
            float next=recovery?Pacing.Step(t.Last,current,duration,rate,.6f):LaunchStep(t.Last,current,duration,rate,t.Clip,clip);
            t.Last=current;t.Clip=clip;
            if(!(next>current))return false;
            // Any failed or interrupted write discards the baseline. A lost
            // confirmation must never turn a previous boost into a fresh delta.
            ticks.Remove(timer);
            if(recovery) {
                if(!g.FlightRecovery(e,timer,raw,3-next))return false;
            } else if(g.Link(u,"_mission")!=owner || g.Number(owner,"_currentMissionState")!=2 ||
                g.Link(owner,"_prelaunchTimer")!=timer || !g.Flag(timer,"_started") || g.Flag(timer,"_paused") ||
                g.Flag(g.Scene,"_isGamePaused") || g.Flag(u,"_isGrounded") || g.Link(u,"_currentRegion")!=0 ||
                !g.UpdateValue(timer,"GameTimer","_elapsedTime",raw,next))return false;
            t.Last=next;
            ticks[timer]=t;
            Advanced++;
            return true;
        }
        internal int Update(int rate,bool paused) {
            if(paused || !Pacing.ValidRate(rate) || !g.Current()){Reset();return 0;}
            // If the game advances unusually far between samples (native
            // fast-forward or a long frame), reduce only local playback.
            float now=g.Value(g.Timer,"_elapsedTime"),dt=now-lastGame;
            if(lastGame>=0 && dt!=0)limit=dt<0 || dt>=.18f?1:dt>=.10f?2:dt>=.06f?4:20;
            lastGame=now;
            var keep=new HashSet<long>();
            var seen=new HashSet<long>();
            int active=0;
            Moving=0;
            try {
                long manager=g.Instance("UnitManager");
                if(manager==0)return 0;
                foreach(long u in g.Items(manager,"_units").Distinct()) {
                    if(!g.Is(u,"Unit") || g.Ptr(u+16)==0 || g.Flag(u,"_isBeingDestroyed"))continue;
                    long area=g.Link(u,"_currentRegion");
                    int type=g.Number(u,"_unitType");
                    bool ground=g.Flag(u,"_isGrounded");
                    if(area==0 ? ground || !LaunchSite(type,g.Type(g.Link(u,"_lastRegion"))) : !LandingSite(type,g.Type(area)))continue;
                    if(ground) {
                        long move=g.Link(u,"_movementAction");
                        if(!g.Is(move,"PathedMovementAction") || !(g.Value(move,"_stunTimer")>0))continue;
                    }
                    Game.Engine e=g.FlightEngine(u);
                    if(e==null)continue;
                    Phase phase=ReadPhase(g,e);
                    bool played=false;
                    if(Animated(phase)) {
                        played=Animate(e,phase,rate);
                        if(played)keep.Add(u);
                    }
                    bool recovery=phase==Phase.Recovery;
                    // The local prelaunch timer can outlast the animation. Only
                    // carry forward an already observed launch for that mission.
                    bool tail=false;
                    if(!ground && area==0 && !played && phase==Phase.None) {
                        long mission=g.Link(u,"_mission");
                        if(g.Is(mission,"Mission") && ticks.ContainsKey(g.Link(mission,"_prelaunchTimer"))) {
                            Game.Clip c=g.FlightLayer(e,1);
                            tail=c!=null && c.Is(Game.Launch,2099838080) && c.Progress>=1;
                        }
                    }
                    if(phase!=Phase.None || tail)Moving++;
                    bool tick=limit>1 && (played || tail || recovery) && Advance(e,phase,rate,seen);
                    if(played || tick)active++;
                }
                return active;
            } finally {
                foreach(long u in changes.Keys.Where(k=>!keep.Contains(k)).ToArray())Release(u);
                foreach(long k in ticks.Keys.Where(k=>!seen.Contains(k)).ToArray())ticks.Remove(k);
            }
        }
    }
}
