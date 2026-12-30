// Run via TestDeckRepair.ps1. All IDs identify local objects only.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CarrierDeckTrainer
{
    internal sealed class Game
    {
        readonly Dictionary<long,Dictionary<string,object>> fields=new Dictionary<long,Dictionary<string,object>>();
        readonly Dictionary<long,long> ptrs=new Dictionary<long,long>();
        internal readonly long Scene,Timer,Manager,Env,Deck;
        internal readonly List<long> Jobs=new List<long>(),Fires=new List<long>();
        internal int Writes;
        internal bool MissReadback;
        internal Action Recheck;
        internal Game() {
            Scene=Create("LevelManager"); Timer=Create("GameTimer");
            Manager=Create("CrewManager"); Env=Create("EnvironmentManager"); Deck=Create("DeckManager");
            this[Scene,"_isGamePaused"]=false;
            this[Manager,"_crewTasks"]=Jobs;
            this[Env,"_fireSections"]=Fires;
            this[Deck,"_carrierLayout"]=0L;
        }
        internal long Create(string type) {
            long id=(fields.Count+1)*1000;
            fields.Add(id,new Dictionary<string,object>{{"type",type}});
            ptrs[id+16]=1;
            return id;
        }
        internal void Layout(long target) {
            long layout=Create("CarrierLayout"), link=Create("MalfunctionerLink"), array=Create("Array");
            this[Deck,"_carrierLayout"]=layout;
            this[layout,"_malfunctioners"]=array;
            this[link,"_malfunctioningObject"]=target;
            ptrs[array+24]=1;
            ptrs[array+32]=link;
        }
        internal object this[long id,string field] {
            get { return fields[id][field]; }
            set { fields[id][field]=value; }
        }
        internal void Destroy(long id) {ptrs[id+16]=0;}
        internal long Ptr(long id) {return ptrs[id];}
        internal void IndexTypes() {}
        internal long Class(string name) {return 1;}
        internal bool Is(long id,string type) {return id!=0 && (string)this[id,"type"]==type;}
        internal bool Flag(long id,string field) {return (bool)this[id,field];}
        internal float Value(long id,string field) {return (float)this[id,field];}
        internal int Number(long id,string field) {return (int)this[id,field];}
        internal long Link(long id,string field) {return (long)this[id,field];}
        internal long Instance(string type) {return new[]{Manager,Env,Deck}.Single(id=>Is(id,type));}
        internal long[] Items(long id,string field) {
            if(id==Manager && Recheck!=null)Recheck();
            return ((IEnumerable<long>)this[id,field]).ToArray();
        }
        internal bool UpdateValue(long id,string type,string field,float old,float next) {
            if(type!="GameTimer" || field!="_elapsedTime" || id==Timer || !Is(id,type) ||
                Value(id,field)!=old || !(next>old && next<Value(id,"_duration")) || Flag(Scene,"_isGamePaused"))
                throw new InvalidOperationException("Invalid write");
            this[id,field]=next;
            Writes++;
            return !MissReadback;
        }
    }

    internal static class DeckRepairTests
    {
        sealed class Job
        {
            internal readonly Game G;
            internal readonly long Task,Action,Target,Timer;
            internal readonly long[] Crew;
            internal readonly float Duration;
            internal float Now {
                get {return G.Value(Timer,"_elapsedTime");}
                set {G[Timer,"_elapsedTime"]=value;}
            }
            internal Job(Game g,int kind=3) {
                G=g;
                bool fire=kind<0;
                int count=fire?1:kind==2?6:4;
                Duration=fire?2f:30f;
                Task=g.Create("CrewTask");
                Timer=g.Create("GameTimer");
                Action=g.Create(fire?"ExtinguishFireAction":"RepairMalfunctionAction");
                Target=g.Create(fire?"FireSection":"MalfunctioningObject");
                g[Task,"_requiredCrewMemberType"]=6;
                g[Task,"_requiredCrewCount"]=count;
                g[Task,"_actionToPerform"]=Action;
                g[Task,"_progressTimer"]=Timer;
                g[Task,"_workDuration"]=Duration;
                g[Timer,"_started"]=true;
                g[Timer,"_paused"]=g[Timer,"_useUnscaledTime"]=false;
                g[Timer,"_duration"]=Duration;
                Now=0;
                if(fire) {
                    g[Action,"_fireSection"]=Target;
                    g[Action,"_timeToExtinguish"]=Duration;
                    g[Target,"_extinguishFireAction"]=Action;
                    g.Fires.Add(Target);
                } else {
                    g[Action,"_malfunctioningObject"]=Target;
                    g[Action,"_requiredCrewMemberType"]=6;
                    g[Action,"_requiredCrewCount"]=count;
                    g[Action,"_repairTime"]=Duration;
                    g[Target,"_malfunctionType"]=kind;
                    g[Target,"_isMalfunctioning"]=true;
                }
                Crew=Enumerable.Range(0,count).Select(i=>g.Create("CrewMember")).ToArray();
                g[Task,"_assignedCrewMembers"]=Crew;
                foreach(long c in Crew) {
                    g[c,"_crewMemberType"]=6;
                    g[c,"_target"]=0L;
                    g[c,"_isWorking"]=true;
                }
                g.Jobs.Add(Task);
            }
        }

        static int checks;
        static void Check(bool ok,string message) {
            if(!ok)throw new InvalidOperationException(message);
            checks++;
        }
        static bool Near(float a,float b) {return Math.Abs(a-b)<.0001f;}

        static void Rates() {
            foreach(int rate in new[]{2,5,10,20,50,100})
            foreach(int kind in new[]{0,2,3,-1}) {
                Game g=new Game();
                Job j=new Job(g,kind);
                var ops=new DeckRepairOps(g);
                Check(ops.Update(rate,false)==0 && ops.Working==1,"need baseline");
                j.Now=.01f;
                Check(ops.Update(rate,false)==1 && ops.Advanced==1,"first advance");
                Check(Near(j.Now,Math.Min(.01f*rate,rate==100?j.Duration*.46f:j.Duration)),"rate");
                float after=j.Now;
                ops.Update(rate,false);
                Check(j.Now==after && g.Writes==1,"no repeated step");
                int frames=1;
                while(j.Now<j.Duration-.0003f && frames<3000) {
                    if(j.Now+.01f>=j.Duration)break;
                    j.Now+=.01f;
                    ops.Update(rate,false);
                    frames++;
                }
                Check(j.Now<j.Duration && j.Now+.01f>=j.Duration && frames>=2,"reserve final tick");
                Check(Math.Abs(frames*.01f-j.Duration/rate)<.021f,"whole work time");
                Check(g.Jobs.Contains(j.Task) && g.Flag(j.Timer,"_started") && g.Flag(j.Crew[0],"_isWorking") &&
                    (kind<0?g.Fires.Contains(j.Target):g.Flag(j.Target,"_isMalfunctioning")),"no forced completion");
            }
        }

        static void Reject(Action<Game,Job> change,int kind=3) {
            Game g=new Game();
            Job j=new Job(g,kind);
            var ops=new DeckRepairOps(g);
            ops.Update(10,false);
            j.Now=.05f;
            change(g,j);
            ops.Update(10,false);
            Check(g.Writes==0,"unexpected advance "+change.Method.Name);
        }
        static void Invalid() {
            Reject((g,j)=>g[j.Action,"type"]="RepairAction");
            Reject((g,j)=>g[j.Action,"type"]="RefuelAction");
            Reject((g,j)=>g[j.Task,"_requiredCrewMemberType"]=2);
            Reject((g,j)=>g[j.Crew[0],"_crewMemberType"]=1);
            Reject((g,j)=>g[j.Crew[0],"_target"]=j.Target);
            Reject((g,j)=>g[j.Crew[0],"_isWorking"]=false);
            Reject((g,j)=>g[j.Task,"_assignedCrewMembers"]=j.Crew.Take(3));
            Reject((g,j)=>g[j.Task,"_assignedCrewMembers"]=Enumerable.Repeat(j.Crew[0],4));
            Reject((g,j)=>g[j.Task,"_assignedCrewMembers"]=j.Crew.Reverse());
            Reject((g,j)=>g[j.Action,"_requiredCrewCount"]=6);
            Reject((g,j)=>g[j.Action,"_requiredCrewMemberType"]=1);
            Reject((g,j)=>g[j.Action,"_repairTime"]=31f);
            Reject((g,j)=>g[j.Task,"_workDuration"]=31f);
            Reject((g,j)=>g[j.Task,"_progressTimer"]=g.Timer);
            Reject((g,j)=>g[j.Target,"_isMalfunctioning"]=false);
            Reject((g,j)=>g.Destroy(j.Crew[0]));
            Reject((g,j)=>g.Destroy(j.Action));
            Reject((g,j)=>g.Destroy(j.Target));
            Reject((g,j)=>g[j.Timer,"_started"]=false);
            Reject((g,j)=>g[j.Timer,"_paused"]=true);
            Reject((g,j)=>g[j.Timer,"_useUnscaledTime"]=true);
            Reject((g,j)=>g[g.Scene,"_isGamePaused"]=true);
            Reject((g,j)=>g[j.Timer,"_duration"]=float.NaN);
            Reject((g,j)=>j.Now=float.NaN);
            Reject((g,j)=>j.Now=1f);
            Reject((g,j)=>j.Now=30f);
            Reject((g,j)=>g.Fires.Clear(),-1);
            Reject((g,j)=>g[j.Target,"_extinguishFireAction"]=0L,-1);
            Reject((g,j)=>g[j.Action,"_timeToExtinguish"]=1f,-1);
            Reject((g,j)=>{int n=0; g.Recheck=delegate{if(++n==2)g.Jobs.Clear();};});
            Reject((g,j)=>{int n=0; g.Recheck=delegate{if(++n==2)g[j.Target,"_isMalfunctioning"]=false;};});
        }

        static void Transitions() {
            Game g=new Game();
            var ops=new DeckRepairOps(g);
            var device=new Job(g,2);
            var fire=new Job(g,-1);
            long last=device.Crew.Last();
            g[last,"_target"]=device.Target;
            ops.Update(10,false);
            fire.Now=device.Now=.03f;
            Check(ops.Update(10,false)==1 && Near(fire.Now,.30f) && Near(device.Now,.03f),"approach vs active work");
            g[last,"_target"]=0L;
            device.Now=.07f;
            ops.Update(10,false);
            Check(Near(device.Now,.07f),"no credit before arrival");
            fire.Now+=.02f;
            device.Now+=.02f;
            Check(ops.Update(5,false)==2 && Near(fire.Now,.40f) && Near(device.Now,.17f),"parallel / rate change");
            ops.Update(10,true);
            device.Now+=.04f;
            Check(ops.Update(10,false)==0 && Near(device.Now,.21f),"pause");
            device.Now=.01f;
            ops.Update(10,false);
            Check(Near(device.Now,.01f),"timer rewind");
            ops.Reset();
            device.Now=.03f;
            Check(ops.Update(100,false)==0 && Near(device.Now,.03f),"reset");
            g.MissReadback=true;
            device.Now+=.01f;
            Check(ops.Update(10,false)==0 && Near(device.Now,.13f),"unverified");
            g.MissReadback=false;
            Check(ops.Update(10,false)==0 && Near(device.Now,.13f),"no unverified compounding");
            device.Now+=.01f;
            Check(ops.Update(3,false)==0 && Near(device.Now,.14f),"bad rate");
            g.Jobs.Clear();
            Check(ops.Update(10,false)==0 && ops.Working==0 && ops.Advanced==3,"release");
        }

        static void Observer() {
            Game g=new Game();
            var j=new Job(g);
            g.Layout(j.Target);
            g.Jobs.Clear();
            g[j.Target,"_isMalfunctioning"]=false;
            var lines=new List<string>();
            var probe=new DeckProbe(g,lines.Add);
            probe.Sample(0);
            g[j.Target,"_isMalfunctioning"]=true;
            probe.Sample(1);
            g.Jobs.Add(j.Task);
            g[j.Timer,"_started"]=false;
            foreach(var c in j.Crew) {
                g[c,"_target"]=j.Target;
                g[c,"_isWorking"]=false;
            }
            probe.Sample(2);
            g[j.Timer,"_started"]=true;
            g[j.Crew[0],"_target"]=0L;
            foreach(var c in j.Crew)g[c,"_isWorking"]=true;
            probe.Sample(3);
            foreach(var c in j.Crew)g[c,"_target"]=0L;
            j.Now=1f;
            probe.Sample(4);
            j.Now=29f;
            probe.Sample(6.9);
            g[j.Target,"_isMalfunctioning"]=false;
            probe.Sample(7);
            Check(probe.Completed==0 && probe.Active==1,"repair alone is not release");
            g.Jobs.Clear();
            probe.Sample(7.1);
            Check(probe.Completed==0,"task removal alone is not release");
            foreach(var c in j.Crew)g[c,"_isWorking"]=false;
            probe.Sample(7.2);
            Check(probe.Completed==1 && probe.Repaired==1 && probe.Active==0 &&
                lines.Any(s=>s.Contains("confirmed total=6.000 queue=0.000 approach=2.000 work=4.000 post_arrival=3.000") &&
                s.Contains("release_delay=0.200")),"repair timestamps");
            var fire=new Job(g,-1);
            fire.Now=.1f;
            probe.Sample(8);
            g.Jobs.Clear();
            g.Fires.Clear();
            g[fire.Crew[0],"_isWorking"]=false;
            probe.Sample(8.2);
            Check(probe.Completed==2 && probe.Extinguished==1 && probe.Active==0,"fire completed");
            g[j.Target,"_isMalfunctioning"]=true;
            g.Jobs.Add(j.Task);
            probe.Sample(9);
            g.Jobs.Clear();
            probe.Sample(9.1);
            probe.Sample(10.2);
            Check(probe.Completed==2 && lines.Any(s=>s.Contains("unconfirmed")),"cancellation not counted");
            Check(g.Writes==0,"observer writes");
        }

        static void Main() {
            Rates();
            Invalid();
            Transitions();
            Observer();
            Console.WriteLine("PASS: DeckRepairOps + DeckProbe, {0} offline assertions",checks);
        }
    }
}
