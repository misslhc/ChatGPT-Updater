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
        const string RefreshIcon="M 6,1 A 7,7 0 1 0 15,10 M 10,1 L 10,1 M 14,4 L 14,4";
        const string DownIcon="M 4,13 H 13 A 3.5,3.5 0 0 0 13,6 A 5,5 0 0 0 3,6 A 3.6,3.6 0 0 0 4,13 M 8,6 V 10 M 6,8 H 10";
        const string StopIcon="M 2,2 L 14,14 M 14,2 L 2,14";
        Schedule schedule;
        Release latest;
        Version local;
        bool busy, locked,closing,checking,refreshAfterCheck;
        UpdateSource source;
        bool storeSelected {get{return source==UpdateSource.Store;}}
        CancellationTokenSource cancel;
        public PanelWindow() {
            var area=SystemParameters.WorkArea;
            var ratio=Math.Min(1,Math.Min(area.Width/Win.Width,area.Height/Win.Height));
            Win.Width*=ratio; Win.Height*=ratio;
            Get<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{ if(e.ButtonState==MouseButtonState.Pressed) Win.DragMove(); };
            Btn("Exit").Click+=(s,e)=>Win.Close();
            Btn("Minimize").Click+=(s,e)=>Win.WindowState=WindowState.Minimized;
            Btn("About").Click+=(s,e)=>Info("ChatGPT 更新助手  1.2.0\n\n仅检查所选来源，定时提醒沿用上次选择。微软商店模式从微软获取零售包，校验 SHA-256 及签名。首次安装可选择磁盘，更新沿用原盘。\n\n安装前请退出 ChatGPT。系统盘使用离线许可证和 DISM 设备预配，影响以后创建的用户。其他盘仅为当前用户安装，可能需要微软商店许可和管理员授权。完成后清理下载文件。\n\n同一用户只保留一个提醒任务，新版会接管已启用的旧版任务。检查时会短暂运行，发现新版后在右下角提醒，不自动安装。");
            Btn("Source").Click+=(s,e)=>{
                try {Process.Start(new ProcessStartInfo(storeSelected?"https://apps.microsoft.com/detail/9PLM9XGG6VKS":"https://learn.chatgpt.com/docs/enterprise/windows-deployment"){UseShellExecute=true});}
                catch(Exception ex){Info(ex.Message);}
            };
            Btn("Action").Click+=(s,e)=>{
                if(busy) {if(!locked && cancel!=null) cancel.Cancel(); return;}
                if(latest!=null && latest.Newer(local)) StartInstall(null); else Check();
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
            Get<ListBox>("Disks").SelectionChanged+=(s,e)=>ShowDiskNote();
            Btn("CancelDisk").Click+=(s,e)=>CloseDisks();
            Btn("ConfirmDisk").Click+=(s,e)=>{
                var selected=Get<ListBox>("Disks").SelectedItem as InstallDisk;
                if(selected==null) return;
                CloseDisks();
                StartInstall(selected);
            };
            Win.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Escape) return;
                if(Get<Border>("DiskOverlay").IsVisible) CloseDisks();
                else if(Get<Border>("Overlay").IsVisible) CloseTime();
            };
        }
        void Info(string message) {MessageBox.Show(Win,message,Win.Title,MessageBoxButton.OK,MessageBoxImage.Information);}
        public void Start() {
            ReadSchedule();
            try { source=SourcePreference.Load(); }
            catch(Exception ex) {Info("无法读取更新源设置，本次默认使用官方离线源。\n"+ex.Message);}
            SelectSource(source);
            Get<RadioButton>("Official").Checked+=(s,e)=>ChangeSource(UpdateSource.Official);
            Get<RadioButton>("Store").Checked+=(s,e)=>ChangeSource(UpdateSource.Store);
            Check();
        }
        internal void SelectSource(UpdateSource value) {
            source=value;
            Get<RadioButton>(storeSelected?"Store":"Official").IsChecked=true;
            Txt("SourceLabel").Text=storeSelected?"微软商店页面":"OpenAI 部署说明";
            Btn("Source").ToolTip=storeSelected?"查看微软商店中的 ChatGPT":"查看 OpenAI 离线部署说明";
        }
        void ChangeSource(UpdateSource value) {
            if(source==value) return;
            if(busy && !checking) {SelectSource(source);return;}
            try { SourcePreference.Save(value); }
            catch(Exception ex) {
                SelectSource(source);
                Info("无法保存所选来源，已保留原设置。\n"+ex.Message);
                return;
            }
            SelectSource(value);
            latest=null;
            Txt("Latest").Text="—";
            Txt("CheckedAt").Text="尚未检查";
            if(checking) {
                refreshAfterCheck=true;
                cancel.Cancel();
            } else Check();
        }
        internal void ShowDisks(InstallDisk[] disks) {
            var list=Get<ListBox>("Disks");
            list.ItemsSource=disks;
            list.SelectedIndex=disks.Length==0?-1:0;
            ShowDiskNote();
            Get<Grid>("MainContent").IsEnabled=false;
            Get<Border>("DiskOverlay").Visibility=Visibility.Visible;
            list.Focus();
        }
        void ShowDiskNote() {
            var disk=Get<ListBox>("Disks").SelectedItem as InstallDisk;
            Btn("ConfirmDisk").IsEnabled=disk!=null;
            Btn("ConfirmDisk").Content=disk==null?"下载安装":"安装到 "+disk.Root.Substring(0,2);
            Txt("DiskNote").Text=disk==null?"未发现可用的本地 NTFS 固定磁盘。":
                disk.SystemDisk?"使用离线许可证为设备预配，需要管理员授权，也会影响以后创建的账户。":
                "仅为当前账户安装，可能需要微软商店许可。首次启用此盘时，Windows 将请求授权创建 WindowsApps 目录。";
        }
        void CloseDisks() {
            Get<Border>("DiskOverlay").Visibility=Visibility.Collapsed;
            Get<Grid>("MainContent").IsEnabled=true;
            Btn("Action").Focus();
        }
        void ReadSchedule() {
            try {
                schedule=new Schedule();
                schedule.Load();
                try { schedule.AdoptEarlierVersion(); }
                catch(Exception ex) {Txt("ScheduleHint").ToolTip="接管旧版提醒失败。"+ex.Message;}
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

            bool ok=status=="已是最新版本" || status=="安装成功" || status=="更新成功" || status=="本地版本较新";
            bool error=status.Contains("未完成") || status.Contains("取消");
            Get<Image>("BadgeMark").Visibility=ok || error ? Visibility.Collapsed:Visibility.Visible;
            Get<Path>("Symbol").Visibility=ok || error ? Visibility.Visible:Visibility.Collapsed;
            Get<Path>("Symbol").Data=Geometry.Parse(error?"M 14,0 V 18 M 14,28 V 29":"M 0,15 L 10,25 31,3");
            Get<Path>("Compare").Data=Geometry.Parse(ok && status!="本地版本较新" ? "M 0,1 H 16 M 0,8 H 16":"M 0,7 H 18");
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
            string date=release.Source==UpdateSource.Store?"微软商店正式版":release.Date.ToString("yyyy 年 M 月 d 日")+" 发布";
            if(release.Newer(local)) {
                Display(local==null?"未检测到 ChatGPT":"发现新版本",date,local==null?"点击下载安装，选择 ChatGPT 的安装磁盘。":"请先退出 ChatGPT，更新将沿用当前安装磁盘。");
                Action(local==null?"下载安装":"一键更新",DownIcon,true);
            } else {
                Display(local==release.Number?"已是最新版本":"本地版本较新",date,local==release.Number?"已与所选来源同步":"保留当前版本，助手不会降级安装。");
                Action("检查更新",RefreshIcon,true);
            }
        }
        internal void Error(string status,Exception ex) {
            string hint=ex.Message;
            if(ex is WebException) hint="无法连接下载服务，请检查网络和系统代理。"+hint;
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
            Get<Border>("SourcePicker").IsEnabled=true;
            busy=false; locked=false;
            cancel.Dispose(); cancel=null;
            Bar.Visibility=Visibility.Collapsed;
            if(closing) Win.Close();
        }
        async void Check() {
            Begin();
            checking=true;
            var selected=source;
            latest=null;
            Display("正在检查更新",storeSelected?"正在连接微软商店":"正在连接 OpenAI","正在读取所选源的版本信息…");
            Txt("Latest").Text="—";
            try {
                Txt("Arch").Text=Local.Architecture;
                local=Local.Installed();
                Txt("Current").Text=local==null?"未安装":local.ToString();
                var r=await Task.Run(()=>Release.Fetch(selected,cancel.Token));
                cancel.Token.ThrowIfCancellationRequested();
                Render(local,r);
            } catch(Exception ex) {
                if(!refreshAfterCheck) Error(ex is OperationCanceledException?"已取消检查":"检查未完成",ex);
            } finally {
                checking=false;
                End();
                if(refreshAfterCheck && !closing) {refreshAfterCheck=false;Check();}
            }
        }

        internal void Progress(long n,long total,double speed) {
            Bar.Visibility=Visibility.Visible;
            Bar.IsIndeterminate=total<=0;
            Bar.Value=total<=0?0:100.0*n/total;
            string size=total<=0?"":String.Format(" / {0:F1} MB",total/1048576.0);
            Txt("Detail").Text=total<=0?"正在下载安装包":String.Format("正在下载安装包   {0:F0}%",Bar.Value);
            Txt("Note").Text=String.Format("{0:F1} MB{1}    ·    {2:F1} MB/s",n/1048576.0,size,speed/1048576.0);
            Txt("Note").ToolTip=null;
            if(n==total) Txt("Detail").Text="安装包已下载";
        }

        void StartInstall(InstallDisk selected) {
            if(busy) return;
            var r=latest;
            if(r==null || r.Source!=source) {Check();return;}
            try {
                var installed=Local.FindPackage();
                local=installed==null?null:installed.Version;
                if(!r.Newer(local)) {Render(local,r);return;}
                if(selected!=null && installed!=null)
                    throw new IOException("检测到 ChatGPT 已安装，请重新检查后在原盘更新。");
                var plan=InstallPlan.Create(installed,()=>{
                    if(selected==null) ShowDisks(InstallDisk.Choices());
                    return selected;
                });
                if(plan==null) return;
                plan.Validate(r,installed);
                Update(r,plan);
            } catch(Exception ex) {Error("安装检查未完成",ex);}
        }
        async void Update(Release r,InstallPlan plan) {
            Begin();
            Get<Border>("SourcePicker").IsEnabled=false;
            var files=new Pair(AppDomain.CurrentDomain.BaseDirectory,r.Arch,plan.Disk.SystemDisk);
            var token=cancel.Token;
            try {
                string drive=plan.Disk.Root.Substring(0,2);
                Display(plan.FirstInstall?"正在下载安装包":"正在下载更新",storeSelected?"正在获取微软商店下载地址":"正在连接 OpenAI","安装位置 "+drive+"，下载文件暂存到助手所在目录。");
                await Task.Run(()=>files.Download(r,(n,t,s)=>Win.Dispatcher.Invoke(()=>Progress(n,t,s)),token));
                token.ThrowIfCancellationRequested();
                Bar.Visibility=Visibility.Collapsed;
                Display("正在验证文件",storeSelected?"检查 SHA-256、数字签名和包身份":"检查数字签名和包身份",plan.Disk.SystemDisk?"正在核对发布者、架构、版本与许可证格式。":"正在核对发布者、架构和版本。");
                int exit=await Task.Run(()=>files.Verified(r,()=>{
                    token.ThrowIfCancellationRequested();
                    if(!r.Newer(Local.Installed())) return 0;
                    Win.Dispatcher.Invoke(()=>{
                        token.ThrowIfCancellationRequested();
                        while(Running()) if(MessageBox.Show(Win,"请先保存工作并从托盘退出 ChatGPT，然后点击“确定”继续。助手不会强制关闭应用。",Win.Title,MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)
                            throw new OperationCanceledException();

                        locked=true;
                        Action("部署中",DownIcon,false);
                        Display(plan.FirstInstall?"正在安装 ChatGPT":"正在安装更新","安装位置  "+drive,
                            plan.Disk.SystemDisk?"请确认 Windows 管理员授权，等待设备预配完成。":"正在为当前用户安装，请按 Windows 提示操作。");
                    });
                    return files.Install(plan,r);
                },token));
                locked=true;
                Action("核对中",RefreshIcon,false);
                Display("正在核对版本","Windows 已完成部署","正在读取当前账户的版本信息…");
                for(int i=0;i<10;i++) {
                    var installed=Local.FindPackage();
                    local=installed==null?null:installed.Version;
                    if(installed!=null) plan.CheckLocation(installed.Location);
                    if(!r.Newer(local) || exit==3010) break;
                    await Task.Delay(900);
                }
                if(!r.Newer(local)) {
                    Render(local,r);
                    Display(plan.FirstInstall?"安装成功":"更新成功","版本 "+local+"  ·  安装盘 "+drive,
                        exit==3010?"请重启电脑以完成部署。":"正在清理下载文件…");
                } else {
                    latest=null;
                    Display("等待系统生效","当前账户尚未确认目标版本和磁盘",exit==3010?"请重启电脑后重新检查。":"请注销并重新登录 Windows 后检查版本。");
                    Action("重新检查",RefreshIcon,true);
                }
            } catch(Exception ex) {
                Error(ex is OperationCanceledException?"已取消操作":plan.FirstInstall?"安装未完成":"更新未完成",ex);
            } finally {
                locked=true;
                bool clean=files.Clean();
                if(!clean) Info("部分临时文件仍被占用，请稍后手动删除本次下载的文件。\n\n"+files.Package+(plan.Disk.SystemDisk?"\n"+files.License:""));
                if(Txt("Note").Text=="正在清理下载文件…") {
                    Txt("Note").Text=clean?"已自动删除本次下载文件。":"部分临时文件仍被占用。";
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



