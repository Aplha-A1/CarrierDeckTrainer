using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CarrierDeckTrainer
{
    internal sealed partial class Game
    {
        internal const string Move="<MovementRoutine>c__Iterator0", Lift="<MoveRoutine>c__Iterator0";
        const int ClassImage=0x48, ClassName=0x50, ClassToken=0x60, ClassFields=0xb0, ClassNext=0x108, RuntimeInfo=0x100;
        long image;
        readonly Dictionary<string,long> classes=new Dictionary<string,long>();
        readonly Dictionary<long,Dictionary<string,int>> offsets=new Dictionary<long,Dictionary<string,int>>();
        readonly Dictionary<long,string> names=new Dictionary<long,string>();
        static readonly HashSet<string> wanted=new HashSet<string>(("UnitAnimationController UnitDestructionController LaunchAction LandAction Catapult LandingStrip HelicopterBay RegionBlockingArea ArrestorCableController RepairMalfunctionAction ExtinguishFireAction MalfunctioningObject FireSection CarrierLayout MalfunctionerLink EnvironmentManager GameManager Fuel CrewManager CrewMember CrewStation CargoVehicle VehicleCargoBay DeckObject Region ParkingBay VehicleParkingBay CargoCarrier UnitManager LevelManager MissionManager DeckManager MenuScreenManager Unit EnemyMission Mission CrewTask GameTimer Health FloatRange PathedMovementAction Elevator QuickGameModeTemplate CampaignLevelTemplate RepairAction RefuelAction LoadForAIR LoadForAMP LoadForCAS LoadForEWA LoadForRES LoadForSPE LoadForSUB LoadForSUR "+Move+" "+Lift).Split(' '));

        // This Mono build keeps a copy of the CLI image. Look for its image descriptor
        // only on attach. Never treat a bare string or a PE header as proof of identity.
        internal Func<bool> Cancelled=delegate{return false;};
        internal void Bind()
        {
            var disk=File.ReadAllBytes(Path.Combine(Root,Scripts));
            var buffer=new byte[1024*1024+64];
            var candidates=new HashSet<long>();
            foreach(var r in Regions()) {
                if(r.Type!=0x20000 || r.Protect!=4 || r.Length<128) continue;
                for(long start=r.Start;start<r.Start+r.Length;start+=1048576) {
                    if(Cancelled())throw new OperationCanceledException();
                    int count=(int)Math.Min(buffer.Length,r.Start+r.Length-start);
                    if(!Read(start,buffer,count)) continue;
                    for(int j=24;j+24<count;j+=8) {
                        if(buffer[j+1]!=((disk.Length>>8)&255) || BitConverter.ToInt32(buffer,j)!=disk.Length) continue;
                        long at=start+j-24;
                        if(Name(Ptr(at+0x28))!="Assembly-CSharp") continue;
                        long raw=Ptr(at+16);
                        if(raw==0 || Ptr(at+0x60)<raw || Ptr(at+0x68)>=raw+disk.Length) continue;
                        var live=Bytes(raw,disk.Length);
                        if(live!=null && live.SequenceEqual(disk) && Ptr(at+0x3f0)!=0) candidates.Add(at);
                    }
                }
            }
            if(candidates.Count!=1) throw InvalidBuild(candidates.Count==0?"等待游戏脚本载入或版本不匹配":"发现多份运行时脚本，已停止连接",candidates.Count==0?"Error.Connect":"Error.Unsafe");
            image=candidates.Single();
            IndexTypes();
            if(!classes.ContainsKey("GameManager") || !classes.ContainsKey("LevelManager")) throw new InvalidDataException("游戏正在初始化，尚未定位关卡管理器");
            Field("LevelManager","_carrierHealth");
            Field("LevelManager","_levelTimer");
        }
        internal void IndexTypes()
        {
            int size=Int(image+0x3e8);
            var table=Ptr(image+0x3f0);
            if(size<1||size>32768||table==0) throw new InvalidDataException("Mono 类表不可用");
            var buckets=Bytes(table,size*8);
            if(buckets==null) throw new IOException("无法读取游戏类表");
            for(int j=0;j<size;j++) {
                int depth=0;
                for(long c=BitConverter.ToInt64(buckets,j*8); c!=0 && depth++<64; c=Ptr(c+ClassNext)) {
                    if(Ptr(c+ClassImage)!=image || (Int(c+ClassToken)>>24)!=2) continue;
                    var n=Name(Ptr(c+ClassName));
                    if(!wanted.Contains(n)) continue;
                    if((n==Move || n==Lift) && Name(Ptr(Ptr(c+0x38)+ClassName))!=(n==Move?"PathedMovementAction":"Elevator")) continue;
                    if(classes.ContainsKey(n) && c!=classes[n]) throw new InvalidDataException("无法唯一识别 "+n);
                    classes[n]=c;
                    names[c]=n;
                }
            }
        }
        internal long Class(string n) { long c; return classes.TryGetValue(n,out c)?c:0; }
        internal long Table(long c) {
            if(c==0)return 0;
            long runtime=Ptr(c+RuntimeInfo);
            long vt=runtime==0?0:Ptr(runtime+8);
            return vt!=0 && Ptr(vt)==c ? vt : 0;
        }
        internal long Instance(string n) {
            long c=Class(n);
            if(c==0)return 0;
            long parent=Ptr(c+0x30);
            if(Ptr(parent+ClassImage)!=image || Name(Ptr(parent+ClassName))!="SingletonBehaviour" + (char)96 + "1")return 0;
            long vt=Table(parent);
            if(vt==0)return 0;
            long obj=Ptr(Ptr(vt+0x18));
            return Is(obj,n) && Ptr(obj+16)!=0 ? obj : 0;
        }
        internal string Type(long obj) {
            string n;
            long c=Ptr(Ptr(obj));
            return names.TryGetValue(c,out n)?n:"";
        }
        internal bool Is(long obj,string n) {
            long c=Class(n);
            return obj!=0 && c!=0 && Ptr(Ptr(obj))==c;
        }
        internal int Field(string type,string field) {
            long c=Class(type);
            Dictionary<string,int> found;
            if(c==0) throw new InvalidDataException("未定位 "+type);
            if(!offsets.TryGetValue(c,out found)) {
                int count=Int(c+0x9c),size=Int(c+28);
                long begin=Ptr(c+ClassFields);
                if(begin==0 || count<1 || count>512 || size<16 || size>65536)throw new InvalidDataException(type+" 字段尚未就绪");
                found=new Dictionary<string,int>();
                for(int i=0;i<count;i++) {
                    long row=begin+i*32;
                    if(Ptr(row+16)!=c)throw new InvalidDataException(type+" 字段所属类型不符");
                    string n=Name(Ptr(row+8));
                    int offset=Int(row+24);
                    if(offset>=16 && offset<size && n.Length!=0)found[n]=offset;
                }
                if(!found.ContainsKey(field)) throw new InvalidDataException(type+" 缺少 "+field);
                offsets[c]=found;
            }
            int index;
            if(!found.TryGetValue(field,out index))throw new InvalidDataException(type+" 缺少 "+field);
            return index;
        }
        internal long Address(long o,string field) {return o+Field(Type(o),field);}
        internal long Link(long o,string field) {return Ptr(Address(o,field));}
        internal int Number(long o,string field) {return Int(Address(o,field));}
        internal bool Flag(long o,string field) {
            long p=Address(o,field);
            if(!Read(p,tmp,1) || tmp[0]>1) throw new InvalidDataException("状态异常 "+field);
            return tmp[0]!=0;
        }
        internal float Single(long p) {
            if(!Read(p,tmp,4)) throw new IOException("计时对象已失效");
            return BitConverter.ToSingle(tmp,0);
        }
        internal float Value(long o,string field) {return Single(Address(o,field));}
        internal long[] Items(long manager,string field) {
            long list=Link(manager,field);
            if(list==0||Name(Ptr(Ptr(Ptr(list))+ClassName))!="List"+(char)96+"1") throw new InvalidDataException("队列尚未就绪 "+field);
            long array=Ptr(list+16);
            int count=Int(list+24),version=Int(list+28);
            if(count==0)return new long[0];
            if(count<0||count>2048||array==0||Ptr(array+24)<count || Ptr(array+24)>8192)throw new InvalidDataException("队列长度异常 "+field);
            var data=Bytes(array+32,count*8);
            if(data==null || array!=Ptr(list+16) || Int(list+28)!=version || Int(list+24)!=count)throw new IOException("队列正在更新");
            var result=new long[count];
            Buffer.BlockCopy(data,0,result,0,data.Length);
            return result;
        }
        internal bool Bound {
            get {return image!=0 && Ptr(Class("GameManager")+ClassImage)==image && Name(Ptr(image+0x28))=="Assembly-CSharp";}
        }
    }
}
