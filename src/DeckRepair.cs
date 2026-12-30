using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    // Only the scaled work clock of a staffed, on-site damage-control task.
    // The game retains all assignments, damage flags, effects and callbacks.
    internal sealed class DeckRepairOps
    {
        readonly Game g;
        readonly Stopwatch clock=Stopwatch.StartNew();
        long nextIndex;
        readonly Dictionary<long,Tick> work=new Dictionary<long,Tick>();
        internal int Working,Advanced;

        sealed class Tick
        {
            internal long Task,Action,Target;
            internal long[] Crew;
            internal float Last,Duration;
            internal bool Confirmed;
        }

        internal DeckRepairOps(Game g) {this.g=g;}
        internal void Reset() {work.Clear();Working=0;}

        bool Running(long timer)
        {
            return timer!=g.Timer && g.Is(timer,"GameTimer") && g.Flag(timer,"_started") &&
                   !g.Flag(timer,"_paused") && !g.Flag(timer,"_useUnscaledTime");
        }

        bool AtSite(long[] crew,int required)
        {
            // BeginWork can run within the arrival loop. Even a member still
            // en route may already have _isWorking set. Require every arrival.
            return crew.Length==required && crew.Distinct().Count()==required &&
                crew.All(c=>g.Is(c,"CrewMember") && g.Ptr(c+16)!=0 &&
                    g.Number(c,"_crewMemberType")==6 && g.Link(c,"_target")==0 && g.Flag(c,"_isWorking"));
        }

        bool Damaged(long action,long target,bool fire,int required,float duration)
        {
            if(g.Ptr(action+16)==0 || g.Ptr(target+16)==0)return false;
            if(fire) {
                if(required!=1 || !g.Is(action,"ExtinguishFireAction") || !g.Is(target,"FireSection") ||
                    g.Link(action,"_fireSection")!=target || g.Link(target,"_extinguishFireAction")!=action ||
                    g.Value(action,"_timeToExtinguish")!=duration)return false;
                long manager=g.Instance("EnvironmentManager");
                return manager!=0 && g.Items(manager,"_fireSections").Contains(target);
            }
            return g.Is(action,"RepairMalfunctionAction") && g.Is(target,"MalfunctioningObject") &&
                g.Link(action,"_malfunctioningObject")==target && g.Flag(target,"_isMalfunctioning") &&
                g.Number(action,"_requiredCrewMemberType")==6 && g.Number(action,"_requiredCrewCount")==required &&
                g.Value(action,"_repairTime")==duration;
        }

        internal int Update(int rate,bool paused)
        {
            if(paused || !Pacing.ValidRate(rate)) {Reset();return 0;}
            long manager=g.Instance("CrewManager");
            if(manager==0)throw new IOException("等待地勤队列");
            var tasks=g.Items(manager,"_crewTasks");
            if(tasks.Length!=0 && clock.ElapsedMilliseconds>=nextIndex &&
                (g.Class("CrewTask")==0 || g.Class("RepairMalfunctionAction")==0 || g.Class("ExtinguishFireAction")==0)) {
                nextIndex=clock.ElapsedMilliseconds+2000;
                g.IndexTypes();
            }
            int result=0;
            Working=0;
            var live=new HashSet<long>();
            foreach(long task in tasks) {
                if(!g.Is(task,"CrewTask"))throw new InvalidDataException("地勤任务已切换");
                if(g.Number(task,"_requiredCrewMemberType")!=6)continue;
                long action=g.Link(task,"_actionToPerform");
                bool fire=g.Is(action,"ExtinguishFireAction");
                if(!fire && !g.Is(action,"RepairMalfunctionAction"))continue;
                long timer=g.Link(task,"_progressTimer");
                if(!Running(timer))continue;
                long target=g.Link(action,fire?"_fireSection":"_malfunctioningObject");
                int required=g.Number(task,"_requiredCrewCount");
                float duration=g.Value(timer,"_duration");
                if(target==0 || required<1 || required>32 || !(duration>0 && duration<600) ||
                    g.Value(task,"_workDuration")!=duration || !Damaged(action,target,fire,required,duration))continue;
                var crew=g.Items(task,"_assignedCrewMembers");
                if(!AtSite(crew,required))continue;
                float now=g.Value(timer,"_elapsedTime");
                if(!(now>=0 && now<duration) || !live.Add(timer))continue;
                Working++;
                Tick prior;
                if(!work.TryGetValue(timer,out prior) || prior.Task!=task || prior.Action!=action ||
                    prior.Target!=target || prior.Duration!=duration || now<prior.Last || !prior.Crew.SequenceEqual(crew)) {
                    work[timer]=new Tick{Task=task,Action=action,Target=target,Duration=duration,Crew=crew,Last=now};
                    continue;
                }
                float next=Pacing.Step(prior.Last,now,duration,rate,rate==100?duration*.46f:duration);
                prior.Last=now;
                if(next>now) {
                    // Reject stale references even if the old timer is still allocated.
                    if(g.Instance("CrewManager")!=manager || !g.Items(manager,"_crewTasks").Contains(task) ||
                        !g.Is(task,"CrewTask") || g.Link(task,"_actionToPerform")!=action ||
                        g.Link(task,"_progressTimer")!=timer || !crew.SequenceEqual(g.Items(task,"_assignedCrewMembers")) ||
                        !AtSite(crew,required) || !Damaged(action,target,fire,required,duration) ||
                        !Running(timer) || g.Value(timer,"_duration")!=duration || g.Flag(g.Scene,"_isGamePaused")) {
                        work.Remove(timer);
                        continue;
                    }
                    if(g.UpdateValue(timer,"GameTimer","_elapsedTime",now,next)) {
                        prior.Last=next;
                        prior.Confirmed=true;
                        Advanced++;
                    } else {
                        // A concurrent game tick or failed read-back invalidates
                        // the baseline. Never multiply a possibly written step.
                        work.Remove(timer);
                        continue;
                    }
                }
                if(prior.Confirmed)result++;
            }
            foreach(long timer in work.Keys.Where(p=>!live.Contains(p)).ToArray())work.Remove(timer);
            return result;
        }
    }
}
