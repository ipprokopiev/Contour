using Clipper2Lib;

partial class Contour {
    sealed record ShopBend(int Number,int Element,bool Up,double Angle,double Radius,PathsD Lines){
        public double Length=>Lines.Sum(SegmentLength);
        public string Direction=>Up?"Нагоре":"Надолу";
    }
    sealed record FlatJob(PathsD Material,PathsD Marks,List<ShopBend> Bends,bool TrimCut,List<string> Warnings,
        string Title,string Stock,string Machine,double Thickness,double K){
        public RectD Bounds=>Clipper.GetBounds(Material);
        public double Area=>Math.Abs(Clipper.Area(Material));
        public double Mass(double density)=>Area*Thickness*density/1e9;
        public string Size=>$"{Num(Bounds.Width)} × {Num(Bounds.Height)} × {Num(Thickness)} мм";
    }
    static double SegmentLength(PathD line)=>Math.Abs(line[0].x-line[^1].x)+Math.Abs(line[0].y-line[^1].y);
    static PathsD ClipLines(PathsD lines,PathsD region){
        if(lines.Count==0)return [];
        var clip=new ClipperD(5);
        clip.AddOpenSubject(lines);clip.AddClip(region);
        PathsD result=[];
        if(!clip.Execute(ClipType.Intersection,FillRule.NonZero,new PathsD(),result))
            throw new InvalidOperationException("Неуспешно пресичане на контура.");
        return result;
    }
    FlatJob PrepareJob(){
        var camera=(ox,oy,scale);
        try{
            ox=oy=0;scale=8;
            BuildMetal();
            var m=doc.metal;var box=FlatBox();
            var sheet=SheetPath();var outline=box?.Boundary(sheet)??sheet;
            PathsD holes=[],marks=[];
            for(int i=0;i<doc.list.Count;i++){
                var o=doc.list[i];
                if(TypeOf(o)==2||o.GetValueOrDefault("guide")==1)continue;
                if(TypeOf(o)==6&&IsGuide(doc.list,doc.Links,i))continue;
                var path=new PathD(Geometry(o).Select(p=>new PointD(p.X/scale,p.Y/scale)));
                if(OpenPath(o))marks.Add(path);
                else holes.Add(path);
            }
            var material=Clipper.Difference(new PathsD{outline},holes,FillRule.NonZero,4);
            if(material.Count==0)throw new InvalidOperationException("Не остава материал за разгъвката.");
            // Preserve analytical circles and arcs unless a cut intersects another contour.
            double Area(PathD path)=>Math.Abs(Clipper.Area(Clipper.Union(new PathsD{path},new PathsD(),FillRule.NonZero,4)));
            bool trim=holes.Count>0&&(material.Count!=1+holes.Count||
                Math.Abs(Area(outline)-holes.Sum(Area)-Math.Abs(Clipper.Area(material)))>.0001);
            List<ShopBend> bends=[];
            for(int i=0;i<doc.list.Count;i++){
                var o=doc.list[i];
                if(!FullFold(o)||o["a"]==0)continue;
                var axis=new PathD{new(o["x"],o["y"]),new(o["x2"],o["y2"])};
                PathsD lines=[axis];
                if(box?.Zone(i+1) is {} zone)lines=ClipLines(lines,[zone]);
                lines=ClipLines(lines,material);
                if(lines.Count==0)throw new InvalidOperationException($"Сгъвка {i+1} не пресича материал.");
                bends.Add(new(bends.Count+1,i+1,BendSign(o)*o["a"]>0,Math.Abs(o["a"]),o["bendRadius"],lines));
            }
            var warnings=PressWarnings(doc,bends.ToDictionary(b=>b.Element,b=>b.Number));
            if(trim)warnings.Add("Пресичащите се контури за рязане се обединяват в DXF с линейни участъци.");
            return new(material,ClipLines(marks,material),bends,trim,warnings,documentName,
                m.Rule?.Material??"Без материал",m.Rule?.Machine??"Без профил",m.Thickness,m.K);
        }finally{(ox,oy,scale)=camera;}
    }
    static double StockDensity(string name)=>name switch{
        "Стомана"=>7850,"Неръждаема стомана"=>7900,"Алуминий"=>2700,"Мед"=>8960,"Месинг"=>8500,_=>0
    };
}
