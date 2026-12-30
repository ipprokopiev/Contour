using System.Text.Json;
using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    PartState Part=>doc.part;
    PartBody body;
    PathsD reference=[];
    int picked,over;
    bool HasProfileSteps=>Part.Steps.Take(StepCount).Any(x=>!x.Suppressed&&x.Form?.Datum==null);
    int StepCount=>!Part.Editing?Part.Steps.Count:Part.EditIndex>=0?Part.EditIndex:Part.Steps.Count-1;
    int activeStep=-1;
    bool reviewing;
    static readonly string[] planeNames=["XY  ·  Отгоре","XZ  ·  Отпред","YZ  ·  Отстрани"];

    void RestorePart(){
        ResetFilter();
        ResetBrowser();
        jointMode=null;
        choosingPlane=false;requestedCut=null;cubeHover=0;regionView=null;
        picked=over=0;reference=[];body=null;activeStep=-1;reviewing=false;
        if(Part==null)return;
        if(Parts!=null){inModel=true;body=Assemble(Part);return;}
        inModel=Part.Draft==null;
        body=BuildPart(Part.Steps.Take(StepCount));
        if(inModel)Adopt(body);
        if(!inModel){
            reference=body.Section(Part.Draft,-1);
            if(reference.Count==0)reference=body.Section(Part.Draft,1);
            if(Part.SelectedRegions!=null){
                try{ShowRegions(BuildRegions(),Part.SelectedRegions);}
                catch(InvalidOperationException){Part.SelectedRegions=null;}
            }
        }
    }
    void NewPart(){
        if(!CanReplaceSketch())return;
        doc=new(){part=new(),w=200,h=140};documentName="Нов 3D детайл";
        revisionPath=null;savedSketch=null;history.Clear();redo.Clear();Open();Fit();
    }
    void ConvertToPart(){
        if(doc.list.Any(o=>TypeOf(o)==2)){
            MessageBox.Show(this,"Премахнете сгъвките или използвайте режим „Ламарина“.","Contour");return;
        }
        Push();doc.part=new(){Draft=SketchPlane.Principal(0,doc.w,doc.h)};
        RestorePart();Choose(0);Fit();
    }
    void PrincipalSketch(int index){
        var size=Ask("Работна равнина "+planeNames[index][..2],["Ширина (мм)","Височина (мм)"],
            [Math.Max(200,body.Extent.Length()*1.5),Math.Max(140,body.Extent.Length()*1.2)],v=>v.All(x=>x>=.01),
            !HasProfileSteps?"Начертайте профил или изтеглете цялата рамка без скицирани елементи.":"Равнината минава през началото на осите в центъра на рамката.");
        if(size!=null)BeginSketch(SketchPlane.Principal(index,size[0],size[1]),size[0],size[1]);
    }
    void EditSourceSketch(int id){
        var source=Part.Steps.FirstOrDefault(s=>s.Id==id);
        if(source==null||source.Suppressed||source.Import!=null||source.Treatment!=null||source.Form!=null)return;
        BeginSketch(source.Plane,source.Width,source.Height,source);
    }
    void ApplySketchChanges(){
        view.Focus();
        if(CornerMode&&corners.Count>0){if(previewSize==null)return;ApplyCorners();}
        var original=Part.Steps[StepCount];
        try{
            var rebuilt=PreviewProfile(original.Cut,original.Depth,original.Through,original.Operation,original.TargetBodies,true);
            Push();FinishSketch(rebuilt);
            status.Text=$"    Скица D{original.Id} е обновена заедно със зависимите операции.";
        }catch(InvalidOperationException ex){
            MessageBox.Show(this,ex.Message+"\nМоделът е запазен. Проверете контурите и зависимите операции.",
                "Редакция на скица",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    SoftButton ApplySketchButton(){
        var button=ActionButton("Приложи промените","\uE73E",218,ApplySketchChanges,true);
        button.Name="applySketch";button.Enabled=!SelectingRegions||SelectedKeys.Length>0;
        help.SetToolTip(button,"Запази дълбочината и преизчисли всички операции, които използват скицата.");
        return button;
    }
    void BeginSketch(SketchPlane plane,double w,double h,PartStep edit=null,bool copy=false){
        var intent=requestedCut;
        Push();
        Part.Draft=plane;Part.Editing=edit!=null&&!copy;Part.EditIndex=Part.Editing?Part.Steps.IndexOf(edit):-1;
        doc.w=w;doc.h=h;doc.list=edit?.Items.Select(o=>new Item(o)).ToList()??[];
        doc.Links=edit?.Links?.ToList()??[];
        doc.extra.Clear();doc.locked=false;
        if(edit!=null)foreach(var (k,v) in edit.Frame)if(k!="w"&&k!="h")doc.extra[k]=JsonSerializer.SerializeToElement(v);
        RestorePart();requestedCut=copy?null:edit?.Inward??intent;Choose(0);Fit();
    }
    static SketchPlane FaceFrame(PartBody.Surface face,out double w,out double h){
        var n=face.Plane.N;
        var z=new P3(0,0,1);
        var u=Math.Abs(n.Z)>1-1e-12?new P3(Math.Sign(n.Z),0,0):n.Cross(z).Unit();
        var v=n.Cross(u).Unit();
        var result=new SketchPlane("Лице",face.Plane.Origin,u,v);
        var points=face.Loops.SelectMany(p=>p).Select(p=>result.Local(face.Plane.World(p))).ToArray();
        double x=points.Min(p=>p.x),y=points.Min(p=>p.y);
        w=points.Max(p=>p.x)-x;h=points.Max(p=>p.y)-y;
        return result with{Origin=result.World(x,y)};
    }
    void OnFace(){
        if(picked<=0||picked>body.Planes.Count)return;
        var plane=FaceFrame(body.Planes[picked-1],out double w,out double h);
        if(w<.001||h<.001)return;
        BeginSketch(plane with{Link=SelectedLink(plane)},w,h);
    }
    static SketchPlane Tilt(SketchPlane plane,double w,double h,double offset,double x,double y){
        var pivot=plane.World(w/2,h/2)+plane.N*offset;
        double a=x*Math.PI/180,b=y*Math.PI/180;
        var v=plane.V*Math.Cos(a)+plane.N*Math.Sin(a);
        var u=plane.U*Math.Cos(b)-plane.U.Cross(v)*Math.Sin(b);
        return new("Помощна равнина",pivot-u*(w/2)-v*(h/2),u,v);
    }
    void CustomPlane(){
        var plane=FaceFrame(body.Planes[picked-1],out double w,out double h);
        var args=Ask("Равнина спрямо лице",["Отместване (мм)","Завъртане X (°)","Завъртане Y (°)"],[0,0,0],
            a=>Math.Abs(a[1])<=180&&Math.Abs(a[2])<=180,
            "Положителният отстъп е навън. Равнината се завърта около центъра си първо по X, после по локалната Y.");
        if(args!=null){
            var link=SelectedLink(plane);
            if(link!=null)link=link with{Offset=args[0],AngleX=args[1],AngleY=args[2]};
            BeginSketch(Tilt(plane,w,h,args[0],args[1],args[2]) with{Link=link},w,h);
        }
    }
    void Adopt(PartBody next){
        Part.Steps=next.Resolved;
        Part.NextId=Math.Max(Part.NextId,Part.Steps.Select(s=>s.Id).DefaultIfEmpty().Max()+1);
    }
    void FinishSketch(PartBody next){
        requestedCut=null;regionView=null;Part.SelectedRegions=null;
        Adopt(next);
        Part.Draft=null;Part.Editing=false;Part.EditIndex=-1;activeStep=-1;reviewing=false;
        doc.list=[];doc.Links=[];doc.extra.Clear();doc.locked=false;
        body=next;reference=[];picked=over=0;inModel=true;
        rx=ry=Rectangle.Empty;preview=null;position.Text="";
        Choose(0);modelZoom=1;modelPan=PointF.Empty;zoomValue.Text="100 %";view.Invalidate();
    }
    void CancelSketch(){
        if(doc.list.Count>0&&MessageBox.Show(this,"Да затворя ли скицата без прилагане?","Contour",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Push();FinishSketch(BuildPart(Part.Steps));
    }
    void CommitProfile(bool cut,double depth){
        var next=PreviewProfile(cut,depth);
        Push();FinishSketch(next);
    }
    PartBody PreviewProfile(bool cut,double depth,bool through=false,BodyMode mode=BodyMode.Auto,string[] targets=null,bool sketchOnly=false){
        if(Reusing)return PreviewSaved(cut,depth,through,mode,targets);
        if(doc.list.Count==0&&HasProfileSteps)
            throw new InvalidOperationException("Начертайте затворена фигура върху равнината.");
        var all=Part.Steps.ToList();
        var step=new PartStep(Part.Draft,doc.w,doc.h,doc.list,depth,cut,doc.Fields()){
            Id=Part.NextId,Spec=pull?.Spec,Through=through,Regions=Part.SelectedRegions,Operation=mode,TargetBodies=targets,Links=doc.Links.ToList()};
        if(Part.Editing){
            var old=all[StepCount];
            var expressions=new Dictionary<string,string>(old.Expressions);
            if(!sketchOnly&&(through||step.Inward!=old.Inward))expressions.Remove("depth");
            // Explicit sketch edits replace only the expressions they touch.
            void Changed(string key,double a,double b){if(Math.Abs(a-b)>1e-8)expressions.Remove(key);}
            Changed("depth",old.Depth,depth);Changed("w",old.Width,doc.w);Changed("h",old.Height,doc.h);
            foreach(var item in old.Items){
                if(!item.ContainsKey("uid"))continue;
                var now=doc.list.FirstOrDefault(o=>o.GetValueOrDefault("uid")==item["uid"]);
                foreach(var (key,value) in item){
                    if(now==null||!now.ContainsKey(key))expressions.Remove(ItemKey(item,key));
                    else Changed(ItemKey(item,key),value,now[key]);
                }
            }
            foreach(var key in old.Frame.Keys.Where(IsCornerKey))Changed(key,old.Frame[key],step.Frame.GetValueOrDefault(key));
            int uid=(int)old.Items.Select(o=>o.GetValueOrDefault("uid")).DefaultIfEmpty().Max();
            var items=doc.list.Select(o=>new Item(o)).ToList();
            foreach(var o in items)if(!o.ContainsKey("uid"))o["uid"]=++uid;
            all[StepCount]=sketchOnly
                ?old with{Width=doc.w,Height=doc.h,Items=items,Frame=step.Frame,Links=step.Links,
                    Regions=Part.SelectedRegions??old.Regions,Expressions=expressions}
                :step with{Id=old.Id,Name=old.Name,Items=items,Expressions=expressions};
        }else all.Add(step);
        return BuildPart(all);
    }
    IEnumerable<PointD> SketchDatumPoints(){
        if(Part?.Draft==null||body==null)yield break;
        foreach(var s in body.Resolved.Where(s=>!s.Suppressed&&s.Form?.Datum is {Kind:"Point",Hidden:false}))
            if(Math.Abs(Part.Draft.Distance(s.Plane.Origin))<.00001)yield return Part.Draft.Local(s.Plane.Origin);
    }
    void DrawReference(){
        if(Part?.Draft==null)return;
        var center=ScreenPt(doc.w/2,doc.h/2);
        var guide=Color.FromArgb(202,217,233);
        view.Line(guide,new((float)ox,center.Y),ScreenPt(doc.w,doc.h/2));
        view.Line(guide,new(center.X,(float)oy),ScreenPt(doc.w/2,doc.h));
        foreach(var strip in PartBody.Strips(reference))view.PathGL(9,Color.FromArgb(226,237,250),ToScreen(strip));
        foreach(var loop in reference)view.PathGL(2,Color.FromArgb(75,117,166),ToScreen(loop));
        foreach(var p in SketchDatumPoints()){
            var v=ScreenPt(p.x,p.y);
            view.Line(sideB,new(v.X-6,v.Y),new(v.X+6,v.Y));view.Line(sideB,new(v.X,v.Y-6),new(v.X,v.Y+6));
        }
    }
}
