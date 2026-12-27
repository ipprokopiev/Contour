using System.Numerics;

partial class Contour {
    static readonly string[] datumKinds=["ThreePoints","Midplane","Tangent","Path","TwoPoints","Holes","Cylinder","Point"];
    static string XYZ(P3 p)=>$"{Num(p.X)} · {Num(p.Y)} · {Num(p.Z)}";
    void ConstructionMenu(ContextMenuStrip menu){
        var group=new ToolStripMenuItem("Конструктивна геометрия");
        foreach(var kind in datumKinds){
            if(kind is "TwoPoints" or "Point")group.DropDownItems.Add(new ToolStripSeparator());
            var spec=new Construction(kind,[]);
            var item=group.DropDownItems.Add(spec.Title,null,(_,_)=>StartDatum(kind));
            item.Enabled=spec.Points||body.Faces.Count>0;
        }
        menu.Items.Add(group);menu.Items.Add(new ToolStripSeparator());
    }
    void StartDatum(string kind,int index=-1){
        var basis=index<0?body:BuildPart(Part.Steps.Take(index));
        if(basis.Extent.Length()<.001f)basis.Extent=new(200,140,100);
        PartStep step;
        if(index>=0)step=Part.Steps[index];
        else{
            List<DatumPick> inputs=[];
            if(kind=="Midplane"&&picked>0)inputs.Add(DatumFace(basis,basis.Planes[picked-1]));
            if(kind=="Path"&&pickedEdges.Count==1)inputs.Add(new(default,Edge:pickedEdges[0]));
            if(kind is "TwoPoints" or "ThreePoints" or "Point"&&chosenVertex is {} pt)inputs.Add(new(new(pt.X,pt.Y,pt.Z)));
            step=new(SketchPlane.Principal(0,1,1),1,1,[],1,false,new()){
                Id=Part.NextId,Form=new FormFeature("Datum",null,0,0,0){Datum=new(kind,inputs.ToArray(),kind=="Path"?50:0)}};
        }
        feature=new(){Index=index,Step=step,DirectBase=basis};
        picked=over=0;choosingPlane=false;ResetFilter();Choose(0);
        status.Text="    "+step.Form.Title+"   ·   Enter за прилагане   ·   Esc за отказ";
    }
    static DatumPick DatumFace(PartBody b,PartBody.Surface face){
        var link=Locate(b.Resolved.Where(s=>b.Origins[face.BodyKey].Contains(s.Id)&&s.Form==null&&s.Import==null&&s.Treatment==null)
            .SelectMany(s=>Supports(s,Profiles(s))),face.Plane);
        return FaceDatum(face,link==null?null:link with{BodyKey=face.BodyKey});
    }
    void SetInputs(FeatureEdit e,DatumPick[] inputs){
        featureTimer.Stop();
        e.Step=e.Step with{Form=e.Step.Form with{Datum=e.Step.Form.Datum with{Inputs=inputs}}};
        hoverEdge=null;hoverVertex=null;over=0;PanelFields();view.Focus();view.Invalidate();
    }
    void DatumClick(FeatureEdit e,Point pixel){
        var spec=e.Step.Form.Datum;var mesh=e.DirectBase;
        if(spec.Inputs.Length>=spec.Required)return;
        DatumPick input=null;
        if(spec.Points){
            var existing=NearestDatumPoint(mesh,pixel);
            if(existing!=null)input=new(existing.Plane.Origin,Source:existing.Id);
            else{
                DrawOrHitRims(pixel,true);
                if(hoverVertex is {} p)input=new(new(p.X,p.Y,p.Z));
            }
        }else if(spec.Kind=="Path"){
            if(DrawOrHitRims(pixel) is {} edge)input=new(default,Edge:edge);
        }else{
            if(spec.Kind=="Holes"&&DrawOrHitRims(pixel) is {} ring&&mesh.CircleRims.TryGetValue(ring,out var circular))
                input=circular;
            if(input==null&&SurfaceHit(mesh,pixel) is {} hit){
                int id=mesh.Faces[hit.Triangle].BendId;
                if(spec.Kind=="Midplane"){
                    if(id>0)input=DatumFace(mesh,mesh.Planes[id-1]);
                }else{
                    var cylinder=mesh.JointFaces.FirstOrDefault(x=>x.Start<=hit.Triangle&&hit.Triangle<x.End).Anchor;
                    if(cylinder?.Radius>0)input=new(cylinder.Point,cylinder.Normal,cylinder.Radius,mesh.Faces[hit.Triangle].BodyKey);
                }
            }
        }
        if(input==null){e.Note.Text="Неподходящ избор. Следвайте указанието горе.";e.Note.ForeColor=warning;return;}
        SetInputs(e,[..spec.Inputs,input]);
    }
    void DatumInspector(FeatureEdit e){
        var spec=e.Step.Form.Datum;
        right.Controls.Add(Title(spec.Title,218,14));
        PartNote(spec.Kind switch{
            "Midplane"=>"Посочете две успоредни плоски лица. Равнината минава по средата.",
            "Path"=>"Изберете ръб или траектория от Sweep. Задайте позиция като процент от дължината.",
            "Cylinder"=>"Щракнете върху цилиндричната стена на отвор или вал.",
            "Tangent"=>"Изберете цилиндрична стена и задайте ъгъл около оста ѝ.",
            "Holes"=>"Изберете два кръгови ръба или цилиндрични стени за центровете.",
            _=>"Изберете връх или конструктивна точка в изгледа, или въведете координати в мм."},86);
        var inputs=spec.Inputs;
        right.Controls.Add(Caption($"Избрани   ·   {inputs.Length} от {spec.Required}",218));
        void Coordinates(int index){
            var point=index<inputs.Length?inputs[index].Point:default;
            var v=Ask("Конструктивна точка",["X (мм)","Y (мм)","Z (мм)"],[point.X,point.Y,point.Z],a=>a.All(q=>Math.Abs(q)<1e7));
            if(v==null)return;
            var next=inputs.ToList();var pick=new DatumPick(new(v[0],v[1],v[2]));
            if(index==next.Count)next.Add(pick);else next[index]=pick;
            SetInputs(e,next.ToArray());
        }
        for(int i=0;i<inputs.Length;i++){
            int index=i;var item=inputs[i];
            string text=item.Source>0?(spec.Kind=="Path"?"Sweep":"Точка")+$" D{item.Source}":item.Edge!=null?"Ръб · тяло "+item.Edge.Body:XYZ(item.Point);
            var row=new Surface{Width=218,Height=38};
            var label=ActionButton($"{i+1}   {text}","",174,()=>Coordinates(index));
            label.Enabled=spec.Points;help.SetToolTip(label,text);
            var remove=ActionButton("×","",38,()=>SetInputs(e,inputs.Where((_,j)=>j!=index).ToArray()));
            remove.Left=176;row.Controls.AddRange([label,remove]);right.Controls.Add(row);
        }
        if(spec.Points&&inputs.Length<spec.Required){
            right.Controls.Add(ActionButton("+ Координати X, Y, Z","",216,()=>Coordinates(inputs.Length)));
            var prior=e.DirectBase.Resolved.Where(s=>!s.Suppressed&&s.Form?.Datum?.Kind=="Point").ToArray();
            if(prior.Length>0)right.Controls.Add(ActionButton("От запазена точка ▾","",216,()=>{
                var menu=new ContextMenuStrip{Font=Ui(14)};
                foreach(var s in prior)menu.Items.Add($"D{s.Id}   {XYZ(s.Plane.Origin)}",null,(_,_)=>SetInputs(e,[..inputs,new(s.Plane.Origin,Source:s.Id)]));
                menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(Cursor.Position);
            }));
        }
        if(spec.Kind=="Path"&&inputs.Length==0)
            foreach(var sweep in e.DirectBase.Resolved.Where(s=>!s.Suppressed&&s.Spec?.Kind=="Sweep"))
                right.Controls.Add(ActionButton($"Траектория D{sweep.Id}","",216,()=>SetInputs(e,[new(default,Source:sweep.Id)])));
        if(spec.Kind is "Path" or "Tangent"){
            string label=spec.Kind=="Path"?"Позиция 0 – 100 (%)":"Ъгъл около оста (°)";
            right.Controls.Add(Caption(label,218));e.Amount=new(){Text=DepthText(spec.Value)};
            right.Controls.Add(new InputFrame(e.Amount,label,214));
            e.Amount.TextChanged+=(_,_)=>{
                e.Apply.Enabled=false;featureTimer.Stop();featureTimer.Start();
            };
        }
        e.Note=Caption("",218,82);right.Controls.Add(e.Note);
        e.Apply=ActionButton("Приложи","\uE73E",216,()=>EndForm(true),true);right.Controls.Add(e.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",216,()=>EndForm(false)));
        e.Update=()=>{
            featureTimer.Stop();e.Preview=null;
            try{
                double value=spec.Value;
                if(e.Amount!=null&&!Parse(e.Amount.Text,out value))throw new InvalidOperationException("Въведете число.");
                e.Step=e.Step with{Form=e.Step.Form with{Datum=spec with{Value=value}}};
                if(inputs.Length!=spec.Required){
                    e.Note.ForeColor=muted;e.Note.Text="Очаква се избор в изгледа.";return;
                }
                var steps=Part.Steps.ToList();
                if(e.Index<0)steps.Add(e.Step);else steps[e.Index]=e.Step;
                e.Preview=BuildPart(steps);
                var frame=e.Preview.Resolved.First(s=>s.Id==e.Step.Id).Plane;
                e.Note.ForeColor=muted;e.Note.Text="X · Y · Z   (мм)\n"+XYZ(frame.Origin);
            }catch(InvalidOperationException ex){e.Note.Text=ex.Message;e.Note.ForeColor=warning;}
            finally{e.Apply.Enabled=e.Preview!=null;view.Invalidate();}
        };
        e.Update();
    }
    void SketchOnConstruction(PartStep s){
        double span=Math.Max(100,body.Extent.Length()*1.1);
        var size=Ask($"Скица върху D{s.Id}",["Ширина (мм)","Височина (мм)"],[span,span],a=>a.All(x=>x>=.01));
        if(size!=null)BeginSketch(OnDatum(s,size[0],size[1]),size[0],size[1]);
    }
    void DatumActions(PartStep step){
        var d=step.Form.Datum;
        if(d.Plane)right.Controls.Add(ActionButton("Нова скица тук","\uE70F",216,()=>SketchOnConstruction(step),true));
        right.Controls.Add(ActionButton(d.Hidden?"Покажи":"Скрий","\uE7B3",216,()=>{
            Push();Part.Steps[activeStep]=step with{Form=step.Form with{Datum=d with{Hidden=!d.Hidden}}};
            PanelFields();view.Invalidate();
        }));
    }
    PointF DatumPixel(RenderMesh mesh,P3 point){
        var (r,d,_,k)=view.Basis(mesh,yaw,elevation,modelZoom);var v=(point.Float()-mesh.Center)*k;
        return new(view.Width*.5f+modelPan.X+Vector3.Dot(r,v),view.Height*.5f+modelPan.Y+Vector3.Dot(d,v));
    }
    PartStep NearestDatumPoint(PartBody mesh,Point pixel)=>mesh.Resolved.Where(s=>!s.Suppressed&&s.Form?.Datum is {Kind:"Point",Hidden:false}
        &&Dist2(pixel,DatumPixel(mesh,s.Plane.Origin))<100).MinBy(s=>Dist2(pixel,DatumPixel(mesh,s.Plane.Origin)));
    void DrawDatums(PartBody mesh,RenderMesh camera){
        if(Parts!=null||SelectingRegions||pull!=null||inspection!=null)return;
        PointF P(P3 p)=>DatumPixel(camera,p);
        void Dot(P3 point,Color ink){
            var c=P(point);
            view.PathGL(9,ink,Enumerable.Range(0,20).Select(i=>new PointF(c.X+5*MathF.Cos(i*MathF.PI/10),c.Y+5*MathF.Sin(i*MathF.PI/10))));
        }
        double size=Math.Max(1,camera.Extent.Length()*.34);
        foreach(var s in mesh.Resolved){
            if(s.Suppressed||s.Form?.Datum is not {} spec)continue;
            bool selected=feature?.Step.Id==s.Id||feature==null&&activeStep>=0&&activeStep<Part.Steps.Count&&Part.Steps[activeStep].Id==s.Id;
            if(spec.Hidden&&feature?.Step.Id!=s.Id)continue;
            var f=s.Plane;var origin=f.Origin;var label=P(origin);
            Color ink=selected?blue:Color.FromArgb(179,94,15);
            if(spec.Plane){
                var corners=new[]{P(f.World(-size,-size)),P(f.World(size,-size)),P(f.World(size,size)),P(f.World(-size,size))};
                view.PathGL(2,ink,corners,selected?3:2);label=corners[2];
                view.Line(ink,P(f.World(-size,0)),P(f.World(size,0)));
                view.Line(ink,P(f.World(0,-size)),P(f.World(0,size)));
            }else if(spec.Axis){
                label=P(origin+f.N*(size*1.7));view.PathGL(1,ink,[P(origin-f.N*(size*1.7)),label],selected?4:2);
            }
            Dot(origin,ink);view.LabelAt("D"+s.Id,label.X+18,label.Y-14,ink,Color.White);
        }
        if(feature?.Step.Form.Datum is {} active){
            foreach(var input in active.Inputs)if(active.Kind!="Path")Dot(input.Point,sideB);
            if(active.Points)DrawOrHitRims(vertices:true);
            if(active.Kind is "Path" or "Holes")DrawOrHitRims();
        }
    }
}
