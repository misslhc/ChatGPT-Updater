using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;

namespace Updater {
    internal sealed class PanelWindow {
        public readonly Window Win=Program.Load("Main");
        T Get<T>(string name) where T:class { return (T)Win.FindName(name); }
        Button Btn(string name) {return Get<Button>(name);}
        TextBlock Txt(string name) {return Get<TextBlock>(name);}
        CheckBox Toggle {get{return Get<CheckBox>("Toggle");}}
        ProgressBar Bar {get{return Get<ProgressBar>("Progress");}}
        const string RefreshIcon="M 15,1 V 6 H 10 M 15,6 A 7,7 0 1 0 15,11";
        const string DownIcon="M 8,0 V 11 M 3,6 L 8,11 13,6 M 1,13 V 16 H 15 V 13";
        const string StopIcon="M 2,2 L 14,14 M 14,2 L 2,14";
        Schedule schedule;
        Release latest;
        Version local;
        bool busy, locked,closing;
        CancellationTokenSource cancel;
        public PanelWindow() {
            var area=SystemParameters.WorkArea;
            var ratio=Math.Min(1,Math.Min(area.Width/Win.Width,area.Height/Win.Height));
            Win.Width*=ratio; Win.Height*=ratio;
            Get<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{ if(e.ButtonState==MouseButtonState.Pressed) Win.DragMove(); };
            Btn("Exit").Click+=(s,e)=>Win.Close();
            Btn("Minimize").Click+=(s,e)=>Win.WindowState=WindowState.Minimized;
            Btn("About").Click+=(s,e)=>Info("ChatGPT 更新助手  1.0.0\n\n第三方工具，适用于 Windows x64 和 ARM64。仅通过 OpenAI 官方源查询版本和下载安装包，无需登录。\n\n安装前请退出 ChatGPT。Windows 会请求管理员授权，使用 DISM 进行设备级预配，也会影响以后创建的用户。安装结束或取消后，助手会删除本次下载的安装包和离线许可证。\n\n启用提醒会添加当前用户的每日计划任务。移动或删除助手前请先关闭提醒。检查时会短暂运行，发现新版后在右下角提醒，不自动安装。");
            Btn("Source").Click+=(s,e)=>{
                try {Process.Start(new ProcessStartInfo("https://learn.chatgpt.com/docs/enterprise/windows-deployment"){UseShellExecute=true});}
                catch(Exception ex){Info(ex.Message);}
            };
            Btn("Action").Click+=(s,e)=>{
                if(busy) {if(!locked && cancel!=null) cancel.Cancel(); return;}
                if(latest!=null && latest.Newer(local)) Update(); else Check();
            };
            Win.Closing+=(s,e)=>{
                if(!busy) return;
                e.Cancel=true;
                if(locked) { Info("Windows 正在部署或清理文件，请稍候。");return; }
                closing=true;
                cancel.Cancel();
            };
            for(int i=0;i<60;i++) {
                if(i<24) Get<ComboBox>("Hours").Items.Add(i.ToString("00"));
                Get<ComboBox>("Minutes").Items.Add(i.ToString("00"));
            }
            Toggle.Click+=(s,e)=>{ if(Toggle.IsChecked==true) EditTime(); else Save(false); };
            Btn("TimeButton").Click+=(s,e)=>EditTime();
            Btn("CancelTime").Click+=(s,e)=>CloseTime();
            Btn("SaveTime").Click+=(s,e)=>Save(true);
            Win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape && Get<Border>("Overlay").IsVisible)CloseTime();};
        }
        void Info(string message) {MessageBox.Show(Win,message,Win.Title,MessageBoxButton.OK,MessageBoxImage.Information);}
        public void Start() {
            ReadSchedule();
            Check();
        }
        void ReadSchedule() {
            try {
                schedule=new Schedule();
                schedule.Load();
                ShowSchedule(schedule.Enabled,schedule.Hour,schedule.Minute,schedule.Moved);
            } catch(Exception ex) {
                schedule=null;
                Toggle.IsEnabled=false;
                Btn("TimeButton").Visibility=Visibility.Collapsed;
                Txt("ScheduleHint").Text="计划任务不可用，仍可手动检查";
                Txt("ScheduleHint").ToolTip=ex.Message;
            }
        }
        internal void ShowSchedule(bool enabled,int hour,int minute,bool moved) {
            Toggle.IsChecked=enabled;
            Btn("TimeButton").Content="每天  "+hour.ToString("00")+":"+minute.ToString("00");
            Btn("TimeButton").Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            Txt("ScheduleHint").Text=!enabled?"仅在打开助手时检查更新":moved?"任务路径已变化，点击时间重新保存":"发现新版时在桌面右下角提醒";
        }
        internal void EditTime() {
            Toggle.IsChecked=schedule!=null && schedule.Enabled;
            Get<ComboBox>("Hours").SelectedIndex=schedule==null?10:schedule.Hour;
            Get<ComboBox>("Minutes").SelectedIndex=schedule==null?0:schedule.Minute;
            Get<Border>("Overlay").Visibility=Visibility.Visible;
            Get<Border>("Overlay").Focusable=true;
            Get<Border>("Overlay").Focus();
            System.Windows.Input.KeyboardNavigation.SetTabNavigation(Get<Border>("Overlay"),KeyboardNavigationMode.Cycle);
        }
        void CloseTime() {
            Get<Border>("Overlay").Visibility=Visibility.Collapsed;
            Toggle.IsChecked=schedule!=null && schedule.Enabled;
            Toggle.Focus();
        }
        void Save(bool on) {
            try {
                schedule.Save(on,Get<ComboBox>("Hours").SelectedIndex,Get<ComboBox>("Minutes").SelectedIndex,on?schedule.Reminded:"");
            } catch(Exception ex) { Info("无法更改计划任务，请检查账户权限。\n\n"+ex.Message); }
            CloseTime();
            ReadSchedule();
        }
        void Action(string label,string icon,bool enabled) {
            Btn("Action").IsEnabled=enabled;
            Txt("ActionText").Text=label;
            Get<Path>("ActionIcon").Data=Geometry.Parse(icon);
        }
        internal void Display(string status,string detail,string note) {

            bool ok=status=="已是最新版本" || status=="更新成功" || status=="本地版本较新";
            bool error=status.Contains("未完成") || status.Contains("取消");
            string symbol=ok?"M 0,15 L 10,25 31,3":error?"M 14,0 V 18 M 14,28 V 29":
                status.Contains("正在") || status.Contains("等待")?"M 30,0 V 11 H 19 M 30,11 A 14,14 0 1 0 30,21":
                "M 15,0 V 24 M 4,13 L 15,24 26,13 M 1,31 H 29";
            Get<Path>("Symbol").Data=Geometry.Parse(symbol);
            Get<Path>("Compare").Data=Geometry.Parse(ok && status!="本地版本较新" ? "M 0,1 H 16 M 0,8 H 16":"M 0,7 H 20 M 13,0 L 20,7 13,14");
            Txt("Status").Text=status;
            Txt("Detail").Text=detail;
            Txt("Note").Text=note;
            Txt("Note").ToolTip=note;
        }
        internal void Render(Version installed,Release release) {
            local=installed; latest=release;
            Txt("Arch").Text=release.Arch;
            Txt("Current").Text=local==null?"未安装":local.ToString();
            Txt("Latest").Text=release.Number.ToString();
            Txt("CheckedAt").Text="上次检查  "+DateTime.Now.ToString("HH:mm:ss");
            string date=release.Date.ToString("yyyy 年 M 月 d 日")+" 发布";
            if(release.Newer(local)) {
                Display(local==null?"未检测到 ChatGPT":"发现新版本",date,"请先退出 ChatGPT，安装需管理员授权，完成后自动清理");
                Action(local==null?"下载安装":"一键更新",DownIcon,true);
            } else {
                Display(local==release.Number?"已是最新版本":"本地版本较新",date,local==release.Number?"已与 OpenAI 官方版本同步":"保留当前版本，助手不会降级安装。");
                Action("检查更新",RefreshIcon,true);
            }
        }
        internal void Error(string status,Exception ex) {
            string hint=ex.Message;
            if(ex is WebException) hint="无法连接官方源，请检查网络和系统代理。"+hint;
            if(ex is UnauthorizedAccessException) hint="无法写入助手目录。请将 EXE 移到可写的本地文件夹。";
            if(ex is OperationCanceledException) hint="已停止本次操作，可以重新检查。";
            Display(status,ex is OperationCanceledException?"操作已取消":"请重试或查看错误详情",hint);
            Txt("Detail").ToolTip=hint;
            Action("重新检查",RefreshIcon,true);
            latest=null;
        }
        void Begin() {
            busy=true;
            cancel=new CancellationTokenSource();
            Txt("Detail").ToolTip=null;
            Bar.Visibility=Visibility.Collapsed;
            Action("取消",StopIcon,true);
        }
        void End() {
            busy=false; locked=false;
            cancel.Dispose(); cancel=null;
            Bar.Visibility=Visibility.Collapsed;
            if(closing) Win.Close();
        }
        async void Check() {
            Begin();
            Display("正在检查更新","正在连接 OpenAI","正在读取官方版本清单…");
            Txt("Latest").Text="—";
            try {
                Txt("Arch").Text=Local.Architecture;
                local=Local.Installed();
                Txt("Current").Text=local==null?"未安装":local.ToString();
                var r=await Task.Run(()=>Release.Fetch(cancel.Token));
                Render(local,r);
            } catch(Exception ex) { Error(ex is OperationCanceledException?"已取消检查":"检查未完成",ex); }
            finally {End();}
        }

        internal void Progress(long n,long total,double speed) {
            Bar.Visibility=Visibility.Visible;
            Bar.IsIndeterminate=total<=0;
            Bar.Value=total<=0?0:100.0*n/total;
            string size=total<=0?"":String.Format(" / {0:F1} MB",total/1048576.0);
            Txt("Detail").Text=total<=0?"正在下载安装包":String.Format("正在下载安装包   {0:F0}%",Bar.Value);
            Txt("Note").Text=String.Format("{0:F1} MB{1}    ·    {2:F1} MB/s",n/1048576.0,size,speed/1048576.0);
            Txt("Note").ToolTip=null;
            if(n==total) Txt("Detail").Text="正在下载许可证";
        }

        async void Update() {
            var r=latest;
            Begin();
            var files=new Pair(AppDomain.CurrentDomain.BaseDirectory,r.Arch);
            var token=cancel.Token;
            try {
                local=Local.Installed();
                if(!r.Newer(local)) {Render(local,r);return;}
                Display("正在下载更新","正在连接官方源","安装包与许可证将暂存到助手所在目录。");
                await Task.Run(()=>files.Download(r,(n,t,s)=>Win.Dispatcher.Invoke(()=>Progress(n,t,s)),token));
                token.ThrowIfCancellationRequested();
                Bar.Visibility=Visibility.Collapsed;
                Display("正在验证文件","检查数字签名和包身份","正在核对发布者、架构、版本与许可证格式。");
                int exit=await Task.Run(()=>files.Verified(r,()=>{
                    token.ThrowIfCancellationRequested();
                    if(!r.Newer(Local.Installed())) return 0;
                    Win.Dispatcher.Invoke(()=>{
                        token.ThrowIfCancellationRequested();
                        while(Running()) if(MessageBox.Show(Win,"请先保存工作并从托盘退出 ChatGPT，然后点击“确定”继续。助手不会强制关闭应用。",Win.Title,MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)
                            throw new OperationCanceledException();

                        locked=true;
                        Action("部署中",DownIcon,false);
                        Display("正在安装更新","请确认 Windows 管理员授权","将为设备预配 ChatGPT，请等候部署结束。");
                    });
                    return files.Install();
                }));
                locked=true;
                Action("核对中",RefreshIcon,false);
                Display("正在核对版本","Windows 已完成部署","正在读取当前账户的版本信息…");
                for(int i=0;i<10;i++) {
                    local=Local.Installed();
                    if(!r.Newer(local) || exit==3010) break;
                    await Task.Delay(900);
                }
                if(!r.Newer(local)) {
                    Render(local,r);
                    Display("更新成功","已确认当前版本  "+local,exit==3010?"请重启电脑以完成部署。":"正在清理安装包和许可证…");
                } else {
                    latest=null;
                    Display("等待系统生效","设备已预配，当前账户尚未确认新版",exit==3010?"请重启电脑后重新检查。":"请注销并重新登录 Windows 后检查版本。");
                    Action("重新检查",RefreshIcon,true);
                }
            } catch(Exception ex) {
                Error(ex is OperationCanceledException?"已取消更新":"更新未完成",ex);
            } finally {
                locked=true;
                bool clean=files.Clean();
                if(!clean) Info("部分临时文件仍被占用，请稍后手动删除本次下载的文件。\n\n"+files.Package+"\n"+files.License);
                if(Txt("Note").Text=="正在清理安装包和许可证…") {
                    Txt("Note").Text=clean?"已自动删除本次安装包和离线许可证。":"部分临时文件仍被占用。";
                    Txt("Note").ToolTip=null;
                }
                End();
            }
        }
        static bool Running() {
            var processes=Process.GetProcessesByName("ChatGPT");
            int active=Process.GetCurrentProcess().SessionId;
            try {
                foreach(var p in processes) {
                    try { if(p.SessionId==active && !p.HasExited) return true; }
                    catch(InvalidOperationException) { }
                }
                return false;
            } finally {foreach(var p in processes)p.Dispose();}
        }
    }
}



