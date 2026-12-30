using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CarrierDeckTrainer
{
    // Only CD.exe from the validated Unity build. No remote code, allocation or permission changes.
    internal sealed partial class Game : IDisposable
    {
        internal readonly Process Process;
        internal readonly string Root;
        internal const string Version = "1.1.4 · 17101646";
        internal const string Scripts = @"CD_Data\Managed\Assembly-CSharp.dll";
        internal const string Runtime = @"CD_Data\Mono\EmbedRuntime\mono.dll";
        private static readonly Dictionary<string,string> Fingerprints = new Dictionary<string,string> {
            {"CD.exe","A9B2FED0F1D099A2568F449239D2620235B5560341D3907DD05634B54B67660C"},
            {"UnityPlayer.dll","8C1BBB00B5C4CF69335BEEBB2D955D91EAE41DF1FB7A3B97D2B063A57BE021EC"},
            {@"CD_Data\Managed\UnityEngine.AIModule.dll","3FF748E9F6D9E39ED82D0AB5811F65B3029B42577101D9CBBCC66C53B8D913C3"},
            {@"CD_Data\Managed\UnityEngine.AnimationModule.dll","4EC9CF071C427E349D1CA377F47FB1D914042C4D15840C98F9ED82B408CACDF2"},
            {Scripts,"A3F3BD24D906B629DB45B0FB8C96B6BCEAF6937C12D5CC37E3936D75C4DC1D69"},
            {Runtime,"D84D29B1E3C6D135AC4E13520C794D8E0259E0524855D6C6CFCDC45C8D70486A"}
        };
        internal static InvalidDataException InvalidBuild(string message,string key="Error.Version")
        {
            var ex=new InvalidDataException(message);
            ex.Data["Trainer.Message"]=key;
            return ex;
        }
        internal static void Verify(string dir)
        {
            using(var sha=SHA256.Create())
                foreach(var f in Fingerprints) {
                    string file=Path.Combine(dir,f.Key);
                    if(!File.Exists(file)) throw InvalidBuild("未找到支持的 Carrier Deck 游戏文件");
                    using(var stream = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                        if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=f.Value)
                            throw InvalidBuild("不支持的版本 · "+Path.GetFileName(file)+" 不匹配");
                }
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Region {
            internal long Start,Allocation;
            public uint Initial,Pad;
            internal long Length;
            internal uint State,Protect,Type,Reserved;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        private static extern SafeProcessHandle OpenProcess(int flags,bool inherit,int pid);
        [DllImport("kernel32.dll")]
        private static extern int VirtualQueryEx(SafeProcessHandle h,long address,out Region info,int size);
        [DllImport("kernel32.dll", SetLastError=true)]
        private static extern bool ReadProcessMemory(SafeProcessHandle h,long address,[Out]byte[] b,int n,out long done);
        readonly SafeProcessHandle reader;
        internal Game(Process game) {
            if(!Environment.Is64BitProcess || !String.Equals(game.ProcessName,"CD",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("只支持 64 位 Carrier Deck");
            Process=game;
            Root=Path.GetDirectoryName(game.MainModule.FileName);
            Verify(Root);
            bool mono=false,unity=false;
            foreach(ProcessModule mod in game.Modules) {
                mono |= String.Equals(mod.FileName,Path.Combine(Root,Runtime),StringComparison.OrdinalIgnoreCase);
                unity |= String.Equals(mod.FileName,Path.Combine(Root,"UnityPlayer.dll"),StringComparison.OrdinalIgnoreCase);
            }
            if(!mono||!unity) throw new InvalidOperationException("等待 Unity 和 Mono 初始化");
            reader=OpenProcess(0x410,false,game.Id);
            if(reader.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            if(game.HasExited) {reader.Dispose(); throw new InvalidOperationException("游戏已退出");}
        }
        internal IEnumerable<Region> Regions() {
            Region r;
            long pos=0;
            while(VirtualQueryEx(reader,pos,out r,48)==48 && r.Start+r.Length>pos) {
                if(r.State==0x1000 && (r.Protect&0x100)==0 && (r.Protect&0x4e)!=0) yield return r;
                pos=r.Start+r.Length;
            }
        }
        internal bool Read(long p,byte[] b,int size) {
            long got;
            return p>=65536 && p<0x7fffffffffffL && ReadProcessMemory(reader,p,b,size,out got) && got==size;
        }
        internal byte[] Bytes(long p,int n) { byte[] b=new byte[n]; return Read(p,b,n)?b:null; }
        readonly byte[] tmp=new byte[8];
        internal long Ptr(long p) { return Read(p,tmp,8)?BitConverter.ToInt64(tmp,0):0; }
        internal int Int(long p) { if(!Read(p,tmp,4)) throw new IOException("对象已失效"); return BitConverter.ToInt32(tmp,0); }
        internal string Name(long p) {
            byte[] b=Bytes(p,96);
            if(b==null) return "";
            int n=Array.IndexOf(b,(byte)0);
            return n>0?Encoding.ASCII.GetString(b,0,n):"";
        }
        partial void CloseWriter();
        public void Dispose() { CloseWriter(); reader.Dispose(); Process.Dispose(); }
    }
}
