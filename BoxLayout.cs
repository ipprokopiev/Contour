using Clipper2Lib;
using Bend=MetalModel.Bend;
using Item=System.Collections.Generic.Dictionary<string,double>;

// All panels share the inner tangency lines of the bends around the floor. The masks
// partition the original blank, so a hole crossing a bend stays a single cut.
sealed class BoxLayout {
    readonly PathsD across=[],sides=[];
    readonly bool relieved;
    readonly Dictionary<int,PathD> zones=[];
    public PathD Zone(int id)=>zones.GetValueOrDefault(id);
    readonly double left,right,top,bottom;
    public double BaseX=>(left+right)/2;
    public double BaseY=>(top+bottom)/2;
    readonly bool[] walls;
    public bool HasWall(int side)=>walls[side-1];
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
        if(relieved){
            foreach(var strip in PartBody.Strips(new PathsD{Boundary(sheet)}))yield return strip;
            yield break;
        }
        foreach(var panel in across.Concat(sides))
            foreach(var p in Clipper.Intersect(new PathsD{sheet},new PathsD{panel},FillRule.NonZero,4))
                yield return p;
    }
    public BoxLayout(Sheet doc,List<Bend> horizontal,List<Bend> vertical){
        var m=doc.metal;
        (Bend[] Low,Bend[] High) Chains(List<Bend> bends,double length,double? floor){
            bends.Sort((a,b)=>a.Offset.CompareTo(b.Offset));
            double end=0;
            foreach(var b in bends){
                double half=b.Width(m)/2;
                if(half<=0)throw new InvalidOperationException("Подгъвът изисква положителна добавка BA.");
                if(b.Offset<=half||length-b.Offset<=half)
                    throw new InvalidOperationException($"Преместете сгъвка {b.Index} навътре, за да остане място за стената.");
                if(b.Offset-half<end)
                    throw new InvalidOperationException($"Зоната на сгъвка {b.Index} се застъпва със съседната.");
                end=b.Offset+half;
            }
            // Walk from the floor outwards on each side. The reference edge
            // determines a lone wall, not the order of the bends in a chain.
            int split=bends.TakeWhile(b=>b.Offset<=(floor??length/2)).Count();
            if(floor.HasValue&&floor>0&&floor<length&&!bends.Any(b=>Math.Abs(b.Offset-floor.Value)<=b.Width(m)/2))
                return (bends.Take(split).Reverse().ToArray(),bends.Skip(split).ToArray());
            if(bends.Count==1){
                if(doc.list[bends[0].Index-1].TryGetValue("fromEnd",out var side))split=side==1?0:1;
            }else if(split==0||split==bends.Count){
                bool sameEdge=bends.All(b=>doc.list[b.Index-1].GetValueOrDefault("fromEnd",-1)==(split==0?1:0));
                if(!sameEdge)split=Enumerable.Range(1,bends.Count-1).MaxBy(i=>
                    bends[i].Offset-bends[i-1].Offset-(bends[i].Width(m)+bends[i-1].Width(m))/2);
            }
            return (bends.Take(split).Reverse().ToArray(),bends.Skip(split).ToArray());
        }
        var (upper,lower)=Chains(horizontal,doc.h,m.FloorY);
        var (west,east)=Chains(vertical,doc.w,m.FloorX);
        walls=[upper.Length>0,lower.Length>0,west.Length>0,east.Length>0];
        static Bend? Root(Bend[] chain)=>chain.Length==0?null:chain[0];
        var t=Root(upper);var b=Root(lower);var l=Root(west);var r=Root(east);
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
        void Flange(Bend[] chain,bool alongX,bool high){
            if(chain.Length==0)return;
            var f=chain[0];
            var set=alongX?across:sides;
            double root=alongX?(high?bottom:top):(high?right:left);
            double a=alongX?left:top,z=alongX?right:bottom;
            double outer=high?(alongX?doc.h:doc.w):0;
            double width=f.Width(m),lip=root+(high?width:-width);
            (double Ramp,double Reach,double Return) Relief(Bend[] neighbor,double room,bool farEnd){
                if(Root(neighbor) is not {} n||Math.Abs(Math.Abs(f.Angle)-Math.PI/2)>1e-6||
                   Math.Abs(n.Angle-f.Angle)>1e-6)return (0,0,0);
                bool highY=alongX?high:farEnd,highX=alongX?farEnd:high;
                var seam=m.Corner((highY?2:0)+(highX?1:0));
                double gap=seam?.Gap??Math.Min(.2,m.Thickness*.1);
                double inner=seam==null?Math.Max(0,n.Radius-gap):n.Radius-gap;
                // A plain wall caps the ends of the wall carrying a return.
                bool plain=chain.Length==1,adjacentPlain=neighbor.Length==1;
                bool cover=seam?.Joint switch{"X"=>alongX,"Y"=>!alongX,_=>plain==adjacentPlain?alongX:plain};
                double reach=seam?.Joint=="Weld"?n.Radius-gap/Math.Sqrt(2):cover?n.Radius+m.Thickness:inner;
                if(seam!=null&&reach>room+.0001)throw new InvalidOperationException("Няма достатъчно материал за покриване на стената.");
                reach=Math.Min(room,reach);
                double rim=reach;
                if(!cover&&chain.Length>1&&neighbor.Length>1&&
                   Math.Abs(neighbor[1].Angle-n.Angle)<1e-6&&Math.Abs(chain[1].Angle-f.Angle)<1e-6){
                    // Opposing returns meet at a butt joint. End one at the
                    // inner edge of the adjacent lip, leaving the seam gap.
                    var turn=neighbor[1];
                    double length=alongX?doc.w:doc.h;
                    double tail=(turn.Offset<n.Offset?turn.Offset:length-turn.Offset)-turn.Width(m)/2;
                    rim=Math.Min(reach,n.Radius-turn.Radius-tail-gap);
                }
                if(chain.Length>1&&chain[1].Hem&&Math.Sign(chain[1].Angle)==Math.Sign(f.Angle))
                    rim=Math.Min(rim,n.Radius-gap);
                return (Math.Min(room,Math.Min(width*.75,Math.Min(inner,reach))),reach,rim);
            }
            var low=Relief(alongX?west:upper,a,false);
            var far=Relief(alongX?east:lower,(alongX?doc.w:doc.h)-z,true);
            if(z+far.Reach-a+low.Reach<.001||z+far.Ramp-a+low.Ramp<.001)
                throw new InvalidOperationException("Фугата е твърде голяма за стената.");
            PointD P(double u,double v)=>alongX?new(v,u):new(u,v);
            Panel(set,P(root,a),P(root,z),P(lip,z+far.Ramp),P(lip,a-low.Ramp));
            zones[f.Index]=set[^1];
            double sign=high?1:-1;
            void Strip(double start,double stop,double min,double max){
                if(Math.Abs(stop-start)<1e-9)return;
                Panel(set,P(start,min),P(start,max),P(stop,max),P(stop,min));
            }
            double endWall=chain.Length==1?outer:chain[1].Offset-sign*chain[1].Width(m)/2;
            bool Paired(Bend[] neighbor)=>f.Hem&&neighbor.Length>0&&neighbor[0].Angle==f.Angle;
            bool cutLow=Paired(alongX?west:upper),cutFar=Paired(alongX?east:lower);
            if(cutLow||cutFar){
                double tail=Math.Abs(endWall-lip),u=a+(cutLow?tail:0),v=z-(cutFar?tail:0);
                if(v-u<.001)throw new InvalidOperationException("Съседните подгъви са твърде дълги.");
                Panel(set,P(lip,a),P(lip,z),P(endWall,v),P(endWall,u));
            }else Strip(lip,endWall,a-low.Reach,z+far.Reach);
            if(chain.Length==1)return;
            double min=a-low.Return,max=z+far.Return;
            if(max-min<.001)throw new InvalidOperationException("Няма място за борда. Намалете ширината на съседните бордове.");
            Strip(endWall,outer,min,max);
            foreach(var turn in chain.Skip(1)){
                double half=turn.Width(m)/2;
                zones[turn.Index]=[P(turn.Offset-half,min),P(turn.Offset-half,max),
                    P(turn.Offset+half,max),P(turn.Offset+half,min)];
            }
        }
        Flange(upper,true,false);Flange(lower,true,true);
        Flange(west,false,false);Flange(east,false,true);
        PathsD cuts=[];
        for(int i=0;i<4;i++){
            bool highX=i%2==1,highY=i>=2;
            if(m.Corner(i) is not {} seam||!walls[highX?3:2]||!walls[highY?1:0])continue;
            seam.Validate();
            if(seam.Shape=="Auto")continue;
            if(seam.Size*2>=right-left||(seam.SizeY??seam.Size)*2>=bottom-top)
                throw new InvalidOperationException("Освобождаването е твърде голямо за дъното.");
            cuts.Add(seam.Cut(highX?right:left,highY?bottom:top));
        }
        if(cuts.Count>0){
            relieved=true;
            PathsD Trim(PathsD paths)=>Clipper.Difference(paths,cuts,FillRule.NonZero,4);
            across=Trim(across);sides=Trim(sides);
            foreach(var id in zones.Keys.ToArray()){
                var trimmed=Trim(new PathsD{zones[id]});
                if(trimmed.Count!=1)throw new InvalidOperationException("Освобождаването прекъсва сгъвката.");
                zones[id]=trimmed[0];
            }
            if(Clipper.Union(across,sides,FillRule.NonZero,4).Count!=1)
                throw new InvalidOperationException("Намалете размера на освобождаването.");
        }
    }
}

partial class Contour {
    (List<Bend> Across,List<Bend> Sides) ActiveFolds(){
        List<Bend> across=[],sides=[];
        for(int i=0;i<doc.list.Count;i++){
            var o=doc.list[i];
            if(TypeOf(o)!=2||o["a"]==0||AwaitingAxis&&o==Selected)continue;
            if(!FullFold(o))throw new InvalidOperationException($"Сгъвка {i+1} е свободна линия. Заменете я със сгъвка по X или Y.");
            var b=new Bend(o[PositionKey(o)],BendSign(o)*o["a"]*Math.PI/180,o["bendRadius"],i+1);
            if(!b.Valid)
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
