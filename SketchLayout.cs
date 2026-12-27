using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    // All layout distances are in sketch coordinates, independent of the camera.
    readonly record struct SpanMM(double Start,double End){
        public double Center=>(Start+End)/2;
        public double Size=>End-Start;
        public double At(int side)=>side<0?Start:side>0?End:Center;
    }
    static SpanMM SketchSpan(Item item,bool x){
        string key=x?"x":"y";
        double origin=item[key];
        switch(TypeOf(item)){
            case 9:
                var values=CurvePoints(item).Select(p=>x?p.x:p.y).ToArray();
                return new(values.Min(),values.Max());
            case 1:return new(origin-item["d"]/2,origin+item["d"]/2);
            case 2:case 6:
                double end=item[key+"2"];return new(Math.Min(origin,end),Math.Max(origin,end));
            case 3:
                double half=item[x?"w":"h"]/2;return new(origin-half,origin+half);
            case 4:return new(origin,origin+item[x?"w":"h"]);
            case 5:
                double lo=double.MaxValue,hi=double.MinValue;
                void Include(double p){lo=Math.Min(lo,p);hi=Math.Max(hi,p);}
                for(int i=0;i<CornerCount(item);i++){
                    var (vx,vy,direction,q)=AtVertex(item,i);
                    double p=x?vx:vy,dir=direction-(x?0:Math.PI/2);
                    var (r,a,b)=Existing(item,i);
                    if(a>0){
                        Include(p+a*Math.Sin(dir-q));Include(p-b*Math.Sin(dir+q));
                    }else if(r>0){
                        double sweep=item.GetValueOrDefault("s"+i);
                        double halfArc=sweep>0?Math.Min(q,sweep*Math.PI/360):q;
                        double center=p-r*Math.Cos(q-halfArc)/Math.Cos(q)*Math.Cos(dir);
                        Include(center+r*Math.Cos(dir-halfArc));Include(center+r*Math.Cos(dir+halfArc));
                        if(Math.Abs(Math.IEEERemainder(dir,Math.Tau))<=halfArc)Include(center+r);
                        if(Math.Abs(Math.IEEERemainder(dir-Math.PI,Math.Tau))<=halfArc)Include(center-r);
                    }else Include(p);
                }
                return new(lo,hi);
            default:throw new InvalidOperationException("Неподдържан елемент.");
        }
    }
    void ShiftBy(Item item,bool x,double delta){
        if(Math.Abs(delta)<1e-10)return;
        if(FullFold(item)){
            if(x==AlongX(item))return;
            double offset=item[PositionKey(item)]+delta;
            if(offset<0||offset>FoldLimit(item))throw new InvalidOperationException("Сгъвката излиза извън листа.");
            PlaceFold(item,!x,offset);return;
        }
        string k=x?"x":"y";
        item[k]+=delta;
        if(item.ContainsKey(k+"2"))item[k+"2"]+=delta;
    }
    bool SameKind=>Selected!=null&&group.All(i=>TypeOf(doc.list[i])==TypeOf(Selected)&&
        (TypeOf(Selected)!=9||CurveOf(doc.list[i])==CurveOf(Selected)));
    bool HasFolds=>group.Any(i=>FullFold(doc.list[i]));
    bool ParallelFolds=>FullFold(Selected)&&group.All(i=>FullFold(doc.list[i])&&AlongX(doc.list[i])==AlongX(Selected));
    bool GroupWritable=>group.Skip(1).All(i=>!OwnerLocked(i));
    void ApplyLayout(Action<List<Item>> arrange){
        if(!Multi||!GroupWritable)return;
        var items=group.Select(i=>new Item(doc.list[i])).ToList();
        try{arrange(items);}
        catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
        var trial=CopyItems(doc.list);
        for(int i=1;i<group.Count;i++)trial[group[i]]=items[i];
        if(!ResolveSketch(trial,doc.Links,group,true))return;
        Choose(0,sel,group);
    }
    void MatchShape(){
        if(!SameKind)return;
        ApplyLayout(items=>{
            var source=items[0];
            foreach(var item in items.Skip(1)){
                if(TypeOf(source)==2){
                    foreach(var k in new[]{"a","bendRadius","direction"})item[k]=source.GetValueOrDefault(k,1);
                    continue;
                }
                double cx=SketchSpan(item,true).Center,cy=SketchSpan(item,false).Center;
                // Keep identity and location separate from the copied geometry.
                bool ShapeKey(string key)=>key is "x" or "y" or "x2" or "y2" or "w" or "h" or "d" or "r" or "n"
                    ||key is "curve" or "count" or "closed"||key.StartsWith("px")||key.StartsWith("py")
                    ||IsCornerKey(key)||key.StartsWith('s')&&int.TryParse(key.AsSpan(1),out _);
                foreach(var k in item.Keys.Where(ShapeKey).ToArray())item.Remove(k);
                foreach(var (k,v) in source)if(ShapeKey(k))item[k]=v;
                ShiftBy(item,true,cx-SketchSpan(item,true).Center);
                ShiftBy(item,false,cy-SketchSpan(item,false).Center);
            }
        });
    }
    void AlignGroup(bool x,int side){
        if(HasFolds)return;
        ApplyLayout(items=>{
            double target=SketchSpan(items[0],x).At(side);
            foreach(var item in items.Skip(1))ShiftBy(item,x,target-SketchSpan(item,x).At(side));
        });
    }
    void SpaceGroup(bool x,double gap,bool centers){
        if(!double.IsFinite(gap)||gap<0||centers&&gap==0)return;
        if(HasFolds&&(!ParallelFolds||x==AlongX(Selected)||gap==0))return;
        ApplyLayout(items=>{
            var order=items.OrderBy(o=>SketchSpan(o,x).Center).ToList();
            int origin=order.IndexOf(items[0]);
            double cross=SketchSpan(items[0],!x).Center;
            foreach(int sign in new[]{-1,1}){
                for(int i=origin+sign;i>=0&&i<order.Count;i+=sign){
                    var current=order[i];
                    var prev=SketchSpan(order[i-sign],x);
                    var span=SketchSpan(current,x);
                    double distance=centers?gap:gap+(prev.Size+span.Size)/2;
                    ShiftBy(current,x,prev.Center+sign*distance-span.Center);
                    ShiftBy(current,!x,cross-SketchSpan(current,!x).Center);
                }
            }
        });
    }
}
