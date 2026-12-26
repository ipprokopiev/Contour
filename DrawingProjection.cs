using System.Numerics;
using Clipper2Lib;

sealed partial class PartBody {
    // Measure the solid, not the sampled circumference of an extruded arc.
    public P3 DrawingSize{get;private set;}
    public void MeasureDrawing(){
        if(solid==null)return;
        var box=new OCC.Core.Bnd.Bnd_Box();
        OCC.Core.BRepBndLib.BRepBndLib.AddOptimal(solid,ref box,false,false);
        var lo=box.CornerMin();var hi=box.CornerMax();
        DrawingSize=new(hi.X()-lo.X(),hi.Y()-lo.Y(),hi.Z()-lo.Z());
    }
}

// Orthographic projection with analytic visibility intervals on the display mesh.
// The result is a list of vector strokes in model millimetres, independent of the viewport.
sealed class DrawingProjection {
    public readonly record struct Stroke(P3 A,P3 B,bool Hidden);
    public readonly List<Stroke> Lines=[];
    public readonly double Width,Height;
    public readonly P3 Center;
    public static DrawingProjection Front(RenderMesh mesh)=>new(mesh,new(1,0,0),new(0,0,-1));
    public static DrawingProjection Left(RenderMesh mesh)=>new(mesh,new(0,1,0),new(0,0,-1));
    public static DrawingProjection Top(RenderMesh mesh)=>new(mesh,new(1,0,0),new(0,1,0));
    public static DrawingProjection Iso(RenderMesh mesh)=>new(mesh,new(Math.Sqrt(.75),-Math.Sqrt(.75),0),new(.5,.5,-1));
    static double Cross(P3 a,P3 b)=>a.X*b.Y-a.Y*b.X;
    readonly record struct Triangle(P3 A,P3 B,P3 C,P3 Normal){
        // Clip the segment against the three projected sides and the face plane.
        public bool Covers(P3 p,P3 q,double tolerance,out double lo,out double hi){
            lo=0;hi=1;
            static bool Trim(double a,double b,ref double l,ref double h){
                if(a<0&&b<0)return false;
                if(a<0)l=Math.Max(l,a/(a-b));
                if(b<0)h=Math.Min(h,a/(a-b));
                return h>l;
            }
            double bias=tolerance*Normal.Z;
            return Trim(Normal.Dot(A-p)-bias,Normal.Dot(A-q)-bias,ref lo,ref hi)&&
                Trim(Cross(B-A,p-A),Cross(B-A,q-A),ref lo,ref hi)&&
                Trim(Cross(C-B,p-B),Cross(C-B,q-B),ref lo,ref hi)&&
                Trim(Cross(A-C,p-C),Cross(A-C,q-C),ref lo,ref hi);
        }
    }
    DrawingProjection(RenderMesh mesh,P3 right,P3 down){
        var toward=right.Cross(down).Unit();
        P3 Project(Vector3 point){
            var v=new P3(point.X-mesh.Center.X,point.Y-mesh.Center.Y,point.Z-mesh.Center.Z);
            return new(right.Dot(v),down.Dot(v),toward.Dot(v));
        }
        var triangles=new List<Triangle>();
        HashSet<(P3,P3)> edges=[];
        Dictionary<(P3,P3),int> sides=[];
        double left=double.PositiveInfinity,top=left,bottom=-left,far=-left;
        static (P3,P3) Key(P3 a,P3 b)=>(a.X,a.Y,a.Z).CompareTo((b.X,b.Y,b.Z))<0?(a,b):(b,a);
        // Where adjacent triangles project onto the same side of an edge,
        // a smooth surface (for example a cylinder) has a view-dependent outline.
        void Side(P3 a,P3 b,P3 other){
            left=Math.Min(left,a.X);far=Math.Max(far,a.X);top=Math.Min(top,a.Y);bottom=Math.Max(bottom,a.Y);
            var key=Key(a,b);
            var sign=Math.Sign(Cross(key.Item2-key.Item1,other-key.Item1));
            if(sides.TryGetValue(key,out var prior)){
                if(prior*sign>=0&&Math.Abs(sign)+Math.Abs(prior)>0)edges.Add(key);
            }else sides[key]=sign;
        }
        void Add(P3 a,P3 b,P3 c){
            var n=(b-a).Cross(c-a);
            if(n.Dot(n)<1e-22)return;
            Side(a,b,c);Side(b,c,a);Side(c,a,b);
            if(Math.Abs(n.Z)>1e-12)
                triangles.Add(n.Z>0?new(a,b,c,n):new(a,c,b,n*-1));
        }
        foreach(var f in mesh.Faces){
            var a=Project(f.A);var b=Project(f.B);var c=Project(f.C);var d=Project(f.D);
            Add(a,b,c);Add(c,d,a);
        }
        foreach(var (a,b) in mesh.Edges)edges.Add(Key(Project(a),Project(b)));
        Width=far-left;Height=bottom-top;Center=new((far+left)/2,(top+bottom)/2,0);
        if(!(Width>0&&Height>0&&double.IsFinite(Width+Height)))throw new InvalidOperationException("Липсва обем за чертежа.");
        // Sheet panels meet along non-matching tessellation seams. Their projected
        // union supplies the full silhouette even when no mesh edge spans a seam.
        if(mesh is MetalModel){
            var surfaces=new PathsD();
            foreach(var (a,b,c,_) in triangles)
                surfaces.Add([new(a.X,a.Y),new(b.X,b.Y),new(c.X,c.Y)]);
            foreach(var loop in Clipper.Union(surfaces,new PathsD(),FillRule.NonZero,5)){
                var previous=loop[^1];
                foreach(var pt in loop){
                    Lines.Add(new(new(previous.x,previous.y,0),new(pt.x,pt.y,0),false));
                    previous=pt;
                }
            }
        }
        // Restrict triangle tests to the cells touched by the current segment.
        const int count=24;
        var cells=new List<int>[count*count];
        int X(double x)=>Math.Clamp((int)((x-left)*count/Width),0,count-1);
        int Y(double y)=>Math.Clamp((int)((y-top)*count/Height),0,count-1);
        for(int i=0;i<triangles.Count;i++){
            var (a,b,c,_)=triangles[i];
            int x0=X(Math.Min(a.X,Math.Min(b.X,c.X))),x1=X(Math.Max(a.X,Math.Max(b.X,c.X)));
            int y0=Y(Math.Min(a.Y,Math.Min(b.Y,c.Y))),y1=Y(Math.Max(a.Y,Math.Max(b.Y,c.Y)));
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)(cells[y*count+x]??=[]).Add(i);
        }
        int[] seen=new int[triangles.Count];
        int id=0;
        var intervals=new List<(double Start,double End)>();
        double tolerance=Math.Max(1e-6,mesh.Extent.Length()*1e-7);
        foreach(var (p,q) in edges){
            var delta=q-p;
            if(delta.X*delta.X+delta.Y*delta.Y<1e-12)continue;
            id++;intervals.Clear();
            int x0=X(Math.Min(p.X,q.X)),x1=X(Math.Max(p.X,q.X));
            int y0=Y(Math.Min(p.Y,q.Y)),y1=Y(Math.Max(p.Y,q.Y));
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                if(cells[y*count+x] is not {} cell)continue;
                foreach(int i in cell){
                    if(seen[i]==id)continue;
                    seen[i]=id;
                    if(triangles[i].Covers(p,q,tolerance,out double a,out double b))intervals.Add((a,b));
                }
            }
            intervals.Sort();
            void Emit(double from,double to,bool hidden){
                if(to-from>1e-8)Lines.Add(new(p+delta*from,p+delta*to,hidden));
            }
            double end=0,start=0;
            foreach(var interval in intervals){
                if(interval.End<=end)continue;
                if(interval.Start>end){
                    Emit(start,end,true);
                    Emit(end,interval.Start,false);
                    start=interval.Start;
                }
                end=interval.End;
            }
            Emit(start,end,true);
            Emit(end,1,false);
        }
    }
    // Locate the actual supporting vertices so the witness lines also reach
    // stepped profiles and the tangencies of rounded corners.
    public double Witness(bool vertical,bool last){
        double result=double.PositiveInfinity;
        void Check(P3 point){
            var p=point-Center;
            double offset=vertical?-p.Y:p.X;
            double target=(vertical?Height:Width)*(last?.5:-.5);
            if(Math.Abs(offset-target)<.0001)
                result=Math.Min(result,vertical?p.X+Width/2:p.Y+Height/2);
        }
        foreach(var line in Lines){Check(line.A);Check(line.B);}
        return double.IsFinite(result)?result:0;
    }
}
