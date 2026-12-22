using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Updater {
    internal sealed class InstalledPackage {
        public readonly Version Version;
        public readonly string FullName;
        public InstalledPackage(Version version,string fullName) {
            Version=version;
            FullName=fullName;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetStagedPackagePathByFullName(string name,ref uint length,StringBuilder path);

        // Also detects an identical MSIX staged by a different account on another volume.
        internal static string PackagePath(string fullName) {
            uint length=0;
            int result=GetStagedPackagePathByFullName(fullName,ref length,null);
            if(result==15700 || result==1168 || result==2 || result==15601) return null;
            if(result!=122) throw new Win32Exception(result);
            var path=new StringBuilder(checked((int)length));
            result=GetStagedPackagePathByFullName(fullName,ref length,path);
            if(result!=0) throw new Win32Exception(result);
            return path.ToString();
        }

        internal string Location {
            get {
                var path=PackagePath(FullName);
                if(String.IsNullOrEmpty(path)) throw new IOException("无法确认 ChatGPT 的安装位置，请检查原磁盘。");
                return path;
            }
        }
    }

    internal sealed class InstallDisk {
        internal static readonly string SystemRoot=Path.GetPathRoot(Environment.SystemDirectory);
        public string Root {get; private set;}
        public string VolumeName {get; private set;}
        public long FreeBytes {get; private set;}
        public bool SystemDisk {get{return String.Equals(Root,SystemRoot,StringComparison.OrdinalIgnoreCase);}}
        public string Title {get{return Root.Substring(0,2)+(SystemDisk?"   系统盘":"   本地磁盘");}}
        public string FreeText {get{return String.Format("可用 {0:0.#} GB",FreeBytes/1073741824.0);}}

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool GetVolumeNameForVolumeMountPoint(string root,StringBuilder name,uint capacity);

        internal InstallDisk(string root,string volumeName,long free) {
            Root=root;
            VolumeName=volumeName;
            FreeBytes=free;
        }
        internal static InstallDisk Read(string root,bool firstInstall) {
            if(String.IsNullOrEmpty(root) || root.Length!=3 || root[0]<'A' || root[0]>'Z' || root.Substring(1)!=@":\")
                throw new IOException("无法识别安装盘，请检查应用安装路径。");
            var drive=new DriveInfo(root);
            if(!drive.IsReady || (firstInstall && (drive.DriveType!=DriveType.Fixed ||
                !String.Equals(drive.DriveFormat,"NTFS",StringComparison.OrdinalIgnoreCase))))
                throw new IOException(root+" 暂不可用，请检查安装磁盘。");
            var name=new StringBuilder(64);
            if(!GetVolumeNameForVolumeMountPoint(root,name,64))
                throw new IOException("无法识别 "+root+" 的卷标识。",new Win32Exception(Marshal.GetLastWin32Error()));
            return new InstallDisk(root,name.ToString().TrimEnd('\\'),drive.AvailableFreeSpace);
        }

        internal static InstallDisk[] Choices() {
            var drives=new List<InstallDisk>();
            foreach(var drive in DriveInfo.GetDrives()) {
                try {
                    if(drive.DriveType==DriveType.Fixed) drives.Add(Read(drive.Name,true));
                } catch(IOException) { }
                  catch(UnauthorizedAccessException) { }
            }
            return drives.OrderByDescending(d=>d.SystemDisk).ThenBy(d=>d.Root).ToArray();
        }

        internal void Recheck(bool firstInstall) {
            var current=Read(Root,firstInstall);
            if(!String.Equals(current.VolumeName,VolumeName,StringComparison.OrdinalIgnoreCase))
                throw new IOException("安装盘已更换，请重新检查。");
        }
    }

    internal sealed class InstallPlan {
        public readonly InstallDisk Disk;
        readonly string originalStore;
        public bool FirstInstall {get{return originalStore==null;}}
        internal InstallPlan(InstallDisk disk,string previousLocation) {
            Disk=disk;
            if(previousLocation!=null) {
                CheckLocation(previousLocation);
                originalStore=Path.GetDirectoryName(previousLocation);
            }
        }
        internal static InstallPlan Create(InstalledPackage installed,Func<InstallDisk> choose) {
            if(installed==null) {
                var selection=choose();
                return selection==null?null:new InstallPlan(selection,null);
            }
            var path=installed.Location;
            return new InstallPlan(InstallDisk.Read(Path.GetPathRoot(path),false),path);
        }
        internal void CheckLocation(string location) {
            if(String.IsNullOrEmpty(location) || !location.StartsWith(Disk.Root,StringComparison.OrdinalIgnoreCase) ||
               (originalStore!=null && !String.Equals(Path.GetDirectoryName(location),originalStore,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("目标为 "+Disk.Root+"，检测到的包位置为 "+location+"。请核对安装位置。");
        }
        internal void Validate(Release release,InstalledPackage current) {
            Disk.Recheck(FirstInstall);
            if(FirstInstall!=(current==null))
                throw new IOException("ChatGPT 的安装状态已变化，请重新检查。");
            if(current!=null) CheckLocation(current.Location);
            string fullName="OpenAI.Codex_"+release.Number+"_"+release.Arch+"__2p2nqsd0c76g0";
            string staged=InstalledPackage.PackagePath(fullName);
            if(staged!=null) CheckLocation(staged);
        }
    }
}
