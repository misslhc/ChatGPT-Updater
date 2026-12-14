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
    class Tests {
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
        [STAThread]
        static int Main(string[] args) {
            try {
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
                    Reject(()=>Trust.Identity(f,l,Release.Parse(json.Replace("x64","arm64"),"arm64")),"wrong MSIX identity");
                }
                Reject(()=>pair.Verified(r,()=>true),"unsigned MSIX");
                Assert(pair.Clean()&&File.Exists(pair.Package)&&File.Exists(pair.License),"preserve user files");
                File.Delete(pair.Package);File.Delete(pair.License);
                try {pair.Download(r,null,new CancellationToken(true));}catch(OperationCanceledException){}
                Assert(pair.Clean() && Directory.GetFiles(scratch).Length==0,"cancel and clean");
                Directory.Delete(scratch);
                var app=new Application();
                var p=new PanelWindow();
                Version old=new Version("26.1201.5006.0");
                p.ShowSchedule(false,10,0,false);
                p.Render(old,r);
                Image(p.Win,"available");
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



