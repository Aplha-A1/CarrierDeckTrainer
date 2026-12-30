using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    // Changes follow advances observed in the game's local clocks. No wall-clock
    // catch-up, no rewriting durations and no completing work on the game's behalf.
    internal static class Pacing
    {
        internal static bool ValidRate(int rate) {
            return rate==2||rate==5||rate==10||rate==20||rate==50||rate==100;
        }
        internal static float Step(float previous,float current,float duration,int rate,float cap) {
            float dt=current-previous;
            if(!ValidRate(rate) || !(previous>=0 && dt>0 && dt<0.5f && current<duration && duration<1000f && cap>0))return current;
            float limit=duration-Math.Min(.0002f,duration*.01f);
            return Math.Max(current,Math.Min(limit,current+Math.Min((rate-1)*dt,Math.Max(0,cap-dt))));
        }
    }
    internal sealed class Operations
    {
        readonly Game g;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Dictionary<long,long> repair=new Dictionary<long,long>();
        readonly Dictionary<long,Tick> work=new Dictionary<long,Tick>(),motion=new Dictionary<long,Tick>();
        readonly Dictionary<long,List<long>> moving=new Dictionary<long,List<long>>();
        readonly Dictionary<long,long> commands=new Dictionary<long,long>(),lastAdvance=new Dictionary<long,long>(),lastSearch=new Dictionary<long,long>();
        long nextScan,nextHealthScan,nextIndex,nextLifts;
        long[] lifts=new long[0];
        internal int Healed,Accelerated,Advanced,LiftSteps;
        internal int HealthCount { get {return repair.Count;} }
        internal int Working,Moving;
        class Tick {internal long Owner,Command;internal int Phase,Node;internal float Last,Duration;internal bool Confirmed;}
        static readonly HashSet<string> service=new HashSet<string>(new[]{"RefuelAction","RepairAction","LoadForAIR","LoadForAMP","LoadForCAS","LoadForEWA","LoadForRES","LoadForSPE","LoadForSUB","LoadForSUR"});
        readonly bool trucks;
        internal Operations(Game game,bool cargo=false) {g=game;trucks=cargo;}
        internal static bool MatchesUnit(int type,bool truck) {
            return truck ? type==12 : type>=1 && type<=11;
        }
        internal HashSet<long> Aircraft() {return Units(false);}
        internal HashSet<long> Units(bool truck) {
            var ret=new HashSet<long>();
            long manager=g.Instance("UnitManager");
            if(manager==0)throw new IOException("等待机队就绪");
            foreach(long u in g.Items(manager,"_units")) {
                if(!g.Is(u,"Unit") || g.Ptr(u+16)==0)continue;
                int t=g.Number(u,"_unitType");
                if(MatchesUnit(t,truck) && !g.Flag(u,"_isBeingDestroyed"))ret.Add(u);
            }
            return ret;
        }
        internal int Fleet(HashSet<long> planes,bool paused) {
            foreach(long u in repair.Keys.Where(x=>!planes.Contains(x)).ToArray())repair.Remove(u);
            if(repair.Count<planes.Count && clock.ElapsedMilliseconds>=nextHealthScan) {
                nextHealthScan=clock.ElapsedMilliseconds+750;
                var missing=new HashSet<long>(planes.Except(repair.Keys));
                foreach(long action in g.Objects("RepairAction",missing,false)) {
                    long u=g.Link(action,"_unit"),h=g.Link(action,"_health");
                    if(g.Ptr(action+16)!=0 && g.Is(h,"Health") && g.Ptr(h+16)!=0 && planes.Contains(u))
                        repair[u]=action;
                }
            }
            int count=0;
            foreach(var kv in repair.ToArray()) {
                long u=kv.Key,a=kv.Value;
                if(!g.Is(a,"RepairAction") || g.Ptr(a+16)==0 || g.Link(a,"_unit")!=u) {repair.Remove(u);continue;}
                long hp=g.Link(a,"_health");
                if(!g.Is(hp,"Health") || g.Ptr(hp+16)==0){repair.Remove(u);continue;}
                float max=g.Value(hp,"_maxHealth"),current=g.Value(hp,"_currentHealth");
                if(!(max==100 && current<=max && current>=-1000))throw new InvalidDataException("飞机生命结构异常");
                // Do not revive a lost unit, roll back a malfunction or invalidate a
                // repair tutorial. Incoming combat rolls are handled separately.
                if(current<=0)continue;
                if(!paused && current<max && g.Flag(u,"_isOnMission") && g.Number(hp,"_nextMalfunction")==0 &&
                    g.Link(a,"_unit")==u && g.Link(a,"_health")==hp && !g.Flag(u,"_isBeingDestroyed")) {
                    if(g.UpdateValue(hp,"Health","_currentHealth",current,max))Healed++;
                }
                count++;
            }
            return count;
        }
        internal void ResetService() {work.Clear();Working=0;}
        internal void ResetMove() {motion.Clear();moving.Clear();commands.Clear();lastAdvance.Clear();lastSearch.Clear();Moving=0;nextScan=0;}
        internal int Service(int rate,bool paused) {
            long manager=g.Instance("CrewManager");
            if(manager==0)throw new IOException("等待地勤队列");
            int result=0; Working=0;
            var live=new HashSet<long>();
            foreach(long job in g.Items(manager,"_crewTasks")) {
                if(!g.Is(job,"CrewTask"))throw new InvalidDataException("地勤任务已切换");
                long action=g.Link(job,"_actionToPerform");
                if(!service.Contains(g.Type(action)))continue;
                long timer=g.Link(job,"_progressTimer");
                if(!g.Is(timer,"GameTimer") || timer==g.Timer)throw new InvalidDataException("整备计时器异常");
                if(!g.Flag(timer,"_started") || g.Flag(timer,"_paused") || g.Flag(timer,"_useUnscaledTime"))continue;
                float duration=g.Value(timer,"_duration"),now=g.Value(timer,"_elapsedTime");
                if(!(duration>0 && duration<600 && now>=0))continue;
                live.Add(timer);Working++;
                Tick prior;
                if(!work.TryGetValue(timer,out prior) || prior.Owner!=job || prior.Duration!=duration || now<prior.Last || paused) {
                    work[timer]=new Tick{Owner=job,Duration=duration,Last=now};continue;
                }
                float next=Pacing.Step(prior.Last,now,duration,rate,rate==100?duration*.46f:duration);
                prior.Last=now;
                if(next>now && g.Link(job,"_progressTimer")==timer && g.Link(job,"_actionToPerform")==action &&
                   g.Flag(timer,"_started") && !g.Flag(timer,"_paused") && !g.Flag(g.Scene,"_isGamePaused") &&
                   g.UpdateValue(timer,"GameTimer","_elapsedTime",now,next)){
                    prior.Last=next;prior.Confirmed=true;Accelerated++;
                }
                if(prior.Confirmed)result++;
            }
            foreach(long p in work.Keys.Where(x=>!live.Contains(x)).ToArray())work.Remove(p);
            return result;
        }

        bool MatchesRegion(long iter,long owner) {
            long goal=g.Link(owner,"_targetedRegion");
            return goal!=0 && goal==g.Link(iter,"region");
        }
        bool OwnsMovement(long owner,HashSet<long> units) {
            long u=g.Link(owner,"_unit");
            return units.Contains(u) && g.Is(u,"Unit") && g.Ptr(u+16)!=0 &&
                MatchesUnit(g.Number(u,"_unitType"),trucks) && g.Link(u,"_movementAction")==owner &&
                g.Flag(u,"_isGrounded") && !g.Flag(u,"_isBeingDestroyed");
        }
        void FindRoutines(string type,HashSet<long> owners,bool cached) {
            if(owners.Count==0)return;
            foreach(long iter in g.Objects(type,owners,cached)) {
                if(g.Number(iter,"$PC")<=0 || g.Flag(iter,"$disposing"))continue;
                long action=g.Link(iter,"$this");
                if(trucks && !MatchesRegion(iter,action))continue;
                List<long> list;
                if(!moving.TryGetValue(action,out list))moving[action]=list=new List<long>();
                if(!list.Contains(iter))list.Add(iter);
            }
        }
        internal int Movement(HashSet<long> planes,int rate,bool paused) {
            long nowMs=clock.ElapsedMilliseconds;
            if(!trucks && nowMs>=nextLifts) {
                long deck=g.Instance("DeckManager");
                if(deck==0)throw new IOException("等待甲板就绪");
                lifts=g.Items(deck,"_regions").Where(x=>g.Is(x,"Elevator")).ToArray();
                nextLifts=nowMs+1000;
            }
            var active=new HashSet<long>();
            foreach(long u in planes) {
                if(!g.Is(u,"Unit") || !MatchesUnit(g.Number(u,"_unitType"),trucks))continue;
                long a=g.Link(u,"_movementAction");
                if(!g.Is(a,"PathedMovementAction") || !g.Flag(a,"_isMoving") || g.Link(a,"_unit")!=u ||
                    !g.Flag(u,"_isGrounded") || g.Link(a,"_movementRoutine")==0)continue;
                active.Add(a);
            }
            var platforms=new HashSet<long>(lifts.Where(x=>g.Is(x,"Elevator") && g.Ptr(x+16)!=0 && g.Flag(x,"_isMoving")));
            Moving=active.Count+platforms.Count;
            if(Moving==0 || paused) {ResetMove();return 0;}
            foreach(long owner in commands.Keys.Where(x=>!active.Contains(x)&&!platforms.Contains(x)).ToArray()) {
                commands.Remove(owner);lastAdvance.Remove(owner);lastSearch.Remove(owner);
            }
            foreach(long owner in active.Concat(platforms)) {
                long id=active.Contains(owner)?g.Link(owner,"_movementRoutine"):g.Number(owner,"<MovementDirection>k__BackingField");
                long priorId;
                if(!commands.TryGetValue(owner,out priorId) || priorId!=id) {
                    commands[owner]=id;lastSearch[owner]=nowMs;lastAdvance.Remove(owner);
                    moving.Remove(owner);nextScan=0;
                }
            }
            foreach(long owner in moving.Keys.ToArray()) {
                if(!active.Contains(owner)&&!platforms.Contains(owner)){moving.Remove(owner);continue;}
                moving[owner].RemoveAll(x=>!g.Is(x,platforms.Contains(owner)?Game.Lift:Game.Move) || g.Link(x,"$this")!=owner ||
                    g.Number(x,"$PC")<=0 || g.Flag(x,"$disposing"));
                if(moving[owner].Count==0)moving.Remove(owner);
            }
            // A cancelled iterator can still be reachable until the next GC.
            // Rediscover a stalled owner, never use a stale PC as a completion signal.
            var stalled=new HashSet<long>(commands.Keys.Where(o=>nowMs-lastSearch[o]>650 &&
                 (!lastAdvance.ContainsKey(o) || nowMs-lastAdvance[o]>500)));
            var missing=new HashSet<long>(active.Where(x=>!moving.ContainsKey(x)||stalled.Contains(x)));
            var elevators=new HashSet<long>(platforms.Where(x=>!moving.ContainsKey(x)||stalled.Contains(x)));
            if((missing.Count+elevators.Count)>0 && nowMs>=nextScan) {
                if((missing.Count>0 && g.Class(Game.Move)==0 || elevators.Count>0 && g.Class(Game.Lift)==0) && nowMs>=nextIndex) {
                    g.IndexTypes();nextIndex=nowMs+1000;
                }
                foreach(long o in missing.Concat(elevators))lastSearch[o]=nowMs;
                FindRoutines(Game.Move,missing,true); FindRoutines(Game.Lift,elevators,true);
                missing.RemoveWhere(x=>moving.ContainsKey(x)&&!stalled.Contains(x));
                elevators.RemoveWhere(x=>moving.ContainsKey(x)&&!stalled.Contains(x));
                FindRoutines(Game.Move,missing,false); FindRoutines(Game.Lift,elevators,false);
                nextScan=nowMs+180;
            }
            var live=new HashSet<long>();
            int confirmed=0;
            foreach(var item in moving) {
                long owner=item.Key;
                bool lift=platforms.Contains(owner);
                string type=lift?Game.Lift:Game.Move;
                foreach(long iter in item.Value) {
                    if(!g.Is(iter,type) || g.Link(iter,"$this")!=owner)continue;
                    int pc=g.Number(iter,"$PC");
                    if(lift ? pc!=1 : pc!=2 && pc!=3 && pc!=5 && pc!=6)continue;
                    string field=lift?"<t>__0":"<time>__0";
                    string length=lift?"<modifiedMovementDuration>__0":pc==3?"<movementDuration>__1":"<pivotDuration>__0";
                    float current=g.Value(iter,field),duration=g.Value(iter,length);
                    int node=lift?0:g.Number(iter,"<nodeIndex>__0");
                    if(!(duration>0 && duration<120 && current>=0 && current<duration))continue;
                    live.Add(iter);
                    Tick prior;
                    if(!motion.TryGetValue(iter,out prior)||prior.Owner!=owner||prior.Command!=commands[owner]||prior.Phase!=pc||prior.Node!=node||prior.Duration!=duration||current<prior.Last) {
                        motion[iter]=new Tick{Owner=owner,Command=commands[owner],Phase=pc,Node=node,Duration=duration,Last=current};continue;
                    }
                    float cap=lift?.35f:pc==3?(trucks?.18f:.145f):trucks?.35f:.20f;
                    float end=duration;
                    // The truck's Bezier exit evaluates an unclamped parameter.
                    // Leave both sides of the turn to the engine's branch checks.
                    if(trucks && pc==3) {
                        bool exiting=g.Flag(iter,"<isExitingCurve>__0");
                        float boundary=g.Value(iter,exiting?"<curveEndTime>__1":"<curveStartTime>__1");
                        if(current<boundary)end=Math.Min(end,boundary);
                    }
                    float next=Pacing.Step(prior.Last,current,end,rate,cap);
                    prior.Last=current;
                    // An abandoned iterator may retain $PC. Require its own clock to
                    // be progressing and check its owner and node again after sampling.
                    if(next>current && g.Number(iter,"$PC")==pc && g.Link(iter,"$this")==owner &&
                       commands[owner]==(lift?g.Number(owner,"<MovementDirection>k__BackingField"):g.Link(owner,"_movementRoutine")) &&
                       (lift || (g.Number(iter,"<nodeIndex>__0")==node && OwnsMovement(owner,planes))) && (!trucks || MatchesRegion(iter,owner)) && g.Flag(owner,"_isMoving") &&
                       !g.Flag(g.Scene,"_isGamePaused") && g.UpdateValue(iter,type,field,current,next)) {
                        prior.Last=next;lastAdvance[owner]=nowMs;if(lift)LiftSteps++;else Advanced++;
                    }
                }
                // Retain the success indication across a short same-command node boundary.
                long last;
                if(lastAdvance.TryGetValue(owner,out last) && nowMs-last<140)confirmed++;
            }
            foreach(long key in motion.Keys.Where(x=>!live.Contains(x)).ToArray())motion.Remove(key);
            return confirmed;
        }
    }
}
