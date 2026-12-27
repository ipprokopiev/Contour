using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    enum Extra { None,Arc,Ellipse,Spline,Trim,Extend,Offset,Mirror,Project,Guide,Text,Linear,Circular }
    static string ExtraName(Extra mode)=>mode switch{
        Extra.Arc=>"Дъга по три точки",Extra.Ellipse=>"Елипса",Extra.Spline=>"Сплайн",
        Extra.Trim=>"Подрежи",Extra.Extend=>"Удължи",Extra.Offset=>"Отмести контур",
        Extra.Mirror=>"Огледално копие",Extra.Project=>"Проектиране на ръб",
        Extra.Guide=>"Помощна геометрия",Extra.Text=>"Текст",Extra.Linear=>"Линейно размножаване",
        Extra.Circular=>"Кръгово размножаване",_=>"Още инструменти"
    };
    SoftButton extraButton;
    Extra extra;
    readonly PathD pins=[];
    PointD? cursorMM;
    PathsD projected=[];
    PathD hotProjection;
    string lettering;
    double[] options;
    void ExtraMenu(){
        var menu=new ContextMenuStrip{Font=Ui(15)};
        foreach(var mode in Enum.GetValues<Extra>().Skip(1)){
            if(mode is Extra.Trim or Extra.Text or Extra.Linear)menu.Items.Add(new ToolStripSeparator());
            bool need=mode is Extra.Mirror or Extra.Offset or Extra.Guide or Extra.Linear or Extra.Circular;
            var button=new ToolStripMenuItem(ExtraName(mode)){Checked=extra==mode,Enabled=mode!=Extra.Project||Part?.Draft!=null&&body?.Rims.Count>0};
            if(need&&sel<0)button.ToolTipText="Първо маркирайте един или повече елементи.";
            button.Click+=(_,_)=>StartExtra(mode);menu.Items.Add(button);
        }
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(extraButton,extraButton.Width,0);
    }
    void StopExtra(){
        extra=Extra.None;pins.Clear();cursorMM=null;projected=[];hotProjection=null;
        if(extraButton!=null){extraButton.Chosen=false;extraButton.Invalidate();}
    }
    void StartExtra(Extra mode){
        if(inModel||inspection!=null||dragging||selectionDrag!=null)return;
        if(CornerMode&&corners.Count!=0){status.Text="    Приложете или отменете редакцията на ъглите.";return;}
        var marks=CurrentMarks();
        StopExtra();
        bool use=mode is Extra.Mirror or Extra.Offset or Extra.Guide or Extra.Linear or Extra.Circular;
        if(use&&(marks.Count==0||marks.Any(i=>TypeOf(doc.list[i])==2))){
            status.Text="    Първо маркирайте фигури или линии без сгъвки.";return;
        }
        ResetFilter();SelectItems(use?marks:[]);
        try{
            if(mode==Extra.Guide){
                if(marks.Any(OwnerLocked)){status.Text=LockedHint;return;}
                bool on=marks.Any(i=>!doc.list[i].ContainsKey("guide"));
                Push();foreach(int i in marks){if(on)doc.list[i]["guide"]=1;else doc.list[i].Remove("guide");}
                SelectItems(marks);return;
            }
            if(mode==Extra.Offset){
                var distance=Ask(ExtraName(mode),["Разстояние (мм)"],[5],a=>Math.Abs(a[0])>.0001,"Положително за навън, отрицателно за навътре. При права линия знакът избира страната.");
                if(distance!=null)AddShapes(marks.SelectMany(i=>OffsetItems(doc.list[i],distance[0])));return;
            }
            if(mode==Extra.Linear){
                var v=Ask(ExtraName(mode),["Общ брой","Стъпка X (мм)","Стъпка Y (мм)"],[3,20,0],a=>CountOk(a[0])&&(a[1]!=0||a[2]!=0),"Включва оригинала. Отрицателна стъпка обръща посоката.");
                if(v!=null)AddShapes(PatternItems((int)v[0],v[1],v[2]));return;
            }
            if(mode==Extra.Circular){
                options=Ask(ExtraName(mode),["Общ брой","Стъпка (°)"],[6,60],a=>CountOk(a[0])&&Math.Abs(a[1]) is >0 and <360,"Включва оригинала. След потвърждение посочете центъра.");
                if(options==null)return;
            }
            if(mode==Extra.Text){
                lettering=Microsoft.VisualBasic.Interaction.InputBox("Текст за превръщане в контури","Текст").Trim();
                if(lettering.Length==0)return;
                if(lettering.Length>120)throw new InvalidOperationException("Въведете до 120 знака.");
                options=Ask("Текст",["Височина (мм)"],[10],a=>a[0]>=.1&&a[0]<=10000,"Буквите стават отделни контури. Посочете горния ляв ъгъл.");
                if(options==null)return;
            }
            if(mode==Extra.Project){
                if(Part?.Draft==null)return;
                foreach(var edge in body.Rims.Values){
                    PathD path=[];
                    foreach(var v in edge){
                        var p=Part.Draft.Local(new(v.X,v.Y,v.Z));
                        if(path.Count==0||Length2D(path[^1],p)>.0001)path.Add(p);
                    }
                    if(path.Count>=2)projected.Add(path);
                }
            }
            extra=mode;extraButton.Chosen=true;extraButton.Invalidate();view.Focus();view.Invalidate();
            var hint=mode switch{
                Extra.Arc=>"начало, точка върху дъгата, край",Extra.Ellipse=>"център, после ъгъл на рамката",
                Extra.Spline=>"посочвайте точки · Enter за край или щракнете върху началото за затваряне",
                Extra.Trim=>"посочете частта от права линия за премахване",Extra.Extend=>"посочете края на линия за удължаване",
                Extra.Mirror=>"две точки върху оста",Extra.Project=>"посочете проектиран ръб",
                Extra.Text=>"посочете горния ляв ъгъл",_=>"посочете центъра"
            };
            status.Text="    "+ExtraName(mode)+" · "+hint+" · Esc за отказ";
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
        bool CountOk(double n)=>n is >=2 and <=500&&n%1==0&&n*marks.Count<=2000;
    }
    void AddShapes(IEnumerable<Item> shapes){
        var items=shapes.ToList();
        if(items.Count==0||items.Any(o=>!Valid(o)))throw new InvalidOperationException("Няма валиден контур.");
        int start=doc.list.Count;Push();doc.list.AddRange(items);SelectItems(Enumerable.Range(start,items.Count));
    }
    void MoveExtra(Point pixel){
        if(extra==Extra.Project)hotProjection=projected.FirstOrDefault(p=>NearPath(p,pixel));
        var w=World(pixel);
        cursorMM=extra is not (Extra.Project or Extra.Trim or Extra.Extend)&&SnapTo(pixel) is {} match
            ?new(match.X,match.Y):new(Math.Round(w.X,3),Math.Round(w.Y,3));
        if(extra==Extra.Spline&&pins.Count>=3&&Dist2(ScreenPt(pins[0].x,pins[0].y),pixel)<100)cursorMM=pins[0];
        view.Invalidate();
    }
    void FinishSpline(bool closed){
        if(pins.Count<3){status.Text="    Посочете поне три различни точки.";return;}
        AddShapes([CurveItem(pins,closed,CurveType.Spline)]);
    }
    void ExtraClick(Point pixel){
        MoveExtra(pixel);var p=cursorMM.Value;
        try{
            switch(extra){
                case Extra.Trim:case Extra.Extend:CutLine(pixel,extra==Extra.Extend);return;
                case Extra.Text:AddShapes(LetterPaths(lettering,p,options[0]));return;
                case Extra.Project:
                    if(hotProjection==null)return;
                    bool closed=Length2D(hotProjection[0],hotProjection[^1])<.001;
                    var projected=hotProjection.Count==2?LineItem(hotProjection[0],hotProjection[1]):CurveItem(hotProjection,closed,CurveType.Projection);
                    projected["projection"]=1;projected["locked"]=1;AddShapes([projected]);return;
                case Extra.Circular:AddShapes(PatternItems((int)options[0],options[1],0,p));return;
                case Extra.Spline:
                    if(pins.Count>=3&&Length2D(p,pins[0])<.0001){FinishSpline(true);return;}
                    if(pins.Count>=500)throw new InvalidOperationException("Завършете сплайна с Enter.");
                    break;
                case Extra.Mirror when pins.Count==1:
                    AddShapes(CurrentMarks().Select(i=>Transformed(doc.list[i],v=>MirrorPoint(v,pins[0],p))));return;
                case Extra.Ellipse when pins.Count==1:
                    AddShapes([EllipseItem(pins[0],2*Math.Abs(p.x-pins[0].x),2*Math.Abs(p.y-pins[0].y))]);return;
                case Extra.Arc when pins.Count==2:AddShapes([CurveItem([..pins,p],false,CurveType.Arc)]);return;
            }
            if(pins.Count==0||Length2D(pins[^1],p)>.00001)pins.Add(p);
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
    }
    void DrawExtra(){
        if(!inModel&&extra==Extra.None&&!Multi&&Selected is {} o&&TypeOf(o)==9&&CurveOf(o) is (CurveType.Arc or CurveType.Spline)){
            foreach(var p0 in ControlsOf(o)){
                var vertex=ScreenPt(p0.x,p0.y);
                view.PathGL(9,blue,Enumerable.Range(0,16).Select(i=>new PointF(vertex.X+4*MathF.Cos(i*MathF.PI/8),vertex.Y+4*MathF.Sin(i*MathF.PI/8))));
            }
        }
        if(extra==Extra.None||inModel)return;
        PointF P(PointD p)=>ScreenPt(p.x,p.y);
        foreach(var path in projected)view.PathGL(3,path==hotProjection?blue:sideB,path.Select(P),path==hotProjection?4:1);
        foreach(var pt in pins){
            var v=P(pt);view.PathGL(9,blue,Enumerable.Range(0,20).Select(i=>new PointF(v.X+4*MathF.Cos(i*MathF.PI/10),v.Y+4*MathF.Sin(i*MathF.PI/10))));
        }
        if(cursorMM is not {} p||pins.Count==0)return;
        PathD pts=[..pins,p];
        if(extra==Extra.Ellipse)pts=CurvePoints(EllipseItem(pins[0],2*Math.Abs(p.x-pins[0].x),2*Math.Abs(p.y-pins[0].y)));
        if(extra==Extra.Spline)pts=SplinePath(pts,false);
        if(extra==Extra.Arc&&pins.Count==2)try{pts=CurvePoints(CurveItem(pts,false,CurveType.Arc));}catch(InvalidOperationException){}
        view.PathGL(extra==Extra.Ellipse?2:3,blue,pts.Select(P),2);
    }
}
