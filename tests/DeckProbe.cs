using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    // Per-level observer. All timestamps are observation times on the caller's
    // pause-adjusted monotonic clock. No inference of elapsed time from frame rate.
    internal sealed class DeckProbe
    {
        readonly Game g;
        readonly Action<string> log;
        readonly Dictionary<long, Job> active = new Dictionary<long, Job>();
        readonly Dictionary<long, string> devices = new Dictionary<long, string>();
        readonly Dictionary<long, int> members = new Dictionary<long, int>();
        readonly HashSet<long> seen = new HashSet<long>();
        int serial;
        double nextWarn, nextIndex;
        bool indexed, firesSampled;
        internal int Completed, Repaired, Extinguished;
        internal int Active { get { return active.Count; } }

        sealed class Job
        {
            internal int Id, Required;
            internal string Target;
            internal bool Fire;
            internal double Damage=-1, Task=-1, Assigned=-1, Started=-1, Arrived=-1, Restored=-1, Removed=-1, Released=-1;
            internal long TaskId, Timer;
            internal long[] Crew = new long[0];
            internal readonly HashSet<long> Arrivals = new HashSet<long>();
            internal float Last=-1, Duration, AtArrival=-1, NextLog;
        }

        internal DeckProbe(Game g, Action<string> log) { this.g=g; this.log=log; }

        static string F(double x) { return x < 0 ? "NA" : x.ToString("F3",CultureInfo.InvariantCulture); }
        static string Span(double a, double b) { return a < 0 || b < a ? "NA" : F(b-a); }
        void Note(double t, Job j, string message)
        {
            log("DECK t="+F(t)+" id="+j.Id+" target="+j.Target+" "+message);
        }

        void Layout()
        {
            long manager=g.Instance("DeckManager");
            if(manager==0)return;
            long layout=g.Link(manager,"_carrierLayout");
            if(!g.Is(layout,"CarrierLayout"))return;
            long array=g.Link(layout,"_malfunctioners");
            long count=array==0?0:g.Ptr(array+24);
            if(count<1 || count>64)return;
            for(int i=0;i<count;i++) {
                long link=g.Ptr(array+32+i*8);
                if(!g.Is(link,"MalfunctionerLink"))continue;
                long device=g.Link(link,"_malfunctioningObject");
                if(!g.Is(device,"MalfunctioningObject") || g.Ptr(device+16)==0)continue;
                devices[device]=Name(device)+"-"+i;
            }
        }
        string Name(long device)
        {
            int kind=g.Number(device,"_malfunctionType");
            return kind==0?"Elevator":kind==1?"RepairBay":kind==2?"LandingStrip":kind==3?"Catapult":"Unknown";
        }

        Job Begin(long target, bool fire, double t, bool observed)
        {
            Job j;
            if(active.TryGetValue(target,out j))return j;
            string tag;
            if(!devices.TryGetValue(target,out tag))tag=fire?"Fire":Name(target);
            j=new Job {Id=++serial,Target=tag,Fire=fire,Damage=observed?t:-1};
            active.Add(target,j);
            Note(t,j,observed?"damage":"already_damaged");
            return j;
        }

        void Observe(long task, double t, HashSet<long> fires)
        {
            if(!g.Is(task,"CrewTask"))return;
            long action=g.Link(task,"_actionToPerform");
            bool fire=g.Is(action,"ExtinguishFireAction");
            if(!fire && !g.Is(action,"RepairMalfunctionAction"))return;
            long target=g.Link(action,fire?"_fireSection":"_malfunctioningObject");
            if(!g.Is(target,fire?"FireSection":"MalfunctioningObject"))return;
            if(fire ? fires==null || !fires.Contains(target) : !g.Flag(target,"_isMalfunctioning"))return;
            long timer=g.Link(task,"_progressTimer");
            if(!g.Is(timer,"GameTimer"))return;
            Job j=Begin(target,fire,t,false);
            if(j.TaskId!=0 && (j.TaskId!=task || j.Timer!=timer)) {
                Note(t,j,"replaced");
                active.Remove(target);
                j=Begin(target,fire,t,false);
            }
            if(j.TaskId==0) {
                j.Task=t;
                j.TaskId=task;
                j.Timer=timer;
                j.Duration=g.Value(timer,"_duration");
                j.Required=g.Number(task,"_requiredCrewCount");
                Note(t,j,"task required="+j.Required+" nominal="+F(j.Duration));
            }
            var crew=g.Items(task,"_assignedCrewMembers");
            if(crew.Any(c=>!g.Is(c,"CrewMember") || g.Ptr(c+16)==0))return;
            if(!crew.SequenceEqual(j.Crew)) {
                foreach(var c in crew)if(!members.ContainsKey(c))members.Add(c,members.Count+1);
                j.Crew=crew;
                j.Assigned=crew.Length==j.Required?t:-1;
                j.Arrived=-1;
                j.AtArrival=-1;
                j.Arrivals.IntersectWith(crew);
                Note(t,j,"assigned n="+crew.Length+" crew="+String.Join(",",crew.Select(c=>members[c].ToString())));
            }
            bool started=g.Flag(timer,"_started") && !g.Flag(timer,"_paused");
            float elapsed=g.Value(timer,"_elapsedTime");
            foreach(var c in crew)
                if(g.Link(c,"_target")==0 && j.Arrivals.Add(c))Note(t,j,"arrive member="+members[c]);
            if(started && j.Started<0) {
                j.Started=t;
                Note(t,j,"work_start elapsed="+F(elapsed)+" arrived="+j.Arrivals.Count);
            }
            if(j.Arrived<0 && j.Assigned>=0 && j.Arrivals.Count==j.Required) {
                j.Arrived=t;
                j.AtArrival=elapsed;
                Note(t,j,"arrive_all elapsed="+F(elapsed));
            }
            if(started && elapsed>j.Last) {
                j.Last=elapsed;
                if(elapsed>=j.NextLog || elapsed>=j.Duration-.001f && j.NextLog<j.Duration+1) {
                    Note(t,j,"progress elapsed="+F(elapsed)+" nominal="+F(j.Duration));
                    j.NextLog=elapsed>=j.Duration-.001f?j.Duration+1:elapsed+j.Duration/10;
                }
            }
        }

        void Check(long target, Job j, double t, HashSet<long> fires, long[] tasks)
        {
            bool restored=j.Fire ? fires!=null && !fires.Contains(target) :
                g.Is(target,"MalfunctioningObject") && g.Ptr(target+16)!=0 && !g.Flag(target,"_isMalfunctioning");
            if(restored && j.Restored<0) {
                j.Restored=t;
                Note(t,j,j.Fire?"fire_removed":"operational");
            }
            if(j.TaskId!=0 && tasks.Contains(j.TaskId))return;
            if(j.TaskId==0 && !restored)return;
            if(j.Removed<0) {
                j.Removed=t;
                Note(t,j,j.TaskId==0?"task_unobserved":"task_removed");
            }
            if(j.Released<0 && j.Assigned>=0 && j.Crew.Length>0) {
                int free=0, reassigned=0;
                foreach(long c in j.Crew) {
                    if(!g.Is(c,"CrewMember") || g.Ptr(c+16)==0)continue;
                    if(tasks.Any(q=>g.Is(q,"CrewTask") && g.Items(q,"_assignedCrewMembers").Contains(c)))reassigned++;
                    else if(!g.Flag(c,"_isWorking"))free++;
                }
                if(free+reassigned==j.Required) {
                    j.Released=t;
                    Note(t,j,"released free="+free+" reassigned="+reassigned);
                }
            }
            if(j.Started>=0 && j.Restored>=0 && j.Released>=0 && j.Last>0) {
                Completed++;
                if(j.Fire)Extinguished++;else Repaired++;
                Note(t,j,"confirmed total="+Span(j.Damage,j.Restored)+" queue="+Span(j.Task,j.Assigned)+
                    " approach="+Span(j.Assigned,j.Arrived)+" work="+Span(j.Started,j.Restored)+
                    " post_arrival="+Span(j.Arrived,j.Restored)+" arrival_elapsed="+F(j.AtArrival)+
                    " last_elapsed="+F(j.Last)+" release_delay="+Span(j.Restored,j.Released));
                active.Remove(target);
            } else if(t-j.Removed>1) {
                Note(t,j,"unconfirmed");
                active.Remove(target);
            }
        }

        internal void Sample(double seconds)
        {
            try {
                if(!indexed && seconds>=nextIndex) {
                    nextIndex=seconds+2;
                    g.IndexTypes();
                    Layout();
                    indexed=devices.Count>0 && g.Class("ExtinguishFireAction")!=0 && g.Class("CrewTask")!=0;
                    if(indexed)log("DECK t="+F(seconds)+" layout count="+devices.Count);
                }
                long manager=g.Instance("CrewManager");
                if(manager==0)return;
                var tasks=g.Items(manager,"_crewTasks");
                foreach(var target in devices.Keys) {
                    if(!g.Is(target,"MalfunctioningObject") || g.Ptr(target+16)==0)continue;
                    if(g.Flag(target,"_isMalfunctioning"))Begin(target,false,seconds,seen.Contains(target));
                    seen.Add(target);
                }
                long env=g.Instance("EnvironmentManager");
                var fires=env==0?null:new HashSet<long>(g.Items(env,"_fireSections"));
                if(fires!=null) {
                    foreach(long target in fires)if(g.Is(target,"FireSection"))Begin(target,true,seconds,firesSampled);
                    firesSampled=true;
                }
                foreach(long task in tasks)Observe(task,seconds,fires);
                foreach(var pair in active.ToArray())Check(pair.Key,pair.Value,seconds,fires,tasks);
            }
            catch(Exception ex) {
                if(!(ex is IOException || ex is InvalidDataException))throw;
                if(seconds>=nextWarn) {
                    nextWarn=seconds+2;
                    log("DECK t="+F(seconds)+" sample_skipped "+ex.Message);
                }
            }
        }
    }
}
