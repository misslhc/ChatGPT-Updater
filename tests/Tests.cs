using System;
using System.Net;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Linq;
using System.Xml.Linq;

namespace Updater {
    // Exercise real task definitions without ever registering them with Windows.
    internal sealed class TestFolder {
        public string Name;
        public dynamic Definition;
        public bool Enabled { get {return Definition.Settings.Enabled;} }
        public object GetTask(string name) {
            if(Name!=name) throw new FileNotFoundException();
            return this;
        }
        public void RegisterTaskDefinition(string name,object definition,int flags,string sid,object password,int logon,object sddl) {
            if(name!="ChatGPT-Update-Reminder-"+sid || (Name==null?flags!=2:flags!=4)) throw new Exception("Duplicate task");
            Name=name;
            Definition=definition;
        }
        public void DeleteTask(string name,int flags) {
            if(name!=Name) throw new Exception("Wrong task");
            Name=null;
            Definition=null;
        }
    }
    class Tests {
        static void ScheduleTests(string oldPath,string newPath) {
            var folder=new TestFolder();
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            var old=new Schedule(folder,(object)service,oldPath);
            var newer=new Schedule(folder,(object)service,newPath);
            old.Save(true,10,45,"26.1.2.3");
            newer.Load();
            newer.AdoptEarlierVersion();
            old.Load();
            Assert(old.Moved && !newer.Moved && newer.Enabled && newer.Hour==10 && newer.Minute==45 &&
                newer.Reminded=="26.1.2.3","new EXE takes over, preserve reminder and skip");
            old.AdoptEarlierVersion();
            newer.Save(true,14,15,"");
            newer.Save(true,14,15,"");
            Assert((bool)(folder.Definition.Actions.Count==1 && folder.Definition.Triggers.Count==1 &&
                folder.Definition.Actions[1].Path==newPath && folder.Definition.Settings.MultipleInstances==2),
                "single task/action/trigger, repeated save");
            folder.Definition.RegistrationInfo.Author="Someone else";
            try {newer.Save(true,11,22,""); throw new Exception("Foreign task replaced");}
            catch(InvalidOperationException) {Console.WriteLine("PASS guard foreign task");}
            folder.Definition.RegistrationInfo.Author="ChatGPT Update Helper / 1";
            newer.Save(false,0,0,"");
            Assert(folder.Name==null,"disable one task");
        }

