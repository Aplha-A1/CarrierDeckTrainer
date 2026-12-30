using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32.SafeHandles;

namespace CarrierDeckTrainer
{
    internal sealed partial class Game
    {
        // All writes are limited to fields on live objects. Do not expose a general
        // write-by-address API, change page permissions or touch game files.
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool WriteProcessMemory(SafeProcessHandle h,long address,byte[] data,int size,out long count);
        SafeProcessHandle writer;
        partial void CloseWriter() { if(writer!=null)writer.Dispose(); }
        internal void Prepare() {
            if(writer!=null && !writer.IsInvalid)return;
            if(!Bound || Process.HasExited)throw new IOException("游戏连接已失效");
            CloseWriter();
            writer=OpenProcess(0x28,false,Process.Id);
            if(writer.IsInvalid||Process.HasExited)throw new IOException("无法访问游戏，请检查双方运行权限");
        }
        internal int VerifiedWrites;
        internal long Scene;
        internal long Timer;
        internal bool Current() {
            return Scene!=0 && Timer!=0 && Instance("LevelManager")==Scene && Link(Scene,"_levelTimer")==Timer && Is(Timer,"GameTimer");
        }

        internal bool UpdateValue(long obj,string type,string field,float old,float value) {
            if(!(value>old && value<=1000 && old>=0))return false;
            bool valid=(type=="GameTimer" && field=="_elapsedTime") ||
                       (type==Move && field=="<time>__0") ||
                       (type==Lift && field=="<t>__0") ||
                       (type=="Health" && field=="_currentHealth");
            if(!valid)throw new InvalidDataException("拒绝非目标字段");
            return Change(obj,type,field,BitConverter.GetBytes(old),BitConverter.GetBytes(value));
        }
        internal bool RestoreHP(int hp,int max) {
            return hp>0 && hp<max && max<=100 && Number(Scene,"_maxCarrierHealth")==max &&
                Change(Scene,"LevelManager","_carrierHealth",BitConverter.GetBytes(hp),BitConverter.GetBytes(max));
        }
        internal bool SetIncoming(long mission,long timer,bool carrier,byte[] before,byte[] after) {
            if(before.Length!=(carrier?4:8) || after.Length!=before.Length ||
               (!before.All(b=>b==0) && !after.All(b=>b==0)))throw new InvalidDataException("伤害记录不符");
            if(!Is(mission,"EnemyMission") || !Is(timer,"GameTimer") || Link(mission,"_attackTimer")!=timer)return false;
            return Change(mission,"EnemyMission",carrier?"_carrierDamage":"_attackDamageRange",before,after);
        }
        bool Change(long obj,string type,string field,byte[] before,byte[] after) {
            if(!Current() || !Is(obj,type) || Ptr(obj)!=Table(Class(type)))return false;
            long address=obj+Field(type,field);
            int n=after.Length;
            Region region;
            if(address%4!=0 || n!=before.Length || (n==8 && address%8!=0) || address+n>obj+Int(Class(type)+28) ||
                VirtualQueryEx(reader,address,out region,48)!=48 || region.State!=0x1000 || region.Type!=0x20000 ||
                (region.Protect!=4 && region.Protect!=0x40) || address+n>region.Start+region.Length)
                throw new InvalidDataException("目标不在已确认的游戏数据区");
            if(!Is(obj,type) || !Read(address,tmp,n))return false;
            for(int i=0;i<n;i++)if(tmp[i]!=before[i])return false;
            if(Process.HasExited)return false;
            long written;
            if(!WriteProcessMemory(writer,address,after,n,out written)||written!=n)throw new InvalidDataException("游戏拒绝更新，已停止该功能");
            if(!Read(address,tmp,n))return false;
            for(int i=0;i<n;i++) if(tmp[i]!=after[i])return false;
            VerifiedWrites++;
            return true;
        }

