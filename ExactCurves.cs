using Clipper2Lib;
using OCC.Core.gp;
using OCC.Core.Geom2d;
using OCC.Core.TColgp;
using OCC.Core.TColStd;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    // Cubic spans share their end poles. Unit weights and automatic handles
    // reproduce the Catmull-Rom interpolation in existing documents exactly.
    sealed record SplineNet(PathD Poles,double[] Weights){
        public int Spans=>(Poles.Count-1)/3;
        public PointD At(double parameter){
            int span=Math.Clamp((int)parameter,0,Spans-1);
            double t=parameter-span,s=1-t,x=0,y=0,w=0;
            void Sum(int offset,double basis){
                int j=3*span+offset;double v=basis*Weights[j];
                x+=v*Poles[j].x;y+=v*Poles[j].y;w+=v;
            }
            Sum(0,s*s*s);Sum(1,3*s*s*t);Sum(2,3*s*t*t);Sum(3,t*t*t);
            return new(x/w,y/w);
        }
        public Geom2d_BSplineCurve Native(){
            using var poles=new TColgp_Array1OfPnt2d(1,Poles.Count);
            using var weights=new TColStd_Array1OfReal(1,Poles.Count);
            using var knots=new TColStd_Array1OfReal(1,Spans+1);
            using var mult=new TColStd_Array1OfInteger(1,Spans+1);
            for(int i=0;i<Poles.Count;i++){
                var p=new gp_Pnt2d(Poles[i].x,Poles[i].y);poles.SetValue(i+1,in p);weights.SetValue(i+1,Weights[i]);
            }
            for(int i=0;i<=Spans;i++){knots.SetValue(i+1,i);mult.SetValue(i+1,i==0||i==Spans?4:3);}
            return new(poles,weights,knots,mult,3,false);
        }
        public Item ToItem(bool closed){
            var o=CurveItem(Poles.Where((p,i)=>i%3==0),closed,CurveType.Spline);
            if((int)o["count"]!=Spans+(closed?0:1))throw new InvalidOperationException("Съвпадащи възли на сплайна.");
            for(int i=0;i<Poles.Count;i++){
                if(i%3!=0)SetHandle(o,i,Poles[i],Poles[i%3==1?i-1:i+1]);
                if(Weights[i]!=1)o["wt"+i]=Weights[i];
            }
            return o;
        }
    }
    static void SetHandle(Item o,int index,PointD handle,PointD anchor){
        o["hx"+index]=handle.x-anchor.x;o["hy"+index]=handle.y-anchor.y;
    }
    static SplineNet Net(Item o){
        var pts=ControlsOf(o);bool closed=ClosedCurve(o);
        int n=pts.Count,spans=closed?n:n-1;
        PointD P(int i)=>pts[closed?(i+n)%n:Math.Clamp(i,0,n-1)];
        PathD poles=[pts[0]];
        var weights=new double[3*spans+1];
        for(int j=0;j<weights.Length;j++)weights[j]=o.GetValueOrDefault("wt"+j,1);
        for(int i=0;i<spans;i++){
            void Arm(int j,int sign){
                var a=P(j);var b=P(j+1);var c=P(j-1);int k=3*j+sign;
                poles.Add(new(a.x+o.GetValueOrDefault("hx"+k,sign*(b.x-c.x)/6),
                              a.y+o.GetValueOrDefault("hy"+k,sign*(b.y-c.y)/6)));
            }
            Arm(i,1);Arm(i+1,-1);poles.Add(P(i+1));
        }
        return new(poles,weights);
    }
    static PathD SampleNet(Item o){
        var net=Net(o);PathD path=[];
        for(int i=0;i<net.Spans;i++)for(int j=0;j<32;j++)path.Add(net.At(i+j/32d));
        if(!ClosedCurve(o))path.Add(net.Poles[^1]);
        return path;
    }
    readonly record struct Oval(PointD Center,double A,double B,double Rotation,double Start,double Sweep){
        public PointD At(double angle){
            double x=A*Math.Cos(angle),y=B*Math.Sin(angle),c=Math.Cos(Rotation),s=Math.Sin(Rotation);
            return new(Center.x+x*c-y*s,Center.y+x*s+y*c);
        }
        public Geom2d_Ellipse Native(){
            var p=new gp_Pnt2d(Center.x,Center.y);var d=new gp_Dir2d(Math.Cos(Rotation),Math.Sin(Rotation));
            var axis=new gp_Ax2d(in p,in d);return new(in axis,A,B);
        }
    }
    static Oval EllipseOf(Item o){
        double w=o["w"]/2,h=o["h"]/2;
        return new(new(o["x"],o["y"]),Math.Max(w,h),Math.Min(w,h),o.GetValueOrDefault("rotation")+(h>w?Math.PI/2:0),
            o.GetValueOrDefault("start"),o.GetValueOrDefault("sweep",Math.Tau));
    }
    static PathD SampleOval(Item o){
        var oval=EllipseOf(o);
        int n=Math.Max(8,(int)Math.Ceiling(128*oval.Sweep/Math.Tau));
        return new(Enumerable.Range(0,n+(ClosedCurve(o)?0:1)).Select(i=>oval.At(oval.Start+oval.Sweep*i/n)));
    }
    internal static PathD SampleExact(Item o)=>CurveOf(o)==CurveType.Ellipse?SampleOval(o):SampleNet(o);
    internal static Geom2d_Curve NativeCurve(Item o){
        if(CurveOf(o)==CurveType.Spline)return Net(o).Native();
        var oval=EllipseOf(o);
        if(ClosedCurve(o))return oval.Native();
        using var basis=oval.Native();
        return new Geom2d_TrimmedCurve(basis,oval.Start,oval.Start+oval.Sweep,true,false);
    }
    internal static IEnumerable<PointD> Enclosure(Item o){
        if(CurveOf(o)==CurveType.Spline)return Net(o).Poles;
        var e=EllipseOf(o);
        return new PointD[]{new(e.Center.x-e.A,e.Center.y-e.A),new(e.Center.x+e.A,e.Center.y+e.A)};
    }
}
sealed partial class PartBody {
    static OCC.Core.TopoDS.TopoDS_Edge ExactEdge(SketchPlane plane,Segment segment){
        var p=Point(plane.Origin);var n=new gp_Dir(plane.N.X,plane.N.Y,plane.N.Z);
        var u=new gp_Dir(plane.U.X,plane.U.Y,plane.U.Z);
        var axes=new gp_Ax3(in p,in n,in u);var basis=new gp_Pln(in axes);
        using var flat=Contour.NativeCurve(segment.Exact);
        using var curve=OCC.Core.GeomAPI.GeomAPI.To3d(flat,in basis);
        if(segment.Backwards)curve.Reverse();
        using var edge=new OCC.Core.BRepBuilderAPI.BRepBuilderAPI_MakeEdge(curve);
        return edge.Edge();
    }
}
