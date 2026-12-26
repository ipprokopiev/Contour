using System.Text.Json;

sealed class RecentFiles(string storage){
    const int Limit=8;
    public List<string> Paths{get;}=Read(storage);
    static List<string> Read(string file){
        try{
            if(!File.Exists(file))return [];
            return (JsonSerializer.Deserialize<string[]>(File.ReadAllText(file))??[])
                .Where(p=>!string.IsNullOrWhiteSpace(p)&&Path.IsPathFullyQualified(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(Limit).ToList();
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return [];}
    }
    public void Update(string path,bool add){
        Paths.RemoveAll(p=>StringComparer.OrdinalIgnoreCase.Equals(p,path));
        if(add)Paths.Insert(0,path);
        if(Paths.Count>Limit)Paths.RemoveRange(Limit,Paths.Count-Limit);
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(storage));
            File.WriteAllText(storage+".tmp",JsonSerializer.Serialize(Paths));
            File.Move(storage+".tmp",storage,true);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            // A read-only profile should not prevent editing a sketch.
            System.Diagnostics.Debug.WriteLine(e.Message);
        }
    }
}

partial class Contour{
    readonly RecentFiles recentFiles=new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Contour","recent.json"));
    void RememberFile(string path)=>recentFiles.Update(path,true);

    Panel RecentPanel(){
        var panel=new Surface{BackColor=Color.White};
        panel.Paint+=(_,e)=>{using var line=new Pen(divider);e.Graphics.DrawLine(line,0,0,0,panel.Height);};
        var heading=Title("Последни файлове",215,14);
        heading.Location=new Point(16,12);
        panel.Controls.Add(heading);
        if(recentFiles.Paths.Count==0){
            var empty=new Label{Text="Тук ще виждате скиците, които отваряте или запазвате.",Font=Ui(14),ForeColor=muted,
                Location=new Point(18,60),Height=90};
            panel.Controls.Add(empty);
            panel.Resize+=(_,_)=>empty.Width=Math.Max(1,panel.Width-34);
            return panel;
        }
        var rows=new Surface{AutoScroll=true,BackColor=Color.White};
        panel.Controls.Add(rows);
        int y=0;
        foreach(string path in recentFiles.Paths){
            string folder=Path.GetDirectoryName(path)??"";
            string caption=Path.GetFileName(folder);
            var file=ActionButton(Path.GetFileName(path),"\uE8A5",200,()=>OpenSketch(path));
            file.Detail=caption.Length>0?caption:folder;
            file.AccessibleName=path;file.UseMnemonic=false;file.AutoEllipsis=false;
            file.Location=new Point(0,y);file.Height=57;
            var forget=ActionButton("","\uE711",32,()=>{
                recentFiles.Update(path,false);
                ShowHome();
            });
            forget.ForeColor=muted;
            forget.AccessibleName="Премахни от списъка "+file.Text;
            forget.Location=new Point(200,y+11);forget.Height=35;
            help.SetToolTip(file,path);
            help.SetToolTip(forget,"Премахни от списъка. Файлът ще остане на диска.");
            rows.Controls.AddRange([file,forget]);
            y+=59;
        }
        void ResizeList(){
            rows.Bounds=new Rectangle(9,60,Math.Max(1,panel.Width-14),Math.Max(1,panel.Height-65));
            int width=rows.Width-38-SystemInformation.VerticalScrollBarWidth;
            foreach(Control item in rows.Controls){
                if(item is SoftButton { Detail:not null })item.Width=Math.Max(1,width);
                else item.Left=width;
            }
        }
        panel.Resize+=(_,_)=>ResizeList();
        return panel;
    }
}
