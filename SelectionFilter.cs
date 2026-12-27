using System.Numerics;

partial class Contour {
    enum PickKind { All,Points,Lines,Circles,Profiles,Folds,Edges,Faces,Bodies,Sketches,Components,Free,Fixed }
    static string PickName(PickKind k)=>k switch{
        PickKind.Points=>"Точки",PickKind.Lines=>"Прави линии",PickKind.Circles=>"Кръгове",
        PickKind.Profiles=>"Затворени фигури",PickKind.Folds=>"Сгъвки",PickKind.Edges=>"Ръбове",
        PickKind.Faces=>"Плоски лица",PickKind.Bodies=>"Тела",PickKind.Sketches=>"Скици",
        PickKind.Components=>"Компоненти",PickKind.Free=>"Нефиксирани",PickKind.Fixed=>"Фиксирани",_=>"Всичко"
    };
    SoftButton sketchFilter,modelFilter;
    PickKind filter;
    readonly List<EdgeRef> pickedEdges=[];
    EdgeRef hoverEdge;
    Vector3? hoverVertex,chosenVertex;
    string chosenBody;
    int hoverSketch;
    readonly Dictionary<int,List<Vector3[]>> filterLoops=[];
    (double X,double Y)? chosenPoint;
    bool FilterReady=>inspection==null&&jointMode==null&&rim==null&&pull==null&&extension==null&&feature==null&&
        !reviewing&&!choosingPlane&&!SelectingRegions&&tool==0;
    PickKind SelectionKind=>FilterReady?filter:PickKind.All;
    bool SpecialPick=>Part!=null&&inModel&&SelectionKind is (PickKind.Points or PickKind.Edges or PickKind.Bodies or PickKind.Sketches);
    IEnumerable<PickKind> AvailableFilters(){
        yield return PickKind.All;
        if(!inModel){
            yield return PickKind.Points;yield return PickKind.Lines;yield return PickKind.Circles;
            yield return PickKind.Profiles;
            if(Part==null)yield return PickKind.Folds;
        }else if(Parts!=null){
            yield return PickKind.Components;yield return PickKind.Free;yield return PickKind.Fixed;
        }else if(Part==null)yield return PickKind.Edges;
        else if(body?.MeshOnly==false&&body.Faces.Count>0){
            if(body.Rims.Count>0){yield return PickKind.Points;yield return PickKind.Edges;}
            if(body.Planes.Count>0)yield return PickKind.Faces;
            if(body.Bodies.Count>0)yield return PickKind.Bodies;
            if(Part.Steps.Any(IsSourceSketch))yield return PickKind.Sketches;
        }
    }
    static bool IsSourceSketch(PartStep s)=>!s.Suppressed&&s.Import==null&&s.SketchSource==0&&s.Treatment==null&&(s.Form==null||s.Form.Kind=="Revolve");
    void FilterMenu(){
        var button=inModel?modelFilter:sketchFilter;
        var menu=new ContextMenuStrip{Font=Ui(15)};
        foreach(var k in AvailableFilters()){
            var item=new ToolStripMenuItem(PickName(k)){Checked=filter==k};
            item.Click+=(_,_)=>SetFilter(k);menu.Items.Add(item);
        }
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(button,new Point(0,inModel?0:button.Height),inModel?ToolStripDropDownDirection.AboveRight:ToolStripDropDownDirection.BelowRight);
    }
    void ResetFilter(){
        filter=PickKind.All;chosenPoint=null;chosenBody=null;hoverEdge=null;hoverSketch=0;
        pickedEdges.Clear();filterLoops.Clear();hotBody=null;hoverVertex=chosenVertex=null;
    }
    void SetFilter(PickKind kind){
        ResetFilter();view.Focus();filter=kind;
        if(inModel){activeStep=-1;picked=over=0;}
        if(kind==PickKind.Sketches){
            foreach(var s in Part.Steps.Where(IsSourceSketch)){
                try{filterLoops[s.Id]=SketchLoops(s);}
                catch(InvalidOperationException){continue;}
            }
        }
        Choose(0);
        status.Text="    Избор · "+PickName(kind)+(kind==PickKind.All?"":"    ·    Esc за всички")+
            (kind==PickKind.Edges&&Part!=null?"    ·    Изберете ръбове за закръгляне или фаска":kind==PickKind.Sketches?"    ·    Щракнете върху контур":"");
    }
    void RefreshFilter(){
        if(!FilterReady||!AvailableFilters().Contains(filter))ResetFilter();
        modelFilter.Visible=inModel&&FilterReady&&AvailableFilters().Skip(1).Any();
        sketchFilter.Enabled=FilterReady||!inModel&&!CornerMode&&inspection==null;
        var b=inModel?modelFilter:sketchFilter;
        b.Text=(filter==PickKind.Profiles?"Контури":PickName(filter))+"  ▾";b.Chosen=filter!=PickKind.All;
        b.AccessibleName="Филтър за избор · "+PickName(filter);
        help.SetToolTip(b,b.AccessibleName);b.Invalidate();
    }
    bool AcceptItem(Dictionary<string,double> item)=>SelectionKind switch{
        PickKind.Points=>false,PickKind.Lines=>TypeOf(item)==6,PickKind.Circles=>TypeOf(item)==1,
        PickKind.Profiles=>!OpenPath(item),PickKind.Folds=>TypeOf(item)==2,_=>true
    };
    bool AcceptComponent(int id)=>id>0&&(SelectionKind switch{
        PickKind.Free=>!Parts[id-1].Fixed,PickKind.Fixed=>Parts[id-1].Fixed,_=>true
    });
    void DrawPickedPoint(){
        if(inModel||SelectionKind!=PickKind.Points||chosenPoint is not {} p)return;
        var a=ScreenPt(p.X,p.Y);
        view.PathGL(9,blue,Enumerable.Range(0,20).Select(i=>new PointF(a.X+5*MathF.Cos(i*MathF.PI/10),a.Y+5*MathF.Sin(i*MathF.PI/10))));
        view.LabelAt($"X {Num(p.X)}   Y {Num(p.Y)} мм",a.X,a.Y<46?a.Y+28:a.Y-28,blue,Color.White,view.AxisFont);
    }
    string BodyAt(Point pt)=>SurfaceHit(body,pt) is {} h?body.Faces[h.Triangle].BodyKey:null;
    List<Vector3[]> SketchLoops(PartStep s)=>BuildRegionView([s],true).Areas.SelectMany(a=>a.Loops)
        .Select(loop=>loop.Select(p=>s.Plane.World(p).Float()).ToArray()).ToList();
    int SketchAt(Point pt,bool draw=false){
        var (r,d,_,k)=view.Basis(body,yaw,elevation,modelZoom);
        PointF Project(Vector3 w){
            var v=(w-body.Center)*k;
            return new(view.Width*.5f+modelPan.X+Vector3.Dot(r,v),view.Height*.5f+modelPan.Y+Vector3.Dot(d,v));
        }
        using var pen=new Pen(Color.Black,14);
        foreach(var (id,loops) in filterLoops.Reverse()){
            foreach(var loop in loops){
                if(draw){view.PathGL(2,id==hoverSketch?blue:sideB,loop.Select(Project),id==hoverSketch?4:2);continue;}
                if(loop.Length<3)continue;
                using var path=new System.Drawing.Drawing2D.GraphicsPath();
                path.AddPolygon(loop.Select(Project).ToArray());
                if(path.IsOutlineVisible(pt,pen))return id;
            }
        }
        return 0;
    }
    void FilterHover(Point p){
        bool hit;
        if(filter==PickKind.Points){DrawOrHitRims(p,true);hit=hoverVertex!=null;}
        else if(filter==PickKind.Edges){hoverEdge=DrawOrHitRims(p);hit=hoverEdge!=null;}
        else if(filter==PickKind.Bodies){var key=BodyAt(p);hotBody=key??chosenBody;hit=key!=null;}
        else{hoverSketch=SketchAt(p);hit=hoverSketch!=0;}
        view.Cursor=hit?Cursors.Hand:Cursors.Default;view.Invalidate();
    }
    void ClearFilterHover(){
        if(!SpecialPick)return;
        hoverEdge=null;hoverVertex=null;hoverSketch=0;hotBody=chosenBody;view.Invalidate();
    }
    void FilterClick(Point p){
        if(filter==PickKind.Points){
            DrawOrHitRims(p,true);chosenVertex=hoverVertex;
        }else if(filter==PickKind.Edges){
            var edge=DrawOrHitRims(p);
            if(edge==null)pickedEdges.Clear();
            else if(!pickedEdges.Remove(edge))pickedEdges.Add(edge);
            status.Text=$"    Избрани ръбове · {pickedEdges.Count}    ·    Закръгляне или фаска";
        }else if(filter==PickKind.Bodies){
            var key=BodyAt(p);chosenBody=chosenBody==key?null:key;
            PanelFields();HighlightBody(chosenBody);
            if(chosenBody!=null)status.Text="    "+BrowserName("B"+chosenBody,"Тяло "+chosenBody)+"   ·   "+Num(body.Bodies[chosenBody]/1000)+" см³";
        }else if(SketchAt(p) is int id&&id>0)ShowSketches(id);
        view.Invalidate();
    }
}
