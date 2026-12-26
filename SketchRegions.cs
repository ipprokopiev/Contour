using Clipper2Lib;
using System.Numerics;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    sealed record SketchArea(string Key,PathsD Loops){
        public readonly List<PathD> Fill=PartBody.Strips(Loops).ToList();
        public PointD Anchor(){
            var strip=Fill.MaxBy(s=>Math.Abs(Clipper.Area(s)));
            return new(strip.Average(v=>v.x),strip.Average(v=>v.y));
        }
    }
    sealed class RegionView {
        public readonly List<SketchArea> Areas=[];
        public readonly RenderMesh Camera=new();
    }
    RegionView regionView;
    bool SelectingRegions=>regionView!=null&&pull==null;

    // Tessellation is only for picking and shading. The solid uses the original wires.
    static PathD OutlineForPicking(List<Segment> loop){
        PathD points=[];
        foreach(var edge in loop){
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
        if(doc.list.Count==0&&StepCount>0)
            throw new InvalidOperationException("Начертайте затворена фигура върху равнината.");
        var items=doc.list.Select(o=>new Item(o)).ToList();
        int uid=Part.Editing?(int)Part.Steps[StepCount].Items.Select(i=>i.GetValueOrDefault("uid")).DefaultIfEmpty().Max():0;
        uid=Math.Max(uid,(int)items.Select(i=>i.GetValueOrDefault("uid")).DefaultIfEmpty().Max());
        foreach(var o in items)if(!o.ContainsKey("uid"))o["uid"]=++uid;
        var step=new PartStep(Part.Draft,doc.w,doc.h,items,1,false,doc.Fields());
        var result=new RegionView();
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        void Include(Vector3 point){min=Vector3.Min(min,point);max=Vector3.Max(max,point);}
        if(body.Faces.Count>0){Include(body.Center-body.Extent/2);Include(body.Center+body.Extent/2);}
        foreach(var (key,loops) in Partition(Profiles(step))){
            var area=new SketchArea(key,loops);
            if(area.Fill.Count==0)continue;
            result.Areas.Add(area);
            foreach(var point in loops.SelectMany(path=>path))Include(Part.Draft.World(point).Float());
        }
        if(result.Areas.Count==0)throw new InvalidOperationException("Не е намерена затворена област.");
        result.Camera.Center=(min+max)/2;result.Camera.Extent=max-min;
        return result;
    }
    static IEnumerable<(string Key,PathsD Loops)> Partition(List<List<Segment>> paths){
        // Each cell is identified by the set of closed loops containing it.
        var cells=new Dictionary<string,PathsD>();
        foreach(var loop in paths.OrderBy(ProfileKeys.Loop,StringComparer.Ordinal)){
            string key=ProfileKeys.Loop(loop);
            PathsD shape=[OutlineForPicking(loop)];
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
        var selected=Part.SelectedRegions.ToHashSet();
        if(!selected.Add(key))selected.Remove(key);
        SetAreas(selected.ToArray());
    }
    void SetAreas(string[] keys){
        Part.SelectedRegions=keys;
        redo.Clear();
        var scroll=-right.AutoScrollPosition.Y;
        PanelFields();right.AutoScrollPosition=new(0,scroll);
        view.Focus();view.Invalidate();
    }
    void RegionInspector(){
        var regions=regionView.Areas;
        int count=Part.SelectedRegions.Length;
        right.Controls.Add(Title("Избор на контури",220,14));
        PartNote("Щракнете в една или повече области. Повторно щракване отменя избора.",70);
        right.Controls.Add(ActionButton("Редактирай скицата","\uE70F",220,EditContours,false,false));
        right.Controls.Add(Rule(215));
        right.Controls.Add(Caption($"Избрани   ·   {count} от {regions.Count}",218));
        bool all=count==regions.Count;
        right.Controls.Add(ActionButton(all?"Изчисти избора":"Избери всички",all?"\uE711":"\uE73E",215,
            ()=>SetAreas(all?[]:regions.Select(a=>a.Key).ToArray())));
        for(int j=0;j<regions.Count;j++){
            int index=j;var a=regions[j];bool selected=Part.SelectedRegions.Contains(a.Key);
            var row=ActionButton($"Контур {j+1}",selected?"\uE73E":"\uE739",217,()=>ToggleArea(index));
            row.Chosen=selected;row.Name="region"+j;
            row.MouseEnter+=(_,_)=>{over=index+1;view.Invalidate();};
            row.MouseLeave+=(_,_)=>{over=0;view.Invalidate();};
            right.Controls.Add(row);
        }
    }
    PointF RegionPoint(PointD point){
        var camera=regionView.Camera;
        var (r,d,_,factor)=view.Basis(camera,yaw,elevation,modelZoom);
        var delta=(Part.Draft.World(point).Float()-camera.Center)*factor;
        return new(view.Width*.5f+modelPan.X+Vector3.Dot(delta,r),view.Height*.5f+modelPan.Y+Vector3.Dot(delta,d));
    }
    int RegionHit(Point pt){
        for(int i=0;i<regionView.Areas.Count;i++){
            using var path=new System.Drawing.Drawing2D.GraphicsPath();
            foreach(var loop in regionView.Areas[i].Loops)path.AddPolygon(loop.Select(RegionPoint).ToArray());
            if(path.IsVisible(pt))return i+1;
        }
        return 0;
    }
    void DrawRegions(){
        for(int i=0;i<regionView.Areas.Count;i++){
            var a=regionView.Areas[i];
            bool chosen=Part.SelectedRegions.Contains(a.Key),hot=over==i+1;
            var fill=chosen?Color.FromArgb(hot?185:150,0,105,233):Color.FromArgb(hot?165:90,138,209,255);
            view.PathGL(7,fill,a.Fill.SelectMany(strip=>strip).Select(RegionPoint));
            foreach(var loop in a.Loops)view.PathGL(2,hot||chosen?blue:Color.FromArgb(43,94,147),loop.Select(RegionPoint),hot?3:2);
        }
    }
}
