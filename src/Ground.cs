using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

namespace CarrierDeckTrainer
{
    internal sealed partial class Game
    {
        // Steam 17101646, Unity 2017.4.40f1 x64 only. Never edit the component,
        // which retains each member's randomized speed for the life of the agent.
        internal sealed class Agent {
            internal long Member,Wrapper,Native,Handle;
            internal int Slot,InstanceId;
            internal float Base;
            internal long Original {get{return Pair(4,Base);}}
        }
        internal static long Pair(float acceleration,float speed) {
            return (long)(uint)BitConverter.ToInt32(BitConverter.GetBytes(acceleration),0) |
                ((long)BitConverter.ToInt32(BitConverter.GetBytes(speed),0)<<32);
        }
        internal Agent Identify(long person) {
            if(!Is(person,"CrewMember") || Ptr(person+16)==0)return null;
            int kind=Number(person,"_crewMemberType");
            if(kind<1 || kind>7)return null;
            long a=Link(person,"_navMeshAgent"),c=Ptr(Ptr(a));
            if(a==0 || c==0 || Name(Ptr(c+ClassName))!="NavMeshAgent" ||
                Name(Ptr(c+0x58))!="UnityEngine.AI")return null;
            long n=Ptr(a+16);
            if(n==0 || Ptr(n+0x28)!=a)return null;
            // The registration index at 0x78 diverges from the crowd slot
            // after a restart. Check the complete handle including generation.
            long handle=Ptr(n+0x60);
            if((handle&15)!=1 || handle>>32==0)return null;
            int id=(int)handle>>4;
            float speed=Single(n+0x50);
            if(id<0 || id>=512 || !(speed>=4.25f && speed<=5.75f) ||
               Single(n+0x54)!=300 || Single(n+0x58)!=4 || Single(n+0x5c)!=1 ||
               Single(n+0x48)!=1.7f || Int(n+0x84)!=50 || Int(n+0x7c)!=4)return null;
            return new Agent{Member=person,Wrapper=a,Native=n,Handle=handle,Slot=id,InstanceId=Int(n+8),Base=speed};
        }
        const int Stride=704;
        internal long Crowd(long header) {
            if(header==0)return 0;
            int count=Int(header-28),cap=Int(header-32);
            if(count<6 || cap<count || cap>512 || Ptr(header+16)!=cap || Ptr(header+24)!=cap ||
                Int(header+8)!=76 || Int(header+40)!=76 || Ptr(header+48)!=cap)return 0;
            return Ptr(header);
        }
        internal long Parameters(long header,long data,Agent a) {
            if(data==0 || Crowd(header)!=data || a.Slot>=Int(header-32))return 0;
            long n=a.Native;
            if(!Is(a.Member,"CrewMember") || Ptr(a.Member+16)==0 || Link(a.Member,"_navMeshAgent")!=a.Wrapper ||
               Ptr(a.Wrapper+16)!=n || Ptr(n+0x28)!=a.Wrapper || Int(n+8)!=a.InstanceId || Ptr(n+0x60)!=a.Handle ||
               Single(n+0x50)!=a.Base || Single(n+0x58)!=4 || Single(n+0x5c)!=1)return 0;
            long p=data+Stride*a.Slot+336;
            float radius=Single(n+0x44);
            if(!(radius>=.009f && radius<=.51f && Math.Abs(Single(p-8)-radius)<.001f) ||
                Single(p-4)!=1.7f || Single(p+8)!=1 || (Int(p+12)&0xffff00)!=0x40f00)return 0;
            return p;
        }
        // Locate Unity's live vector descriptor, not a loose copy of a float.
        // Require a unique descriptor matching independently randomized members.
        internal long FindCrowd(long[] members) {
            var anchors=members.Select(Identify).Where(x=>x!=null).GroupBy(x=>x.Slot).Select(x=>x.First()).ToArray();
            if(anchors.Length<6)return 0;
            var found=new HashSet<long>();
            foreach(var r in Regions()) {
                if(r.Protect!=4 || r.Type!=0x20000)continue;
                for(long start=r.Start; start<r.Start+r.Length;start+=scratch.Length) {
                    if(Cancelled())return 0;
                    int size=(int)Math.Min(scratch.Length,r.Start+r.Length-start);
                    if(!Read(start,scratch,size))continue;
                    for(int k=0;k<size;k+=8) {
                        if(scratch[k]!=76 || BitConverter.ToInt32(scratch,k)!=76)continue;
                        long header=start+k-8;
                        if(header<r.Start+32 || header+64>r.Start+r.Length)continue;
                        long data=Crowd(header);
                        if(data==0 || (data&7)!=0)continue;
                        int hits=0;
                        foreach(var a in anchors) {
                            long p=Parameters(header,data,a);
                            if(p!=0 && Ptr(p)==a.Original && ++hits>=6){found.Add(header);break;}
                        }
                    }
                }
            }
            return found.Count==1?found.Single():0;
        }
        internal bool Tune(long header,long data,Agent agent,long before,float acceleration,float speed) {
            if(!(speed>=agent.Base && speed<=90 && acceleration>=4 && acceleration<=4096))return false;
            long after=Pair(acceleration,speed);
            bool restoring=after==agent.Original;
            if(!Current() || (!restoring && Flag(Scene,"_isGamePaused")))return false;
            if(!restoring && speed>agent.Base && !Flag(agent.Member,"_isNavmeshAgentMoving") && Link(agent.Member,"_target")==0)return false;
            long p=Parameters(header,data,agent);
            Region r;
            if(p==0 || (p&7)!=0 || VirtualQueryEx(reader,p,out r,48)!=48 || r.State!=0x1000 ||
                r.Type!=0x20000 || r.Protect!=4 || p+8>r.Start+r.Length || Process.HasExited)return false;
            if(Ptr(header)!=data || Ptr(p)!=before)return false;
            long written;
            if(!WriteProcessMemory(writer,p,BitConverter.GetBytes(after),8,out written) || written!=8)
                throw new InvalidDataException("无法更新导航速度");
            if(Ptr(p)!=after || Ptr(header)!=data)return false;
            VerifiedWrites++;
            return true;
        }
    }

