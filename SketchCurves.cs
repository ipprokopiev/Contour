using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    enum CurveType { Polyline,Arc,Ellipse,Spline,Text,Projection,Offset }
    static CurveType CurveOf(Item o)=>(CurveType)o.GetValueOrDefault("curve");
    static bool ClosedCurve(Item o)=>o.GetValueOrDefault("closed")==1;
    static bool OpenPath(Item o)=>TypeOf(o) is 2 or 6||TypeOf(o)==9&&!ClosedCurve(o);
    static string ShapeName(Item o)=>TypeOf(o)!=9?names[TypeOf(o)]:CurveOf(o) switch{
        CurveType.Arc=>"Дъга",CurveType.Ellipse=>"Елипса",CurveType.Spline=>"Сплайн",
        CurveType.Text=>"Текст",CurveType.Projection=>"Проекция",CurveType.Offset=>"Отместване",_=>"Контур"
    };
    static double Length2D(PointD a,PointD b)=>Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y));
    static PointD Mix(PointD a,PointD b,double t)=>new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t);
    static Item CurveItem(IEnumerable<PointD> source,bool closed,CurveType kind=CurveType.Polyline){
        PathD pts=[];
        foreach(var p in source)if(pts.Count==0||Length2D(pts[^1],p)>.00001)pts.Add(p);
        if(closed&&pts.Count>1&&Length2D(pts[^1],pts[0])<.00001)pts.RemoveAt(pts.Count-1);
        if(pts.Count<(closed?3:2)||pts.Count>10000)throw new InvalidOperationException("Проверете точките на контура.");
        var start=pts[0];
        Item o=new(){{"t",9},{"x",start.x},{"y",start.y},{"curve",(int)kind},{"closed",closed?1:0},{"count",pts.Count}};
        for(int i=1;i<pts.Count;i++){o["px"+i]=pts[i].x-start.x;o["py"+i]=pts[i].y-start.y;}
        if(!ValidCurve(o))throw new InvalidOperationException("Изберете три различни точки извън една права.");
        return o;
    }
    static Item EllipseItem(PointD center,double w,double h)=>new(){{"t",9},{"x",center.x},{"y",center.y},{"w",w},{"h",h},{"curve",2},{"closed",1}};
    static bool ValidCurve(Item o){
        if(CurveOf(o)==CurveType.Ellipse)return o.GetValueOrDefault("w")>0&&o.GetValueOrDefault("h")>0&&
            (ClosedCurve(o)||o.GetValueOrDefault("sweep") is >0 and <Math.Tau);
        if(CurveOf(o)==CurveType.Spline&&o.Any(k=>k.Key.StartsWith("wt")&&!(k.Value>0&&k.Value<=1e6)))return false;
        double n=o.GetValueOrDefault("count");
        if(n%1!=0||n<(ClosedCurve(o)?3:2)||n>10000)return false;
        for(int i=1;i<n;i++)if(!o.ContainsKey("px"+i)||!o.ContainsKey("py"+i))return false;
        return CurveOf(o)!=CurveType.Arc||n==3&&!ClosedCurve(o)&&Math.Abs(o["px1"]*o["py2"]-o["py1"]*o["px2"])>1e-8;
    }
    static PathD ControlsOf(Item o){
        double x=o["x"],y=o["y"];
        PathD pts=[new(x,y)];
        if(CurveOf(o)==CurveType.Ellipse)return pts;
        for(int i=1;i<o.GetValueOrDefault("count");i++)pts.Add(new(x+o["px"+i],y+o["py"+i]));
        return pts;
    }
    static PathD SplinePath(PathD pts,bool closed){
        PathD result=[];
        PointD P(int i)=>pts[closed?(i+pts.Count)%pts.Count:Math.Clamp(i,0,pts.Count-1)];
        for(int i=0;i<pts.Count-(closed?0:1);i++){
            var a=P(i-1);var b=P(i);var c=P(i+1);var d=P(i+2);
            for(int j=0;j<20;j++){
                double t=j/20d;
                double V(double p,double q,double r,double s)=>q+.5*t*(r-p+t*(2*p-5*q+4*r-s+t*(3*(q-r)+s-p)));
                result.Add(new(V(a.x,b.x,c.x,d.x),V(a.y,b.y,c.y,d.y)));
            }
        }
        if(!closed)result.Add(pts[^1]);return result;
    }
    static PathD CurvePoints(Item o){
        var pts=ControlsOf(o);
        switch(CurveOf(o)){
            case CurveType.Arc:
                var arc=OutlineForPicking([new(pts[0],pts[2],"arc",pts[1])]);arc.Add(pts[2]);return arc;
            case CurveType.Ellipse:case CurveType.Spline:return SampleExact(o);
            default:return pts;
        }
    }
    static List<Segment> CurveEdges(Item o,string key){
        if(CurveOf(o)==CurveType.Arc){
            var v=ControlsOf(o);return [new(v[0],v[2],key,v[1])];
        }
        var p=CurvePoints(o);List<Segment> edges=[];
        if(CurveOf(o) is CurveType.Ellipse or CurveType.Spline)
            return [new(p[0],ClosedCurve(o)?p[0]:p[^1],key+".edge0",Exact:o)];
        for(int i=0;i<p.Count-(ClosedCurve(o)?0:1);i++)edges.Add(new(p[i],p[(i+1)%p.Count],key+".edge"+i));
        return edges;
    }
    static PathD ShapePath(Item o){
        if(TypeOf(o)==9)return CurvePoints(o);
        if(TypeOf(o) is 2 or 6)return [new(o["x"],o["y"]),new(o["x2"],o["y2"])];
        var shape=new Item(o);shape.Remove("guide");
        return OutlineForPicking(Profiles(new(SketchPlane.Principal(0,1,1),1,1,[shape],1,false,new())).Single());
    }
    void EditCurvePoints(Item item){
        var points=ControlsOf(item);
        SoftButton button=null;
        button=ActionButton("Редактирай точки ▾","",216,()=>{
            var menu=new ContextMenuStrip{Font=Ui(14)};
            for(int i=0;i<points.Count;i++){
                int index=i;var p=points[i];
                menu.Items.Add($"{i+1}    X {Num(p.x)}    Y {Num(p.y)}",null,(_,_)=>{
                    var v=Ask("Точка от кривата",["X (мм)","Y (мм)"],[p.x,p.y],a=>a.All(q=>Math.Abs(q)<1e7));
                    if(v==null)return;
                    var changed=new PathD(points){[index]=new(v[0],v[1])};
                    try{
                        var next=CurveItem(changed,ClosedCurve(item),CurveOf(item));
                        if(next["count"]!=points.Count)throw new InvalidOperationException("Съседните точки трябва да са различни.");
                        Push();foreach(var pair in next)item[pair.Key]=pair.Value;
                        Choose(0,sel);
                    }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
                });
            }
            menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(button,0,button.Height);
        });
        right.Controls.Add(button);
    }
}
