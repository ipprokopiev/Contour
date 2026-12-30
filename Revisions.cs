using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

partial class Contour {
    string revisionPath;
    const int RevisionLimit=30;
    static string RevisionDirectory(string path,string root=null){
        string key=Path.GetFullPath(path).ToUpperInvariant();
        string id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(root??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Contour","Revisions"),id);
    }
    static List<FileInfo> RevisionFiles(string dir){
        if(!Directory.Exists(dir))return [];
        return new DirectoryInfo(dir).GetFiles("*.cntr1")
            .Where(f=>f.Name.Length==19+ProjectExtension.Length&&long.TryParse(Path.GetFileNameWithoutExtension(f.Name),out _))
            .OrderByDescending(f=>f.Name,StringComparer.Ordinal).ToList();
    }
    static void WriteProject(string path,string json,bool overwrite){
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                using(var writer=new StreamWriter(output,new UTF8Encoding(false),4096,true))writer.Write(json);
                output.Flush(true);
            }
            if(overwrite&&File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{RemoveStage(temp);}
    }
    static void ArchiveRevision(string dir,string json,DateTime utc){
        Directory.CreateDirectory(dir);
        var latest=RevisionFiles(dir).FirstOrDefault();
        long tick=utc.Ticks;
        if(latest!=null){
            if(File.ReadAllText(latest.FullName)==json)return;
            tick=Math.Max(tick,long.Parse(Path.GetFileNameWithoutExtension(latest.Name))+1);
        }
        var path=Path.Combine(dir,tick.ToString("D19")+ProjectExtension);
        WriteProject(path,json,false);
        File.SetLastWriteTimeUtc(path,utc);
    }
    static string SaveRevision(string path,string json,string root=null){
        var dir=RevisionDirectory(path,root);
        // Preserve the on-disk version even for projects created by older releases.
        if(File.Exists(path)){
            var previous=File.ReadAllText(path);
            if(previous!=json)ArchiveRevision(dir,previous,File.GetLastWriteTimeUtc(path));
        }
        WriteProject(path,json,true);
        try{
            ArchiveRevision(dir,json,File.GetLastWriteTimeUtc(path));
            foreach(var old in RevisionFiles(dir).Skip(RevisionLimit))old.Delete();
            return null;
        }catch(Exception ex){
            return "Проектът е записан, но историята на ревизиите не е обновена напълно.\n"+ex.Message;
        }
    }
    void RestoreRevision(string path){
        var next=ReadProject(File.ReadAllText(path));
        var old=doc;bool wasModel=inModel;
        var before=JsonSerializer.Serialize(old);
        if(before==JsonSerializer.Serialize(next))return;
        void SetDocument(Sheet source,bool model){
            doc=source;inModel=model&&doc.metal!=null;
            RestorePart();Choose(0);Fit();
        }
        try{SetDocument(next,wasModel);}
        catch{SetDocument(old,wasModel);throw;}
        history.Push(before);redo.Clear();RefreshHeader();
        status.Text="    Възстановена ревизия · Ctrl+Z за връщане · Ctrl+S за запис";
        if(recoveryTimer!=null){FinishCopy();Checkpoint();}
    }
    void RevisionDialog(Action<Form> check=null,string root=null){
        if(!started||!exchangeButton.Enabled)return;
        view.Focus();
        if(revisionPath==null){
            MessageBox.Show(this,"Запазете проекта с Ctrl+S, за да започнете история на ревизиите.","Ревизии");
            return;
        }
        List<FileInfo> files;
        try{files=RevisionFiles(RevisionDirectory(revisionPath,root));}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Ревизии");return;}
        if(files.Count==0){
            MessageBox.Show(this,"За този файл още няма ревизии. При следващия запис ще запазя и предишното му съдържание.","Ревизии");
            return;
        }
        using var dlg=new Form{Text="Contour · История на ревизиите",Font=Ui(14),BackColor=Color.White,
            ForeColor=navy,ClientSize=new(694,530),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,
            MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var heading=Title(documentName,650,17);heading.Location=new(20,9);heading.AutoEllipsis=true;
        var location=Caption(revisionPath,650);location.Location=new(20,50);location.AutoEllipsis=true;
        var list=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
            BorderStyle=BorderStyle.FixedSingle,HeaderStyle=ColumnHeaderStyle.Nonclickable,Bounds=new(20,89,654,246),
            AccessibleName="Записани ревизии",ForeColor=navy};
        list.Columns.Add("Дата и час",239);list.Columns.Add("Размер",143);list.Columns.Add("Версия",242);
        foreach(var f in files){
            var row=new ListViewItem(f.LastWriteTime.ToString("dd.MM.yyyy    HH:mm:ss.fff"));
            row.SubItems.Add($"{f.Length/1024d:N1} КБ");
            row.SubItems.Add(f==files[0]?"Последна ревизия":"Предишна ревизия");
            list.Items.Add(row);
        }
        var details=Title("",650,12);details.Location=new(20,339);
        var note=Caption($"Пазят се до {RevisionLimit} различни записа на този компютър за всеки файлов път.\nВъзстановяването сменя проекта в редактора. Файлът се променя само при запис.",650,60);
        note.Location=new(20,382);
        var cancel=Btn("Отказ",()=>dlg.Close(),100);cancel.Location=new(402,465);cancel.DialogResult=DialogResult.Cancel;
        var restore=Btn("Възстанови",()=>{},158,true);restore.Location=new(516,465);
        var copy=Btn("Запази копие…",()=>{},152);copy.Location=new(20,465);
        dlg.Controls.AddRange([heading,location,list,details,note,cancel,restore,copy]);dlg.CancelButton=cancel;
        var current=JsonSerializer.Serialize(doc);
        FileInfo SelectedFile()=>list.SelectedIndices.Count==0?null:files[list.SelectedIndices[0]];
        void SelectedRevision(){
            restore.Enabled=copy.Enabled=false;details.Text="";
            if(SelectedFile() is not {} file)return;
            try{
                var json=File.ReadAllText(file.FullName);
                var sheet=JsonSerializer.Deserialize<Sheet>(json);
                string info=sheet.part?.Components is {} components?$"Сглобка · {components.Count} {(components.Count==1?"компонент":"компонента")}":
                    sheet.part!=null?$"3D детайл · {sheet.part.Steps.Count} {(sheet.part.Steps.Count==1?"операция":"операции")}":
                    $"{(sheet.metal==null?"Скица":"Ламарина")} · {Num(sheet.w)} × {Num(sheet.h)} мм · {sheet.list.Count} {(sheet.list.Count==1?"елемент":"елемента")}";
                details.Text=info+(current==json?"   ·   Съвпада с редактора":"");
                restore.Enabled=current!=json;copy.Enabled=true;
            }catch{details.Text="Ревизията е повредена или недостъпна. Изберете друга.";}
        }
        list.SelectedIndexChanged+=(_,_)=>SelectedRevision();
        restore.Click+=(_,_)=>{
            if(SelectedFile() is not {} file)return;
            try{RestoreRevision(file.FullName);dlg.Close();}
            catch(Exception ex){MessageBox.Show(dlg,"Ревизията не може да се възстанови.\n"+ex.Message,"Contour");}
        };
        copy.Click+=(_,_)=>{
            if(SelectedFile() is not {} file)return;
            using var save=new SaveFileDialog{Filter=ProjectFilter,DefaultExt="cntr1",OverwritePrompt=true,
                FileName=$"{documentName}-{file.LastWriteTime:yyyyMMdd-HHmmss}.cntr1",InitialDirectory=Path.GetDirectoryName(revisionPath)};
            if(save.ShowDialog(dlg)!=DialogResult.OK)return;
            try{
                var target=Path.GetFullPath(save.FileName);
                if(!target.EndsWith(ProjectExtension,StringComparison.OrdinalIgnoreCase)||
                    string.Equals(target,revisionPath,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Изберете друго име с разширение .cntr1.");
                var json=File.ReadAllText(file.FullName);
                ReadProject(json);
                var warning=SaveRevision(target,json);
                RememberFile(target);
                details.Text="Запазено копие · "+Path.GetFileName(target);
                if(warning!=null)MessageBox.Show(dlg,warning,"Ревизии");
            }catch(Exception ex){MessageBox.Show(dlg,ex.Message,"Копие на ревизия");}
        };
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{
            list.Items[0].Selected=true;list.Focus();SelectedRevision();
            if(check!=null)try{check(dlg);}finally{dlg.Close();}
        };
        dlg.ShowDialog(this);
    }
}
