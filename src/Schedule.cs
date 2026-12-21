using System;
using System.IO;
using System.Security.Principal;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Updater {
    internal sealed class Schedule {
        const string Owner="ChatGPT Update Helper / 1";
        const string Args="--check-silent";
        readonly string sid=WindowsIdentity.GetCurrent().User.Value;
        readonly string path=Process.GetCurrentProcess().MainModule.FileName;
        // Keep the task ID, author and arguments compatible with 1.0, regardless of EXE path.
        string Name { get { return "ChatGPT-Update-Reminder-"+sid; } }
        dynamic root;
        dynamic service;
        public Schedule() {
            service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            root=service.GetFolder(@"\");
        }
        internal Schedule(object folder,object scheduler,string executable) {
            root=folder;
            service=scheduler;
            path=executable;
        }
        dynamic Read() {
            dynamic task;
            try { task=root.GetTask(Name); }
            catch(COMException ex) { if((uint)ex.ErrorCode==0x80070002) return null; throw; }
            catch(FileNotFoundException) { return null; }
            dynamic d=task.Definition;
            if(d.RegistrationInfo.Author!=Owner || d.Actions.Count!=1 || d.Actions[1].Arguments!=Args ||
               d.Triggers.Count!=1 || d.Triggers[1].Type!=2 || d.Principal.RunLevel!=0)
                throw new InvalidOperationException("已存在同名的其他任务，请在任务计划程序中确认。");
            return task;
        }
        public bool Enabled;
        public int Hour=10, Minute=0;
        public string Reminded="";
        public bool Moved;
        string registeredPath;
        internal void AdoptEarlierVersion() {
            if(!Enabled || !Moved) return;
            var current=FileVersionInfo.GetVersionInfo(path);
            if(File.Exists(registeredPath)) {
                var previous=FileVersionInfo.GetVersionInfo(registeredPath);
                Version oldVersion,newVersion;
                if(previous.ProductName!=current.ProductName || !Version.TryParse(previous.FileVersion,out oldVersion) ||
                   !Version.TryParse(current.FileVersion,out newVersion) || oldVersion>=newVersion) return;
            }
            Save(true,Hour,Minute,Reminded);
        }
        public void Load() {
            dynamic t=Read();
            if(t==null) { Enabled=false; Reminded=""; Moved=false; return; }
            dynamic d=t.Definition;
            Enabled=t.Enabled;
            var start=DateTime.Parse((string)d.Triggers[1].StartBoundary,CultureInfo.InvariantCulture);
            Hour=start.Hour; Minute=start.Minute;
            Reminded=(string)d.RegistrationInfo.Description ?? "";
            registeredPath=(string)d.Actions[1].Path;
            Moved=!String.Equals(path,registeredPath,StringComparison.OrdinalIgnoreCase);
        }
        public dynamic Build(int hour,int minute,string reminded) {
            dynamic d=service.NewTask(0);
            d.RegistrationInfo.Author=Owner;
            d.RegistrationInfo.Description=reminded;
            d.Principal.UserId=sid;
            d.Principal.LogonType=3; // interactive user only
            d.Principal.RunLevel=0;
            d.Settings.Enabled=true;
            d.Settings.StartWhenAvailable=true;
            d.Settings.DisallowStartIfOnBatteries=false;
            d.Settings.StopIfGoingOnBatteries=false;
            d.Settings.MultipleInstances=2;
            d.Settings.ExecutionTimeLimit="PT5M";
            dynamic trigger=d.Triggers.Create(2);
            trigger.DaysInterval=(short)1;
            var time=DateTime.Today.AddHours(hour).AddMinutes(minute);
            if(time<=DateTime.Now) time=time.AddDays(1);
            trigger.StartBoundary=time.ToString("yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture);
            dynamic action=d.Actions.Create(0);
            action.Path=path;
            action.Arguments=Args;
            return d;
        }
        public void Save(bool enabled,int hour,int minute,string reminded) {
            dynamic existing=Read();
            if(!enabled) {
                if(existing!=null) root.DeleteTask(Name,0);
            } else {
                if(hour<0 || hour>23 || minute<0 || minute>59) throw new ArgumentOutOfRangeException();
                dynamic d=Build(hour,minute,reminded);
                // Update the validated definition in place. A concurrent create must not overwrite another task.
                root.RegisterTaskDefinition(Name,d,existing==null ? 2 : 4,sid,null,3,null);
            }
            Load();
        }
    }
}