    internal sealed class GroundCrew
    {
        readonly Game g;
        internal GroundCrew(Game game){g=game;}
        readonly Stopwatch clock=Stopwatch.StartNew();
        long header,nextCheck;
        sealed class Entry {
            internal Game.Agent Agent;
            internal long Last,Unconfirmed;
        }
        readonly Dictionary<long,Entry> pending=new Dictionary<long,Entry>();
        internal int Applied;
        internal int Count {get{return pending.Count;}}
        internal bool Waiting {get;private set;}
        internal static float Speed(float basis,int rate) {
            return Pacing.ValidRate(rate) && basis>=4.25f && basis<=5.75f ? Math.Min(90f,basis*rate):0;
        }
        internal bool Locate(long[] members) {
            if(header!=0 && g.Crowd(header)!=0)return true;
            if(clock.ElapsedMilliseconds<nextCheck)return false;
            header=g.FindCrowd(members);
            nextCheck=clock.ElapsedMilliseconds+(header==0?5000:0);
            return header!=0;
        }
        internal bool Ready() {
            long manager=g.Instance("CrewManager");
            return manager!=0 && Locate(g.Items(manager,"_crewMembers"));
        }
        internal void Release(bool final=false){Update(0,final);}
        internal int Update(int rate,bool final=false) {
            long manager=g.Instance("CrewManager");
            if(manager==0)throw new IOException("等待地勤队列");
            var all=g.Items(manager,"_crewMembers");
            if(!Locate(all)){Waiting=true;return 0;}
            long data=g.Crowd(header);
            Waiting=false;
            int active=0;
            foreach(long person in pending.Keys.Except(all).ToArray())pending.Remove(person);
            foreach(long person in all) {
                Entry prior;
                bool known=pending.TryGetValue(person,out prior);
                if(!g.Is(person,"CrewMember") || g.Ptr(person+16)==0){pending.Remove(person);continue;}
                bool walk=rate!=0 && (g.Link(person,"_target")!=0 || g.Flag(person,"_isNavmeshAgentMoving"));
                if(!walk && !known)continue;
                var agent=known?prior.Agent:g.Identify(person);
                long p=agent==null?0:g.Parameters(header,data,agent);
                if(p==0) {
                    Waiting|=walk;
                    if(known && (g.Link(person,"_navMeshAgent")!=agent.Wrapper ||
                        g.Ptr(agent.Wrapper+16)!=agent.Native || g.Int(agent.Native+8)!=agent.InstanceId ||
                        g.Ptr(agent.Native+0x60)!=agent.Handle))
                        pending.Remove(person);
                    continue;
                }
                long current=g.Ptr(p);
                if(current==0){Waiting|=walk;continue;}
                if(current!=agent.Original && (!known || (current!=prior.Last && current!=prior.Unconfirmed))) {
                    // Another writer owns this record. Do not overwrite an unknown value.
                    pending.Remove(person);Waiting|=walk;continue;
                }
                float speed=agent.Base,accel=4;
                if(walk) {
                    float remaining=g.Single(p+312);
                    float maximum=Speed(agent.Base,rate);
                    // The local steering distance may not yet describe a full route.
                    // A moving agent with an independently observed far destination
                    // can still use a conservative walking cap. Never alter its path.
                    if((remaining<=1 || remaining>=1000) && g.Flag(person,"_isNavmeshAgentMoving")) {
                        float x=g.Single(p-336)-g.Single(p-324);
                        float z=g.Single(p-328)-g.Single(p-316);
                        float squared=x*x+z*z;
                        if(squared>4 && squared<400*400) {
                            remaining=(float)Math.Sqrt(squared);
                            maximum=Math.Min(maximum,30);
                        }
                    }
                    if(remaining>1 && remaining<1000) {
                        // Bound the approach by live remaining distance. Keep the last
                        // metre, braking, avoidance and arrival entirely in Unity.
                        speed=Math.Max(agent.Base,Math.Min(maximum,remaining*8f));
                        float factor=maximum/agent.Base;
                        accel=4*factor*factor;
                    } else walk=false;
                }
                // On a mid-route reduction allow the existing acceleration budget
                // to brake the agent first. Never write a velocity vector.
                if(known && !final && accel<BitConverter.ToSingle(BitConverter.GetBytes(current),0) && !g.Flag(g.Scene,"_isGamePaused")) {
                    float vx=g.Single(p+300),vz=g.Single(p+308);
                    if(vx*vx+vz*vz>(speed+.1f)*(speed+.1f))
                        accel=BitConverter.ToSingle(BitConverter.GetBytes(current),0);
                }
                long next=Game.Pair(accel,speed);
                if(next!=current) {
                    if(!known)pending[person]=prior=new Entry{Agent=agent};
                    prior.Last=current;prior.Unconfirmed=next;
                    if(!g.Tune(header,data,agent,current,accel,speed)){Waiting|=walk;continue;}
                    if(walk)Applied++;
                }
                if(next==agent.Original)pending.Remove(person);
                else {
                    prior.Last=next;prior.Unconfirmed=0;
                    if(walk)active++;
                }
            }
            return active;
        }
    }
}

