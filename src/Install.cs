using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;
using System.Threading;

namespace Updater {
    internal static class Trust {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfo {
            public uint size;
            [MarshalAs(UnmanagedType.LPWStr)] public string path;
            public IntPtr file,subject;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Data {
            public uint size;
            public IntPtr policy,sip;
            public uint ui,revocation,choice;
            public IntPtr info;
            public uint stateAction;
            public IntPtr state,url;
            public uint flags,context;
            public IntPtr settings;
        }
        [DllImport("wintrust.dll", ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref Data data);
        public static void Signature(string path) {
            var guid=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var file=new FileInfo { size=(uint)Marshal.SizeOf(typeof(FileInfo)),path=path };
            var data=new Data { size=(uint)Marshal.SizeOf(typeof(Data)), ui=2, choice=1, stateAction=1 };
            data.info=Marshal.AllocHGlobal((int)file.size);
            Marshal.StructureToPtr(file,data.info,false);
            try {
                int hr=WinVerifyTrust(new IntPtr(-1),ref guid,ref data);
                if(hr!=0) throw new InvalidDataException("安装包数字签名未通过 Windows 验证（0x"+hr.ToString("X8")+"）。");
            } finally {
                data.stateAction=2;
                WinVerifyTrust(new IntPtr(-1),ref guid,ref data);
                Marshal.DestroyStructure(data.info,typeof(FileInfo));
                Marshal.FreeHGlobal(data.info);
            }
        }
        static XElement ReadXml(Stream input) {
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=4194304 };
            using(var reader=XmlReader.Create(input,settings)) return XElement.Load(reader);
        }
        public static void Identity(Stream package,Stream license,Release r) {
            using(var zip=new ZipArchive(package,ZipArchiveMode.Read,true)) {
                var entry=zip.Entries.SingleOrDefault(x=>x.FullName.Equals("AppxManifest.xml",StringComparison.OrdinalIgnoreCase));
                if(entry==null || entry.Length>4194304) throw new InvalidDataException("安装包缺少有效的清单。");
                using(var s=entry.Open()) {
                    var root=ReadXml(s);
                    var id=root.Elements(root.Name.Namespace+"Identity").Single();
                    if((string)id.Attribute("Name")!="OpenAI.Codex" ||
                       !String.Equals((string)id.Attribute("Publisher"),"CN=50BDFD77-8903-4850-9FFE-6E8522F64D5B",StringComparison.OrdinalIgnoreCase) ||
                       (string)id.Attribute("Version")!=r.Number.ToString() ||
                       (string)id.Attribute("ProcessorArchitecture")!=r.Arch)
                        throw new InvalidDataException("安装包的名称、发布者、版本或架构不匹配。");
                }
            }
            if(license==null) return;
            var xml=ReadXml(license);
            if(xml.Name.LocalName!="License" || xml.Attribute("LicenseID")==null)
                throw new InvalidDataException("离线许可证格式不正确。");
        }
    }

    // Track ownership only after CreateNew succeeds. Never delete by wildcard.
    internal sealed class Pair {
        public readonly string Package,License;
        bool ownPackage,ownLicense;
        readonly bool useOfflineLicense;
        public Pair(string directory,string arch,bool useOfflineLicense=true) {
            this.useOfflineLicense=useOfflineLicense;
            string key=Guid.NewGuid().ToString("N");
            Package=Path.Combine(directory,"ChatGPT-"+arch+"-"+key+".msix");
            License=Path.Combine(directory,"ChatGPT-License-"+key+".xml");
        }
        public void Download(Release r,Action<long,long,double> progress,CancellationToken token) {
            var url=r.Resolve(token);
            using(var f=new FileStream(Package,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                ownPackage=true;
                Release.Transfer(url,f,r.Source==UpdateSource.Store?r.Size:4294967296L,progress,token);
            }
            if(!useOfflineLicense) return;
            using(var f=new FileStream(License,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                ownLicense=true;
                Release.Transfer(Release.License,f,1048576,null,token);
            }
        }
        public T Verified<T>(Release r,Func<T> action,CancellationToken token=default(CancellationToken)) {
            using(var msix=File.Open(Package,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var xml=useOfflineLicense?File.Open(License,FileMode.Open,FileAccess.Read,FileShare.Read):null) {
                if(r.Source==UpdateSource.Store) Store.Verify(msix,r,token);
                token.ThrowIfCancellationRequested();
                Trust.Signature(Package);
                Trust.Identity(msix,xml,r);
                return action();
            }
        }
        public static bool Remove(string path,bool owned) {
            if(!owned) return true;
            for(int i=0;i<6;i++) {
                try { File.Delete(path); return true; }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
                Thread.Sleep(250);
            }
            return false;
        }
        public bool Clean() { return Remove(Package,ownPackage) & Remove(License,ownLicense); }

        public int Install(InstallPlan plan,Release release) {
            var current=Local.FindPackage();
            if(current!=null && current.Version>=release.Number) return 0;
            plan.Validate(release,current);
            if(!plan.Disk.SystemDisk) return VolumeDeployment.Install(plan,Package,release);
            if(!useOfflineLicense) throw new InvalidOperationException("系统盘部署需要离线许可证。");
            var system=Environment.SystemDirectory;
            var info=new ProcessStartInfo {
                FileName=Path.Combine(system,"dism.exe"),WorkingDirectory=system,
                Arguments="/Online /Add-ProvisionedAppxPackage /PackagePath:\""+Package+"\" /LicensePath:\""+License+"\" /Region:all /NoRestart",
                UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden
            };
            try {
                using(var p=Process.Start(info)) {
                    p.WaitForExit();
                    if(p.ExitCode!=0 && p.ExitCode!=3010)
                        throw new InvalidOperationException("Windows 部署失败（0x"+p.ExitCode.ToString("X8")+"）。请检查公司安装策略或 DISM 日志。");
                    return p.ExitCode;
                }
            } catch(Win32Exception e) {
                if(e.NativeErrorCode==1223) throw new OperationCanceledException();
                throw;
            }
        }
    }
}
