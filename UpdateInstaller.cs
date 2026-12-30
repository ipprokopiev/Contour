using System.Diagnostics;

partial class Contour {
    static string UpdateEvent(int pid)=>$@"Local\Contour.Update.{pid}";
    static string HelperEvent(int pid)=>$@"Local\Contour.Ready.{pid}";
    static void RemoveStage(string path){
        try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static Process Launch(string exe,params string[] args){
        var options=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)};
        foreach(var arg in args)options.ArgumentList.Add(arg);
        return Process.Start(options)??throw new IOException();
    }
    async Task<bool> InstallUpdate(string staged,bool automatic){
        int pid=Environment.ProcessId;
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,HelperEvent(pid));
        using var helper=Launch(staged,"--apply-update",pid.ToString());
        if(!await Task.Run(()=>ready.WaitOne(12000))||helper.HasExited||IsDisposed||
           !home.Visible||!Enabled||automatic&&started)return false;
        using var signal=new EventWaitHandle(true,EventResetMode.ManualReset,UpdateEvent(pid));
        Close(); // PreserveForUpgrade writes the session and cancels closing if saving fails.
        if(IsDisposed)ready.Reset(); // Authorize replacement only after a successful close.
        return IsDisposed;
    }

    // This mode runs from the verified download. Only the live Contour instance
    // in the same directory can request replacement of its own executable.
    static void ApplyUpdate(int pid){
        string source=Environment.ProcessPath;
        string target=Path.Combine(AppContext.BaseDirectory,"Contour.exe");
        string file=Path.GetFileName(source);
        if(!file.StartsWith("Contour-")||!file.EndsWith(".update.exe")||
           !Guid.TryParseExact(file[8..^11],"N",out var id))return;
        try{
            using var parent=Process.GetProcessById(pid);
            if(!string.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))return;
            using var ready=EventWaitHandle.OpenExisting(HelperEvent(pid));
            ready.Set();
            if(!parent.WaitForExit(30000)||ready.WaitOne(0))return;
        }catch(Exception){return;}

        string next=source+".tmp",backup=source+".old";
        bool replaced=false;
        try{
            File.Copy(source,next);
            File.Replace(next,target,backup);
            replaced=true;
            using var app=Launch(target,"--updated",pid.ToString(),id.ToString("N"));
            if(app.WaitForExit(1800)&&app.ExitCode!=0)throw new IOException();
            RemoveStage(backup);
        }catch(Exception){
            try{
                if(replaced)File.Replace(backup,target,null);
                using var restored=Launch(target,"--restore-update",pid.ToString());
            }catch(Exception){
                MessageBox.Show("Неуспешен рестарт. Проверете папката на Contour и запазената сесия в "+SessionPath(pid),"Contour");
            }
        }finally{RemoveStage(next);}
    }
    async Task AfterLaunch(string[] args){
        int pid=0;
        bool update=args.Length>=2&&int.TryParse(args[1],out pid)&&args[0] is "--resume-update" or "--restore-update" or "--updated";
        if(update)ResumeUpgrade(pid);
        BeginRecovery();
        if(update){
            if(args[0]=="--restore-update"){updateMessage="Възстановена е предишната версия";RefreshUpdate();return;}
            if(args is ["--updated",_,var token]&&Guid.TryParseExact(token,"N",out var id)){
                updateMessage="Обновяването е успешно";RefreshUpdate();
                await Task.Delay(3000);
                RemoveStage(Path.Combine(AppContext.BaseDirectory,$"Contour-{id:N}.update.exe"));
                return;
            }
        }
        await CheckRelease(true);
    }
}
