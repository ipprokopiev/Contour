using Clipper2Lib;
using OCC.Core.gp;
using OCC.Core.GC;
using OCC.Core.BRepAlgoAPI;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.BRepCheck;
using OCC.Core.BRepClass3d;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.BRepGProp;
using OCC.Core.BRepPrimAPI;
using OCC.Core.GProp;
using OCC.Core.TopoDS;
using Item=System.Collections.Generic.Dictionary<string,double>;

record Segment(PointD A,PointD B,string Key,PointD? Arc=null,Item Exact=null,bool Backwards=false);
static class ProfileKeys {
    public static bool IsFrame(string key)=>key=="frame"||key.StartsWith("frame#",StringComparison.Ordinal);
    // Stable across edits to dimensions, chamfers and fillets.
    public static string Loop(List<Segment> loop){
        if(loop.Count==0)throw new InvalidOperationException("Празен контур.");
        var key=loop[0].Key;
        if(key.StartsWith("line.")){
            // Older histories keyed open spline boundaries by their twenty chords per span.
            IEnumerable<string> Keys(Segment edge){
                if(edge.Exact?.GetValueOrDefault("curve")!=3)return [edge.Key];
                string prefix=edge.Key[..^1];
                return Enumerable.Range(0,20*((int)edge.Exact["count"]-1)).Select(i=>prefix+i);
            }
            return string.Join("+",loop.SelectMany(Keys).Order(StringComparer.Ordinal));
        }
        if(key.StartsWith("1."))return key;
        return key[..key.LastIndexOf('.')];
    }
}
partial class Contour {
    // Keep analytic arcs all the way to the B-rep. Pixel coordinates and zoom
    // must not change the result of a boolean operation.
    static List<List<Segment>> Profiles(PartStep s){
        List<List<Segment>> paths=[];
        static bool Near(PointD a,PointD b,double eps=1e-8)=>Math.Abs(a.x-b.x)<eps&&Math.Abs(a.y-b.y)<eps;
        var lines=new List<List<Segment>>();
        for(int k=0;k<Math.Max(1,s.Items.Count);k++){
            var o=s.Items.Count==0?s.Frame:s.Items[k];
            int t=TypeOf(o);
            if(o.GetValueOrDefault("guide")==1)continue;
            if(t==9){
                var edges=CurveEdges(o,(ClosedCurve(o)?"9.":"line.")+o.GetValueOrDefault("uid",k+1));
                if(ClosedCurve(o))paths.Add(edges);else lines.Add(edges);
                continue;
            }
            if(t==6){
                if(!IsGuide(s.Items,s.Links,k))lines.Add([new(new(o["x"],o["y"]),new(o["x2"],o["y2"]),"line."+o.GetValueOrDefault("uid",k+1))]);
                continue;
            }
            List<Segment> loop=[];
            string key=s.Items.Count==0?"frame":$"{t}.{o.GetValueOrDefault("uid",k+1)}";
            if(t==1){
                double cx=o["x"],cy=o["y"],radius=o["d"]/2;
                PointD a=new(cx+radius,cy),b=new(cx-radius,cy);
                loop.Add(new(a,b,key,new(cx,cy+radius)));loop.Add(new(b,a,key,new(cx,cy-radius)));
            }else{
                if(t==3){
                    double w=o["w"],h=o["h"],r=Math.Min(w,h)/2;
                    o=new(o){{"r0",r},{"r1",r},{"r2",r},{"r3",r}};
                    o["t"]=4;o["x"]-=w/2;o["y"]-=h/2;
                }
                List<(PointD a,PointD b,PointD? mid)> corners=[];
                for(int i=0;i<CornerCount(o);i++){
                    var (x,y,dir,q)=AtVertex(o,i);
                    var (r,a,b)=Existing(o,i);
                    if(r>0){
                        double sweep=o.GetValueOrDefault("s"+i);
                        double half=sweep>0?Math.Min(q,sweep*Math.PI/360):q;
                        double d=r*Math.Cos(q-half)/Math.Cos(q);
                        PointD At(double angle)=>new(x-d*Math.Cos(dir)+r*Math.Cos(dir+angle),y-d*Math.Sin(dir)+r*Math.Sin(dir+angle));
                        corners.Add((At(-half),At(half),At(0)));
                    }else if(a>0)corners.Add((new(x+a*Math.Sin(dir-q),y-a*Math.Cos(dir-q)),
                        new(x-b*Math.Sin(dir+q),y+b*Math.Cos(dir+q)),null));
                    else corners.Add((new(x,y),new(x,y),null));
                }
                for(int i=0;i<corners.Count;i++){
                    var c=corners[i];var next=corners[(i+1)%corners.Count];
                    if(!Near(c.a,c.b))loop.Add(new(c.a,c.b,key+".corner"+i,c.mid));
                    if(!Near(c.b,next.a))loop.Add(new(c.b,next.a,key+".edge"+i));
                }
            }
            paths.Add(loop);
        }
        while(lines.Count>0){
            var loop=lines[0];lines.RemoveAt(0);
            while(!Near(loop[^1].B,loop[0].A,.001)){
                var b=loop[^1].B;
                int idx=lines.FindIndex(l=>Near(b,l[0].A,.001)||Near(b,l[^1].B,.001));
                if(idx<0)throw new InvalidOperationException("Свържете краищата на правите линии в затворен контур.");
                var next=lines[idx];lines.RemoveAt(idx);
                if(!Near(b,next[0].A,.001))next=next.AsEnumerable().Reverse().Select(e=>e with{A=e.B,B=e.A,Backwards=!e.Backwards}).ToList();
                next[0]=next[0] with{A=b};loop.AddRange(next);
            }
            if(loop.Count<3&&!loop.Any(e=>e.Arc!=null||e.Exact!=null))throw new InvalidOperationException("Контурът изисква поне три върха.");
            loop[^1]=loop[^1] with{B=loop[0].A};paths.Add(loop);
        }
        // Keep legacy sketches unchanged unless the outer region was chosen.
        if(s.Items.Count>0&&s.Regions?.Any(ProfileKeys.IsFrame)==true)
            paths.AddRange(Profiles(s with{Items=[],Regions=null}));
        return paths;
    }
}

