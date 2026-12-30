using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    // One instance per level. Caller supplies unpaused real seconds. We never
    // count the early OnUnitLanded broadcast as proof of physical touchdown.
    internal sealed class FlightProbe
    {
        readonly Game g;
        readonly Action<string> log;
        readonly Dictionary<long,Plane> units=new Dictionary<long,Plane>();
        readonly Dictionary<long,Job> jobs=new Dictionary<long,Job>();
        readonly Dictionary<long,int> sites=new Dictionary<long,int>();
        readonly Dictionary<long,double> catapults=new Dictionary<long,double>();
        static readonly string[] names={"unknown","Hornet","SuperHornet","Prowler","Hawkeye","Osprey",
            "Greyhound","Seahawk","Blackhawk","Chinook","Harrier","Viking"};
        sealed class Plane {
            internal int Id,Type;
            internal long Area,Job;
            internal bool Ground,Crash,Stun,Moving,Known;
            internal string Clip,Phase;
            internal float Speed;
            internal double Depart=-1,Land=-1,Touch=-1,ClipStart=-1,Last=-1,Gap,Next;
        }
        sealed class Job {
            internal int Id,State=-1;
            internal bool Pre,Running;
            internal double Launch=-1,Flight=-1,Wait=-1;
        }
        int nextId,nextJob;
        internal int Launches,AirTasks,Landings,Touchdowns,Completed,Unlocked,Released;
        string queue,at;
        bool error;
        double time;
        internal FlightProbe(Game game,Action<string> output){g=game;log=output;}
        static string F(double t){return t.ToString("0.000",CultureInfo.InvariantCulture);}
        static string Bit(bool b){return b?"1":"0";}
        string Since(double start){return start<0?"partial":F(time-start);}
        string Site(long area) {
            if(area==0)return "none";
            if(!sites.ContainsKey(area))sites[area]=sites.Count+1;
            string name=g.Type(area);
            return (name==""?"other":name)+"-"+sites[area];
        }
        string Mission(long m) {
            if(!g.Is(m,"Mission"))return "none";
            if(!jobs.ContainsKey(m))jobs[m]=new Job{Id=++nextJob};
            return jobs[m].Id.ToString(CultureInfo.InvariantCulture);
        }
        void ObserveJob(long m,bool removed) {
            if(!g.Is(m,"Mission"))return;
            string id=Mission(m);
            Job j=jobs[m];
            int state=g.Number(m,"_currentMissionState"),type=g.Number(m,"_requiredUnitType");
            long t=g.Link(m,"_prelaunchTimer"),c=g.Link(m,"_currentTimer");
            bool pre=g.Is(t,"GameTimer") && g.Flag(t,"_started");
            bool running=state==2 && g.Is(c,"GameTimer") && g.Flag(c,"_started");
            if(j.State!=state || j.Pre!=pre || j.Running!=running || removed) {
                string ev=removed?"queue_exit":j.State<0?"mission_seen":state==4?"mission_complete":
                    running && !j.Running?"air_task":pre && !j.Pre?"prelaunch":state==3?"return_queue":"mission";
                string line=at+"job="+id+" type="+type+" event="+ev+" state="+state+
                    " pre="+Bit(pre)+" task="+Bit(running)+" assigned="+g.Items(m,"_assignedUnits").Length;
                if(g.Is(t,"GameTimer"))line+=" pre_clock="+F(g.Value(t,"_elapsedTime"))+"/"+F(g.Value(t,"_duration"));
                if(g.Is(c,"GameTimer"))line+=" task_clock="+F(g.Value(c,"_elapsedTime"))+"/"+F(g.Value(c,"_duration"));
                if(j.State>=0 && pre && !j.Pre)j.Launch=time;
                if(running && !j.Running) {
                    line+=" pre_s="+Since(j.Launch);
                    if(j.State>=0)j.Flight=time;
                    if(j.Launch>=0)AirTasks++;
                }
                if(state==3 && j.State!=3) {
                    line+=" task_s="+Since(j.Flight);
                    if(j.State>=0)j.Wait=time;
                }
                if(state==4)line+=" queue_s="+Since(j.Wait);
                log(line);
            }
            j.State=state;j.Pre=pre;j.Running=running;
        }
        static string Clip(Game.Clip c,Game.Clip w) {
            if(w!=null && w.Name==Game.WarmUp)return "WarmUp";
            if(c==null)return "unknown";
            switch(c.Name) {
                case Game.Launch:return c.Progress<1?"Launch":"Launched";
                case Game.Landing:return "Landing";
                case Game.Miss:return "Miss";
                case Game.Idle:return "Base";
                case 503502064:case 1298776153:return "Crash";
                default:return "other";
            }
        }
        void ObservePlane(long u,Plane p) {
            bool grounded=g.Flag(u,"_isGrounded");
            long area=g.Link(u,"_currentRegion"),last=g.Link(u,"_lastRegion"),job=g.Link(u,"_mission");
            bool launch=FlightOps.LaunchSite(p.Type,g.Type(last)),land=FlightOps.LandingSite(p.Type,g.Type(area));
            bool inspect=!grounded || land || p.Known && (!p.Ground || p.Stun || p.Crash || p.Area!=area && p.Land>=0);
            if(g.Is(area,"Catapult") && !catapults.ContainsKey(area))catapults[area]=-1;
            if(g.Is(last,"Catapult") && !catapults.ContainsKey(last))catapults[last]=-1;
            if(inspect) {
                Game.Engine e=g.FlightEngine(u);
                Game.Clip c=g.FlightLayer(e,1),w=g.FlightLayer(e,0);
                long d=g.Link(u,"_unitDestructionController"),move=g.Link(u,"_movementAction");
                bool crash=g.Is(d,"UnitDestructionController") && g.Flag(d,"_canCrash");
                float stun=g.Is(move,"PathedMovementAction")?g.Value(move,"_stunTimer"):0;
                bool moving=g.Is(move,"PathedMovementAction") && g.Flag(move,"_isMoving");
                string phase=e==null?"unknown":FlightOps.ReadPhase(g,e).ToString();
                // Only an actual wait-for-warmup blocks the takeoff. The wing
                // layer can also animate independently during a fixed-wing launch.
                string clip=Clip(c,phase=="Warm"?w:null);
                float speed=e==null?0:e.Speed;
                Game.Clip playing=clip=="WarmUp"?w:c;
                string info=" job="+Mission(job)+" site="+Site(area)+" last="+Site(last)+" ground="+Bit(grounded)+
                    " crash="+Bit(crash)+" stun="+F(stun)+" taxi="+Bit(moving)+" phase="+phase+" clip="+clip+
                    " drive="+F(speed)+" norm="+(playing==null?"na":F(playing.Progress))+
                    " length="+(playing==null?"na":F(playing.Length));
                string prefix=at+"u="+p.Id+" plane="+names[p.Type]+" event=";
                if(p.Last>=0)p.Gap=Math.Max(p.Gap,time-p.Last);
                bool known=p.Known;
                bool depart=known && p.Ground && !grounded && area==0 && launch;
                bool accepted=known && !grounded && land && p.Area!=area;
                if(depart || accepted)p.Gap=p.Last<0?0:time-p.Last;
                string gap=" gap="+F(p.Gap);
                if(!known)log(prefix+"observed partial=1"+info);
                if(depart) {
                    Launches++;p.Depart=time;
                    Job first;
                    if(jobs.TryGetValue(job,out first) && first.Pre && first.Launch<0)first.Launch=time;
                    log(prefix+"launch"+info+gap);
                }
                if(accepted){Landings++;p.Land=time;p.Touch=-1;log(prefix+"landing_reserved previous_job="+Mission(p.Job)+info+gap);}
                if(known && !p.Ground && grounded && land) {
                    Touchdowns++;p.Touch=time;
                    log(prefix+"touchdown landing_s="+Since(p.Land)+info+gap);
                }
                if(known && p.Crash && !crash && grounded && land) {
                    Completed++;
                    log(prefix+"landing_end landing_s="+Since(p.Land)+" since_touch_s="+Since(p.Touch)+info+gap);
                }
                if(known && p.Stun && stun<=0 && grounded && p.Touch>=0) {
                    Unlocked++;
                    log(prefix+"lock_end landing_s="+Since(p.Land)+" since_touch_s="+Since(p.Touch)+info+gap);
                }
                if(known && !p.Moving && moving && p.Touch>=0)
                    log(prefix+"taxi_start landing_s="+Since(p.Land)+info+gap);
                if(known && p.Area!=area && FlightOps.LandingSite(p.Type,g.Type(p.Area)) && p.Land>=0) {
                    Released++;
                    log(prefix+"site_left previous="+Site(p.Area)+" landing_s="+Since(p.Land)+info+gap);
                    p.Land=-1;p.Touch=-1;
                }
                if(p.Clip!=clip) {
                    string extra=" from="+(p.Clip??"none")+" prev_clip_s="+Since(p.ClipStart);
                    if(clip=="Launched" && p.Clip=="Launch")extra+=" launch_s="+Since(p.Depart);
                    log(prefix+"clip"+extra+info+gap);
                    p.ClipStart=known?time:-1;p.Next=time+.5;
                } else if(p.Phase!=phase || p.Speed!=speed)log(prefix+"playback"+info+gap);
                else if(time>=p.Next && (phase!="None" || clip=="Landing" || clip=="Launch")) {
                    log(prefix+"progress"+info+gap);p.Next=time+.5;
                }
                p.Clip=clip;p.Speed=speed;p.Phase=phase;p.Crash=crash;p.Stun=stun>0;p.Moving=moving;
            }
            p.Ground=grounded;p.Area=area;p.Known=true;p.Last=time;p.Job=job;
        }
        internal void Sample(double seconds) {
            if(!(seconds>=0 && seconds<double.MaxValue))return;
            time=seconds;at="flight t="+F(time)+" ";
            try {
                long manager=g.Instance("UnitManager"),orders=g.Instance("MissionManager");
                if(manager==0 || orders==0 || !g.Current())return;
                at+="game="+F(g.Value(g.Timer,"_elapsedTime"))+" ";
                var inbound=g.Items(orders,"_inboundMissionQueue");
                var outbound=g.Items(orders,"_outboundMissionQueue");
                var all=new HashSet<long>(inbound.Concat(outbound));
                foreach(long m in all)ObserveJob(m,false);
                var live=new HashSet<long>();
                int waiting=0,reserved=0;
                var linked=new HashSet<long>();
                foreach(long u in g.Items(manager,"_units")) {
                    if(!g.Is(u,"Unit") || g.Ptr(u+16)==0 || g.Flag(u,"_isBeingDestroyed"))continue;
                    int type=g.Number(u,"_unitType");
                    if(type<1 || type>=names.Length || !live.Add(u))continue;
                    Plane p;
                    if(!units.TryGetValue(u,out p))units[u]=p=new Plane{Id=++nextId,Type=type};
                    ObservePlane(u,p);
                    if(p.Job!=0 && linked.Add(p.Job) && !all.Contains(p.Job))ObserveJob(p.Job,false);
                    if(!p.Ground && FlightOps.LandingSite(p.Type,g.Type(p.Area)))reserved++;
                    if(!p.Ground && p.Area==0 && g.Is(p.Job,"Mission") && g.Number(p.Job,"_currentMissionState")==3)waiting++;
                }
                foreach(long u in units.Keys.Where(k=>!live.Contains(k)).ToArray()) {
                    log(at+"u="+units[u].Id+" event=untracked");units.Remove(u);
                }
                foreach(long m in jobs.Keys.Where(k=>!all.Contains(k) && !linked.Contains(k)).ToArray()) {
                    ObserveJob(m,true);jobs.Remove(m);
                }
                foreach(long a in catapults.Keys.ToArray()) {
                    if(!g.Is(a,"Catapult") || g.Ptr(a+16)==0){catapults.Remove(a);continue;}
                    bool running=g.Link(a,"_launchProcess")!=0;
                    if(running!=(catapults[a]>=0)) {
                        log(at+"site="+Site(a)+" event="+(running?"catapult_active":"catapult_reset occupied_s="+Since(catapults[a])));
                        catapults[a]=running?time:-1;
                    }
                }
                string text="inbound="+inbound.Length+" outbound="+outbound.Length+" waiting_state3="+waiting+
                    " reserved="+reserved+" aircraft="+live.Count;
                if(text!=queue){log(at+"event=queues "+text);queue=text;}
                error=false;
            } catch(Exception ex) {
                if(!(ex is IOException || ex is InvalidDataException))throw;
                if(!error)log(at+"event=missed_sample reason="+ex.Message);
                error=true;
            }
        }
    }
}
