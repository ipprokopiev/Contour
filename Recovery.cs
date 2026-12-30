using System.Text.Json;

partial class Contour {
    // Strings are immutable snapshots. Only the UI thread reads the live document.
    sealed record RecoveryCopy(string Name,DateTime Utc,string Json,string[] Undo,string[] Redo,
        int Selection,double Zoom,double PanX,double PanY,bool Model,double ModelZoom,
        double Yaw,double Elevation,float ModelX,float ModelY,string RevisionPath=null);

    sealed class RecoveryFile : IDisposable {
        readonly FileStream lease;
        public readonly string FileName;
        public RecoveryFile(string path){
            FileName=path;
            lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
        }
        public void Dispose()=>lease.Dispose();
        public void Clear(){
            File.Delete(FileName+".tmp");
            File.Delete(FileName+".bak");
            File.Delete(FileName);
        }
        public void Write(RecoveryCopy copy){
            string tmp=FileName+".tmp";
            using(var output=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(output,copy);
                output.Flush(true);
            }
            if(File.Exists(FileName))File.Replace(tmp,FileName,FileName+".bak");
            else File.Move(tmp,FileName);
        }
        public static IEnumerable<string> Pending(string dir){
            if(!Directory.Exists(dir))return [];
            return Directory.EnumerateFiles(dir,"*.recovery*")
                .Where(f=>f.EndsWith(".recovery")||f.EndsWith(".recovery.bak"))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(f=>f.EndsWith(".bak")?f[..^4]:f).Distinct().ToList();
        }
        public (RecoveryCopy Copy,Sheet Document,bool Previous) Read(){
            foreach(var path in new[]{FileName,FileName+".bak"}){
                if(!File.Exists(path))continue;
                try{
                    using var input=File.OpenRead(path);
                    var copy=JsonSerializer.Deserialize<RecoveryCopy>(input);
                    if(copy?.Json==null||copy.Name==null||copy.Undo==null||copy.Redo==null)continue;
                    var sheet=JsonSerializer.Deserialize<Sheet>(copy.Json);
                    if(sheet?.list==null||!(sheet.w>0&&sheet.h>0)||sheet.metal?.Valid==false)continue;
                    return (copy,sheet,path!=FileName);
                }catch(JsonException){}catch(IOException){}catch(InvalidOperationException){}
            }
            throw new InvalidDataException("Не може да се прочете аварийното копие.");
        }
    }

