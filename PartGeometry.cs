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
record FaceLink(int Source,string Key,int Sign,double Offset=0,double AngleX=0,double AngleY=0){
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string BodyKey{get;init;}
}
record SketchPlane(string Name,P3 Origin,P3 U,P3 V,FaceLink Link=null){
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int DatumId{get;init;}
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
[JsonConverter(typeof(JsonStringEnumConverter<BodyMode>))]
enum BodyMode { Auto,New,Join,Cut,Intersect }
record PartStep(SketchPlane Plane,double Width,double Height,List<Item> Items,double Depth,bool Cut,Item Frame){
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool SketchOnly{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public PullSpec Spec{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public EdgeTreatment Treatment{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ImportedGeometry Import{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<SketchRelation> Links{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FormFeature Form{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public BodyMode Operation{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string[] TargetBodies{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int Batch{get;init;}
    [JsonIgnore] public BodyMode Mode=>Cut?BodyMode.Cut:Operation;
    [JsonIgnore] public bool Inward=>Mode is BodyMode.Cut or BodyMode.Intersect;
    // Reused contours track their original sketch even after history reordering.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int SketchSource{get;init;}
    // Null preserves the even-odd behavior of sketches saved before area selection.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string[] Regions{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool Through{get;init;}
    public int Id{get;init;}
    public string Name{get;init;}
    public bool Suppressed{get;init;}
    public Dictionary<string,string> Expressions{get;init;}=[];
}
class PartState {
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ExplosionOptions Explosion{get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string BomCurrency{get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string,string> BrowserNames{get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<Component> Components{get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string[] SelectedRegions{get;set;}
    public List<PartStep> Steps{get;set;}=[];
    public SketchPlane Draft{get;set;}
    public bool Editing{get;set;}
    public int EditIndex{get;set;}=-1;
    public Dictionary<string,string> Parameters{get;set;}=[];
    public int NextId{get;set;}=1;
}

sealed partial class PartBody:RenderMesh {
    public record Surface(SketchPlane Plane,PathsD Loops,string BodyKey=null);
    public List<Surface> Planes=[];
    public List<PartStep> Resolved=[];
    public double Volume;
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
}
