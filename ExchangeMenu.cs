partial class Contour {
    SoftButton exchangeButton;
    const string ExchangeFilter="STEP, STL, DXF|*.step;*.stp;*.stl;*.dxf|STEP|*.step;*.stp|STL|*.stl|DXF|*.dxf";
    void ExchangeMenu(){
        var menu=new ContextMenuStrip{Font=Ui(15)};
        menu.Items.Add("Импорт на STEP, STL или DXF…",null,(_,_)=>{
            using var dialog=new OpenFileDialog{Filter=ExchangeFilter};
            if(dialog.ShowDialog(this)==DialogResult.OK)OpenSketch(dialog.FileName);
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("История на ревизиите…    Ctrl+Shift+H",null,(_,_)=>RevisionDialog());
        if(CanCam)menu.Items.Add("CAM · Подготовка за CNC…",null,(_,_)=>CamDialog());
        if(CanFem)menu.Items.Add("Якостен анализ (FEM)…",null,(_,_)=>FemDialog());
        if(CanStudio)menu.Items.Add("Визуализация и външен вид…",null,(_,_)=>StudioDialog());
        if(doc.metal!=null||Parts!=null)menu.Items.Add("Разкрой на листове…",null,(_,_)=>NestDialog());
        void Add(string caption,string ext,Action<Stream> write){
            menu.Items.Add(caption,null,(_,_)=>ExportFile(ext,write));
        }
        if(!inModel||doc.metal!=null){
            if(doc.metal!=null)Add("DXF  ·  Разгъвка 1:1","dxf",s=>WriteDxf(s,true,PrepareJob()));
            else{
                Add("DXF  ·  Контури 1:1","dxf",s=>WriteDxf(s,false));
                Add("DXF  ·  Контури с рамка","dxf",s=>WriteDxf(s,true));
            }
        }
        if(doc.metal!=null){
            menu.Items.Add("Производствена разгъвка…",null,(_,_)=>ProductionView());
            Add("STL  ·  Сгъната ламарина","stl",s=>PartBody.WriteStl(BuildMetal(),s));
            Add("STEP  ·  Фасетъчна ламарина","step",s=>PartBody.WriteFacetedStep(BuildMetal(),s));
        }
        if(Part!=null&&Part.Draft==null&&body?.Faces.Count>0){
            if(!body.MeshOnly)Add("STEP  ·  Всички тела","step",s=>BuildPart(Part.Steps,Part.Parameters,stepOutput:s));
            else Add("STEP  ·  Затворена фасетъчна мрежа","step",s=>PartBody.WriteFacetedStep(body,s));
            Add("STL  ·  Мрежа в мм","stl",s=>PartBody.WriteStl(body,s));
        }
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(exchangeButton,0,exchangeButton.Height);
    }
    void ExportFile(string ext,Action<Stream> write,Form owner=null,string suffix=""){
        if(owner==null)view.Focus();
        using var dialog=new SaveFileDialog{Filter=$"{ext.ToUpperInvariant()}|*.{ext}",DefaultExt=ext,
            FileName=documentName+suffix+"."+ext,OverwritePrompt=true};
        if(dialog.ShowDialog(owner??this)!=DialogResult.OK)return;
        var path=dialog.FileName;
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            if(!Path.GetExtension(path).Equals("."+ext,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Използвайте разширение ."+ext);
            UseWaitCursor=true;
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite)){
                write(output);
                if(output.Length==0)throw new IOException("Празен файл.");
            }
            File.Move(temp,path,true);status.Text="    Експортирано в "+path;
        }catch(Exception ex){MessageBox.Show(owner??this,ex.Message,"Експорт",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;try{File.Delete(temp);}catch(IOException){}}
    }
    void ImportFile(string path,string extension){
        try{
            if(!CanReplaceSketch())return;
            Sheet next;
            string notice="";
            UseWaitCursor=true;
            if(extension==".dxf"){
                using var input=File.OpenRead(path);
                next=ReadDxf(input,out notice);
                if(next.list.Any(o=>!Valid(o)))throw new InvalidDataException("Проверете размерите в DXF.");
            }else{
                bool mesh=extension==".stl";
                var data=new ImportedGeometry(mesh,File.ReadAllBytes(path));
                var step=new PartStep(SketchPlane.Principal(0,1,1),1,1,[],1,false,new()){Id=1,Import=data};
                var imported=BuildPart([step]);
                next=new(){w=Math.Max(1,imported.Extent.X),h=Math.Max(1,imported.Extent.Y),
                    part=new(){Steps=[step],NextId=Math.Max(2,imported.Bodies.Count+1)}};
            }
            if(notice!=""&&MessageBox.Show(this,notice+"\nДа отворя ли скицата?","Импорт на DXF",
                MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return;
            doc=next;history.Clear();redo.Clear();revisionPath=null;savedSketch="";
            documentName=Path.GetFileNameWithoutExtension(path);
            Open();Fit();RememberFile(path);
            status.Text="    Импортирано от "+extension.ToUpperInvariant()+"   ·   Ctrl+S за запис в .cntr1";
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Импорт",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;}
    }
}