        static Release StoreTests() {
            string hash="ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=";
            string json=@"{""Product"":{""ProductId"":""9PLM9XGG6VKS"",""DisplaySkuAvailabilities"":[{""Sku"":{""Properties"":{""Packages"":[{
                ""PackageFamilyName"":""OpenAI.Codex_2p2nqsd0c76g0"",""PackageFormat"":""Msix"",
                ""PackageFullName"":""OpenAI.Codex_26.1215.5372.0_x64__2p2nqsd0c76g0"",
                ""MaxDownloadSizeInBytes"":3,""HashAlgorithm"":""SHA256"",""Hash"":""HASH""
            }]}}}]}}".Replace("HASH",hash);
            var r=Store.Parse(json,"x64");
            Assert(r.Source==UpdateSource.Store && r.Number==new Version("26.1215.5372.0"),"store x64");
            Assert(Store.Parse(json.Replace("x64","arm64"),"arm64").Arch=="arm64","store ARM64");
            Reject(()=>Store.Parse(json,"arm64"),"wrong store architecture");
            Reject(()=>Store.Parse(json.Replace("9PLM9XGG6VKS","Other"),"x64"),"wrong store app");
            Reject(()=>Store.Parse(json.Replace(hash,"invalid"),"x64"),"invalid SHA-256");
            var token=CancellationToken.None;
            Store.Verify(new MemoryStream(Encoding.ASCII.GetBytes("abc")),r,token);
            Reject(()=>Store.Verify(new MemoryStream(new byte[3]),r,token),"incorrect SHA-256");
            Reject(()=>Store.Verify(new MemoryStream(new byte[4]),r,token),"incorrect size");
            string url="http://tlu.dl.delivery.mp.microsoft.com/filestreamingservice/files/"+Guid.NewGuid()+"?P1=123";
            Assert(Store.Allowed(url) && !Store.Allowed(url.Replace(".com/",".com.evil.com/")) &&
                !Store.Allowed(url.Replace("http:","file:")) && !Store.Allowed(url.Replace("tlu.","evil@tlu.")),"CDN allowlist");
            XNamespace ns="http://www.microsoft.com/SoftwareDistribution/Server/ClientWebService";
            var links=new XElement("links",new XElement(ns+"FileLocation",new XElement(ns+"Url",url),new XElement(ns+"FileDigest","test")));
            Assert(RetailLinks.PickUrl(links,"test")==url,"match temporary URL");
            Reject(()=>RetailLinks.PickUrl(links,"other"),"mismatched download");
            Assert(SourcePreference.Parse("Store")==UpdateSource.Store && SourcePreference.Parse("Official")==UpdateSource.Official,"independent source settings");
            Reject(()=>SourcePreference.Parse("unknown"),"unknown source");
            return r;
        }
        static void Assert(bool v,string name) {
            if(!v)throw new Exception("FAILED: "+name);
            Console.WriteLine("PASS "+name);
        }
        static void Reject(Action a,string name) {
            try{a();}catch(InvalidDataException){Console.WriteLine("PASS rejected "+name);return;}
            throw new Exception("FAILED: accepted "+name);
        }
        static void Image(Window w,string file) {
            var root=(FrameworkElement)w.Content;
            var size=new Size(w.Width,w.Height);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            var target=new RenderTargetBitmap((int)w.Width,(int)w.Height,96,96,PixelFormats.Pbgra32);
            target.Render(root);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using(var f=File.Create("work\\"+file+".png")) png.Save(f);
        }
        static void RejectLocation(Action action,string name) {
            try { action(); } catch(IOException) {Console.WriteLine("PASS rejected "+name);return;}
            throw new Exception("FAILED: accepted "+name);
        }
        static void DiskTests(PanelWindow panel,Release release) {
            var system=InstallDisk.Read(InstallDisk.SystemRoot,true);
            var second=new InstallDisk(system.Root==@"D:\"?@"E:\":@"D:\",
                @"\\?\Volume{dc7cab69-0000-4000-8000-000000000001}",170L<<30);
            Assert(InstallPlan.Create(null,()=>null)==null,"cancel install before download");
            var first=InstallPlan.Create(null,()=>second);
            Assert(first.FirstInstall && first.Disk==second && !second.SystemDisk,"first install on second disk");
            var update=new InstallPlan(second,second.Root+@"WindowsApps\OpenAI.Codex_old");
            update.CheckLocation(second.Root+@"WindowsApps\OpenAI.Codex_new");
            Assert(!update.FirstInstall && update.Disk==second,"new version in existing non-system store");
            RejectLocation(()=>update.CheckLocation(system.Root+@"WindowsApps\OpenAI.Codex_new"),"drive change");
            RejectLocation(()=>update.CheckLocation(second.Root+@"Elsewhere\OpenAI.Codex_new"),"store change");
            var original=new InstallPlan(system,system.Root+@"Program Files\WindowsApps\old");
            RejectLocation(()=>original.Validate(release,null),"uninstall while downloading");
            var fresh=new InstallPlan(system,null);
            RejectLocation(()=>fresh.Validate(release,new InstalledPackage(release.Number,"dummy")),"installation while downloading");
            RejectLocation(()=>new InstallDisk(system.Root,"replaced",0).Recheck(true),"drive letter reuse");
            RejectLocation(()=>VolumeDeployment.Registration(new InstallDisk(@"X:\","invalid",0)),"invalid volume ID");
            string file=@"C:\A & B\测试 '1'.msix";
            var deploy=VolumeDeployment.Deployment(second,file);
            var register=VolumeDeployment.Registration(second);
            Assert(!deploy.UseShellExecute && deploy.EnvironmentVariables["CHATGPT_VERIFIED_PACKAGE"]==file &&
                !deploy.Arguments.Contains(file) && deploy.Arguments.Contains("-Volume $volume") &&
                register.Verb=="runas" && !register.Arguments.Contains("Add-AppxPackage") &&
                register.Arguments.Contains(second.Root+"WindowsApps"),"per-user deploy and separate volume registration");
            panel.Render(null,release);
            var confirm=(System.Windows.Controls.Button)panel.Win.FindName("ConfirmDisk");
            var cancel=(System.Windows.Controls.Button)panel.Win.FindName("CancelDisk");
            var list=(System.Windows.Controls.ListBox)panel.Win.FindName("Disks");
            var overlay=(FrameworkElement)panel.Win.FindName("DiskOverlay");
            panel.ShowDisks(new[]{system,second});
            list.SelectedIndex=1;
            Assert(overlay.Visibility==Visibility.Visible && confirm.IsEnabled &&
                confirm.Content.ToString().EndsWith(second.Root.Substring(0,2)),"picker reflects selected drive");
            Image(panel.Win,"disk");
            cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Assert(overlay.Visibility==Visibility.Collapsed && ((FrameworkElement)panel.Win.FindName("MainContent")).IsEnabled,
                "picker cancellation restores main window");
            panel.ShowDisks(new InstallDisk[0]);
            Assert(!confirm.IsEnabled,"no usable disk disables confirmation");
            cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        static void LocalDisks() {
            var disks=InstallDisk.Choices();
            foreach(var disk in disks) Console.WriteLine(disk.Title+" "+disk.FreeText);
            Assert(disks.Any(d=>d.SystemDisk),"detect system volume");
            var future=new Release {Number=new Version("99.98.97.96"),Arch=Local.Architecture};
            var installed=Local.FindPackage();
            var plan=InstallPlan.Create(installed,()=>{
                if(installed!=null) throw new Exception("Unexpected disk prompt on upgrade");
                return disks[0];
            });
            plan.Validate(future,installed);
            if(installed!=null) {
                Console.WriteLine(installed.Location);
                Assert(!plan.FirstInstall && plan.Disk.Root==Path.GetPathRoot(installed.Location),"retain actual installation drive");
                plan.Validate(new Release {Number=installed.Version,Arch=Local.Architecture},installed);
            } else Assert(plan.FirstInstall,"first install without registered package");
            Console.WriteLine("PASS read-only package and disk validation");
        }
        [STAThread]
        static int Main(string[] args) {
            try {
                if(args.Length==1 && args[0]=="disks") { LocalDisks();return 0; }
                if(args.Length==3 && args[0]=="replace") {
                    ScheduleTests(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));
                    return 0;
                }
                if(args.Length==1 && args[0]=="schedule") {
                    var s=new Schedule();s.Load();
                    Console.WriteLine("Current user registered: "+Local.Installed()+", reminder="+s.Enabled);
                    dynamic definition=s.Build(10,45,"");
                    var xml=XDocument.Parse((string)definition.XmlText);
                    Func<string,string> field=name=>xml.Descendants().First(x=>x.Name.LocalName==name).Value;
                    Assert(field("Arguments")=="--check-silent" && field("Command").EndsWith("Tests.exe") &&
                        field("StartBoundary").EndsWith("10:45:00") && field("DaysInterval")=="1","task definition (no registration)");

                    return 0;
                }
                string json=@"{""schemaVersion"":1,""releaseDate"":""2026-12-13T06:59:27Z"",""packageVersion"":""26.1209.5187.0"",""packages"":[{""architecture"":""x64"",""downloadUrl"":""https://persistent.oaistatic.com/codex-app-prod/releases/26.1209.5187.0/ChatGPT-x64.msix""}]}";
                var r=Release.Parse(json,"x64");

                if(args.Length==3 && args[0]=="local") {
                    using(var package=File.OpenRead(args[1]))
                    using(var license=File.OpenRead(args[2])) {
                        Trust.Signature(args[1]);
                        Console.WriteLine("PASS Windows package signature");
                        Trust.Identity(package,license,r);
                        Console.WriteLine("PASS official publisher, version, architecture and license format");
                    }
                    return 0;
                }
                Assert(Release.Parse(json.Replace("x64","arm64"),"arm64").Arch=="arm64","ARM64");
                Assert(r.Newer(null)&&r.Newer(new Version("26.1201.5006.0"))&&!r.Newer(r.Number)&&!r.Newer(new Version("27.0.0.1")),"version checks");
                Reject(()=>Release.Parse(json.Replace("oaistatic.com","example.com"),"x64"),"foreign host");
                Reject(()=>Release.Parse(json,"arm64"),"wrong architecture");
                Reject(()=>Release.Parse(json.Replace("schemaVersion\":1","schemaVersion\":2"),"x64"),"unknown schema");
                string scratch=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"case-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(scratch);
                var pair=new Pair(scratch,"x64");
                File.WriteAllText(pair.License,"<License LicenseID='test'/>");
                using(var f=File.Create(pair.Package))
                using(var zip=new ZipArchive(f,ZipArchiveMode.Create))
                using(var w=new StreamWriter(zip.CreateEntry("AppxManifest.xml").Open())) {
                    w.Write("<Package><Identity Name=\"OpenAI.Codex\" Publisher=\"CN=50BDFD77-8903-4850-9FFE-6E8522F64D5B\" Version=\"26.1209.5187.0\" ProcessorArchitecture=\"x64\"/></Package>");
                }
                using(var f=File.OpenRead(pair.Package))
                using(var l=File.OpenRead(pair.License)) {
                    Trust.Identity(f,l,r);
                    f.Position=0;
                    Trust.Identity(f,null,r);
                    Console.WriteLine("PASS per-user package identity without offline license");
                    f.Position=0;
                    Reject(()=>Trust.Identity(f,l,Release.Parse(json.Replace("x64","arm64"),"arm64")),"wrong MSIX identity");
                }
                Reject(()=>pair.Verified(r,()=>true),"unsigned MSIX");
                Assert(pair.Clean()&&File.Exists(pair.Package)&&File.Exists(pair.License),"preserve user files");
                File.Delete(pair.Package);File.Delete(pair.License);
                try {pair.Download(r,null,new CancellationToken(true));}catch(OperationCanceledException){}
                Assert(pair.Clean() && Directory.GetFiles(scratch).Length==0,"cancel and clean");
                Directory.Delete(scratch);
                var store=StoreTests();
                var app=new Application();
                var p=new PanelWindow();
                Version old=new Version("26.1201.5006.0");
                p.ShowSchedule(false,10,0,false);
                DiskTests(p,r);
                p.Render(old,r);
                Image(p.Win,"available");
                p.SelectSource(UpdateSource.Store);
                p.Render(new Version("26.1215.2850.0"),store);
                Image(p.Win,"store");
                p.SelectSource(UpdateSource.Official);
                p.Render(r.Number,r);
                p.ShowSchedule(true,10,45,false);
                Image(p.Win,"current");
                p.Error("检查未完成",new WebException("操作超时。"));
                Image(p.Win,"error");
                p.Render(old,r);
                p.Display("正在下载更新","正在连接官方源","正在下载");
                p.Progress(260000000,773705386,5567000);
                Image(p.Win,"progress");
                p.EditTime();
                Image(p.Win,"time");
                Image(Program.Popup(old,r),"reminder");
                Console.WriteLine("PASS render");
                return 0;
            } catch(Exception e){Console.WriteLine(e.ToString());return 1;}
        }
    }
}



