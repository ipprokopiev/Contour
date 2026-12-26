using System.Numerics;
using System.Text.Json.Serialization;
using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

readonly record struct P3(double X,double Y,double Z){
    public static P3 operator +(P3 a,P3 b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static P3 operator -(P3 a,P3 b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    public static P3 operator *(P3 a,double k)=>new(a.X*k,a.Y*k,a.Z*k);
    public double Dot(P3 b)=>X*b.X+Y*b.Y+Z*b.Z;
    public P3 Cross(P3 b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
    public double Length()=>Math.Sqrt(Dot(this));
    public P3 Unit()=>this*(1/Length());
    public Vector3 Float()=>new((float)X,(float)Y,(float)Z);
}
record SketchPlane(string Name,P3 Origin,P3 U,P3 V){
    [JsonIgnore] public P3 N=>U.Cross(V);
    public P3 World(double x,double y)=>Origin+U*x+V*y;
    public P3 World(PointD p)=>World(p.x,p.y);
    public PointD Local(P3 p)=>new((p-Origin).Dot(U),(p-Origin).Dot(V));
    public double Distance(P3 p)=>(p-Origin).Dot(N);
    public static SketchPlane Principal(int i,double w,double h){
        P3 x=new(1,0,0),y=new(0,1,0),z=new(0,0,1);
        var (name,u,v)=i switch{0=>("XY",x,y),1=>("XZ",x,z*-1),_=>("YZ",y*-1,z*-1)};
        return new(name,u*(-w/2)+v*(-h/2),u,v);
    }
}
record PartStep(SketchPlane Plane,double Width,double Height,List<Item> Items,double Depth,bool Cut,Item Frame);
class PartState {
    public List<PartStep> Steps{get;set;}=[];
    public SketchPlane Draft{get;set;}
    public bool Editing{get;set;}
}

// Each operation is a straight prism in its own orthonormal sketch frame.
// Boolean operations are computed as cross sections on the actual face planes.
sealed class PartBody:RenderMesh {
    public record Surface(SketchPlane Plane,PathsD Loops);
    public List<Surface> Planes=[];
    const int Precision=5;
    const double Tol=.00001;
    public double Volume;
    readonly List<Prism> history=[];
    static PathsD Combine(PathsD a,PathsD b,bool cut){
        if(b.Count==0)return a;
        if(a.Count==0)return cut?[]:b;
        return cut?Clipper.Difference(a,b,FillRule.NonZero,Precision):Clipper.Union(a,b,FillRule.NonZero,Precision);
    }
    // Split a profile into convex strips. Holes and disjoint islands use the
    // same even/odd crossing rule for rendering and sectioning.
    public static IEnumerable<PathD> Strips(PathsD loops){
        var levels=new SortedSet<double>();
        List<(PointD a,PointD b)> edges=[];
        foreach(var path in loops){
            var a=path[^1];
            foreach(var b in path){
                levels.Add(b.y);
                if(a.y!=b.y)edges.Add(a.y<b.y?(a,b):(b,a));
                a=b;
            }
        }
        double low=levels.Min;
        foreach(double high in levels.Skip(1)){
            var ends=new List<(double lo,double hi)>();
            foreach(var (a,b) in edges){
                if(a.y>low||b.y<high)continue;
                double At(double y)=>a.x+(b.x-a.x)*(y-a.y)/(b.y-a.y);
                ends.Add((At(low),At(high)));
            }
            ends.Sort((a,b)=>(a.lo+a.hi).CompareTo(b.lo+b.hi));
            for(int i=1;i<ends.Count;i+=2){
                var a=ends[i-1];var b=ends[i];
                yield return [new(a.lo,low),new(b.lo,low),new(b.hi,high),new(a.hi,high)];
            }
            low=high;
        }
    }
    sealed class Prism {
        public readonly bool Cut;
        public readonly List<Surface> Walls=[];
        readonly List<P3[]> cells=[];
        readonly SketchPlane plane;
        readonly double bottom,top;
        readonly PathsD profile;
        public Prism(PartStep s,PathsD loops){
            plane=s.Plane;Cut=s.Cut;profile=loops;
            bottom=Math.Min(0,s.Depth);top=Math.Max(0,s.Depth);
            var n=plane.N;
            P3 At(PointD p,double z)=>plane.World(p)+n*z;
            Walls.Add(new(plane with{Origin=plane.Origin+n*top},loops));
            Walls.Add(new(plane with{Origin=plane.Origin+n*bottom,V=plane.V*-1},Reflect(loops)));
            foreach(var path in loops){
                var a=path[^1];
                foreach(var b in path){
                    var start=At(a,bottom);var edge=At(b,bottom)-start;
                    double w=edge.Length(),h=top-bottom;
                    if(w>Tol)Walls.Add(new(new("Стена",start,edge.Unit(),n),
                        [[new(0,0),new(w,0),new(w,h),new(0,h)]]));
                    a=b;
                }
            }
            foreach(var strip in Strips(loops))
                cells.Add(strip.Select(p=>At(p,bottom)).Concat(strip.Select(p=>At(p,top))).ToArray());
        }
        // The side selects the one-sided limit at coincident faces. Thus a pad
        // on a face removes its footprint and leaves no internal cap.
        public PathsD Section(SketchPlane f,int side){
            var dot=plane.N.Dot(f.N);
            if(Math.Abs(dot)>1-1e-12){
                double z=plane.Distance(f.Origin)+side*dot*Tol*.25;
                if(z<=bottom||z>=top)return [];
                return Transform(profile,plane,f);
            }
            PathsD parts=[];
            Span<double> distance=stackalloc double[8];
            foreach(var cell in cells){
                int count=0;
                for(int i=0;i<8;i++){
                    double d=f.Distance(cell[i]);
                    distance[i]=Math.Abs(d)<1e-8?-side*1e-10:d;
                    if(distance[i]>0)count++;
                }
                if(count is 0 or 8)continue;
                PathD points=[];
                for(int k=0;k<12;k++){
                    int i=k%8,j=k>=8?i+4:i/4*4+(i+1)%4;
                    double a=distance[i],b=distance[j];
                    if((a<0)==(b<0))continue;
                    points.Add(f.Local(cell[i]+(cell[j]-cell[i])*(a/(a-b))));
                }
                if(points.Count<3)continue;
                double x=points.Average(p=>p.x),y=points.Average(p=>p.y);
                points.Sort((p,q)=>Math.Atan2(p.y-y,p.x-x).CompareTo(Math.Atan2(q.y-y,q.x-x)));
                if(Math.Abs(Clipper.Area(points))>1e-9)parts.Add(points);
            }
            return parts.Count==0?[]:Clipper.Union(parts,new PathsD(),FillRule.NonZero,Precision);
        }
    }
    static PathsD Reflect(PathsD src)=>new(src.Select(path=>new PathD(path.AsEnumerable().Reverse().Select(p=>new PointD(p.x,-p.y)))));
    public static PathsD Transform(PathsD src,SketchPlane from,SketchPlane to){
        var paths=new PathsD();
        foreach(var loop in src){
            var mapped=new PathD(loop.Select(p=>to.Local(from.World(p))));
            if(from.N.Dot(to.N)<0)mapped.Reverse();
            paths.Add(mapped);
        }
        return paths;
    }
    public PathsD Section(SketchPlane f,int side){
        PathsD section=[];
        foreach(var p in history)section=Combine(section,p.Section(f,side),p.Cut);
        return section;
    }
    static bool Same(SketchPlane a,SketchPlane b)=>a.N.Dot(b.N)>1-1e-12&&Math.Abs(a.Distance(b.Origin))<Tol;
    void Insert(Surface face){
        if(face.Loops.Count==0)return;
        int i=Planes.FindIndex(p=>Same(p.Plane,face.Plane));
        if(i<0){Planes.Add(face);return;}
        var prior=Planes[i];
        Planes[i]=new(prior.Plane,Combine(prior.Loops,Transform(face.Loops,face.Plane,prior.Plane),false));
    }
    public void Apply(PartStep step,PathsD loops){
        if(loops.Count==0||Math.Abs(step.Depth)<.001)throw new InvalidOperationException("Необходим е затворен контур и ненулева дълбочина.");
        var prism=new Prism(step,loops);
        var old=Planes;Planes=[];
        foreach(var f in old)
            Insert(new(f.Plane,Combine(f.Loops,prism.Section(f.Plane,step.Cut?-1:1),true)));
        foreach(var wall in prism.Walls){
            var f=wall.Plane;
            var prior=Section(f,1);
            if(step.Cut){
                var cut=Clipper.Intersect(wall.Loops,prior,FillRule.NonZero,Precision);
                Insert(new(f with{V=f.V*-1},Reflect(cut)));
            }else Insert(new(f,Combine(wall.Loops,prior,true)));
        }
        double volume=Planes.Sum(f=>Clipper.Area(f.Loops)*f.Plane.N.Dot(f.Plane.Origin))/3;
        if(volume<1e-7)throw new InvalidOperationException("Операцията премахва целия детайл.");
        if((volume-Volume)*(step.Cut?-1:1)<=1e-7)
            throw new InvalidOperationException(step.Cut?"Изрезът не пресича материал. Проверете контура и посоката.":"Изтеглянето не добавя материал.");
        Volume=volume;history.Add(prism);
    }
    public void Finish(){
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        // Keep silhouettes and sharp edges. Adjacent chords of a circular wall
        // should shade continuously without an outline on each subdivision.
        var borders=new Dictionary<(Vector3,Vector3),(Vector3 A,Vector3 B,P3 Normal,bool Smooth)>();
        static Vector3 Key(Vector3 v)=>new(MathF.Round(v.X,3),MathF.Round(v.Y,3),MathF.Round(v.Z,3));
        for(int i=0;i<Planes.Count;i++){
            var (plane,paths)=Planes[i];
            Vector3 At(PointD p)=>plane.World(p).Float();
            foreach(var strip in Strips(paths))
                Faces.Add(new(At(strip[0]),At(strip[1]),At(strip[2]),At(strip[3]),false,i+1));
            foreach(var loop in paths){
                var a=At(loop[^1]);
                foreach(var p in loop){
                    var b=At(p);min=Vector3.Min(min,b);max=Vector3.Max(max,b);
                    var u=Key(a);var v=Key(b);
                    if(u!=v){
                        var key=(u.X,u.Y,u.Z).CompareTo((v.X,v.Y,v.Z))<0?(u,v):(v,u);
                        bool smooth=borders.TryGetValue(key,out var edge)&&edge.Normal.Dot(plane.N)>.98;
                        borders[key]=(a,b,plane.N,smooth);
                    }
                    a=b;
                }
            }
        }
        foreach(var edge in borders.Values)if(!edge.Smooth)Edges.Add((edge.A,edge.B));
        Center=(min+max)/2;Extent=max-min;
    }
}
