using Clipper2Lib;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.BRepOffsetAPI;
using OCC.Core.TopoDS;
using System.Text.Json.Serialization;

record PullSpec(string Kind,double A=0,double B=0,double C=0,bool Model=false,SketchPlane Target=null,P3[] Rail=null,Dictionary<string,double> Guide=null){
    [JsonIgnore] public bool ArcRail=>Guide?.GetValueOrDefault("curve")==1;
    [JsonIgnore] public bool NativeRail=>Guide?.GetValueOrDefault("curve") is 2 or 3;
    [JsonIgnore] public bool Drill=>Kind is "Hole" or "Counter" or "Sink" or "Tap" or "Stud";
    [JsonIgnore] public string Title=>Kind switch{
        "Hole"=>"Отвор","Counter"=>"Стъпаловиден отвор","Sink"=>"Конусен отвор",
        "Tap"=>"Вътрешна резба","Stud"=>"Външна резба","Both"=>"Проходно в двете посоки",
        "Symmetric"=>"Симетрично","Two"=>"Две посоки","Offset"=>"Начален отстъп",
        "Taper"=>"Наклон","Thin"=>"Тънка стена","Next"=>"До следващо лице","Face"=>"До избрано лице",
        "Sweep"=>"По траектория (Sweep)",_=>"По разстояние"};
    public PartStep Span(PartStep s){
        double sign=Math.Sign(s.Depth);
        double start=Kind switch{"Offset"=>A,"Symmetric"=>-s.Depth/2,_=>-sign*A};
        double length=Kind is "Two" or "Both"?s.Depth+sign*A:s.Depth;
        return s with{Plane=s.Plane with{Origin=s.Plane.Origin+s.Plane.N*start},Depth=length};
    }
}
partial class Contour {
    internal static P3[] GuideRail(PullSpec spec,SketchPlane plane,double x,double y,double sign,out double length){
        var g=spec.Guide;
        if(!OpenPath(g)||TypeOf(g)==2)throw new InvalidOperationException("Изберете отворена крива.");
        if(spec.NativeRail){
            using var curve=NativeCurve(g);
            using var adaptor=new OCC.Core.Geom2dAdaptor.Geom2dAdaptor_Curve(curve);
            length=OCC.Core.GCPnts.GCPnts_AbscissaPoint.Length(adaptor,1e-7);
            return [plane.World(x,y)];
        }
        var pts=spec.ArcRail?ControlsOf(g):ShapePath(g);
        if(pts.Count is <2 or >256||spec.ArcRail&&pts.Count!=3)throw new InvalidOperationException("Невалидна траектория.");
        var a=pts[0];
        double tx=pts[1].x-a.x,ty=pts[1].y-a.y;
        if(spec.ArcRail){
            double u=pts[2].x-a.x,v=pts[2].y-a.y,det=2*(tx*v-ty*u);
            if(Math.Abs(det)<1e-8)throw new InvalidOperationException("Невалидна дъга.");
            double b=tx*tx+ty*ty,c=u*u+v*v,cx=(b*v-c*ty)/det,cy=(c*tx-b*u)/det;
            tx=Math.Sign(det)*cy;ty=-Math.Sign(det)*cx;
            // Twice the turning angle of the two consecutive chords.
            length=2*Math.Sqrt(cx*cx+cy*cy)*Math.Atan2(Math.Abs(det)/2,(pts[1].x-a.x)*u+(pts[1].y-a.y)*v-b);
        }else length=pts.Zip(pts.Skip(1),(p,q)=>Math.Sqrt(Math.Pow(p.x-q.x,2)+Math.Pow(p.y-q.y,2))).Sum();
        double norm=Math.Sqrt(tx*tx+ty*ty);
        if(norm<1e-7||!double.IsFinite(length))throw new InvalidOperationException("Проверете началото на кривата.");
        tx/=norm;ty/=norm;
        return pts.Select(p=>{
            double dx=p.x-a.x,dy=p.y-a.y;
            return plane.World(x+dy*tx-dx*ty,y)+plane.N*(sign*(dx*tx+dy*ty));
        }).ToArray();
    }
    static PartStep ResolveExtent(PartStep s,PartBody result,List<Support> sources){
        var spec=s.Spec;var plane=s.Plane;
        if(spec.Kind=="Both"){
            if(!s.Cut)throw new InvalidOperationException("Изберете изрязване.");
            var bounds=new OCC.Core.Bnd.Bnd_Box();result.IncludeBounds(ref bounds,s.TargetBodies);
            var lo=bounds.CornerMin();var hi=bounds.CornerMax();
            double Reach(P3 n)=>Math.Max(.01,(new P3(n.X>=0?hi.X():lo.X(),n.Y>=0?hi.Y():lo.Y(),n.Z>=0?hi.Z():lo.Z())-plane.Origin).Dot(n)+.01);
            return s with{Depth=Reach(plane.N),Spec=spec with{A=Reach(plane.N*-1)}};
        }
        var parallel=result.Planes.Where(f=>Math.Abs(f.Plane.N.Dot(plane.N))>.99999999);
        double end;
        if(spec.Kind=="Face"){
            var target=spec.Target??throw new InvalidOperationException("Изберете плоско лице.");
            if(target.Link is {} link){
                var match=sources.FirstOrDefault(x=>x.Id==link.Source&&x.Key==link.Key)
                    ??throw new InvalidOperationException("Липсва опорната операция за крайното лице.");
                parallel=parallel.Where(f=>f.BodyKey==link.BodyKey&&Matches(match,f.Plane));
            }else parallel=parallel.Where(f=>Math.Abs(target.Distance(f.Plane.Origin))<.00001);
            var face=parallel.FirstOrDefault()??throw new InvalidOperationException("Крайното лице вече не е налично.");
            end=plane.Distance(face.Plane.Origin);
        }else{
            var region=Partition(Profiles(s)).FirstOrDefault(c=>s.Regions==null||s.Regions.Contains(c.Key));
            if(region.Loops==null)throw new InvalidOperationException("Изберете област.");
            var point=plane.World(new SketchArea(region.Key,region.Loops).Anchor());
            var hits=parallel.Where(f=>s.TargetBodies==null||s.TargetBodies.Contains(f.BodyKey))
                .Where(f=>f.Loops.Count(loop=>Clipper.PointInPolygon(f.Plane.Local(point),loop,6)!=PointInPolygonResult.IsOutside)%2==1)
                .Select(f=>plane.Distance(f.Plane.Origin)).Where(d=>d*Math.Sign(s.Depth)>.00001);
            end=hits.OrderBy(Math.Abs).FirstOrDefault();
        }
        if(Math.Abs(end)<.001)throw new InvalidOperationException("Няма следващо успоредно лице. Обърнете посоката или изберете лице.");
        return s with{Depth=end};
    }
}

