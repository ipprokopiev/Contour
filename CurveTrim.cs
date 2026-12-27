using Clipper2Lib;
using OCC.Core.gp;
using OCC.Core.Geom2d;
using OCC.Core.Geom2dAPI;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static gp_Pnt2d ToNative(PointD p)=>new(p.x,p.y);
    static PointD NativePoint(Geom2d_Curve curve,double t){
        var p=curve.Value(t);return new(p.X(),p.Y());
    }
    static bool ExactSketchCurve(Item o)=>TypeOf(o)==1||TypeOf(o)==9&&CurveOf(o) is CurveType.Arc or CurveType.Ellipse or CurveType.Spline;
    static Geom2d_Line Straight(PointD a,PointD b){
        var p=ToNative(a);var dir=new gp_Dir2d(b.x-a.x,b.y-a.y);
        return new(in p,in dir);
    }
    static Geom2d_Curve SketchCurve(Item o){
        if(TypeOf(o)==1){
            var c=new gp_Pnt2d(o["x"],o["y"]);var d=new gp_Dir2d(1,0);var ax=new gp_Ax2d(in c,in d);
            return new Geom2d_Circle(in ax,o["d"]/2);
        }
        if(CurveOf(o)!=CurveType.Arc)return NativeCurve(o);
        var pts=ControlsOf(o);
        var a=ToNative(pts[0]);var b=ToNative(pts[1]);var c2=ToNative(pts[2]);
        using var arc=new OCC.Core.GC.GC_MakeArcOfCircle2d(in a,in b,in c2);
        return arc.Value();
    }
    static List<double> Crossings(Geom2d_Curve source,IEnumerable<Item> targets){
        var cuts=new List<double>();
        void Intersect(Geom2d_Curve other){
            using var inter=new Geom2dAPI_InterCurveCurve(source,other,1e-8);
            var results=inter.Intersector();
            for(int j=1;j<=inter.NbPoints();j++){
                var p=results.Point(j);double t=p.ParamOnFirst();
                if(double.IsFinite(t)&&!cuts.Any(u=>Math.Abs(t-u)<1e-7))cuts.Add(t);
            }
            GC.KeepAlive(inter);
        }
        foreach(var target in targets){
            if(TypeOf(target)==2)continue;
            if(ExactSketchCurve(target)){
                using var curve=SketchCurve(target);Intersect(curve);continue;
            }
            var p=ShapePath(target);
            for(int i=0;i<p.Count-(OpenPath(target)?1:0);i++){
                var a=p[i];var b=p[(i+1)%p.Count];double length=Length2D(a,b);
                if(length<1e-8)continue;
                using var line=Straight(a,b);
                using var segment=new Geom2d_TrimmedCurve(line,0,length);
                Intersect(segment);
            }
        }
        cuts.Sort();return cuts;
    }
    static SplineNet ClipNet(Item o,double from,double to){
        using var curve=Net(o).Native();
        curve.Segment(from,to);
        PathD poles=[];var weights=new double[curve.NbPoles()];
        for(int i=1;i<=weights.Length;i++){
            var p=curve.Pole(i);poles.Add(new(p.X(),p.Y()));weights[i-1]=curve.Weight(i);
        }
        return new(poles,weights);
    }
    static SplineNet AppendNet(SplineNet a,SplineNet b){
        double scale=a.Weights[^1]/b.Weights[0];
        return new(new PathD(a.Poles.Concat(b.Poles.Skip(1))),[..a.Weights,..b.Weights.Skip(1).Select(w=>w*scale)]);
    }
    static Item SubCurve(Item o,Geom2d_Curve curve,double start,double end){
        if(CurveOf(o)==CurveType.Spline){
            double last=curve.LastParameter();
            if(start>=last)start-=last;
            if(end>last+1e-8)return AppendNet(ClipNet(o,start,last),ClipNet(o,0,end-last)).ToItem(false);
            return ClipNet(o,start,Math.Min(last,end)).ToItem(false);
        }
        if(CurveOf(o)==CurveType.Ellipse){
            return new(o){["closed"]=0,["start"]=start%Math.Tau,["sweep"]=end-start};
        }
        return CurveItem([NativePoint(curve,start),NativePoint(curve,(start+end)/2),NativePoint(curve,end)],false,CurveType.Arc);
    }
    static Item ExtendSpline(Item o,bool first,IEnumerable<Item> targets){
        var net=Net(o);var a=first?net.Poles[0]:net.Poles[^1];var b=first?net.Poles[1]:net.Poles[^2];
        if(Length2D(a,b)<1e-8)throw new InvalidOperationException("Задайте ненулева допирателна.");
        using var line=Straight(a,Mix(a,b,-1));
        double t=Crossings(line,targets).FirstOrDefault(t=>t>1e-6);
        if(t==0)throw new InvalidOperationException("Няма пресичане по допирателната.");
        var p=NativePoint(line,t);
        SplineNet StraightSpan(PointD x,PointD y)=>new([x,Mix(x,y,1d/3),Mix(x,y,2d/3),y],[1,1,1,1]);
        return (first?AppendNet(StraightSpan(p,a),net):AppendNet(net,StraightSpan(a,p))).ToItem(false);
    }
    static List<Item> CutMath(Item o,PointD click,bool extend,IEnumerable<Item> targets){
        using var curve=SketchCurve(o);
        var p=ToNative(click);using var project=new Geom2dAPI_ProjectPointOnCurve(in p,curve);
        if(project.NbPoints()==0)throw new InvalidOperationException("Изберете точка върху кривата.");
        double hit=project.LowerDistanceParameter(),a=curve.FirstParameter(),b=curve.LastParameter();
        const double eps=1e-7;
        if(extend){
            if(!OpenPath(o))throw new InvalidOperationException("Затворена крива няма свободен край.");
            bool first=hit<(a+b)/2;
            if(CurveOf(o)==CurveType.Spline)return [ExtendSpline(o,first,targets)];
            using var basis=((Geom2d_TrimmedCurve)curve).BasisCurve();
            var beyond=Crossings(basis,targets).Select(t=>a+((t-a)%Math.Tau+Math.Tau)%Math.Tau)
                .Where(t=>t>b+eps&&t<a+Math.Tau-eps).ToArray();
            if(beyond.Length==0)throw new InvalidOperationException("Няма пресечна точка за удължаване.");
            return [SubCurve(o,basis,first?beyond.Max()-Math.Tau:a,first?b:beyond.Min())];
        }
        var cuts=Crossings(curve,targets);
        if(!OpenPath(o)){
            if(cuts.Any(s=>s<=a+eps))cuts.RemoveAll(t=>t>=b-eps);
            if(cuts.Count<2)throw new InvalidOperationException("За затворен контур са нужни поне две пресичания.");
            double start=cuts.FirstOrDefault(t=>t>hit,cuts[0]);
            double end=cuts.LastOrDefault(t=>t<=hit,cuts[^1]);
            if(end<=start)end+=b-a;
            return [SubCurve(o,curve,start,end)];
        }
        cuts.RemoveAll(t=>t<=a+eps||t>=b-eps);
        if(cuts.Count==0)throw new InvalidOperationException("Няма вътрешна пресечна точка.");
        var parts=new List<Item>();
        double left=cuts.LastOrDefault(t=>t<hit,a),right=cuts.FirstOrDefault(t=>t>=hit,b);
        if(left>a)parts.Add(SubCurve(o,curve,a,left));
        if(right<b)parts.Add(SubCurve(o,curve,right,b));
        return parts;
    }
    bool CutCurveAt(Point at,bool extend,double nearest){
        int index=-1;
        var mouse=World(at);PointD click=new(mouse.X,mouse.Y);
        for(int i=0;i<doc.list.Count;i++){
            var o=doc.list[i];if(!ExactSketchCurve(o))continue;
            using var curve=SketchCurve(o);
            var p=ToNative(click);using var projection=new Geom2dAPI_ProjectPointOnCurve(in p,curve);
            if(projection.NbPoints()==0)continue;
            double distance=Math.Pow(projection.LowerDistance()*scale,2);
            if(distance<nearest){nearest=distance;index=i;}
        }
        if(index<0)return false;
        if(OwnerLocked(index)||doc.Links.Any(l=>l.Uses(index)))throw new InvalidOperationException("Отключете кривата и отстранете връзките ѝ.");
        var original=doc.list[index];
        var pieces=CutMath(original,click,extend,doc.list.Where(o=>o!=original));
        if(pieces.Count==0||pieces.Any(o=>!Valid(o)))throw new InvalidOperationException("Невалиден участък.");
        foreach(var piece in pieces)if(original.ContainsKey("guide"))piece["guide"]=1;
        if(original.TryGetValue("uid",out var id))pieces[0]["uid"]=id;
        Push();doc.list[index]=pieces[0];doc.list.AddRange(pieces.Skip(1));Choose(0,index);return true;
    }
}