        // Coroutines and RepairAction are not referenced directly from the Unit.
        // Discover them by their actual Mono vtable and confirm the reverse owner link.
        readonly byte[] scratch=new byte[512*1024];
        readonly HashSet<long> objectPages=new HashSet<long>();
        internal void ForgetPages() { objectPages.Clear(); }
        internal IEnumerable<long> Objects(string type,HashSet<long> owners,bool cached) {
            long vt=Table(Class(type));
            if(vt==0 || owners.Count==0)yield break;
            int owner=Field(type,(type=="RepairAction" || type=="CargoVehicle")?"_unit":"$this");
            IEnumerable<Region> areas=cached?objectPages.Select(x=>new Region{Start=x,Length=4096}).ToArray():
                Regions().Where(x=>x.Type==0x20000 && x.Protect==0x40 && x.Length<=128L*1024*1024);
            foreach(var r in areas) {
                for(long page=r.Start;page<r.Start+r.Length;page+=scratch.Length) {
                    if(Cancelled())yield break;
                    int n=(int)Math.Min(scratch.Length,r.Start+r.Length-page);
                    if(!Read(page,scratch,n))continue;
                    for(int i=0;i<n;i+=8) {
                        if(scratch[i]!=(byte)vt||BitConverter.ToInt64(scratch,i)!=vt)continue;
                        long a=page+i;
                        if(owners.Contains(Ptr(a+owner)) && Ptr(a)==vt) {
                            objectPages.Add(a&~4095L);
                            yield return a;
                        }
                    }
                }
            }
        }
    }

    internal sealed class Protection
    {
        readonly Game g;
        readonly bool carrier;
        internal Protection(Game game,bool hull){g=game;carrier=hull;}
        sealed class Record {internal long Timer; internal byte[] Original;}
        readonly Dictionary<long,Record> changed=new Dictionary<long,Record>();
        internal int Count {get{return changed.Count;}}
        internal void Release(long[] queue,Action<string> log) {
            var live=new HashSet<long>(queue);
            foreach(var item in changed.ToArray()) {
                try {
                    var obj=item.Key;
                    var old=item.Value;
                    if(!live.Contains(obj)) {changed.Remove(obj);continue;}
                    if(!g.Is(obj,"EnemyMission") || g.Link(obj,"_attackTimer")!=old.Timer)continue;
                    var data=g.Bytes(g.Address(obj,carrier?"_carrierDamage":"_attackDamageRange"),carrier?4:8);
                    if(data!=null && (!data.All(x=>x==0) || g.SetIncoming(obj,old.Timer,carrier,data,old.Original)))
                        changed.Remove(obj);
                } catch(Exception e){log("任务恢复暂缓 · "+e.Message);}
            }
        }
        internal int Apply(long[] queue,bool enable) {
            var live=new HashSet<long>(queue);
            // No lingering writes through a freed or reused pointer. Combat consumes
            // the mission synchronously after it leaves the queue.
            foreach(long obj in changed.Keys.Where(o=>!live.Contains(o)).ToArray())changed.Remove(obj);
            int verified=0;
            foreach(long obj in queue) {
                if(!g.Is(obj,"EnemyMission"))throw new InvalidDataException("来袭任务身份异常");
                long timer=g.Link(obj,"_attackTimer");
                if(!g.Is(timer,"GameTimer")) throw new IOException("等待来袭任务初始化");
                Record old;
                bool known=changed.TryGetValue(obj,out old);
                if(known && old.Timer!=timer){changed.Remove(obj);known=false;}
                if(!enable && !known)continue;
                long a=g.Address(obj,carrier?"_carrierDamage":"_attackDamageRange");
                byte[] data=g.Bytes(a,carrier?4:8);
                if(data==null) throw new IOException("任务已切换");
                bool clear=data.All(x=>x==0);
                if(!enable) {
                    if(!clear || g.SetIncoming(obj,timer,carrier,data,old.Original))changed.Remove(obj);
                    continue;
                }
                if(!clear){
                    if(!Safe(data,carrier))throw new InvalidDataException("来袭伤害超出支持范围");
                    var zero=new byte[data.Length];
                    changed[obj]=new Record{Timer=timer,Original=data};
                    if(!g.SetIncoming(obj,timer,carrier,data,zero))continue;
                }
                verified++;
            }
            return verified;
        }
        internal static bool Safe(byte[] data,bool carrier) {
            if(carrier) {int n=BitConverter.ToInt32(data,0);return n>=0 && n<=100;}
            float min=BitConverter.ToSingle(data,0),max=BitConverter.ToSingle(data,4);
            return min>=0 && min<=max && max<=1000;
        }
    }
}