sealed partial class PartBody {
    static InvalidOperationException InvalidProfile(string message)=>new(message);
    static List<Segment> SingleProfile(PartStep s,List<List<Segment>> paths){
        var match=paths.Where(p=>s.Regions==null||s.Regions.Contains(ProfileKeys.Loop(p))).ToArray();
        if(match.Length!=1||s.Regions?.Length>1)throw InvalidProfile("Изберете един самостоятелен затворен контур.");
        return match[0];
    }
    static List<Segment> ParallelLoop(List<Segment> loop,double offset){
        if(loop.Count==2&&loop.All(e=>e.Arc!=null)&&loop[0].Key.StartsWith("1.")){
            var a=loop[0].A;var b=loop[0].B;
            double x=(a.x+b.x)/2,y=(a.y+b.y)/2,r=(a.x-b.x)/2+offset;
            if(r<=.0001)throw InvalidProfile("Радиусът става нулев.");
            PointD p=new(x+r,y),q=new(x-r,y);
            return [new(p,q,"circle",new(x,y+r)),new(q,p,"circle",new(x,y-r))];
        }
        if(loop.Any(e=>e.Arc!=null||e.Exact!=null))throw InvalidProfile("Изберете кръг или многоъгълник без дъги.");
        var polys=Clipper.InflatePaths(new PathsD{new PathD(loop.Select(e=>e.A))},offset,JoinType.Miter,EndType.Polygon,10,6);
        if(polys.Count!=1||polys[0].Count!=loop.Count)throw InvalidProfile("Намалете наклона или дебелината.");
        var pts=polys[0];
        return pts.Select((p,i)=>new Segment(p,pts[(i+1)%pts.Count],"edge"+i)).ToList();
    }
    static TopoDS_Shape ThinProfile(PartStep s,List<List<Segment>> profiles){
        var loop=SingleProfile(s,profiles);
        if(s.Spec.A<=0)throw InvalidProfile("Въведете положителна дебелина.");
        using var outer=Extrusion(s,loop);
        using var inner=Extrusion(s,ParallelLoop(loop,-s.Spec.A));
        return Boolean(outer,inner,true);
    }
    static TopoDS_Shape TaperProfile(PartStep s,TopoDS_Wire ring,List<Segment> loop){
        if(Math.Abs(s.Spec.A)>=89)throw InvalidProfile("Наклонът трябва да е под 89°.");
        var end=s with{Plane=s.Plane with{Origin=s.Plane.World(0,0)+s.Plane.N*s.Depth}};
        using var cap=ProfileWire(end,ParallelLoop(loop,Math.Abs(s.Depth)*Math.Tan(s.Spec.A*Math.PI/180)));
        using var loft=new BRepOffsetAPI_ThruSections(true,true,1e-6);
        loft.AddWire(ring);loft.AddWire(cap);loft.Build();
        if(!loft.IsDone())throw InvalidProfile("Неуспешен наклон.");
        return loft.Shape();
    }
    static PartStep WithRail(PartStep s,List<List<Segment>> profiles){
        var loop=SingleProfile(s,profiles);
        var path=s.Spec.Rail;
        if(s.Spec.Guide==null&&(path==null||path.Length<2||path.Length>256))throw InvalidProfile("Невалидна траектория.");
        var points=loop.SelectMany(e=>e.Exact==null?new[]{e.A}:Contour.SampleExact(e.Exact).AsEnumerable()).ToArray();
        var x=(points.Min(p=>p.x)+points.Max(p=>p.x))/2;
        var y=(points.Min(p=>p.y)+points.Max(p=>p.y))/2;
        var world=s.Spec.Guide!=null?Contour.GuideRail(s.Spec,s.Plane,x,y,Math.Sign(s.Depth),out _):
            path.Select((p,i)=>s.Plane.World(x+p.X,y+p.Y)+s.Plane.N*(i==0?0:s.Depth+p.Z-1)).ToArray();
        return s with{Spec=s.Spec with{Rail=world}};
    }
    static TopoDS_Wire SweepWire(PartStep s){
        if(s.Spec.NativeRail){
            using var curve=Contour.NativeCurve(s.Spec.Guide);
            var start=curve.Value(curve.FirstParameter());
            var tangent=curve.DN(curve.FirstParameter(),1);
            double len=tangent.Magnitude();
            if(len<1e-9)throw InvalidProfile("Проверете допирателната в началото на траекторията.");
            double tx=tangent.X()/len,ty=tangent.Y()/len;
            var normal=s.Plane.N*Math.Sign(s.Depth);
            var u=normal*tx-s.Plane.U*ty;var v=normal*ty+s.Plane.U*tx;
            var frame=new SketchPlane("XZ",s.Spec.Rail[0]-u*start.X()-v*start.Y(),u,v);
            using var edge=ExactEdge(frame,new(default,default,"rail",Exact:s.Spec.Guide));
            using var builder=new BRepBuilderAPI_MakeWire(edge);
            return builder.Wire();
        }
        if(s.Spec.ArcRail){
            var pts=s.Spec.Rail;
            using var arc=new OCC.Core.GC.GC_MakeArcOfCircle(Point(pts[0]),Point(pts[1]),Point(pts[2]));
            using var curve=arc.Value();
            using var edge=new BRepBuilderAPI_MakeEdge(curve);
            using var e=edge.Edge();
            using var w=new BRepBuilderAPI_MakeWire(e);
            return w.Wire();
        }
        using var path=new BRepBuilderAPI_MakePolygon();
        foreach(var p in s.Spec.Rail){var v=Point(p);path.Add(in v);}
        return path.Wire();
    }
    static TopoDS_Shape SweepProfile(PartStep s,TopoDS_Wire ring){
        using var wire=SweepWire(s);
        using var pipe=new BRepOffsetAPI_MakePipeShell(wire);
        pipe.SetTransitionMode(BRepBuilderAPI_TransitionMode.BRepBuilderAPI_RightCorner);
        pipe.Add(ring,false,false);pipe.Build();
        if(!pipe.IsDone()||!pipe.MakeSolid())throw InvalidProfile("Проверете траекторията за остри завои или пресичания.");
        return pipe.Shape();
    }
}
