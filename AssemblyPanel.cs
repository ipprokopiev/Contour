using System.Text.Json;

partial class Contour {
    bool DrivesAnother(int id)=>Parts.Any(c=>c.Joint?.Travel?.Drive?.Source==id);
    static Component AfterRemoval(Component c,int id){
        if(c.Parent>id)c=c with{Parent=c.Parent-1};
        if(c.Joint?.Travel is {Drive:{} drive} travel&&drive.Source>id)
            c=c with{Joint=c.Joint with{Travel=travel with{Drive=drive with{Source=drive.Source-1}}}};
        return c;
    }
    void NewAssembly(){
        if(!CanReplaceSketch())return;
        doc=new(){part=new(){Components=[]}};documentName="Нова сглобка";
        revisionPath=null;savedSketch=null;history.Clear();redo.Clear();Open();Fit();
    }
    void SelectComponent(int id,Mount selectedHole=null){
        mount=selectedHole;
        hotAxis=0;
        if(body.Contacts!=null)status.Text="    Щракнете върху детайл за избор   ·   Влачете за въртене";
        body.Contacts=null;
        picked=id;over=0;PanelFields();view.Invalidate();
    }
    void CommitAssembly(List<Component> next,int selection,bool fit=false){
        var mesh=Assemble(new(){Components=next});
        Push();Part.Components=next;body=mesh;SelectComponent(selection);
        if(fit)FitModel();
    }
    void AddComponents(){
        using var dlg=new OpenFileDialog{Multiselect=true,Title="Добавяне към сглобката",
            Filter="3D детайли и ламарина|*.cntr1;*.json;*.step;*.stp;*.stl"};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        try{
            UseWaitCursor=true;
            var next=Parts.ToList();
            double edge=body.Center.X+body.Extent.X*.5;
            foreach(string path in dlg.FileNames){
                Sheet source;
                if(Path.GetExtension(path).ToLowerInvariant() is ".cntr1" or ".json")
                    source=JsonSerializer.Deserialize<Sheet>(File.ReadAllBytes(path));
                else{
                    var data=new ImportedGeometry(path.EndsWith(".stl",StringComparison.OrdinalIgnoreCase),File.ReadAllBytes(path));
                    var step=new PartStep(SketchPlane.Principal(0,1,1),1,1,[],1,false,new()){Id=1,Import=data};
                    source=new(){part=new(){Steps=[step]}};
                }
                var size=Dimensions(ComponentMesh(source),System.Numerics.Matrix4x4.Identity);
                double x=next.Count==0?0:edge+10+size.X*.5;
                next.Add(new(Path.GetFileNameWithoutExtension(path),source,new(x,0,0),Fixed:next.Count==0));
                edge=x+size.X*.5;
            }
            CommitAssembly(next,next.Count,true);
        }catch(Exception e){MessageBox.Show(this,e.Message,"Добавяне на детайл");}
        finally{UseWaitCursor=false;}
    }
    void AssemblyPanel(){
        if(jointMode!=null){JointPanel();return;}
        right.Controls.Add(Title($"Сглобка   ·   {Parts.Count}",218,15));
        void Button(string text,Action run,bool primary=false,bool global=false,bool move=false){
            var button=ActionButton(text,"",216,run,primary,false);
            if(move){button.Name="moveComponent";help.SetToolTip(button,"Премести / завърти   ·   M");}
            if(!global||picked==0)button.Tag=run;
            right.Controls.Add(button);
        }
        Button("Добави детайл…",AddComponents,true,true);
        if(mount!=null&&!body.Mounts.Contains(mount))mount=null;
        if(mount!=null&&mount.Owner==picked){
            var seat=mount;
            Button($"Крепеж за Ø{Num(2*seat.Local.Radius)} мм",()=>HardwareDialog(seat),true);
        }
        Button("Стандартни детайли…",()=>HardwareDialog(null));
        if(Parts.Count>0)Button("Спецификация (BOM)",()=>BomDialog());
        if(Parts.Any(c=>c.Source.metal!=null))Button("Разкрой на листове",()=>NestDialog());
        if(Parts.Count>1)Button("Разглобен изглед",()=>ExplosionDialog());
        if(Parts.Count>1)Button("Провери за сблъсъци",CheckAssembly,global:true);
        if(Parts.Count==0){
            PartNote("Изберете един или няколко 3D детайла или листа от ламарина. Първият детайл се фиксира в началото на координатната система.",148);
            PartNote("Формати   .cntr1, STEP, STL",50);return;
        }
        if(picked>0){
            int index=picked-1;
            var c=Parts[index];
            void Change(Component value){
                if(value.Joint==null&&DrivesAnother(index+1)){status.Text="    Първо откачете задвижваните връзки.";return;}
                var next=Parts.ToList();next[index]=value;CommitAssembly(next,index+1);
            }
            right.Controls.Add(Rule(216));
            var label=Caption($"{picked}   {c.Name}",216);label.AutoEllipsis=true;right.Controls.Add(label);
            var p=c.Center;var r=c.Rotation;
            PartNote($"Център  ·  X {Num(p.X)}   Y {Num(p.Y)}   Z {Num(p.Z)} мм\nЪгли  ·  {Num(r.X)}°   {Num(r.Y)}°   {Num(r.Z)}°",64);
            if(c.Parent>0){
                string[] dirs=["център","+X","+Y","+Z"];
                var axis=dirs[Math.Abs(c.Direction)].Replace("+",c.Direction<0?"−":"+");
                if(c.Joint is {} joint){
                    string kind=joint.Travel?.Name()??(joint.Target.Radius>0?"Съосност":"Лица");
                    if(joint.Travel?.Drive is {} drive)
                        PartNote((drive.Gear()?"Зъбна предавка":"Свързано движение")+$" от №{drive.Source}",46);
                    PartNote($"{kind} към №{c.Parent}\n{Num(c.Gap)} мм   ·   {Num(joint.Twist)}°",51);
                    Button(joint.Travel==null?"Редактирай връзката":"Движение и граници…",()=>BeginJoint(c),joint.Travel!=null);
                }else PartNote($"Към №{c.Parent}   ·   {axis}   ·   {Num(c.Gap)} мм",36);
                Button("Освободи връзката",()=>Change(c with{Parent=0,Direction=0,Gap=0,Joint=null}));
            }else{
                if(!c.Fixed)Button("Премести / завърти…",()=>{
                    var a=Ask("Положение на детайла",["Център X (мм)","Център Y (мм)","Център Z (мм)","Около X (°)","Около Y (°)","Около Z (°)"],
                        [p.X,p.Y,p.Z,r.X,r.Y,r.Z],v=>v.All(x=>Math.Abs(x)<=1e7),"Абсолютни координати на габаритния център. Завъртане по ред X, Y, Z.");
                    if(a!=null)Change(c with{Center=new(a[0],a[1],a[2]),Rotation=new(a[3],a[4],a[5])});
                },move:true);
                if(!c.Fixed&&!c.Hidden){
                    PartNote("Влачете стрелка или дъга. Щракнете за точно преместване или завъртане.",74);
                    var stop=new CheckBox{Text="Спирай при контакт",Font=Ui(14,true),Width=216,Height=28,Checked=stopFreeMotion};
                    stop.CheckedChanged+=(_,_)=>stopFreeMotion=stop.Checked;
                    help.SetToolTip(stop,"За стрелките и дъгите. Проверява и скритите детайли.");
                    right.Controls.Add(stop);
                }
                Button(c.Fixed?"Отключи":"Фиксирай",()=>Change(c with{Fixed=!c.Fixed}));
            }
            if(!c.Fixed&&index>0){
                if(!c.Hidden)Button("Лица и оси…",()=>BeginJoint(null),true);
                SoftButton link=null;
                link=ActionButton(c.Parent>0?"Промени връзката":"Свържи с детайл…","",216,()=>{
                    var menu=new ContextMenuStrip();
                    for(int i=0;i<index;i++){
                        int parent=i+1;
                        var row=new ToolStripMenuItem($"{parent}   {Parts[i].Name}");menu.Items.Add(row);
                        foreach(int dir in new[]{0,1,-1,2,-2,3,-3}){
                            string title=dir==0?"Съвпадащи центрове":(dir>0?"+":"−")+" XYZ"[Math.Abs(dir)]+"   ·   Отстояние…";
                            row.DropDownItems.Add(title,null,(_,_)=>{
                                double[] gap=dir==0?[0]:Ask("Връзка по габарити",["Отстояние (мм)"],[c.Gap],a=>Math.Abs(a[0])<=1e7,
                                    "При 0 габаритите се допират. Центровете се подравняват по другите две оси.");
                                if(gap!=null)Change(c with{Parent=parent,Direction=dir,Gap=gap[0],Joint=null});
                            });
                        }
                    }
                    menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(link,0,link.Height);
                },false,false);
                right.Controls.Add(link);
            }
            Button(c.Hidden?"Покажи":"Скрий",()=>Change(c with{Hidden=!c.Hidden}));
            Button("Дублирай",()=>{
                double w=Dimensions(ComponentMesh(c.Source),Orientation(r)).X;
                var copy=new Component(c.Name+" · копие",c.Source,new(body.Center.X+body.Extent.X*.5+10+w*.5,p.Y,p.Z),r){Specification=c.Specification,Appearance=c.Appearance};
                CommitAssembly([..Parts,copy],Parts.Count+1,true);
            });
            Button("Премахни",()=>{
                if(Parts.Any(q=>q.Parent==index+1)||DrivesAnother(index+1)){
                    MessageBox.Show(this,"Първо освободете връзките към този детайл.","Сглобка");return;
                }
                var next=Parts.Where((_,i)=>i!=index).Select(q=>AfterRemoval(q,index+1)).ToList();
                CommitAssembly(next,0);
            });
        }
        right.Controls.Add(Rule(216));
        if(!BrowserGroup("Детайли",Parts.Count))return;
        if(Parts.Any(c=>c.Hidden))right.Controls.Add(ActionButton("Покажи всички","\uE7B3",216,()=>SetComponentVisibility(0)));
        for(int i=0;i<Parts.Count;i++){
            int id=i+1;var item=Parts[i];
            void Rename()=>RenameItem(item.Name,name=>{
                var next=Parts.ToList();next[id-1]=item with{Name=name};CommitAssembly(next,id);
            });
            var row=BrowserButton($"{id}   {item.Name}",()=>SelectComponent(id),Rename);
            BrowserMenu(row,("Преименувай",Rename),("Изолирай",()=>SetComponentVisibility(id)),(item.Hidden?"Покажи":"Скрий",()=>SetComponentVisibility(id,true)));
            row.Height=50;row.Chosen=picked==id;
            row.Enabled=AcceptComponent(id);
            row.Detail=item.Hidden?"Скрит":item.Fixed?"Фиксиран":item.Parent>0?$"Свързан с №{item.Parent}":"Свободен";
            right.Controls.Add(row);
        }
    }
    void SetComponentVisibility(int id,bool toggle=false){
        var next=Parts.Select((c,i)=>c with{Hidden=toggle?(i+1==id?!c.Hidden:c.Hidden):id!=0&&i+1!=id}).ToList();
        CommitAssembly(next,id);
    }
}
