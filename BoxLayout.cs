using Clipper2Lib;
using Bend=MetalModel.Bend;
using Item=System.Collections.Generic.Dictionary<string,double>;

// All panels share the inner tangency lines of the four bends. The masks
// partition the original blank, so a hole crossing a bend stays a single cut.
sealed class BoxLayout {
    readonly PathsD across=[],sides=[];
    readonly Dictionary<int,PathD> zones=[];
    public PathD Zone(int id)=>zones.GetValueOrDefault(id);
    readonly double left,right,top,bottom;
    public double BaseX=>(left+right)/2;
    public double BaseY=>(top+bottom)/2;
    public PathsD Clip(PathsD blank,bool alongX)=>
        Clipper.Intersect(blank,alongX?across:sides,FillRule.NonZero,4);
    public bool Interior(double x,double y,double x2,double y2)=>
        Math.Abs(x-x2)<.00001&&
        (Math.Abs(x-left)<.00011&&left>0||Math.Abs(x-right)<.00011&&hasRight)&&
        Math.Min(y,y2)>=top-.00011&&Math.Max(y,y2)<=bottom+.00011;
    readonly bool hasRight;
    public PathD Boundary(PathD sheet){
        var all=Clipper.Union(across,sides,FillRule.NonZero,4);
        var paths=Clipper.Intersect(new PathsD{sheet},all,FillRule.NonZero,4);
        return paths.MaxBy(p=>Math.Abs(Clipper.Area(p)))??sheet;
    }
    // Clip convex pieces separately for OpenGL's convex polygon fill.
    public IEnumerable<PathD> Panels(PathD sheet){
        foreach(var panel in across.Concat(sides))
            foreach(var p in Clipper.Intersect(new PathsD{sheet},new PathsD{panel},FillRule.NonZero,4))
                yield return p;
    }
    public BoxLayout(Sheet doc,List<Bend> horizontal,List<Bend> vertical){
        var m=doc.metal;
        (Bend? Low,Bend? High) Sort(List<Bend> bends,double length){
            if(bends.Count>2)throw new InvalidOperationException("За кутия използвайте до две активни сгъвки по X и две по Y.");
            bends.Sort((a,b)=>a.Offset.CompareTo(b.Offset));
            foreach(var b in bends){
                if(b.Offset<=b.Width(m)/2||length-b.Offset<=b.Width(m)/2)
                    throw new InvalidOperationException($"Преместете сгъвка {b.Index} навътре, за да остане място за стената.");
            }
            if(bends.Count==2)return (bends[0],bends[1]);
            var one=bends[0];
            // Files created before edge references were added use the nearer edge.
            bool high=doc.list[one.Index-1].TryGetValue("fromEnd",out var side)?side==1:one.Offset>length/2;
            return high?(null,one):(one,null);
        }
        var (t,b)=Sort(horizontal,doc.h);
        var (l,r)=Sort(vertical,doc.w);
        left=l is {} L?L.Offset+L.Width(m)/2:0;
        right=r is {} R?R.Offset-R.Width(m)/2:doc.w;
        top=t is {} T?T.Offset+T.Width(m)/2:0;
        bottom=b is {} B?B.Offset-B.Width(m)/2:doc.h;
        hasRight=r.HasValue;
        if(right-left<.001||bottom-top<.001)
            throw new InvalidOperationException("Зоните на сгъване се застъпват. Увеличете разстоянието между срещуположните стени.");
        void Panel(PathsD set,PointD a,PointD b,PointD c,PointD d){
            PathD path=[a,b,c,d];
            if(!Clipper.IsPositive(path))path.Reverse();
            set.Add(path);
        }
        Panel(across,new(left,top),new(right,top),new(right,bottom),new(left,bottom));
        // A tapered relief separates the bend zones. At a square corner the
        // X wall covers the cut edge of the Y wall, with a small seam clearance.
        void Flange(Bend? fold,bool alongX,bool high){
            if(fold is not {} f)return;
            var set=alongX?across:sides;
            double root=alongX?(high?bottom:top):(high?right:left);
            double a=alongX?left:top,z=alongX?right:bottom;
            double outer=high?(alongX?doc.h:doc.w):0;
            double width=f.Width(m),lip=root+(high?width:-width);
            (double Ramp,double Reach) Relief(Bend? adjacent,double room){
                if(adjacent is not {} n||Math.Abs(Math.Abs(f.Angle)-Math.PI/2)>1e-6||
                   Math.Abs(n.Angle-f.Angle)>1e-6)return (0,0);
                double gap=Math.Min(.2,m.Thickness*.1);
                double inner=Math.Max(0,n.Radius-gap);
                double reach=alongX?n.Radius+m.Thickness:inner;
                return (Math.Min(room,Math.Min(width*.75,inner)),Math.Min(room,reach));
            }
            var low=Relief(alongX?l:t,a);
            var far=Relief(alongX?r:b,(alongX?doc.w:doc.h)-z);
            PointD P(double u,double v)=>alongX?new(v,u):new(u,v);
            Panel(set,P(root,a),P(root,z),P(lip,z+far.Ramp),P(lip,a-low.Ramp));
            zones[f.Index]=set[^1];
            Panel(set,P(lip,a-low.Reach),P(lip,z+far.Reach),P(outer,z+far.Reach),P(outer,a-low.Reach));
        }
        Flange(t,true,false);Flange(b,true,true);
        Flange(l,false,false);Flange(r,false,true);
    }
}

