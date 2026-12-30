using System.Text.Json;

partial class Contour {
    static void TestRecovery(bool ui){
        string dir=Directory.CreateTempSubdirectory("Contour-check-").FullName;
        using var app=new Contour();
        try{
            app.started=true;
            app.doc=new Sheet{w=240,h=100};
            app.documentName="Капак";
            app.savedSketch=JsonSerializer.Serialize(app.doc);
            app.Checkpoint(dir);
            if(app.recovery!=null)throw new Exception("Recovery on clean document");
            app.Push();app.doc.list.Add(CircleAt(20,40,10));
            app.Checkpoint(dir);app.FinishCopy();
            string path=app.recovery.FileName;
            if(!File.Exists(path))throw new Exception("No first recovery point");
            app.Checkpoint(dir);
            if(app.pendingCopy!=null)throw new Exception("Duplicate snapshot");
            try{using var other=new RecoveryFile(path);throw new Exception("Live recovery lease");}
            catch(IOException){}catch(UnauthorizedAccessException){}
            app.Push();app.doc.w=310;
            app.Checkpoint(dir);app.FinishCopy();
            app.Push();app.doc.w=350;
            app.Checkpoint(dir);app.FinishCopy();
            app.ReleaseRecovery(false);
            if(RecoveryFile.Pending(dir).Single()!=path)throw new Exception("Recovery discovery");
            File.WriteAllText(path+".tmp","{");
            using(var file=new RecoveryFile(path)){
                var latest=file.Read();
                if(latest.Previous||latest.Document.w!=350||latest.Copy.Undo.Length!=3)throw new Exception("Interrupted save");
                File.WriteAllText(path,"{");
                var older=file.Read();
                if(!older.Previous||older.Document.w!=310||older.Document.list.Count!=1)throw new Exception("Recovery backup");
            }
            app.OfferRecovery(dir,(_,_)=>DialogResult.Cancel);
            if(!File.Exists(path)||app.recovery!=null)throw new Exception("Postpone recovery");
            if(ui){
                app.OfferRecovery(dir,(_,previous)=>previous?DialogResult.Yes:throw new Exception("Backup prompt"));
                if(app.documentName!="Капак"||app.doc.w!=310||!app.Dirty(JsonSerializer.Serialize(app.doc)))
                    throw new Exception("Recovered document");
                app.Undo();if(app.doc.w!=240)throw new Exception("Recovery undo");
                app.Redo();if(app.doc.w!=310)throw new Exception("Recovery redo");
                app.Checkpoint(dir);app.ReleaseRecovery(false);
            }
            app.OfferRecovery(dir,(_,_)=>DialogResult.No);
            if(RecoveryFile.Pending(dir).Any())throw new Exception("Recovery cleanup");
            app.doc=StockPlate();app.savedSketch="";app.history.Clear();
            app.Checkpoint(dir);app.FinishCopy();
            if(app.recovery.Read().Document.part.Steps.Count!=2)throw new Exception("3D recovery");
            app.savedSketch=JsonSerializer.Serialize(app.doc);
            app.Checkpoint(dir);
            if(RecoveryFile.Pending(dir).Any())throw new Exception("Recovery after save");
            app.doc=new Sheet{metal=new MetalSettings(),list=[CircleAt(50,40,8)]};
            app.Checkpoint(dir);app.FinishCopy();
            if(app.recovery.Read().Document.metal.Thickness!=1.5)throw new Exception("Sheet metal recovery");
            app.doc=new Sheet{part=new(){Components=[new("Капак",StockPlate(),Fixed:true)]}};
            app.Checkpoint(dir);app.FinishCopy();
            if(app.recovery.Read().Document.part.Components.Single().Name!="Капак")throw new Exception("Assembly recovery");
        }finally{
            app.ReleaseRecovery();
            foreach(var file in Directory.GetFiles(dir))File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
