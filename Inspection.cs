using System.Numerics;

partial class Contour {
    enum InspectKind { Geometry, Points, Centers, Clearance, Properties, Section }
    sealed class Inspection(InspectKind kind){
        public InspectKind Kind=kind;
        public InspectionHit First,Second;
        public SectionState Slice;
        public InspectionValue Result;
    }
    Inspection inspection;
    SoftButton inspectButton;
    RenderMesh InspectMesh=>Part==null?model:body;
    bool NativePart=>inModel&&Part!=null&&Parts==null&&!body.MeshOnly;
    InspectKind DefaultInspection=>NativePart?InspectKind.Geometry:Parts!=null&&Parts.Count(c=>!c.Hidden)>1?InspectKind.Clearance:InspectKind.Points;
    IEnumerable<(InspectKind Kind,string Title)> InspectionModes(){
        if(NativePart)yield return (InspectKind.Geometry,"Ръбове и лица");
        yield return (InspectKind.Points,"Между точки");
        if(NativePart||!inModel)yield return (InspectKind.Centers,"Между центрове");
        if(Parts!=null&&Parts.Count(c=>!c.Hidden)>1)yield return (InspectKind.Clearance,"Минимална хлабина");
        if(inModel)yield return (InspectKind.Properties,"Площ и обем");
        if(inModel)yield return (InspectKind.Section,"Разрез");
    }
    void InspectionMenu(){
        var menu=new ContextMenuStrip{Font=Ui(15)};
        foreach(var (kind,title) in InspectionModes()){
            var item=new ToolStripMenuItem(title){Checked=inspection?.Kind==kind};
            item.Click+=(_,_)=>StartInspection(kind);menu.Items.Add(item);
        }
        if(inspection!=null)menu.Items.Add("Край на проверката",null,(_,_)=>EndInspection());
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(inspectButton,new Point(0,0),ToolStripDropDownDirection.AboveRight);
    }
    void StartInspection(InspectKind kind,Point? initial=null){
        StopExtra();
        if(!inspectButton.Enabled||!CanUseCommands())return;
        if(CornerMode&&corners.Count!=0){status.Text="    Приложете или отменете редакцията на ъглите.";return;}
        view.Focus();SetSnap(null);
        if(inModel&&InspectMesh?.Faces.Count is null or 0){status.Text="    Няма модел за измерване.";return;}
        inspection=new(kind);
        if(kind==InspectKind.Section){
            BeginSection();return;
        }
        if(kind==InspectKind.Properties){
            try{inspection.Result=InspectProperties();}
            catch(Exception ex){inspection=null;status.Text="    "+ex.Message;PanelFields();return;}
        }
        if(kind==InspectKind.Geometry&&initial is {} p&&view.ClientRectangle.Contains(p)&&DrawOrHitRims(p)!=null){
            InspectAt(p);return;
        }
        status.Text="    Проверка   ·   Delete за ново измерване   ·   Esc за край";
        PanelFields();view.Invalidate();
    }
    void EndInspection(){
        if(Slice?.Drag!=null)view.Capture=false;
        inspection=null;SetSnap(null);view.Focus();PanelFields();view.Invalidate();
        status.Text="    Проверката приключи.";
    }
    void InspectionPanel(){
        if(Slice!=null){SectionPanel();return;}
        var s=inspection;
        right.Controls.Add(Title("Проверка",218,16));
        foreach(var (kind,title) in InspectionModes()){
            var b=ActionButton(title,"",216,()=>StartInspection(kind));b.Chosen=s.Kind==kind;
            right.Controls.Add(b);
        }
        right.Controls.Add(Rule(216));
        string hint=s.Kind switch{
            InspectKind.Geometry=>"Изберете ръб или лице. Изберете второ за минимално разстояние и ъгъл между равнини или прави.",
            InspectKind.Centers=>inModel?"Изберете два кръгови ръба или цилиндрични стени. За стена се използва средата на оста.":"Посочете два кръга в скицата.",
            InspectKind.Clearance=>"Посочете два различни детайла. Хлабината е по 3D мрежата.",
            InspectKind.Properties=>Parts!=null?"Сбор за видимите компоненти. Застъпванията се броят поотделно.":"Обща повърхност и обем на модела.",
            _=>inModel?"Изберете две точки върху повърхността на модела.":"Изберете две точки. Прихващат се върхове и центрове."};
        PartNote(hint,100);
        if(s.Result is {} value){
            PartNote(value.Text+(value.Detail==""?"":"\n"+value.Detail),74);
        }
        if(s.Kind!=InspectKind.Properties)right.Controls.Add(ActionButton("Изчисти","",216,()=>StartInspection(s.Kind)));
        right.Controls.Add(ActionButton("Готово","",216,EndInspection,true));
    }
    InspectionValue InspectProperties(){
        double area=0,volume=0;
        bool closed=true;
        if(NativePart){
            BuildPart(Part.Steps,Part.Parameters,inspect:m=>{area=m.SurfaceArea();volume=m.Volume;});
        }else{
            foreach(var group in InspectMesh.Faces.GroupBy(f=>Parts==null?0:f.BendId)){
                double signed=0;var origin=group.First().A;
                bool stl=Parts!=null?ComponentMesh(Parts[group.Key-1].Source) is PartBody{MeshOnly:true}:body?.MeshOnly==true;
                HashSet<(Vector3,Vector3)> boundary=[];
                void Side(Vector3 a,Vector3 b){
                    if(!boundary.Remove((b,a)))boundary.Add((a,b));
                }
                void Triangle(Vector3 a,Vector3 b,Vector3 c){
                    if(stl){Side(a,b);Side(b,c);Side(c,a);}
                    var normal=Vector3.Cross(b-a,c-a);
                    area+=normal.Length()*.5;signed+=Vector3.Dot(a-origin,normal)/6d;
                }
                foreach(var f in group){Triangle(f.A,f.B,f.C);if(f.C!=f.D)Triangle(f.A,f.C,f.D);}
                if(boundary.Count>0)closed=false;
                volume+=Math.Abs(signed);
            }
        }
        string approx=NativePart?"":"≈ ";
        return new($"Площ   {approx}{area:0.###} мм²",default,default,area,
            closed?$"Обем   {approx}{volume/1000:0.###} см³":"Незатворена или неориентирана STL мрежа");
    }
    InspectionHit InspectionPick(Point pt,InspectKind kind){
        if(!inModel){
            int index=ItemAt(pt);
            if(kind==InspectKind.Centers){
                if(index<0||TypeOf(doc.list[index])!=1)throw new InvalidOperationException("Посочете кръг.");
                var circle=doc.list[index];
                return new(new((float)circle["x"],(float)circle["y"],0),Component:index+1);
            }
            var p=World(pt);var snapped=SnapTo(pt);
            return new(new((float)(snapped?.X??p.X),(float)(snapped?.Y??p.Y),0));
        }
        if((kind is InspectKind.Geometry or InspectKind.Centers)&&DrawOrHitRims(pt) is {} edge){
            var pts=body.Rims[edge];
            return new(pts.Length==2?(pts[0]+pts[^1])*.5f:pts[pts.Length/2],Edge:edge);
        }
        var hit=SurfaceHit(InspectMesh,pt)??throw new InvalidOperationException("Посочете повърхност на модела.");
        if(kind==InspectKind.Points){
            var f=InspectMesh.Faces[hit.Triangle];
            var (_,_,_,factor)=view.Basis(InspectMesh,yaw,elevation,modelZoom);
            var nearest=new[]{f.A,f.B,f.C,f.D}.MinBy(v=>Vector3.DistanceSquared(v,hit.At));
            if(Vector3.Distance(nearest,hit.At)*factor<7)hit=hit with{At=nearest};
        }
        return hit;
    }
    void InspectAt(Point pixel){
        if(Slice!=null)return;
        var s=inspection;
        if(s.Kind==InspectKind.Properties)return;
        try{
            var hit=InspectionPick(pixel,s.Kind);
            var first=s.Second==null?s.First:null;
            InspectionValue value=null;
            if(inModel&&s.Kind is InspectKind.Geometry or InspectKind.Centers){
                BuildPart(Part.Steps,Part.Parameters,inspect:m=>value=m.Inspect(first??hit,first==null?null:hit,s.Kind==InspectKind.Centers));
            }else if(first==null){
                string text=s.Kind==InspectKind.Clearance?Parts[hit.Component-1].Name:
                    s.Kind==InspectKind.Centers?$"Ø {doc.list[hit.Component-1]["d"]:0.###} мм   ·   R {doc.list[hit.Component-1]["d"]/2:0.###} мм":"Точка 1";
                value=new(text,hit.At,hit.At,0);
            }else if(s.Kind==InspectKind.Clearance){
                if(hit.Component==first.Component)throw new InvalidOperationException("Изберете различен детайл.");
                CollisionMesh Mesh(int id)=>new(body.Faces.Where(f=>f.BendId==id),false);
                value=Mesh(first.Component).Clearance(Mesh(hit.Component));
                if(value.Value==0)value=value with{A=hit.At,B=hit.At};
            }else{
                var delta=hit.At-first.At;
                value=new($"{(inModel?"≈ ":"")}{delta.Length():0.###} мм",first.At,hit.At,delta.Length(),
                    $"ΔX {delta.X:0.###}   ΔY {delta.Y:0.###}"+(inModel?$"   ΔZ {delta.Z:0.###}":""));
            }
            s.First=first??hit;s.Second=first==null?null:hit;s.Result=value;
            status.Text="    "+value.Text+"   "+value.Detail+"   ·   Esc за край";
        }catch(Exception ex){status.Text="    "+ex.Message;}
        PanelFields();view.Invalidate();
    }
    void DrawInspection(){
        if(Slice!=null){DrawSectionHandle();return;}
        if(inspection?.Result is not {} result)return;
        PointF Project(Vector3 p){
            if(!inModel)return ScreenPt(p.X,p.Y);
            var (r,d,_,factor)=view.Basis(InspectMesh,yaw,elevation,modelZoom);
            var v=(p-InspectMesh.Center)*factor;
            return new(view.Width*.5f+modelPan.X+Vector3.Dot(r,v),view.Height*.5f+modelPan.Y+Vector3.Dot(d,v));
        }
        void Mark(PointF point){
            void Disk(float radius,Color color)=>view.PathGL(9,color,Enumerable.Range(0,24).Select(i=>
                new PointF(point.X+radius*MathF.Cos(i*MathF.PI/12),point.Y+radius*MathF.Sin(i*MathF.PI/12))));
            Disk(6,Color.White);Disk(4,sideB);
        }
        bool total=inspection.Kind==InspectKind.Properties;
        var a=total?new PointF(view.Width/2,52):Project(result.A);var b=total?a:Project(result.B);
        if(!total){
            if(inspection.Second!=null)view.PathGL(1,sideB,[a,b],3);
            Mark(a);Mark(b);
            foreach(var hit in new[]{inspection.First,inspection.Second})
                if(hit?.Edge is {} key)view.PathGL(3,sideB,body.Rims[key].Select(Project),3);
        }
        float x=(a.X+b.X)/2,y=Math.Clamp((a.Y+b.Y)/2,48,Math.Max(48,view.Height-48));
        view.LabelAt(result.Text,x,y-21,sideB,Color.White,view.AxisFont);
        if(result.Detail!="")view.LabelAt(result.Detail,x,y+18,navy,Color.White,view.AxisFont);
    }
}
