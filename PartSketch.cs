using System.Text.Json;
using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    PartState Part=>doc.part;
    PartBody body;
    PathsD reference=[];
    int picked,over;
    int StepCount=>Part.Steps.Count-(Part.Editing?1:0);
    static readonly string[] planeNames=["XY  ·  Отгоре","XZ  ·  Отпред","YZ  ·  Отстрани"];

    PathsD Profile(PartStep s){
        var saved=(ox,oy,scale);
        PathsD loops=[];
        try{
            ox=oy=0;scale=12;
            PathD PathOf(Item o)=>new(Geometry(o).Select(p=>new PointD(p.X/scale,p.Y/scale)));
            foreach(var o in s.Items)if(TypeOf(o) is 1 or 3 or 4 or 5)loops.Add(PathOf(o));
            if(s.Items.Count==0)loops.Add(PathOf(s.Frame));
        }finally{(ox,oy,scale)=saved;}
        var lines=s.Items.Where(o=>TypeOf(o)==6).ToList();
        bool Near(PointD a,PointD b)=>Math.Abs(a.x-b.x)<.001&&Math.Abs(a.y-b.y)<.001;
        PointD End(Item line,bool last)=>new(line[last?"x2":"x"],line[last?"y2":"y"]);
        while(lines.Count>0){
            var first=lines[0];lines.RemoveAt(0);
            PathD loop=[End(first,false),End(first,true)];
            while(!Near(loop[^1],loop[0])){
                var next=lines.FirstOrDefault(l=>Near(loop[^1],End(l,false))||Near(loop[^1],End(l,true)));
                if(next==null)throw new InvalidOperationException("Свържете краищата на правите линии в затворен контур.");
                loop.Add(End(next,Near(loop[^1],End(next,false))));lines.Remove(next);
            }
            loop.RemoveAt(loop.Count-1);
            if(loop.Count<3)throw new InvalidOperationException("Контурът изисква поне три върха.");
            loops.Add(loop);
        }
        return Clipper.Union(loops,new PathsD(),FillRule.EvenOdd,5);
    }
    PartBody BuildPart(IEnumerable<PartStep> steps){
        var result=new PartBody();
        foreach(var step in steps){
            if(step.Width<=0||step.Height<=0||step.Items.Any(o=>!Valid(o)||TypeOf(o)==2)||
               Math.Abs(step.Plane.U.Length()-1)>.000001||Math.Abs(step.Plane.V.Length()-1)>.000001||
               Math.Abs(step.Plane.U.Dot(step.Plane.V))>.000001)throw new InvalidDataException();
            result.Apply(step,Profile(step));
        }
        if(result.Planes.Count>0)result.Finish();
        return result;
    }
    void RestorePart(){
        picked=over=0;reference=[];body=null;
        if(Part==null)return;
        inModel=Part.Draft==null;
        body=BuildPart(Part.Steps.Take(StepCount));
        if(!inModel){
            reference=body.Section(Part.Draft,-1);
            if(reference.Count==0)reference=body.Section(Part.Draft,1);
        }
    }
    void NewPart(){
        if(!CanReplaceSketch())return;
        doc=new(){part=new(),w=200,h=140};documentName="Нов 3D детайл";
        savedSketch=null;history.Clear();Open();Fit();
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
            StepCount==0?"Начертайте профил или изтеглете цялата рамка без скицирани елементи.":"Равнината минава през началото на осите в центъра на рамката.");
        if(size!=null)BeginSketch(SketchPlane.Principal(index,size[0],size[1]),size[0],size[1]);
    }
    void BeginSketch(SketchPlane plane,double w,double h,PartStep edit=null){
        Push();
        Part.Draft=plane;Part.Editing=edit!=null;
        doc.w=w;doc.h=h;doc.list=edit?.Items.Select(o=>new Item(o)).ToList()??[];
        doc.extra.Clear();doc.locked=false;
        if(edit!=null)foreach(var (k,v) in edit.Frame)if(k!="w"&&k!="h")doc.extra[k]=JsonSerializer.SerializeToElement(v);
        RestorePart();Choose(0);Fit();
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
        BeginSketch(plane,w,h);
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
        if(args!=null)BeginSketch(Tilt(plane,w,h,args[0],args[1],args[2]),w,h);
    }
    void FinishSketch(PartBody next){
        Part.Draft=null;Part.Editing=false;
        doc.list=[];doc.extra.Clear();doc.locked=false;
        body=next;reference=[];picked=over=0;inModel=true;
        rx=ry=Rectangle.Empty;preview=null;position.Text="";
        Choose(0);modelZoom=1;modelPan=PointF.Empty;zoomValue.Text="100 %";view.Invalidate();
    }
    void CancelSketch(){
        if(doc.list.Count>0&&MessageBox.Show(this,"Да затворя ли скицата без прилагане?","Contour",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Push();FinishSketch(BuildPart(Part.Steps));
    }
    void Extrude(bool cut){
        view.Focus();
        if(CornerMode&&corners.Count>0){if(previewSize==null)return;ApplyCorners();}
        var previous=Part.Editing?Part.Steps[^1]:null;
        double initial=previous!=null&&previous.Cut==cut?(cut?-previous.Depth:previous.Depth):cut?10:20;
        var depth=Ask(cut?"Изрязване":"Изтегляне",["Дълбочина (мм)"],[initial],v=>Math.Abs(v[0])>=.001,
            (cut?"Положителна стойност реже навътре.":"Положителна стойност добавя навън.")+" За обратна посока въведете отрицателна стойност.");
        if(depth==null)return;
        try{CommitProfile(cut,cut?-depth[0]:depth[0]);}
        catch(InvalidOperationException ex){MessageBox.Show(this,ex.Message,"Contour",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    }
    void CommitProfile(bool cut,double depth){
        if(doc.list.Count==0&&StepCount>0)
            throw new InvalidOperationException("Начертайте затворена фигура върху равнината.");
        var step=new PartStep(Part.Draft,doc.w,doc.h,doc.list,depth,cut,doc.Fields());
        var next=BuildPart(Part.Steps.Take(StepCount).Append(step));
        Push();
        if(Part.Editing)Part.Steps.RemoveAt(Part.Steps.Count-1);
        Part.Steps.Add(step);
        FinishSketch(next);
    }
    void DrawReference(){
        if(Part?.Draft==null)return;
        var center=ScreenPt(doc.w/2,doc.h/2);
        var guide=Color.FromArgb(202,217,233);
        view.Line(guide,new((float)ox,center.Y),ScreenPt(doc.w,doc.h/2));
        view.Line(guide,new(center.X,(float)oy),ScreenPt(doc.w/2,doc.h));
        foreach(var strip in PartBody.Strips(reference))view.PathGL(9,Color.FromArgb(226,237,250),ToScreen(strip));
        foreach(var loop in reference)view.PathGL(2,Color.FromArgb(75,117,166),ToScreen(loop));
    }
}
