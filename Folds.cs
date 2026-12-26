using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    TextBox foldPosition;
    Point foldPress;
    // Keep older sketches with free, two-point fold lines editable.
    static bool FullFold(Item o)=>TypeOf(o)==2&&o.GetValueOrDefault("span") is 1 or 2;
    static bool AlongX(Item o)=>o["span"]==1;
    static string PositionKey(Item o)=>AlongX(o)?"y":"x";
    double FoldLimit(Item o)=>AlongX(o)?doc.h:doc.w;
    static bool FromEnd(Item o)=>o.GetValueOrDefault("fromEnd")==1;
    // The stored line is always in sheet coordinates. Reflection works in both
    // directions, for reading the dimension and for applying an edit.
    double FoldCoordinate(Item o,double value)=>FromEnd(o)?Math.Round(FoldLimit(o)-value,10):value;
    double FoldOffset(Item o)=>FoldCoordinate(o,o[PositionKey(o)]);
    double FieldValue(Item o,string key)=>FullFold(o)&&key==PositionKey(o)?FoldOffset(o):o[key];
    static string ReferenceEdge(Item o)=>AlongX(o)?(FromEnd(o)?"Отдолу":"Отгоре"):(FromEnd(o)?"Отдясно":"Отляво");

    void PlaceFold(Item fold,bool alongX,double offset){
        fold["span"]=alongX?1:2;
        offset=Math.Clamp(offset,0,FoldLimit(fold));
        fold["x"]=alongX?0:offset;
        fold["y"]=alongX?offset:0;
        fold["x2"]=alongX?doc.w:offset;
        fold["y2"]=alongX?offset:doc.h;
    }

    PointF[] FoldEnds(Item fold,PointF[] outline){
        // Intersect the full line with the displayed contour, including
        // rounded and chamfered corners, for both rendering and hit testing.
        bool horizontal=AlongX(fold);
        var origin=ScreenPt(fold["x"],fold["y"]);
        float at=horizontal?origin.Y:origin.X;
        float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
        float Along(PointF p)=>horizontal?p.X:p.Y;
        float Across(PointF p)=>horizontal?p.Y:p.X;
        PointF PointOnLine(float u)=>horizontal?new(u,at):new(at,u);
        void Include(float v){lo=Math.Min(lo,v);hi=Math.Max(hi,v);}
        var a=outline[^1];
        foreach(var b in outline){
            float da=Across(a)-at,db=Across(b)-at;
            if(Math.Abs(da)<.001f)Include(Along(a));
            if((da<0&&db>0)||(da>0&&db<0))
                Include(Along(a)+(Along(b)-Along(a))*da/(da-db));
            a=b;
        }
        if(lo>hi)return [origin,origin];
        return [PointOnLine(lo),PointOnLine(hi)];
    }

    void DrawFoldDistance(Item fold,PointF[] sheet,Color xColor,Color yColor){
        var ends=FoldEnds(fold,sheet);
        var p=new PointF(ends[0].X*.75f+ends[1].X*.25f,ends[0].Y*.75f+ends[1].Y*.25f);
        bool horizontal=AlongX(fold);
        var color=horizontal?yColor:xColor;
        string key=PositionKey(fold);
        string text=key.ToUpperInvariant()+"  "+FoldOffset(fold).ToString("F2").Replace('.',',')+" мм";
        var size=view.LabelSize(text,view.AxisFont);
        float x,y;
        var edge=FromEnd(fold)?ScreenPt(doc.w,doc.h):ScreenPt(0,0);
        float delta=FromEnd(fold)?-7:7;
        if(horizontal){
            view.Line(color,p,new(p.X,edge.Y));
            view.PathGL(3,color,[new(p.X-4,edge.Y+delta),new(p.X,edge.Y),new(p.X+4,edge.Y+delta)]);
            x=p.X+12;y=(edge.Y+p.Y-size.Height)/2;
        }else{
            view.Line(color,p,new(edge.X,p.Y));
            view.PathGL(3,color,[new(edge.X+delta,p.Y-4),new(edge.X,p.Y),new(edge.X+delta,p.Y+4)]);
            x=(edge.X+p.X-size.Width)/2;y=p.Y+12;
        }
        var bounds=new Rectangle(Math.Clamp((int)x,4,Math.Max(4,view.Width-size.Width-4)),
            Math.Clamp((int)y,4,Math.Max(4,view.Height-size.Height-4)),size.Width,size.Height);
        if(horizontal)ry=bounds;else rx=bounds;
        view.DrawLabel(text,bounds,color,Color.White,view.AxisFont);
    }

    void TestFolds(){
        doc=new();history.Clear();Choose(0);Fit();view.Refresh();
        var center=Point.Round(ScreenPt(250,150));
        foreach(var (dx,dy) in new[]{(4,65),(-7,-65),(65,5),(-65,-3)}){
            Choose(2);view.Refresh();PointerDown(center);
            var end=new Point(center.X+dx,center.Y+dy);
            PointerMove(end);view.Refresh();
            bool horizontal=Math.Abs(dy)>Math.Abs(dx);
            var f=Selected;
            var expected=World(end);
            var line=Geometry(f);
            if(!view.Ready||AlongX(f)!=horizontal||!FullFold(f)||
               Math.Abs(f[PositionKey(f)]-(horizontal?expected.Y:expected.X))>.001||
               Math.Abs(Math.Sqrt(Dist2(line[0],line[1]))-(horizontal?doc.w:doc.h)*scale)>.01||
               (horizontal?ry:rx).IsEmpty||!(horizontal?rx:ry).IsEmpty)throw new Exception("Full fold gesture");
            bool reverse=horizontal?dy<0:dx<0;
            if(FromEnd(f)!=reverse||foldPosition.Text!=Num(FoldOffset(f)))throw new Exception("Fold reference");
            PointerMove(new(center.X+(horizontal?120:-dx),center.Y+(horizontal?-dy:120)));
            if(AlongX(f)!=horizontal||FromEnd(f)!=reverse)throw new Exception("Fold axis lock");
            dragging=false;view.Capture=false;
            string key=PositionKey(f);
            if(!SetValue(f,key,25)||f[key]!=(reverse?FoldLimit(f)-25:25))throw new Exception("Fold inspector");
            MoveAxis(key,12.5);
            if(FoldOffset(f)!=12.5)throw new Exception("Fold label");
        }
        var fold=Selected;
        SetValue(doc.Fields(),"w",550);
        if(fold["x"]!=537.5)throw new Exception("Right offset on resize");
        fold.Remove("fromEnd");
        MoveAxis("x",10);
        if(fold["x"]!=10||fold["x2"]!=10)throw new Exception("Fold offset");
        SetValue(doc.Fields(),"h",360);
        if(fold["y2"]!=360)throw new Exception("Fold resize");
        doc.extra["c0"]=System.Text.Json.JsonSerializer.SerializeToElement(40);
        var trimmed=Geometry(fold);
        if(Math.Abs(trimmed[0].Y-ScreenPt(10,30).Y)>.01)throw new Exception("Chamfer intersection");
        doc.extra.Clear();doc.extra["r0"]=System.Text.Json.JsonSerializer.SerializeToElement(50);
        if(Math.Abs(Geometry(fold)[0].Y-ScreenPt(10,20).Y)>.5)throw new Exception("Fillet intersection");
        fold.Remove("span");fold["x2"]=123;
        if(Geometry(fold)[1]!=ScreenPt(123,360))throw new Exception("Legacy fold");
    }
}
