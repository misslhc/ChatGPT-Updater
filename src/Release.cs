using System;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace Updater {
    internal static class Local {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint size, IntPtr buffer);
        [DllImport("kernel32.dll")]
        static extern void GetNativeSystemInfo(IntPtr info);

        public static string Architecture {
            get {
                var ptr = Marshal.AllocHGlobal(64);
                try {
                    GetNativeSystemInfo(ptr);
                    switch(Marshal.ReadInt16(ptr)) {
                        case 9: return "x64";
                        case 12: return "arm64";
                        default: throw new NotSupportedException("仅支持 Windows x64 和 ARM64。");
                    }
                } finally { Marshal.FreeHGlobal(ptr); }
            }
        }
        public static Version Installed() {
            var package=FindPackage();
            return package==null ? null : package.Version;
        }
        internal static InstalledPackage FindPackage() {
            const string family = "OpenAI.Codex_2p2nqsd0c76g0";
            uint count=0, size=0;
            int code = GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref size, IntPtr.Zero);
            if (code!=0 && code!=122) throw new Win32Exception(code);
            if (count==0) return null;
            var names = Marshal.AllocHGlobal(checked((int)count*IntPtr.Size));
            var data = Marshal.AllocHGlobal(checked((int)size*2));
            try {
                code = GetPackagesByPackageFamily(family, ref count, names, ref size, data);
                if (code!=0) throw new Win32Exception(code);
                InstalledPackage result=null;
                for (int i=0; i<count; i++) {
                    var fullName=Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i*IntPtr.Size));
                    var parts=fullName.Split('_');
                    Version v;
                    if (parts.Length==5 && parts[0]=="OpenAI.Codex" && parts[3]=="" &&
                        parts[4]=="2p2nqsd0c76g0" && Version.TryParse(parts[1],out v) && (result==null || v>result.Version))
                        result=new InstalledPackage(v,fullName);
                }
                return result;
            } finally { Marshal.FreeHGlobal(data); Marshal.FreeHGlobal(names); }
        }
    }

    internal sealed class Release {
        public const string Root="https://persistent.oaistatic.com/codex-app-prod/";
        public const string Feed=Root+"windows-release.json", License=Root+"ChatGPT-License.xml";
        public Version Number;
        public string Url, Arch;
        public UpdateSource Source;
        public string Hash, Moniker;
        public long Size;
        public Guid Category;
        public string Label {get{return Source==UpdateSource.Store?"微软商店":"OpenAI 官方离线";}}
        public string Resolve(CancellationToken token) {
            return Source==UpdateSource.Store ? RetailLinks.Resolve(this,token) : Url;
        }
        public DateTime Date;
        public bool Newer(Version installed) { return installed==null || Number>installed; }

        public sealed class Manifest {
            public int schemaVersion {get;set;}
            public string packageVersion {get;set;}
            public string releaseDate {get;set;}
            public Entry[] packages {get;set;}
        }
        public sealed class Entry {
            public string architecture {get;set;}
            public string downloadUrl {get;set;}
        }
        public static Release Parse(string json,string arch) {
            var m=new JavaScriptSerializer { MaxJsonLength=65536, RecursionLimit=12 }.Deserialize<Manifest>(json);
            Version version;
            DateTimeOffset released;
            if (m==null || m.schemaVersion!=1 || m.packages==null ||
                !Version.TryParse(m.packageVersion,out version) || version.Revision<0 ||
                version.ToString()!=m.packageVersion ||
                !DateTimeOffset.TryParse(m.releaseDate,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out released))
                throw new InvalidDataException("官方版本清单格式已改变，已停止更新。");
            if (arch!="x64" && arch!="arm64") throw new NotSupportedException();
            string expected=Root+"releases/"+version+"/ChatGPT-"+arch+".msix";
            foreach (var e in m.packages)
                if (e!=null && e.architecture==arch && e.downloadUrl==expected)
                    return new Release {Number=version, Url=expected, Date=released.LocalDateTime, Arch=arch};
            throw new InvalidDataException("未找到匹配的官方安装包地址，已停止下载。");
        }
        public static Release Fetch(UpdateSource source,CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if(source==UpdateSource.Store) return Store.Fetch(token);
            if(source!=UpdateSource.Official) throw new ArgumentOutOfRangeException("source");
            using(var buffer=new MemoryStream()) {
                Transfer(Feed,buffer,65536,null,token);
                return Parse(Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF'), Local.Architecture);
            }
        }
        public static void Transfer(string url,Stream output,long limit,Action<long,long,double> report,CancellationToken token) {

            for(int attempt=0; ; attempt++) {
                try { TransferOnce(url,output,limit,report,token); return; }
                catch(Exception e) {
                    var web=e as WebException;
                    if(attempt>=2 || limit<=1048576 || !output.CanSeek ||
                        (!(e is IOException) && (web==null || web.Status==WebExceptionStatus.ProtocolError ||
                        web.Status==WebExceptionStatus.TrustFailure || web.Status==WebExceptionStatus.SecureChannelFailure))) throw;
                    token.WaitHandle.WaitOne(1200*(attempt+1));
                    token.ThrowIfCancellationRequested();
                }
            }
        }
        static void TransferOnce(string url,Stream output,long limit,Action<long,long,double> report,CancellationToken token) {
            long start=output.Position;
            var request=(HttpWebRequest)WebRequest.Create(url);
            if(start>0) request.AddRange(start);
            request.AllowAutoRedirect=false;
            request.UserAgent="ChatGPT-Update-Helper/1.2 (Windows)";
            request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            request.Timeout=20000;
            request.ReadWriteTimeout=30000;
            token.ThrowIfCancellationRequested();
            using(token.Register(request.Abort)) {
                try {
                    using(var resp=(HttpWebResponse)request.GetResponse()) {
                        long total=resp.ContentLength;
                        
                        if(resp.StatusCode==HttpStatusCode.PartialContent && start>0 && total>0) {
                            total=checked(total+start);
                            if(resp.Headers["Content-Range"]!="bytes "+start+"-"+(total-1)+"/"+total || total>limit)
                                throw new InvalidDataException("续传范围不一致，请重新下载。");
                        } else if(resp.StatusCode==HttpStatusCode.OK && total<=limit) {
                            if(start>0) {output.SetLength(0); output.Position=0; start=0;}
                        } else
                            throw new InvalidDataException("服务器返回了异常状态或文件过大。");
                        using(var input=resp.GetResponseStream()) {
                            var watch=Stopwatch.StartNew();
                            long done=start,last=0;
                            int n;
                            byte[] buf=new byte[131072];
                            while((n=input.Read(buf,0,buf.Length))!=0) {
                                token.ThrowIfCancellationRequested();
                                done+=n;
                                if(done>limit) throw new InvalidDataException("下载文件超过大小限制。");
                                output.Write(buf,0,n);
                                if(report!=null && (watch.ElapsedMilliseconds-last>=150 || done==total)) {
                                    last=watch.ElapsedMilliseconds;
                                    report(done,total,(done-start)/Math.Max(0.1,watch.Elapsed.TotalSeconds));
                                }
                            }
                            if(done==0 || (total>=0 && done!=total)) throw new IOException("下载不完整，请重试。");
                        }
                    }
                } catch(Exception) { token.ThrowIfCancellationRequested(); throw; }
            }
        }
    }
}

