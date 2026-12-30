using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

partial class Contour {
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);

    static Mutex AcquireInstance(){
        // Limit the lock to this installation and Windows session.
        string key=Environment.ProcessPath.ToUpperInvariant().Replace('\\','/');
        var mutex=new Mutex(false,@"Local\Contour."+key,out bool first);
        if(first)return mutex;
        mutex.Dispose();
        using var current=Process.GetCurrentProcess();
        foreach(var other in Process.GetProcessesByName(current.ProcessName)){
            using(other){
                try{
                    if(other.Id==current.Id||other.SessionId!=current.SessionId||
                       !string.Equals(other.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))continue;
                    var window=other.MainWindowHandle;
                    if(IsIconic(window))ShowWindowAsync(window,9);
                    SetForegroundWindow(window);
                }catch(InvalidOperationException){} // The first window already closed.
                catch(System.ComponentModel.Win32Exception){}
            }
        }
        return null;
    }

    record Session(Sheet Document,int Selection,double Zoom,double PanX,double PanY,bool InEditor,string[] UndoStack,
        string DocumentName=null,string SavedSketch=null,bool InModel=false,string RevisionPath=null);
    static string SessionPath(int pid)=>Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Contour",$"update-{pid}.json");

    void PreserveForUpgrade(object sender,FormClosingEventArgs e){
        if(!EventWaitHandle.TryOpenExisting($@"Local\Contour.Update.{Environment.ProcessId}",out var update))return;
        using(update){
            if(!update.WaitOne(0)||!started)return;
            try{
                if(right.ContainsFocus)view.Focus(); // Commit the active dimension field.
                var session=new Session(doc,sel,zoom,panX,panY,editor.Visible,history.ToArray(),documentName,savedSketch,inModel,revisionPath);
                var path=SessionPath(Environment.ProcessId);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".tmp",JsonSerializer.Serialize(session));
                File.Move(path+".tmp",path,true);
                upgrading=true;
                update.Reset(); // Acknowledge a complete session file to the launcher.
            }catch(Exception ex){
                e.Cancel=true;
                MessageBox.Show(this,"Скицата остава отворена. Неуспешен запис при обновяване.\n"+ex.Message,"Contour");
            }
        }
    }

    void ResumeUpgrade(int pid){
        string path=SessionPath(pid);
        if(!File.Exists(path))return;
        try{
            var session=JsonSerializer.Deserialize<Session>(File.ReadAllText(path));
            doc=session.Document;
            revisionPath=session.RevisionPath;
            documentName=session.DocumentName??documentName;savedSketch=session.SavedSketch;
            history=new Stack<string>(session.UndoStack.Reverse());
            zoom=session.Zoom;panX=session.PanX;panY=session.PanY;
            Open();Choose(0,session.Selection);
            if(session.InModel)SwitchMetalView(true);
            if(!session.InEditor)ShowHome();
            File.Delete(path);
        }catch(Exception ex){
            MessageBox.Show(this,$"Проверете запазената сесия в {path}\n{ex.Message}","Contour");
        }
    }
}