    static string RecoveryFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Contour","Recovery");
    RecoveryFile recovery;
    System.Windows.Forms.Timer recoveryTimer;
    Task pendingCopy;
    string lastCopy;
    bool upgrading,closing,restoreBusy;
    static string[] RecoveryHistory(Stack<string> source){
        // Bound both the operation count and the extra space for large imported solids.
        int room=4_000_000;
        return source.Take(20).TakeWhile(json=>(room-=json.Length)>=0).ToArray();
    }
    RecoveryCopy Snapshot(string json)=>new(documentName,DateTime.UtcNow,json,RecoveryHistory(history),RecoveryHistory(redo),
        sel,zoom,panX,panY,inModel,modelZoom,yaw,elevation,modelPan.X,modelPan.Y,revisionPath);
    bool Dirty(string json)=>started&&(savedSketch!=null||history.Count>0)&&savedSketch!=json;
    void FinishCopy(){
        var task=pendingCopy;pendingCopy=null;
        try{task?.GetAwaiter().GetResult();}
        catch(Exception ex){lastCopy=null;status.Text="    Неуспешен авариен запис · "+ex.Message;}
    }
    void ReleaseRecovery(bool erase=true){
        FinishCopy();lastCopy=null;
        if(recovery==null)return;
        try{if(erase)recovery.Clear();}
        catch(Exception ex){status.Text="    Аварийното копие остана на диска · "+ex.Message;}
        finally{recovery.Dispose();recovery=null;}
    }
    void Checkpoint(string directory=null){
        if(!started||restoreBusy||closing||dragging||view.Capture||!Enabled||pendingCopy?.IsCompleted==false)return;
        FinishCopy();
        try{
            string json=JsonSerializer.Serialize(doc);
            if(!Dirty(json)){ReleaseRecovery();return;}
            if(json==lastCopy)return;
            if(recovery==null){
                directory??=RecoveryFolder;
                Directory.CreateDirectory(directory);
                recovery=new RecoveryFile(Path.Combine(directory,Guid.NewGuid().ToString("N")+".recovery"));
            }
            var file=recovery;
            var copy=Snapshot(json);
            pendingCopy=Task.Run(()=>file.Write(copy));
            lastCopy=json;
        }catch(Exception ex){status.Text="    Неуспешен авариен запис · "+ex.Message;}
    }
    void ApplyRecovery(RecoveryCopy copy,Sheet restored){
        if(restored.list.Any(o=>!Valid(o)))throw new InvalidDataException("Невалиден елемент в аварийното копие.");
        doc=restored;
        documentName=copy.Name;
        revisionPath=copy.RevisionPath;
        // A recovered document always needs a deliberate Save As.
        savedSketch="";
        history=new(copy.Undo.Reverse());redo.Clear();
        foreach(var json in copy.Redo.Reverse())redo.Push(json);
        Open();
        if(copy.Model&&doc.metal!=null)SwitchMetalView(true);
        if(!inModel&&copy.Selection>=0&&copy.Selection<doc.list.Count)Choose(0,copy.Selection);
        zoom=copy.Zoom;panX=copy.PanX;panY=copy.PanY;
        modelZoom=copy.ModelZoom;modelPan=new(copy.ModelX,copy.ModelY);
        yaw=copy.Yaw;elevation=copy.Elevation;
        if(inModel)zoomValue.Text=Num(modelZoom*100)+" %";else Camera();
        view.Invalidate();
        status.Text="    Възстановено аварийно копие · Ctrl+S за запис на проекта";
    }
    void OfferRecovery(string directory,Func<RecoveryCopy,bool,DialogResult> decide=null){
        foreach(var path in RecoveryFile.Pending(directory)){
            RecoveryFile file=null;
            try{
                try{file=new RecoveryFile(path);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                if(!File.Exists(path)&&!File.Exists(path+".bak"))continue;
                var (copy,restored,previous)=file.Read();
                string note=previous?"Последното копие е повредено. Налично е предишното.\n\n":"";
                var answer=decide?.Invoke(copy,previous)??MessageBox.Show(this,note+$"Да възстановя ли „{copy.Name}“ от {copy.Utc.ToLocalTime():dd.MM.yyyy HH:mm:ss}?\n\n"+
                    "Да — отвори копието без промяна на оригинала.\nНе — изтрий аварийното копие.\nОтказ — попитай при следващото стартиране.",
                    "Contour · Възстановяване",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                if(answer==DialogResult.Cancel)return;
                if(answer==DialogResult.No){file.Clear();continue;}
                restoreBusy=true;
                try{
                    ApplyRecovery(copy,restored);
                    if(previous&&File.Exists(path))File.Delete(path);
                    recovery=file;file=null;
                    lastCopy=previous?null:copy.Json;
                    return;
                }catch{
                    started=false;doc=new();history.Clear();redo.Clear();savedSketch=null;
                    inModel=false;ShowHome();throw;
                }finally{restoreBusy=false;}
            }catch(Exception ex){
                if(decide!=null)throw;
                MessageBox.Show(this,$"Копието е запазено за проверка.\n{path}\n\n{ex.Message}","Contour · Възстановяване");
            }finally{file?.Dispose();}
        }
    }
    void BeginRecovery(){
        if(!started){
            try{OfferRecovery(RecoveryFolder);}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Contour · Възстановяване");}
        }
        recoveryTimer=new(){Interval=10000};
        recoveryTimer.Tick+=(_,_)=>Checkpoint();
        recoveryTimer.Start();
        FormClosing+=(_,e)=>{
            if(e.Cancel)return;
            if(!upgrading&&e.CloseReason!=CloseReason.UserClosing){
                FinishCopy();Checkpoint();
            }
            if(!upgrading&&started&&e.CloseReason==CloseReason.UserClosing){
                if(right.ContainsFocus)view.Focus();
                if(Dirty(JsonSerializer.Serialize(doc))){
                    var choice=MessageBox.Show(this,$"Да запазя ли промените в „{documentName}“ преди затваряне?",
                        "Contour",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                    if(choice==DialogResult.Yes)Save();
                    if(choice==DialogResult.Cancel||choice==DialogResult.Yes&&Dirty(JsonSerializer.Serialize(doc))){
                        e.Cancel=true;return;
                    }
                }
            }
            closing=true;
        };
        FormClosed+=(_,e)=>{
            recoveryTimer.Dispose();
            ReleaseRecovery(upgrading||e.CloseReason==CloseReason.UserClosing);
        };
        Checkpoint();
    }
}
