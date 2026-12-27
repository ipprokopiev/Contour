using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static readonly string[] pinKeys=["x","y","x2","y2","d","w","h","r"];
    static readonly string[] pinNames=["X","Y","X₂","Y₂","Диаметър","Ширина","Височина","Радиус"];
    static bool Projected(Item item)=>item.GetValueOrDefault("projection")==1||TypeOf(item)==9&&CurveOf(item)==CurveType.Projection;
    static IEnumerable<string> Variables(Item item){
        if(FullFold(item)){yield return PositionKey(item);yield break;}
        foreach(var key in pinKeys)if(item.ContainsKey(key))yield return key;
        if(TypeOf(item)==9)foreach(var key in item.Keys)
            if(key.StartsWith("px")||key.StartsWith("py"))yield return key;
    }
    static double[] Residual(List<Item> items,SketchRelation link){
        var a=items[link.A];var b=link.B<0?a:items[link.B];
        var x=Pos(a);var y=Pos(b);var u=VectorOf(a);var v=VectorOf(b);
        static double[] XY(P3 p)=>[p.X,p.Y];
        switch(link.Kind){
            case "pin":return [a[pinKeys[link.Ends]]-link.Value];
            case "horizontal":return [u.Y];
            case "vertical":return [u.X];
            case "equal":return TypeOf(a) switch{
                1=>[a["d"]-b["d"]],4=>[a["w"]-b["w"],a["h"]-b["h"]],
                5=>[a["r"]-b["r"],a["n"]-b["n"]],_=>[u.Length()-v.Length()]};
            case "joint":return XY(Pos(a,(link.Ends&1)!=0)-Pos(b,(link.Ends&2)!=0));
            case "center":return XY(x-y);
            case "middle":return XY(x-y+(u-v)*.5);
            case "distance":return link.Value==0?XY(x-y):[(x-y).Length()-link.Value];
            case "parallel":return [Perp(UnitOf(u)).Dot(v)];
            case "normal":return [UnitOf(u).Dot(v)];
            case "angle":{
                double r=link.Value*Math.PI/180;
                return XY(UnitOf(v)-UnitOf(u)*Math.Cos(r)-Perp(UnitOf(u))*Math.Sin(r));
            }
            case "touch":{
                if(TypeOf(a)==1&&TypeOf(b)==1)return [(x-y).Length()-(a["d"]+b["d"])/2];
                bool line=TypeOf(a)==6;
                return [Math.Abs(Perp(UnitOf(line?u:v)).Dot(x-y))-(line?b:a)["d"]/2];
            }
            case "mirror":{
                var axis=items[link.Axis];var n=Perp(UnitOf(VectorOf(axis)));
                P3 Reflect(P3 p)=>p-n*(2*(p-Pos(axis)).Dot(n));
                var p=Reflect(x)-y;
                bool swap=Math.Abs(Math.Abs(n.X)-Math.Abs(n.Y))<1e-8;
                return TypeOf(a) switch{
                    1=>[p.X,p.Y,a["d"]-b["d"]],
                    4=>[p.X,p.Y,a[swap?"h":"w"]-b["w"],a[swap?"w":"h"]-b["h"],
                        swap?Math.Abs(n.X)-Math.Abs(n.Y):n.X*n.Y],
                    6=>[p.X,p.Y,..XY(Reflect(x+u)-y-v)],_=>XY(p)};
            }
            default:throw new InvalidOperationException("Непозната зависимост.");
        }
    }

    // Sparse elimination keeps independent sketches separate. A coordinate can
    // move if it is free or its reduced row depends on a free coordinate.
    sealed class ConstraintMatrix {
        public readonly List<(int Id,string Key)> Columns=[];
        public readonly HashSet<int> Mobile=[];
        public int Freedom=>Columns.Count-pivots.Count;
        readonly Dictionary<int,(Dictionary<int,double> Row,double Value)> pivots=[];
        readonly Dictionary<(int,string),int> index=[];
        const double eps=1e-7;
        static void Subtract(Dictionary<int,double> row,Dictionary<int,double> other,double factor){
            foreach(var (key,value) in other){
                double next=row.GetValueOrDefault(key)-factor*value;
                if(Math.Abs(next)<eps)row.Remove(key);else row[key]=next;
            }
        }
        void Insert(Dictionary<int,double> row,double value){
            foreach(int k in row.Keys.ToArray()){
                if(!pivots.TryGetValue(k,out var prior)||!row.TryGetValue(k,out double c))continue;
                Subtract(row,prior.Row,c);value-=c*prior.Value;
            }
            if(row.Count==0)return;
            int pivot=row.Keys.MaxBy(k=>Math.Abs(row[k]));
            double scale=row[pivot];value/=scale;
            foreach(int k in row.Keys.ToArray())row[k]/=scale;
            foreach(var (k,prior) in pivots){
                if(!prior.Row.TryGetValue(pivot,out double c))continue;
                Subtract(prior.Row,row,c);pivots[k]=(prior.Row,prior.Value-c*value);
            }
            pivots[pivot]=(row,value);
        }
        public ConstraintMatrix(List<Item> items,List<SketchRelation> links,Func<int,string,bool> held=null){
            for(int i=0;i<items.Count;i++){
                var item=items[i];
                if(Locked(item))continue;
                foreach(string key in Variables(item)){
                    if(held?.Invoke(i,key)==true)continue;
                    index[(i,key)]=Columns.Count;Columns.Add((i,key));
                }
            }
            foreach(var link in links){
                var r=Residual(items,link);
                var rows=r.Select(_=>new Dictionary<int,double>()).ToArray();
                foreach(int i in new[]{link.A,link.B,link.Axis}.Where(i=>i>=0).Distinct()){
                    var item=items[i];
                    foreach(string key in Variables(item)){
                        if(!index.TryGetValue((i,key),out int col))continue;
                        double before=item[key],h=1e-5*Math.Max(1,Math.Abs(before)*.001);
                        try{
                            item[key]=before+h;var plus=Residual(items,link);
                            item[key]=before-h;var minus=Residual(items,link);
                            for(int j=0;j<r.Length;j++){
                                double coefficient=(plus[j]-minus[j])/(2*h);
                                if(Math.Abs(coefficient)>=eps)rows[j][col]=coefficient;
                            }
                        }finally{item[key]=before;}
                    }
                }
                for(int j=0;j<r.Length;j++)Insert(rows[j],-r[j]);
            }
            for(int i=0;i<Columns.Count;i++)
                if(!pivots.TryGetValue(i,out var p)||p.Row.Count>1)Mobile.Add(Columns[i].Id);
        }
        public void Step(List<Item> from,List<Item> to,double factor){
            foreach(var (i,p) in pivots){
                var (id,key)=Columns[i];
                to[id][key]=from[id][key]+p.Value*factor;
            }
        }
    }
    static double ErrorNorm(List<Item> items,List<SketchRelation> links){
        double sum=0;
        foreach(var l in links)foreach(var r in Residual(items,l))sum+=r*r;
        return sum;
    }
    static void SolveLinks(List<Item> items,List<SketchRelation> links,IEnumerable<int> drivers,
        Func<int,string,bool> held=null){
        if(links==null||links.Count==0)return;
        foreach(var l in links){
            if(l==null||l.A<0||l.A>=items.Count||l.B>=items.Count||l.Axis>=items.Count||
                l.B==l.A||l.B<0&&l.Kind is not ("horizontal" or "vertical" or "pin")||l.Kind=="mirror"&&l.Axis<0||
                l.Kind=="pin"&&(l.Ends<0||l.Ends>=pinKeys.Length||!items[l.A].ContainsKey(pinKeys[l.Ends])))
                throw new InvalidOperationException("Липсва елемент на зависимост.");
            _=l.Title;
        }
        var fixedIds=drivers.ToHashSet();
        var work=CopyItems(items);
        void Commit(){
            for(int i=0;i<items.Count;i++)foreach(var pair in work[i])items[i][pair.Key]=pair.Value;
        }
        // Keep the familiar propagation direction for uncomplicated edits.
        string message="Проверете размерите и заключените елементи.";
        try{
            PropagateLinks(work,links,fixedIds);
            if(ErrorNorm(work,links)<1e-14&&!fixedIds.Any(i=>Variables(work[i]).Any(k=>
                held?.Invoke(i,k)==true&&Math.Abs(work[i][k]-items[i][k])>1e-8))){Commit();return;}
        }catch(InvalidOperationException ex){message=ex.Message;}
        work=CopyItems(items);
        held??=(i,k)=>fixedIds.Contains(i);
        for(int pass=0;pass<40;pass++){
            var loss=ErrorNorm(work,links);
            if(loss<1e-14){Commit();return;}
            var system=new ConstraintMatrix(work,links,held);
            var trial=CopyItems(work);
            bool improved=false;
            for(double fraction=1;fraction>=1d/1024;fraction*=.5){
                system.Step(work,trial,fraction);
                if(trial.Any(o=>o.Values.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e8)||
                    TypeOf(o)==6&&VectorOf(o).Length()<1e-7||
                    new[]{"d","w","h","r"}.Any(k=>o.TryGetValue(k,out var v)&&v<=0)))continue;
                if(ErrorNorm(trial,links)>=loss)continue;
                work=trial;improved=true;break;
            }
            if(!improved)break;
        }
        throw new InvalidOperationException(message);
    }
}
