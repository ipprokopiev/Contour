using System.Numerics;

// A transient display mesh. The camera, source solids and history stay unchanged.
sealed class SectionMesh:RenderMesh {
    public readonly bool PartShading;
    public readonly List<(Vector3 A,Vector3 B)> Hatch=[];
    public int CapStart;
    public bool OpenContour;
    readonly record struct Cut(Vector2 A,Vector2 B){
        public float X(float y)=>A.X+(B.X-A.X)*((y-A.Y)/(B.Y-A.Y));
    }
    public SectionMesh(RenderMesh source,Vector3 normal,float offset,bool reverse,bool hatch,bool assembly){
        Center=source.Center;Extent=source.Extent;PartShading=source is PartBody;
        var origin=Center+normal*offset;
        var seed=Math.Abs(normal.Z)<.9f?Vector3.UnitZ:Vector3.UnitY;
        var axis=Vector3.Normalize(Vector3.Cross(seed,normal));
        var u=Vector3.Normalize(axis+Vector3.Cross(normal,axis));
        var v=Vector3.Cross(normal,u);
        float Distance(Vector3 p)=>Vector3.Dot(p-origin,normal)*(reverse?-1:1);
        Vector2 Local(Vector3 p)=>new(Vector3.Dot(p-origin,u),Vector3.Dot(p-origin,v));
        Vector3 World(float x,float y)=>origin+u*x+v*y;
        Dictionary<(int,string),List<Cut>> groups=[];
        static Vector3 Crossing(Vector3 a,Vector3 b,float da,float db){
            // Evaluate a shared edge in the same direction in both triangles.
            if(da>0)return Vector3.Lerp(b,a,db/(db-da));
            return Vector3.Lerp(a,b,da/(da-db));
        }
        void Clip(Face face,Vector3 a,Vector3 b,Vector3 c){
            Span<Vector3> vertices=stackalloc Vector3[3]{a,b,c};
            Span<Vector3> polygon=stackalloc Vector3[4];
            int count=0;Vector3? first=null;
            var p=c;float d=Distance(p);
            foreach(var q in vertices){
                float e=Distance(q);
                if((d<0)!=(e<0)){
                    var cross=Crossing(p,q,d,e);
                    polygon[count++]=cross;
                    if(first is not {} start)first=cross;
                    else if(start!=cross){
                        Edges.Add((start,cross));
                        var s=Local(start);var t=Local(cross);
                        if(s.Y!=t.Y){
                            var key=(assembly?face.BendId:0,face.BodyKey);
                            if(!groups.TryGetValue(key,out var cuts))groups[key]=cuts=[];
                            cuts.Add(s.Y<t.Y?new(s,t):new(t,s));
                        }
                    }
                }
                if(e<0)polygon[count++]=q;
                p=q;d=e;
            }
            if(count>=3)Faces.Add(new(polygon[0],polygon[1],polygon[2],polygon[count-1],face.Wall));
        }
        foreach(var f in source.Faces){
            float a=Distance(f.A),b=Distance(f.B),c=Distance(f.C),d=Distance(f.D);
            if(a<0&&b<0&&c<0&&d<0){Faces.Add(f);continue;}
            if(a>=0&&b>=0&&c>=0&&d>=0)continue;
            Clip(f,f.A,f.B,f.C);
            if(f.C!=f.D)Clip(f,f.C,f.D,f.A);
        }
        foreach(var (a,b) in source.Edges){
            float x=Distance(a),y=Distance(b);
            if(x<=0&&y<=0)Edges.Add((a,b));
            else if((x<0)!=(y<0))Edges.Add((x<0?a:b,Crossing(a,b,x,y)));
        }
        CapStart=Faces.Count;
        // Pair intersections on each scan strip separately per component.
        // Alternating spans leave nested holes empty, also for the hatch.
        float spacing=Math.Max(.0001f,Extent.Length()/65);
        foreach(var cuts in groups.Values){
            cuts.Sort((a,b)=>a.A.Y.CompareTo(b.A.Y));
            var levels=new SortedSet<float>();
            foreach(var cut in cuts){levels.Add(cut.A.Y);levels.Add(cut.B.Y);}
            int next=0;List<Cut> active=[];
            float low=levels.Min;
            foreach(float high in levels.Skip(1)){
                active.RemoveAll(edge=>edge.B.Y<=low);
                while(next<cuts.Count&&cuts[next].A.Y<=low)active.Add(cuts[next++]);
                if(active.Count%2!=0){OpenContour=true;low=high;continue;}
                float mid=(low+high)*.5f;
                active.Sort((a,b)=>a.X(mid).CompareTo(b.X(mid)));
                for(int i=1;i<active.Count;i+=2){
                    var left=active[i-1];var right=active[i];
                    Faces.Add(new(World(left.X(low),low),World(right.X(low),low),
                        World(right.X(high),high),World(left.X(high),high),false));
                    if(hatch)for(float y=MathF.Ceiling(low/spacing)*spacing;y<high;y+=spacing)
                        Hatch.Add((World(left.X(y),y),World(right.X(y),y)));
                }
                low=high;
            }
        }
    }
}
