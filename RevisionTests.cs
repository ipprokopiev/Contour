using System.Text.Json;

partial class Contour {
    void TestRevisions(bool ui){
        var temp=Directory.CreateTempSubdirectory("Contour-revisions-");
        string root=temp.FullName;
        var path=Path.Combine(root,"Планка.cntr1");
        var dir=RevisionDirectory(path,root);
        var original=doc;
        try{
            string Version(int w)=>JsonSerializer.Serialize(new Sheet{w=w,h=80,list=[CircleAt(10,20,8)]});
            File.WriteAllText(path,Version(100));
            if(SaveRevision(path,Version(120),root)!=null||SaveRevision(path,Version(120),root)!=null)
                throw new Exception("Save failure");
            var list=RevisionFiles(dir);
            if(list.Count!=2||File.ReadAllText(list[1].FullName)!=Version(100))throw new Exception("Legacy revision or duplicate");
            if(ui){
                revisionPath=path;documentName="Планка";savedSketch=Version(120);
                doc=ReadProject(Version(135));Open();Fit();
                RevisionDialog(dlg=>{
                    var rows=dlg.Controls.OfType<ListView>().Single();
                    rows.Items[1].Selected=true;
                    dlg.Refresh();
                    if(Environment.GetEnvironmentVariable("CONTOUR_REV_TEST") is {} output){
                        using var bitmap=new Bitmap(dlg.Width,dlg.Height);
                        dlg.DrawToBitmap(bitmap,new Rectangle(Point.Empty,dlg.Size));
                        bitmap.Save(output,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    dlg.Controls.OfType<SoftButton>().Single(b=>b.Text=="Възстанови").PerformClick();
                },root);
                if(doc.w!=100||File.ReadAllText(path)!=Version(120))throw new Exception("Restore modified original");
                Undo();if(doc.w!=135)throw new Exception("Lost unsaved edits");
                Redo();if(doc.w!=100)throw new Exception("Redo revision");
                doc=original;history.Clear();redo.Clear();documentName="Нова скица";revisionPath=null;savedSketch=null;
                return;
            }
            string second=Path.Combine(temp.CreateSubdirectory("second").FullName,Path.GetFileName(path));
            SaveRevision(second,Version(85),root);
            if(RevisionFiles(RevisionDirectory(second,root)).Count!=1||RevisionFiles(dir).Count!=2)
                throw new Exception("Revision path isolation");
            for(int i=1;i<=32;i++)SaveRevision(path,Version(120+i),root);
            list=RevisionFiles(dir);
            if(list.Count!=30||File.ReadAllText(list[0].FullName)!=Version(152)||File.ReadAllText(list[^1].FullName)!=Version(123))
                throw new Exception("Revision retention");
            File.WriteAllText(list[1].FullName,"{");
            try{RestoreRevision(list[1].FullName);throw new Exception("Invalid revision accepted");}
            catch(JsonException){}
            if(doc!=original||File.ReadAllText(path)!=Version(152))throw new Exception("Corrupt revision changed project");
            foreach(var model in new[]{StockPlate(),new Sheet{metal=new()},new Sheet{part=new(){Components=[new("Планка",StockPlate(),Fixed:true)]}}}){
                if(SaveRevision(path,JsonSerializer.Serialize(model),root)!=null)throw new Exception("Archive model");
                var loaded=ReadProject(File.ReadAllText(RevisionFiles(dir)[0].FullName));
                if(loaded.part?.Steps.Count!=model.part?.Steps.Count||loaded.metal?.Thickness!=model.metal?.Thickness||
                    loaded.part?.Components?.Count!=model.part?.Components?.Count)throw new Exception("Model revision");
            }
        }finally{
            if(temp.Parent.FullName==new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd(Path.DirectorySeparatorChar)
                &&temp.Name.StartsWith("Contour-revisions-"))temp.Delete(true);
        }
    }
}
