using Clipper2Lib;
using System.Numerics;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    sealed record SketchArea(string Profile,PathsD Loops,PartStep Source=null){
        public string Key=>Source==null?Profile:Source.Id+"/"+Profile;
        public readonly double Size=Math.Abs(Clipper.Area(Loops));
        public readonly List<PathD> Fill=PartBody.Strips(Loops).ToList();
        public PointD Anchor(){
            var strip=Fill.MaxBy(s=>Math.Abs(Clipper.Area(s)));
            return new(strip.Average(v=>v.x),strip.Average(v=>v.y));
        }
    }
    sealed class RegionView {
        public readonly List<SketchArea> Areas=[];
        public readonly RenderMesh Camera=new();
        public string[] SavedSelection;
        public readonly HashSet<int> Hidden=[];
        public bool Visible(SketchArea a)=>a.Source==null||!Hidden.Contains(a.Source.Id);
    }
    RegionView regionView;
    bool SelectingRegions=>regionView!=null&&pull==null;
    bool Reusing=>regionView?.SavedSelection!=null;
    string[] SelectedKeys=>regionView?.SavedSelection??Part.SelectedRegions;

    // Tessellation is only for picking and shading. The solid uses the original wires.
    static PathD OutlineForPicking(List<Segment> loop){
        PathD points=[];
        foreach(var edge in loop){
            if(edge.Exact!=null){
                var sample=SampleExact(edge.Exact);
                if(edge.Backwards)sample.Reverse();
                if(!ClosedCurve(edge.Exact))sample.RemoveAt(sample.Count-1);
                points.AddRange(sample);continue;
            }
            var a=edge.A;var b=edge.B;points.Add(a);
            if(edge.Arc is not {} mid)continue;
            double x=mid.x-a.x,y=mid.y-a.y,u=b.x-a.x,v=b.y-a.y;
            double det=2*(x*v-y*u);
            if(Math.Abs(det)<1e-16)continue;
            double cx=a.x+((x*x+y*y)*v-(u*u+v*v)*y)/det;
            double cy=a.y+((u*u+v*v)*x-(x*x+y*y)*u)/det;
            double start=Math.Atan2(a.y-cy,a.x-cx);
            double sweep=Math.Atan2(b.y-cy,b.x-cx)-start;
            if(det>0&&sweep<0)sweep+=Math.Tau;
            if(det<0&&sweep>0)sweep-=Math.Tau;
            double r=Math.Sqrt((a.x-cx)*(a.x-cx)+(a.y-cy)*(a.y-cy));
            int count=Math.Max(2,(int)Math.Ceiling(Math.Abs(sweep)*32));
            for(int i=1;i<count;i++){
                double angle=start+sweep*i/count;
                points.Add(new(cx+r*Math.Cos(angle),cy+r*Math.Sin(angle)));
            }
        }
        return points;
    }
    RegionView BuildRegions(){
        if(doc.list.Count==0&&HasProfileSteps)
            throw new InvalidOperationException("Начертайте затворена фигура върху равнината.");
        var items=doc.list.Select(o=>new Item(o)).ToList();
        int uid=Part.Editing?(int)Part.Steps[StepCount].Items.Select(i=>i.GetValueOrDefault("uid")).DefaultIfEmpty().Max():0;
        uid=Math.Max(uid,(int)items.Select(i=>i.GetValueOrDefault("uid")).DefaultIfEmpty().Max());
        foreach(var o in items)if(!o.ContainsKey("uid"))o["uid"]=++uid;
        var step=new PartStep(Part.Draft,doc.w,doc.h,items,1,false,doc.Fields()){Links=doc.Links};
        return BuildRegionView([step],false);
    }
    RegionView BuildRegionView(IEnumerable<PartStep> sketches,bool reuse){
        var result=new RegionView{SavedSelection=reuse?[]:null};
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        void Include(Vector3 point){min=Vector3.Min(min,point);max=Vector3.Max(max,point);}
        if(body.Faces.Count>0){Include(body.Center-body.Extent/2);Include(body.Center+body.Extent/2);}
        foreach(var step in sketches){
            var paths=Profiles(step with{Regions=null});
            bool first=reuse?step==Part.Steps.FirstOrDefault(x=>!x.Suppressed&&x.Form?.Datum==null):!HasProfileSteps;
            if(step.Items.Count>0&&(first||step.Regions?.Any(ProfileKeys.IsFrame)==true))
                paths.AddRange(Profiles(step with{Items=[],Regions=null}));
            foreach(var (key,loops) in Partition(paths)){
                var area=new SketchArea(key,loops,reuse?step:null);
                if(area.Fill.Count==0)continue;
                result.Areas.Add(area);
                foreach(var point in loops.SelectMany(path=>path))Include(step.Plane.World(point).Float());
            }
        }
        if(result.Areas.Count==0)throw new InvalidOperationException("Не е намерена затворена област.");
        result.Camera.Center=(min+max)/2;result.Camera.Extent=max-min;
        return result;
    }
    static IEnumerable<(string Key,PathsD Loops)> Partition(List<List<Segment>> paths){
        // Each cell is identified by the set of closed loops containing it.
        var cells=new Dictionary<string,PathsD>();
        PathsD frame=null;
        foreach(var loop in paths.OrderBy(ProfileKeys.Loop,StringComparer.Ordinal)){
            string key=ProfileKeys.Loop(loop);
            PathsD shape=[OutlineForPicking(loop)];
            if(key=="frame"){frame=shape;continue;}
            var remaining=shape;
            foreach(var (id,area) in cells.ToArray()){
                var overlap=Clipper.Intersect(area,shape,FillRule.EvenOdd,6);
                if(overlap.Count==0)continue;
                cells[id+"|"+key]=overlap;
                var rest=Clipper.Difference(area,shape,FillRule.EvenOdd,6);
                if(rest.Count==0)cells.Remove(id);else cells[id]=rest;
                remaining=Clipper.Difference(remaining,area,FillRule.EvenOdd,6);
            }
            if(remaining.Count>0)cells[key]=remaining;
        }
        // Subtract the union of all occupied cells without changing their IDs.
        if(frame!=null){
            foreach(var area in cells.Values)frame=Clipper.Difference(frame,area,FillRule.EvenOdd,6);
            if(frame.Count>0)cells["frame"]=frame;
        }
        foreach(var (key,loops) in cells){
            if(loops.Count==1){yield return (key,loops);continue;}
            // A crossing profile can split the same membership set into separate islands.
            var islands=loops.Where(p=>Clipper.IsPositive(p)).OrderBy(p=>p.Min(v=>v.x))
                .ThenBy(p=>p.Min(v=>v.y)).Select(p=>new PathsD{p}).ToArray();
            if(islands.Length<2){yield return (key,loops);continue;}
            foreach(var hole in loops.Where(p=>!Clipper.IsPositive(p))){
                var parent=islands.Where(a=>Clipper.PointInPolygon(hole[0],a[0],6)!=PointInPolygonResult.IsOutside)
                    .MinBy(a=>Clipper.Area(a[0]));
                parent?.Add(hole);
            }
            for(int i=0;i<islands.Length;i++)yield return (key+"#"+i,islands[i]);
        }
    }
    public static PointD IslandPoint(List<List<Segment>> paths,string key){
        var cell=Partition(paths).FirstOrDefault(c=>c.Key==key);
        if(cell.Loops==null)throw new InvalidOperationException("Разделената област е променена. Изберете я отново.");
        return new SketchArea(key,cell.Loops).Anchor();
    }
    void ShowRegions(RegionView regions,string[] selected){
        regionView=regions;
        Part.SelectedRegions=regions.Areas.Select(a=>a.Key).Where(k=>selected.Contains(k)).ToArray();
        inModel=true;over=picked=0;position.Text="";
    }
    void CompleteSketch(){
        view.Focus();
        if(CornerMode&&corners.Count>0){if(previewSize==null)return;ApplyCorners();}
        try{
            var regions=BuildRegions();
            var previous=Part.Editing?Part.Steps[StepCount].Regions:null;
            Push();ShowRegions(regions,previous??[]);
            Choose(0);FitModel();
            var n=Part.Draft.N;
            if(Math.Abs(n.Z)<.9)yaw=Math.Atan2(n.X,n.Y)+.45;
            if(n.Z<-.1)elevation=-.62;
        }catch(InvalidOperationException ex){
            MessageBox.Show(this,ex.Message,"Завърши скицата",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
    }
    void EditContours(){
        Push();Part.SelectedRegions=null;regionView=null;inModel=false;over=0;
        Choose(0);Fit();
    }
    void ToggleArea(int i){
        var key=regionView.Areas[i].Key;
        var selected=SelectedKeys.ToHashSet();
        if(!selected.Add(key))selected.Remove(key);
        SetAreas(selected.ToArray());
    }
    void SetAreas(string[] keys){
        if(Reusing)regionView.SavedSelection=keys;
        else{Part.SelectedRegions=keys;redo.Clear();}
        over=0;
        var scroll=-right.AutoScrollPosition.Y;
        PanelFields();right.AutoScrollPosition=new(0,scroll);
        view.Focus();view.Invalidate();
    }
    void SelectVisibleAreas()=>SetAreas(regionView.Areas.Where(regionView.Visible).Select(a=>a.Key).ToArray());
    void RegionInspector(){
        var regions=regionView.Areas;
        int count=SelectedKeys.Length;
        right.Controls.Add(Title(Reusing?"Скици на детайла":"Избор на контури",220,14));
        if(Reusing){
            PartNote("Натиснете молива за редакция или изберете контури от една или няколко скици за нова операция.",94);
            right.Controls.Add(ActionButton("Към детайла","\uE72B",218,HideSketches,false,false));
        }else{
            if(Part.Editing)right.Controls.Add(ApplySketchButton());
            else right.Controls.Add(ActionButton("Запази само скицата","",218,SaveSection,false,false));
            PartNote("Щракнете за избор на една или повече области. Влачете избрана област за дълбочина.",88);
            right.Controls.Add(ActionButton("Редактирай скицата","\uE70F",220,EditContours,false,false));
        }
        right.Controls.Add(Rule(215));
        int visible=regions.Count(regionView.Visible);
        right.Controls.Add(Caption($"Избрани   ·   {count} от {visible}",218));
        var actions=new Surface{Width=218,Height=36};
        var all=ActionButton("Всички","\uE73E",104,SelectVisibleAreas);
        var none=ActionButton("Изчисти","\uE711",106,()=>SetAreas([]));
        all.Enabled=count<visible;none.Enabled=count>0;
        none.Left=110;all.Height=none.Height=36;
        actions.Controls.AddRange([all,none]);right.Controls.Add(actions);
        int number=0;
        for(int j=0;j<regions.Count;j++){
            int index=j;var a=regions[j];bool selected=SelectedKeys.Contains(a.Key);
            if(a.Source!=null&&(j==0||a.Source!=regions[j-1].Source)){
                SketchHeading(a.Source);
                number=0;
            }
            if(!regionView.Visible(a))continue;
            string label=ProfileKeys.IsFrame(a.Profile)?
                ((a.Source?.Items??doc.list).Count==0?"Цяла рамка":"Рамка без контурите"):$"Контур {++number}";
            if(a.Profile.StartsWith("frame#"))label+=" "+(int.Parse(a.Profile[6..])+1);
            var row=ActionButton(label,selected?"\uE73E":"\uE739",217,()=>ToggleArea(index));
            row.Chosen=selected;row.Name="region"+j;
            row.MouseEnter+=(_,_)=>{over=index+1;view.Invalidate();};
            row.MouseLeave+=(_,_)=>{over=0;view.Invalidate();};
            right.Controls.Add(row);
        }
    }
    PointF RegionPoint(PointD point,PartStep source=null){
        var camera=regionView.Camera;
        var (r,d,_,factor)=view.Basis(camera,yaw,elevation,modelZoom);
        var delta=((source?.Plane??Part.Draft).World(point).Float()-camera.Center)*factor;
        return new(view.Width*.5f+modelPan.X+Vector3.Dot(delta,r),view.Height*.5f+modelPan.Y+Vector3.Dot(delta,d));
    }
    int RegionHit(Point pt){
        int hit=0;
        double smallest=double.PositiveInfinity;
        for(int i=0;i<regionView.Areas.Count;i++){
            var area=regionView.Areas[i];
            if(!regionView.Visible(area)||area.Size>smallest)continue;
            using var path=new System.Drawing.Drawing2D.GraphicsPath();
            foreach(var loop in area.Loops)path.AddPolygon(loop.Select(p=>RegionPoint(p,area.Source)).ToArray());
            if(path.IsVisible(pt)){hit=i+1;smallest=area.Size;}
        }
        return hit;
    }
    void DrawRegions(){
        for(int i=0;i<regionView.Areas.Count;i++){
            var a=regionView.Areas[i];
            if(!regionView.Visible(a))continue;
            bool chosen=SelectedKeys.Contains(a.Key),hot=over==i+1;
            var fill=chosen?Color.FromArgb(hot?185:150,0,105,233):Color.FromArgb(hot?148:Reusing?28:90,138,209,255);
            PointF Project(PointD p)=>RegionPoint(p,a.Source);
            view.PathGL(7,fill,a.Fill.SelectMany(strip=>strip).Select(Project));
            foreach(var loop in a.Loops)view.PathGL(2,hot||chosen?blue:Reusing?sideB:Color.FromArgb(43,94,147),loop.Select(Project),hot?3:2);
        }
    }
}