partial class Contour {
    (List<Bend> Across,List<Bend> Sides) ActiveFolds(){
        List<Bend> across=[],sides=[];
        for(int i=0;i<doc.list.Count;i++){
            var o=doc.list[i];
            if(TypeOf(o)!=2||o["a"]==0||AwaitingAxis&&o==Selected)continue;
            if(!FullFold(o))throw new InvalidOperationException($"Сгъвка {i+1} е свободна линия. Заменете я със сгъвка по X или Y.");
            var b=new Bend(o[PositionKey(o)],BendSign(o)*o["a"]*Math.PI/180,o.GetValueOrDefault("bendRadius",doc.metal.Radius),i+1);
            if(!(Math.Abs(b.Angle)<Math.PI&&b.Radius>0))
                throw new InvalidOperationException($"Сгъвка {b.Index} изисква радиус над 0 и ъгъл под 180°.");
            (AlongX(o)?across:sides).Add(b);
        }
        return (across,sides);
    }
    BoxLayout FlatBox(){
        if(doc.metal==null)return null;
        try{
            var (h,v)=ActiveFolds();
            return h.Count>0&&v.Count>0?new BoxLayout(doc,h,v):null;
        }catch(InvalidOperationException){return null;} // Keep the draft editable. 3D shows the validation message.
    }
    PathD SheetPath(){
        var fields=doc.Fields();
        if(!CornerMode&&!fields.Keys.Any(IsCornerKey))return [new(0,0),new(doc.w,0),new(doc.w,doc.h),new(0,doc.h)];
        return new(Outline(fields,-1).Select(p=>new PointD((p.X-ox)/scale,(p.Y-oy)/scale)));
    }
    PointF[] ToScreen(PathD path)=>path.Select(p=>ScreenPt(p.x,p.y)).ToArray();
    PointF[] FlatSheet(BoxLayout box){
        if(box!=null){
            var sheet=SheetPath();
            foreach(var panel in box.Panels(sheet))view.PathGL(9,Color.White,ToScreen(panel));
            return ToScreen(box.Boundary(sheet));
        }
        var contour=Outline(doc.Fields(),-1);
        view.PathGL(9,Color.White,contour);
        return contour;
    }
    PointF[] FoldContour(Item fold,BoxLayout box,PointF[] outline){
        // A full line can intersect the neighbouring flange too. Only the
        // tapered part belonging to this fold carries its centre line.
        if(box?.Zone(doc.list.IndexOf(fold)+1) is not {} zone)return outline;
        var pieces=Clipper.Intersect(new PathsD{SheetPath()},new PathsD{zone},FillRule.NonZero,4);
        return pieces.Count>0?ToScreen(pieces[0]):[ScreenPt(fold["x"],fold["y"])];
    }
}
