using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Updater {
    // Only registering an unconfigured WindowsApps volume requires elevation.
    // The package is always registered in the initiating user's session.
    internal static class VolumeDeployment {
        const int NeedsRegistration=20;
        const string ImportAppx=@"
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
Import-Module (Join-Path $PSHOME 'Modules\Appx\Appx.psd1')
";
        const string UserDeploy=@"
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$volume=Get-AppxVolume -Online | Where-Object {
    $_.Name.TrimEnd('\') -eq $env:CHATGPT_TARGET_VOLUME -and
    $_.PackageStorePath.StartsWith($env:CHATGPT_TARGET_ROOT,[StringComparison]::OrdinalIgnoreCase)
}
if (!$volume) { exit 20 }
if (@($volume).Count -ne 1) { exit 21 }
Add-AppxPackage -Path $env:CHATGPT_VERIFIED_PACKAGE -Volume $volume -ErrorAction Stop
$installed=Get-AppxPackage -Name OpenAI.Codex | Where-Object { $_.PackageFamilyName -eq 'OpenAI.Codex_2p2nqsd0c76g0' }
if (!$installed -or $installed.Status -ne 'Ok') { exit 22 }
";
        static ProcessStartInfo Shell(string script,bool admin) {
            string system=Environment.SystemDirectory;
            var info=new ProcessStartInfo {
                FileName=Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe"),
                WorkingDirectory=system,UseShellExecute=admin,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                Arguments="-NoLogo -NoProfile -NonInteractive -Command \""+ImportAppx+script+"\""
            };
            if(admin) info.Verb="runas";
            return info;
        }
        internal static ProcessStartInfo Registration(InstallDisk disk) {
            if(!Regex.IsMatch(disk.Root,@"\A[A-Z]:\\\z") ||
               !Regex.IsMatch(disk.VolumeName,@"\A\\\\\?\\Volume\{[a-fA-F0-9-]{36}\}\z"))
                throw new IOException("无效的磁盘标识。");
            return Shell(@"
Import-Module (Join-Path $PSHOME 'Modules\Storage\Storage.psd1')
$target=Get-Volume -DriveLetter '"+disk.Root[0]+@"'
if ($target.Path.TrimEnd('\') -ne '"+disk.VolumeName+@"' -or $target.FileSystem -ne 'NTFS' -or $target.DriveType -ne 'Fixed') {exit 21}
Add-AppxVolume -Path '"+disk.Root+@"WindowsApps' -Confirm:$false | Out-Null
",true);
        }
        internal static ProcessStartInfo Deployment(InstallDisk disk,string package) {
            var info=Shell(UserDeploy,false);
            info.EnvironmentVariables["CHATGPT_TARGET_ROOT"]=disk.Root;
            info.EnvironmentVariables["CHATGPT_TARGET_VOLUME"]=disk.VolumeName;
            info.EnvironmentVariables["CHATGPT_VERIFIED_PACKAGE"]=package;
            return info;
        }
        static int Run(ProcessStartInfo info) {
            if(!info.UseShellExecute) {
                info.RedirectStandardError=true;
                info.StandardErrorEncoding=Encoding.UTF8;
            }
            try {
                using(var process=Process.Start(info)) {
                    string error=info.RedirectStandardError?process.StandardError.ReadToEnd():"";
                    process.WaitForExit();
                    if(process.ExitCode!=0 && !String.IsNullOrWhiteSpace(error))
                        throw new InvalidOperationException("指定磁盘部署失败。"+error.Trim());
                    return process.ExitCode;
                }
            } catch(Win32Exception ex) {
                if(ex.NativeErrorCode==1223) throw new OperationCanceledException();
                throw;
            }
        }
        internal static int Install(InstallPlan plan,string package,Release release) {
            var disk=plan.Disk;
            int result=Run(Deployment(disk,package));
            if(result==NeedsRegistration && plan.FirstInstall) {
                disk.Recheck(true);
                if(Run(Registration(disk))!=0)
                    throw new IOException("无法在 "+disk.Root+" 创建 Windows 应用存储卷，请确认权限和磁盘状态。");
                var current=Local.FindPackage();
                plan.Validate(release,current);
                result=Run(Deployment(disk,package));
            }
            if(result==NeedsRegistration || result==21) throw new IOException("Windows 无法使用 "+disk.Root+" 上的应用存储卷。");
            if(result==22) throw new IOException("当前用户的应用注册或许可状态异常，请检查 Microsoft Store 许可。");
            if(result!=0) throw new IOException("指定磁盘安装失败，Windows 返回 0x"+result.ToString("X8")+"。");
            return 0;
        }
    }
}