sealed partial class PartBody {
    static gp_Pnt Point(P3 p)=>new(p.X,p.Y,p.Z);
    static TopoDS_Wire ProfileWire(PartStep s,List<Segment> loop){
        using var wire=new BRepBuilderAPI_MakeWire();
        foreach(var segment in loop){
            if(segment.Exact!=null){using var exact=ExactEdge(s.Plane,segment);wire.Add(exact);continue;}
            var a=Point(s.Plane.World(segment.A));var b=Point(s.Plane.World(segment.B));
            if(segment.Arc is {} mid){
                var m=Point(s.Plane.World(mid));
                using var arc=new GC_MakeArcOfCircle(a,m,b);
                using var curve=arc.Value();
                using var edge=new BRepBuilderAPI_MakeEdge(curve);
                using var e=edge.Edge();wire.Add(e);
            }else{
                using var edge=new BRepBuilderAPI_MakeEdge(a,b);
                using var e=edge.Edge();wire.Add(e);
            }
        }
        return wire.Wire();
    }
    static TopoDS_Shape Extrusion(PartStep s,List<Segment> loop){
        using var ring=ProfileWire(s,loop);
        if(s.Spec?.Kind=="Sweep")return SweepProfile(s,ring);
        if(s.Spec?.Kind=="Taper")return TaperProfile(s,ring,loop);
        using var cap=new BRepBuilderAPI_MakeFace(ring,true);
        using var face=cap.Face();
        if(s.Form?.Kind=="Revolve")return Revolve(s,face);
        var d=s.Plane.N*s.Depth;
        using var prism=new BRepPrimAPI_MakePrism(face,new gp_Vec(d.X,d.Y,d.Z));
        return prism.Shape();
    }
    static TopoDS_Shape Boolean(TopoDS_Shape left,TopoDS_Shape right,bool subtract){
        using BRepAlgoAPI_BooleanOperation op=subtract?new BRepAlgoAPI_Cut(left,right):new BRepAlgoAPI_Fuse(left,right);
        if(!op.IsDone())throw new InvalidOperationException("Неуспешна операция с телата.");
        op.SimplifyResult();
        return op.Shape();
    }
    static TopoDS_Shape Island(TopoDS_Shape cells,PartStep s,PointD point){
        var start=s.Plane.World(point);
        var middle=start+s.Plane.N*(s.Depth*.5);
        if(s.Form is {Kind:"Revolve"} f){
            var axis=f.Axis==0?s.Plane.U:s.Plane.V;
            var center=f.Axis==0?s.Plane.World(point.x,f.Offset):s.Plane.World(f.Offset,point.y);
            if(f.ReferenceId>0){axis=f.Opening.N;center=f.Opening.Origin+axis*axis.Dot(start-f.Opening.Origin);}
            var radius=start-center;double angle=s.Depth*Math.PI/360;
            middle=center+radius*Math.Cos(angle)+axis.Cross(radius)*Math.Sin(angle);
        }
        var probe=Point(middle);
        using var parts=new TopExp_Explorer(cells,TopAbs_ShapeEnum.TopAbs_SOLID);
        foreach(var piece in parts){
            using var test=new BRepClass3d_SolidClassifier(piece,probe,1e-7);
            if(test.State()==TopAbs_State.TopAbs_IN)return TopoDS.Solid(piece);
        }
        throw new InvalidOperationException("Проверете избраната област.");
    }
    // Arcs are at most a semicircle. The chord plus the mid-arc displacement
    // bounds them, so non-overlapping contours need no solid subtraction.
    readonly record struct Bounds(double X1,double Y1,double X2,double Y2){
        public bool Disjoint(Bounds b)=>X2<b.X1||Y2<b.Y1||b.X2<X1||b.Y2<Y1;
        public static Bounds For(List<Segment> loop){
            double x1=double.PositiveInfinity,y1=x1,x2=-x1,y2=-x1;
            foreach(var e in loop){
                if(e.Exact!=null)foreach(var p in Contour.Enclosure(e.Exact)){
                    x1=Math.Min(x1,p.x);x2=Math.Max(x2,p.x);y1=Math.Min(y1,p.y);y2=Math.Max(y2,p.y);
                }
                double dx=0,dy=0;
                if(e.Arc is {} m){dx=m.x-(e.A.x+e.B.x)/2;dy=m.y-(e.A.y+e.B.y)/2;}
                x1=Math.Min(x1,Math.Min(e.A.x,e.B.x)+Math.Min(0,dx));
                x2=Math.Max(x2,Math.Max(e.A.x,e.B.x)+Math.Max(0,dx));
                y1=Math.Min(y1,Math.Min(e.A.y,e.B.y)+Math.Min(0,dy));
                y2=Math.Max(y2,Math.Max(e.A.y,e.B.y)+Math.Max(0,dy));
            }
            return new(x1,y1,x2,y2);
        }
    }
    static TopoDS_Shape SelectedTool(PartStep s,List<List<Segment>> profiles){
        var loops=profiles.ToDictionary(ProfileKeys.Loop);
        var bounds=loops.ToDictionary(pair=>pair.Key,pair=>Bounds.For(pair.Value));
        TopoDS_Shape tool=null;
        try{
            foreach(var region in s.Regions.Distinct()){
                var ids=region.Split('#')[0].Split('|');
                if(ids.Any(id=>!loops.ContainsKey(id)))throw new InvalidOperationException("Липсва избран контур. Проверете скицата.");
                var cell=Extrusion(s,loops[ids[0]]);
                try{
                    // Inside every included contour, outside all remaining contours.
                    // Keep the original analytic arcs for all solid operations.
                    foreach(var id in ids.Skip(1)){
                        using var other=Extrusion(s,loops[id]);
                        using var common=new BRepAlgoAPI_Common(cell,other);
                        if(!common.IsDone())throw new InvalidOperationException("Неуспешно пресичане на контури.");
                        var next=common.Shape();cell.Dispose();cell=next;
                    }
                    foreach(var (id,loop) in loops){
                        if(id=="frame")continue;
                        if(ids.Contains(id)||ids.Any(k=>bounds[k].Disjoint(bounds[id])))continue;
                        using var other=Extrusion(s,loop);
                        var next=Boolean(cell,other,true);cell.Dispose();cell=next;
                    }
                    if(region.Contains('#')){
                        var piece=Island(cell,s,Contour.IslandPoint(profiles,region));
                        cell.Dispose();cell=piece;
                    }
                    using var props=new GProp_GProps();
                    BRepGProp.VolumeProperties(cell,props,1e-9);
                    if(props.Mass()<=1e-7)throw new InvalidOperationException("Избрана област вече не съществува. Проверете скицата.");
                    if(tool==null){tool=cell;cell=null;}
                    else{var next=Boolean(tool,cell,false);tool.Dispose();tool=next;}
                }finally{cell?.Dispose();}
            }
            return tool??throw new InvalidOperationException("Изберете поне една област.");
        }catch{tool?.Dispose();throw;}
    }
    static TopoDS_Shape Tool(PartStep s,List<List<Segment>> profiles){
        if(s.Spec is {} spec){
            if(spec.Drill)return Bore(s,profiles);
            if(spec.Kind=="Thin")return ThinProfile(s,profiles);
            if(spec.Kind=="Sweep")s=WithRail(s,profiles);
            if(spec.Kind is "Symmetric" or "Two" or "Offset" or "Both")s=spec.Span(s);
        }
        if(s.Regions!=null)return SelectedTool(s,profiles);
        TopoDS_Shape shape=null;
        try{
            foreach(var loop in profiles){
                var prism=Extrusion(s,loop);
                if(shape==null){shape=prism;continue;}
                // Symmetric difference retains the even-odd rule for nested sketches.
                using(prism){
                    using var a=Boolean(shape,prism,true);
                    using var b=Boolean(prism,shape,true);
                    var next=Boolean(a,b,false);
                    shape.Dispose();shape=next;
                }
            }
            return shape;
        }catch{shape?.Dispose();throw;}
    }
}
