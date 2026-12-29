using Clipper2Lib;


partial class Contour {
    record Blank(Sheet Source,FlatJob Job,int Count,int Grain=0);
    record StockSize(double W,double H,double Gap,double Margin,bool Rotate,int Grain);
    record Placement(Blank Item,double X,double Y,bool Turn){
        readonly RectD bounds=Item.Job.Bounds;
        public PointD Map(PointD p){
            var b=bounds;
            return Turn?new(X+b.bottom-p.y,Y+p.x-b.left):new(X+p.x-b.left,Y+p.y-b.top);
        }
    }
    record CutSheet(StockSize Size,List<Placement> Items){
        public double Area=>Items.Sum(i=>i.Item.Job.Area);
        public double Waste=>100*(1-Area/(Size.W*Size.H));
    }
    readonly record struct FreeBox(double X,double Y,double R,double B){
        public bool Contains(FreeBox a)=>X<=a.X&&Y<=a.Y&&R>=a.R&&B>=a.B;
    }
    Blank PrepareBlank(Sheet source,string name,int count,string stock=null){
        var old=doc;
        try{
            if(source?.metal==null||source.part!=null||source.w<=0||source.h<=0||!source.list.All(Valid))
                throw new InvalidDataException(name+" — изберете детайл от ламарина.");
            doc=source;
            var job=PrepareJob();
            return new(source,job with{Title=name,Stock=string.IsNullOrWhiteSpace(stock)?job.Stock:stock},count);
        }finally{doc=old;}
    }
    List<Blank> NestInputs(){
        if(doc.metal!=null)return [PrepareBlank(doc,documentName,1)];
        return MakeBill().Rows.Where(r=>Parts[r.Members[0]].Source.metal!=null)
            .Select(r=>PrepareBlank(Parts[r.Members[0]].Source,r.Name,r.Count,r.Data.Material)).ToList();
    }
    static List<CutSheet> Nest(List<Blank> parts,StockSize size){
        var (w,h,g,m,rotate,grain)=size;
        if(!(w>2*m&&h>2*m&&m>=0&&g>=0))throw new InvalidOperationException("Проверете размера и отстоянията на листа.");
        if(parts.Count==0||parts.Any(b=>b.Count<1)||parts.Sum(b=>(long)b.Count)>10000)
            throw new InvalidOperationException("Задайте положителни количества до общо 10 000 детайла.");
        List<CutSheet> result=[];
        foreach(var group in parts.GroupBy(b=>(b.Job.Stock,b.Job.Thickness))){
            var dimensions=group.Select(b=>b.Job).Distinct().ToDictionary(j=>j,j=>j.Bounds);
            List<CutSheet> Pack(int mode){
                List<CutSheet> sheets=[];
                List<List<FreeBox>> spaces=[];
                double Score(Blank b){
                    var a=dimensions[b.Job];
                    return (mode%3) switch{0=>a.Width*a.Height,1=>Math.Max(a.Width,a.Height),_=>a.Height};
                }
                foreach(var b in group.OrderByDescending(Score)){
                    var a=dimensions[b.Job];
                    int first=0;
                    for(int copy=0;copy<b.Count;copy++){
                        int page=-1;
                        FreeBox box=default;
                        bool turn=false;
                        for(int s=first;page<0;s++){
                            bool fresh=s==spaces.Count;
                            if(fresh){
                                spaces.Add([new(m,m,w-m+g,h-m+g)]);
                                sheets.Add(new(size,[]));
                            }
                            var best=(double.MaxValue,double.MaxValue,double.MaxValue);
                            foreach(var f in spaces[s])for(int j=0;j<=(rotate?1:0);j++){
                                if(grain!=0&&b.Grain!=0&&(grain!=b.Grain)!=(j==1))continue;
                                double x=(j==0?a.Width:a.Height)+g,y=(j==0?a.Height:a.Width)+g;
                                double dx=f.R-f.X-x,dy=f.B-f.Y-y;
                                if(dx< -1e-8||dy< -1e-8)continue;
                                var rank=mode switch{
                                    0 or 4=>(Math.Min(dx,dy),Math.Max(dx,dy),f.Y),
                                    1 or 5=>(f.Y+y,f.X,dx),
                                    _=>((f.R-f.X)*(f.B-f.Y)-x*y,Math.Min(dx,dy),f.X)};
                                if(rank.CompareTo(best)>=0)continue;
                                best=rank;page=s;box=new(f.X,f.Y,f.X+x,f.Y+y);turn=j==1;
                            }
                            if(fresh&&page<0)throw new InvalidOperationException(b.Job.Title+" не се побира. Проверете листа, полетата и посоката.");
                        }
                        sheets[page].Items.Add(new(b,box.X,box.Y,turn));
                        first=page;
                        // Split every intersected maximal rectangle. The reserved gap is on the right and bottom.
                        List<FreeBox> next=[];
                        foreach(var f in spaces[page]){
                            if(f.X>=box.R||f.Y>=box.B||f.R<=box.X||f.B<=box.Y){next.Add(f);continue;}
                            if(f.X<box.X)next.Add(f with{R=box.X});
                            if(f.Y<box.Y)next.Add(f with{B=box.Y});
                            if(f.R>box.R)next.Add(f with{X=box.R});
                            if(f.B>box.B)next.Add(f with{Y=box.B});
                        }
                        for(int i=next.Count-1;i>=0;i--)
                            for(int j=0;j<next.Count;j++)if(j!=i&&next[j].Contains(next[i])){next.RemoveAt(i);break;}
                        spaces[page]=next;
                    }
                }
                return sheets;
            }
            var best=Enumerable.Range(0,6).Select(Pack).OrderBy(s=>s.Count).ThenBy(s=>s[^1].Area).First();
            result.AddRange(best);
        }
        return result;
    }
}
