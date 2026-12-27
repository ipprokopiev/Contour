using Clipper2Lib;
using System.Drawing.Drawing2D;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static Item LineItem(PointD a,PointD b)=>new(){{"t",6},{"x",a.x},{"y",a.y},{"x2",b.x},{"y2",b.y}};
    static Item Transformed(Item o,Func<PointD,PointD> map){
        Item result;
        if(TypeOf(o)==1){
            var center=map(new(o["x"],o["y"]));result=new(o){["x"]=center.x,["y"]=center.y};
        }else if(TypeOf(o)==6){
            result=LineItem(map(new(o["x"],o["y"])),map(new(o["x2"],o["y2"])));
        }else if(TypeOf(o)==9&&CurveOf(o)==CurveType.Spline){
            var net=Net(o);
            result=new SplineNet(new PathD(net.Poles.Select(map)),net.Weights).ToItem(ClosedCurve(o));
        }else if(TypeOf(o)==9&&CurveOf(o)==CurveType.Ellipse){
            var e=EllipseOf(o);var c=map(e.Center);var a=map(e.At(0));var b=map(e.At(Math.PI/2));
            result=EllipseItem(c,e.A*2,e.B*2);
            result["rotation"]=Math.Atan2(a.y-c.y,a.x-c.x);
            if(!ClosedCurve(o)){
                bool reverse=(a.x-c.x)*(b.y-c.y)<(a.y-c.y)*(b.x-c.x);
                result["closed"]=0;result["start"]=reverse?-e.Start-e.Sweep:e.Start;result["sweep"]=e.Sweep;
            }
        }else if(TypeOf(o)==9){
            result=CurveItem(ControlsOf(o).Select(map),ClosedCurve(o),CurveOf(o));
        }else result=CurveItem(ShapePath(o).Select(map),!OpenPath(o));
        result.Remove("locked");result.Remove("uid");
        if(o.ContainsKey("guide"))result["guide"]=1;
        return result;
    }
    static PointD MirrorPoint(PointD p,PointD a,PointD b){
        double x=b.x-a.x,y=b.y-a.y,len=x*x+y*y;
        if(len<1e-10)throw new InvalidOperationException("Изберете две различни точки за оста.");
        double u=((p.x-a.x)*x+(p.y-a.y)*y)/len;
        return new(2*(a.x+x*u)-p.x,2*(a.y+y*u)-p.y);
    }
    static PointD TurnPoint(PointD p,PointD center,double angle){
        double x=p.x-center.x,y=p.y-center.y,c=Math.Cos(angle),s=Math.Sin(angle);
        return new(center.x+x*c-y*s,center.y+x*s+y*c);
    }
    IEnumerable<Item> PatternItems(int count,double dx,double dy,PointD? pivot=null){
        for(int i=1;i<count;i++)foreach(int index in CurrentMarks()){
            var o=doc.list[index];
            if(pivot is {} center)yield return Transformed(o,p=>TurnPoint(p,center,dx*i*Math.PI/180));
            else{
                var copy=new Item(o);copy.Remove("uid");copy.Remove("locked");
                ShiftBy(copy,true,dx*i);ShiftBy(copy,false,dy*i);yield return copy;
            }
        }
    }
    static IEnumerable<Item> OffsetItems(Item o,double delta){
        if(TypeOf(o)==1){
            if(o["d"]+2*delta<=0)throw new InvalidOperationException("Отместването премахва кръга.");
            yield return new(){{"t",1},{"x",o["x"]},{"y",o["y"]},{"d",o["d"]+2*delta}};yield break;
        }
        var p=ShapePath(o);
        if(TypeOf(o)==6){
            double len=Length2D(p[0],p[1]);if(len<1e-8)throw new InvalidOperationException("Линия без дължина.");
            PointD Shift(PointD a)=>new(a.x-delta*(p[1].y-p[0].y)/len,a.y+delta*(p[1].x-p[0].x)/len);
            yield return LineItem(Shift(p[0]),Shift(p[1]));yield break;
        }
        if(OpenPath(o))throw new InvalidOperationException("Изберете права линия или затворена фигура.");
        var paths=Clipper.InflatePaths(new PathsD{p},delta,JoinType.Miter,EndType.Polygon,2,5);
        if(paths.Count==0)throw new InvalidOperationException("Отместването премахва контура.");
        foreach(var path in paths)yield return CurveItem(path,true,CurveType.Offset);
    }
    static List<Item> LetterPaths(string text,PointD origin,double height){
        using GraphicsPath path=new();
        using FontFamily family=new("Segoe UI");
        path.AddString(text,family,0,100,new PointF(0,0),StringFormat.GenericTypographic);
        path.Flatten(null,.25f);
        var bounds=path.GetBounds();
        if(bounds.Height<=0)throw new InvalidOperationException("Въведете видими знаци.");
        double factor=height/bounds.Height;
        var pts=path.PathPoints;var kinds=path.PathTypes;
        List<Item> result=[];PathD loop=[];
        for(int i=0;i<pts.Length;i++){
            loop.Add(new(origin.x+(pts[i].X-bounds.Left)*factor,origin.y+(pts[i].Y-bounds.Top)*factor));
            if((kinds[i]&128)==0&&i!=pts.Length-1&&(kinds[i+1]&7)!=0)continue;
            if(loop.Count>=3&&Math.Abs(Clipper.Area(loop))>1e-7)result.Add(CurveItem(loop,true,CurveType.Text));
            loop=[];
        }
        return result;
    }
    void CutLine(Point at,bool extend){
        int index=-1;double nearest=49;
        for(int i=0;i<doc.list.Count;i++){
            var candidate=doc.list[i];if(TypeOf(candidate)!=6)continue;
            var start=ScreenPt(candidate["x"],candidate["y"]);var end=ScreenPt(candidate["x2"],candidate["y2"]);
            double dx=end.X-start.X,dy=end.Y-start.Y;
            double t=Math.Clamp(((at.X-start.X)*dx+(at.Y-start.Y)*dy)/Math.Max(1e-12,dx*dx+dy*dy),0,1);
            double distance=Math.Pow(start.X+t*dx-at.X,2)+Math.Pow(start.Y+t*dy-at.Y,2);
            if(distance<nearest){nearest=distance;index=i;}
        }
        if(CutCurveAt(at,extend,nearest))return;
        if(index<0)throw new InvalidOperationException("Щракнете върху линия или крива.");
        if(OwnerLocked(index)||doc.Links.Any(l=>l.Uses(index)))throw new InvalidOperationException("Линията е заключена или има връзки.");
        var o=doc.list[index];var line=ShapePath(o);var a=line[0];var b=line[1];
        double x=b.x-a.x,y=b.y-a.y,sq=x*x+y*y;
        if(sq<1e-12)throw new InvalidOperationException("Линия без дължина.");
        var m=World(at);double hit=((m.X-a.x)*x+(m.Y-a.y)*y)/sq;
        List<double> cuts=[];
        using var straight=Straight(a,b);
        foreach(var other in doc.list){
            if(other==o||TypeOf(other)==2)continue;
            if(TypeOf(other)==1){
                double u=other["x"]-a.x,v=other["y"]-a.y,t=(u*x+v*y)/sq;
                double z=t*t-(u*u+v*v-other["d"]*other["d"]/4)/sq;
                if(z>=0){cuts.Add(t-Math.Sqrt(z));cuts.Add(t+Math.Sqrt(z));}
                continue;
            }
            if(ExactSketchCurve(other)){
                cuts.AddRange(Crossings(straight,[other]).Select(t=>t/Math.Sqrt(sq)));continue;
            }
            var p=ShapePath(other);
            for(int i=0;i<p.Count-(OpenPath(other)?1:0);i++){
                var c=p[i];var d=p[(i+1)%p.Count];
                double u=d.x-c.x,v=d.y-c.y,det=x*v-y*u;
                if(Math.Abs(det)<1e-10)continue;
                double t=((c.x-a.x)*v-(c.y-a.y)*u)/det,f=((c.x-a.x)*y-(c.y-a.y)*x)/det;
                if(f>=-1e-7&&f<=1+1e-7)cuts.Add(t);
            }
        }
        double lo=0,hi=1;Item extra=null;
        if(extend){
            if(hit<.5)lo=cuts.Where(t=>t< -1e-7).DefaultIfEmpty(0).Max();
            else hi=cuts.Where(t=>t>1+1e-7).DefaultIfEmpty(1).Min();
        }else{
            double l=cuts.Where(t=>t>1e-7&&t<1-1e-7&&t<hit).DefaultIfEmpty(0).Max();
            double r=cuts.Where(t=>t>1e-7&&t<1-1e-7&&t>=hit).DefaultIfEmpty(1).Min();
            if(l>0){hi=l;if(r<1)extra=LineItem(Mix(a,b,r),b);}
            else if(r<1)lo=r;
        }
        if(lo==0&&hi==1)throw new InvalidOperationException("Няма пресечна точка в тази посока.");
        Push();
        foreach(var pair in LineItem(Mix(a,b,lo),Mix(a,b,hi)))o[pair.Key]=pair.Value;
        if(extra!=null){if(o.ContainsKey("guide"))extra["guide"]=1;doc.list.Add(extra);}
        Choose(0,index);
    }
    bool NearPath(PathD path,Point at){
        if(path.Count<2)return false;
        using var g=new GraphicsPath();using var pen=new Pen(Color.Black,14);
        g.AddLines(path.Select(p=>ScreenPt(p.x,p.y)).ToArray());return g.IsOutlineVisible(at,pen);
    }
}
