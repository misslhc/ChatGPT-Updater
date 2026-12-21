using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("ChatGPT 更新助手")]
[assembly: AssemblyDescription("ChatGPT 桌面版第三方更新助手")]
[assembly: AssemblyProduct("ChatGPT 更新助手")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace Updater {
    internal static class Program {
        internal static Window Load(string name) {
            var assembly=Assembly.GetExecutingAssembly();
            Window win;
            using(var stream=assembly.GetManifestResourceStream(name+".xaml"))
                win=(Window)XamlReader.Load(stream);
            using(var stream=assembly.GetManifestResourceStream("App.png")) {
                var icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                win.Icon=icon;
                ((Image)win.FindName("AppMark")).Source=icon;
                var badge=win.FindName("BadgeMark") as Image;
                if(badge!=null) badge.Source=icon;
            }
            return win;
        }
        [STAThread]
        static void Main(string[] args) {
            bool silent=args.Length==1 && args[0]=="--check-silent";
            if(args.Length!=0 && !silent) return;
            try {
                bool first;
                using(var single=new Mutex(true,@"Local\Community.ChatGPT.UpdateHelper.1",out first)) {
                    if(!first) {
                        if(!silent) MessageBox.Show("更新助手已在运行，请查看任务栏或桌面右下角。","ChatGPT 更新助手");
                        return;
                    }
                    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                    var app=new Application();
                    app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                    app.DispatcherUnhandledException+=(s,e)=>{
                        if(!silent) MessageBox.Show(e.Exception.Message,"更新助手出现错误");
                        e.Handled=true; app.Shutdown(1);
                    };

                    if(silent) {
                        if(Notify()) {
                            single.ReleaseMutex();
                            single.Dispose();
                            Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName) { UseShellExecute=true });
                        }
                        return;
                    }
                    var panel=new PanelWindow();
                    panel.Win.Closed+=(s,e)=>app.Shutdown();
                    panel.Win.Loaded+=(s,e)=>panel.Start();
                    app.MainWindow=panel.Win;
                    app.Run(panel.Win);
                    GC.KeepAlive(single);
                }
            } catch(Exception e) {
                if(!silent) MessageBox.Show(e.Message,"更新助手无法启动");
                Environment.ExitCode=1;
            }
        }

        internal static Window Popup(Version local,Release r) {
            var win=Load("Reminder");
            ((TextBlock)win.FindName("ReminderTitle")).Text="ChatGPT 有新版本  ·  "+r.Label;
            var area=SystemParameters.WorkArea;
            win.Left=area.Right-win.Width-6;
            win.Top=area.Bottom-win.Height-6;
            ((TextBlock)win.FindName("Versions")).Text="当前 "+local+"     新版 "+r.Number;
            var style=(Style)Load("Main").Resources[typeof(Button)];
            foreach(var name in new[]{"View","Later","Skip"})
                ((Button)win.FindName(name)).Style=style;
            return win;
        }
        static bool Notify() {
            var schedule=new Schedule();
            schedule.Load();
            if(!schedule.Enabled || schedule.Moved) return false;
            var local=Local.Installed();
            if(local==null) return false;
            var r=Release.Fetch(SourcePreference.Load(),CancellationToken.None);
            schedule.Load();
            if(!schedule.Enabled || schedule.Moved || !r.Newer(local) || schedule.Reminded==r.Number.ToString()) return false;
            var win=Popup(local,r);
            bool open=false,skip=false;
            ((Button)win.FindName("View")).Click+=(s,e)=>{open=true;win.Close();};
            ((Button)win.FindName("Later")).Click+=(s,e)=>win.Close();
            ((Button)win.FindName("Skip")).Click+=(s,e)=>{skip=true;win.Close();};
            var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(60)};
            timer.Tick+=(s,e)=>win.Close();
            timer.Start();

            var frame=new DispatcherFrame();
            win.Closed+=(s,e)=>frame.Continue=false;
            win.Show();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            if(skip) {
                schedule.Load();
                if(schedule.Enabled && !schedule.Moved)
                    schedule.Save(true,schedule.Hour,schedule.Minute,r.Number.ToString());
            }
            return open;
        }
    }
}

