using System.Text.Json;
using System.Globalization;
using Item=System.Collections.Generic.Dictionary<string,double>;

class Sheet : System.Text.Json.Serialization.IJsonOnDeserialized {
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
 public FinishStyle Appearance{get;set;}
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
 public StudioView Studio{get;set;}
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
 public DrawingBook Drawing{get;set;}
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
 public PartState part{get;set;}
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
 public MetalSettings metal{get;set;}
 public double w{get;set;}=500;
 public double h{get;set;}=300;
 [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
 public bool locked{get;set;}
 public List<Item> list{get;set;}=[];
 public List<SketchRelation> Links{get;set;}=[];
 [System.Text.Json.Serialization.JsonExtensionData] public Dictionary<string,JsonElement> extra{get;set;}=[];
 public void OnDeserialized(){
    metal?.Rule?.Validate();
    if(metal?.Seams is {} seams){
        if(seams.Length!=4)throw new JsonException();
        foreach(var seam in seams)seam?.Validate();
    }
    // Older files could store a common radius instead of a value on each bend.
    double radius=metal?.LegacyRadius is >0?metal.LegacyRadius.Value:MetalSettings.InitialBendRadius;
    foreach(var item in list??[])
        if(item?.GetValueOrDefault("t")==2)item.TryAdd("bendRadius",radius);
    if(metal!=null)metal.LegacyRadius=null;
 }
 public Item Fields(){
    Item f=new(){{"w",w},{"h",h}};
    if(metal!=null){f["thickness"]=metal.Thickness;f["kFactor"]=metal.K;}
    foreach(var k in extra.Keys)if(k.Length==2&&k[0] is 'r' or 'c' or 'b' or 's'&&k[1] is >= '0' and <= '3')f[k]=extra[k].GetDouble();
    return f;
 }
}
partial class Contour:Form {
 [STAThread] static void Main(string[] args){
    ApplicationConfiguration.Initialize();
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    if(args is ["--apply-update",var parent]&&int.TryParse(parent,out var parentId)){ApplyUpdate(parentId);return;}
    if(args is ["--verify-release",var manifest]){
        Release.Parse(File.ReadAllBytes(manifest)).Verify(Environment.ProcessPath);return;
    }
    if(args is ["--test-ci"]){ReleaseTests();return;}
    bool testing=args.Contains("--test");
    using var instance=testing?null:AcquireInstance();
    if(!testing&&instance==null)return;
    using var app=new Contour();
    if(testing){
        app.favoriteSettings=new(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json"));
        app.view.SynchronousTestFrames=true;
        app.StartPosition=FormStartPosition.Manual;
        app.Location=new(SystemInformation.VirtualScreen.Left-app.Width-64,0);
        app.Opacity=0;
        app.ShowInTaskbar=false;
        app.Shown+=(_,_)=>app.BeginInvoke(app.Test);
    }else{
        app.FormClosing+=app.PreserveForUpgrade;
        app.Shown+=(_,_)=>app.BeginInvoke(()=>_=app.AfterLaunch(args));
    }
    Application.Run(app);
 }
 Sheet doc=new();
 string savedSketch;
 Stack<string> history=new();
 int sel=-1,tool;
 Item Selected=>sel<0?null:doc.list[sel];
 Item preview,original;
 PointF down;
 bool dragging,moved,started;
 double scale,ox,oy;
 Rectangle rx,ry;
 GLView view=new(){Dock=DockStyle.Fill,AllowDrop=true};
 Panel editor=new Surface(){Dock=DockStyle.Fill},home=new Surface(){Dock=DockStyle.Fill};
 FlowLayoutPanel right=Column(DockStyle.Right,265),left=Column(DockStyle.Left,195);
 Label status=new(){Dock=DockStyle.Bottom,Height=34,TextAlign=ContentAlignment.MiddleLeft};
 static Color navy=Color.FromArgb(30,39,54),blue=Color.FromArgb(0,100,219),pale=Color.FromArgb(227,239,255),paper=Color.FromArgb(241,244,248);
 static readonly string[] names=["Избор","Кръг","Сгъвка","Прорез","Правоъгълник","Многоъгълник","Права линия","Закръгляне","Фаска","Крива"];
 Dictionary<string,string> labels=new(){{"w","Ширина"},{"h","Височина"},{"x","X"},{"y","Y"},{"d","Диаметър"},{"r","Радиус"},{"n","Страни"},{"a","Ъгъл °"},{"x2","X₂"},{"y2","Y₂"},{"r0","R горе ляво"},{"r1","R горе дясно"},{"r2","R долу дясно"},{"r3","R долу ляво"}};
 static FlowLayoutPanel Column(DockStyle side,int width)=>new SidePanel(){Dock=side,Width=width,AutoScroll=true,BackColor=Color.White,Padding=new Padding(11,10,7,10),FlowDirection=FlowDirection.TopDown,WrapContents=false};
 static Label Title(string s,int w,int size=11)=>new(){Text=s,Width=w,Height=44,TextAlign=ContentAlignment.MiddleLeft,Font=Ui(size+4,true)};
 static SoftButton Btn(string s,Action click,int w=220,bool active=false){
    var b=new SoftButton{Font=Ui(14),Text=s,Width=w,Height=40,BackColor=active?pale:Color.White,ForeColor=active?blue:navy,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
    b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=pale;b.Click+=(_,_)=>click();return b;
 }
 Contour(){
    Text="Contour";Font=Ui(14);ForeColor=navy;BackColor=paper;
    Icon=new Icon(typeof(Contour),"Contour.Assets.Contour.ico");
    MinimumSize=new Size(960,620);Size=new Size(1320,840);StartPosition=FormStartPosition.CenterScreen;
    BuildEditor();
    BuildViewBar();
    labels["thickness"]="Дебелина";labels["bendRadius"]="Вътрешен радиус";labels["kFactor"]="K-фактор";
    view.Render=()=>{Draw();DrawExtra();DrawSnap();if(!inModel)DrawSelection();DrawPickedPoint();DrawInspection();};
    view.MouseLeave+=(_,_)=>{SetHover(null);SetSnap(null);ClearFilterHover();if(over!=0||cubeHover!=0||hotSide!=0){over=cubeHover=hotSide=0;view.Invalidate();}};
    view.MouseWheel+=(_,e)=>{if(axisDrag==null)ZoomAt(e.Location,e.Delta);};
    view.MouseDown+=(_,e)=>{
        if(curveDrag!=null)return;
        if(axisDrag!=null)return;
        if(inModel&&navMode!=null&&e.Button==MouseButtons.Left){
            view.Focus();navLast=e.Location;view.Capture=true;return;
        }
        if(inspection!=null&&!inModel&&e.Button==MouseButtons.Left){InspectAt(e.Location);return;}
        if(e.Button==MouseButtons.Right){
            if(e.Button==Control.MouseButtons&&!dragging&&!panning&&selectionDrag==null&&radiusDrag==null){
                view.Focus();menuPress=e.Location;menuPanning=false;view.Capture=true;
            }
            return;
        }
        if(inModel){ModelDown(e);return;}
        if(selectionDrag!=null)return;
        if(e.Button==MouseButtons.Middle&&!dragging&&radiusDrag==null){
            view.Focus();panStart=e.Location;panning=true;view.Capture=true;view.Cursor=Cursors.SizeAll;
        }else if(!panning&&e.Button==MouseButtons.Left)PointerDown(e.Location);
    };
    view.MouseMove+=(_,e)=>{
        if(menuPress is {} start){
            if(!menuPanning&&Dist2(start,e.Location)<16)return;
            menuPanning=true;
            if(inModel){
                modelPan.X+=e.X-start.X;modelPan.Y+=e.Y-start.Y;
                menuPress=e.Location;view.Cursor=Cursors.SizeAll;view.Invalidate();
            }
            return;
        }
        if(inModel){if(!Navigate(e.Location))ModelMove(e);return;}
        if(inspection!=null&&!panning){SnapTo(e.Location);return;}
        if(panning)Pan(e.Location);else PointerMove(e.Location);
    };
    view.MouseUp+=(_,e)=>{
        if(curveDrag!=null&&e.Button==MouseButtons.Left){EndHandle(true);return;}
        if(axisDrag!=null){if(e.Button==MouseButtons.Left)ReleaseAxis(e.Location);return;}
        if(navLast!=null&&e.Button==MouseButtons.Left){Navigate(e.Location);SetNavigation(null);return;}
        if(e.Button==MouseButtons.Right){
            if(menuPress is not {} start)return;
            bool click=!menuPanning&&Dist2(start,e.Location)<16;
            menuPress=null;view.Capture=false;view.Cursor=inModel?Cursors.Hand:tool==0?Cursors.Default:Cursors.Cross;
            if(click){if(inspection!=null)InspectionMenu();else ShowCanvasMenu(e.Location);}
            return;
        }
        if(inspection!=null&&inModel){
            bool click=e.Button==MouseButtons.Left&&modelDrag==MouseButtons.Left&&!orbiting&&Dist2(e.Location,partPress)<16;
            view.Capture=false;
            if(click)InspectAt(e.Location);
            return;
        }
        if(inModel){if(Part!=null)PartMouseUp(e);else EdgeUp(e);view.Capture=false;return;}
        if(e.Button==MouseButtons.Left&&selectionDrag!=null){EndSelection(e.Location);return;}
        if(e.Button==MouseButtons.Left&&radiusDrag!=null){EndRadiusDrag(e.Location);return;}
        if(e.Button==MouseButtons.Middle&&panning){Pan(e.Location);StopPan();view.Capture=false;}
        if(e.Button==MouseButtons.Left&&pendingCorner is { } press){
            pendingCorner=null;view.Capture=false;Begin(press.Pixel,0,false);
        }
        if(e.Button==MouseButtons.Left&&dragging){
            if(drawTool is 2 or 4 or 6||Part!=null&&drawTool==1)Motion(e.Location);
            InferNew();
            dragging=false;SetSnap(null);view.Capture=false;PanelFields();view.Invalidate();
        }
    };
    view.MouseCaptureChanged+=(_,_)=>{
        if(!view.Capture&&curveDrag!=null)EndHandle(false);
        if(!view.Capture&&axisDrag!=null)CancelAxis();
        if(!view.Capture&&navLast!=null)SetNavigation(null);
        if(!view.Capture&&Slice!=null)Slice.Drag=null;
        if(!view.Capture)menuPress=null;
        if(!view.Capture&&jointMode?.Drag!=null){jointMode.Drag=null;view.Cursor=Cursors.Hand;}
        if(!view.Capture&&feature?.Press!=null){feature.Press=null;feature.Update();}
        if(!view.Capture&&rim?.Pressed!=null){rim.Pressed=null;rim.Moving=false;UpdateRims();}
        if(!view.Capture&&extension!=null)extension.Dragging=false;
        if(!view.Capture&&selectionDrag!=null)StopSelection();
        if(!view.Capture&&pull?.Drag==true)EndPullDrag();
        if(!view.Capture&&modelDrag!=MouseButtons.None){modelDrag=MouseButtons.None;view.Cursor=Cursors.Hand;}
        if(!view.Capture&&radiusDrag!=null)CancelRadiusDrag();
        if(!view.Capture)pendingCorner=null;
        if(!view.Capture&&panning)StopPan();
        if(dragging&&!view.Capture){dragging=false;SetSnap(null);PanelFields();view.Invalidate();}
    };
    bool CanDrop(int t)=>!inModel&&t>0&&tools.TryGetValue(t,out var button)&&button.Visible;
    view.DragOver+=(_,e)=>{
        if(e.Data.GetData(typeof(int)) is not int t||!CanDrop(t)){e.Effect=DragDropEffects.None;return;}
        var pixel=view.PointToClient(new Point(e.X,e.Y));
        if(t is 7 or 8)SetHover(NearestCorner(pixel));
        var p=World(pixel);e.Effect=DragDropEffects.Copy;
        if(t==4&&SnapTo(pixel) is {} hit)p=new((float)hit.X,(float)hit.Y);
        preview=t<7&&Inside(p)?Make(t,p):null;view.Invalidate();
    };
    view.DragLeave+=(_,_)=>{preview=null;SetHover(null);SetSnap(null);view.Invalidate();};
    view.DragDrop+=(_,e)=>{preview=null;if(e.Data.GetData(typeof(int)) is int t&&CanDrop(t))Begin(view.PointToClient(new Point(e.X,e.Y)),t,true);view.Invalidate();};
    ShowHome();
 }
 static void Clear(Control c){while(c.Controls.Count>0)c.Controls[0].Dispose();}
 void Open(){started=true;inModel=false;RestorePart();home.Hide();editor.Show();Choose(0);if(!restoreBusy)ReleaseRecovery();}
 void New(){
    var v=Ask("Размер на листа",["Ширина (мм)","Височина (мм)"],[500,300],a=>a.All(x=>x>0));
    if(v==null||!CanReplaceSketch())return;documentName="Нова скица";doc=new(){w=v[0],h=v[1]};revisionPath=null;savedSketch=null;history.Clear();redo.Clear();Open();Fit();
 }
 static string Num(double v)=>v.ToString("0.##",CultureInfo.InvariantCulture).Replace('.',',');
 static bool Parse(string s,out double v)=>double.TryParse(s.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&double.IsFinite(v)&&Math.Abs(v)<=1e8;
 double[] Ask(string title,string[] fields,double[] values,Func<double[],bool> valid,string note=null){
    return AskValues(title,fields,values,valid,note);
 }
 const string ProjectExtension=".cntr1";
 const string ProjectFilter="Contour (*"+ProjectExtension+")|*"+ProjectExtension;
 static string ProjectPath(string path){
    // Windows may append the default extension to an explicitly typed old name.
    if(path.EndsWith(ProjectExtension,StringComparison.OrdinalIgnoreCase))
        path=path[..^ProjectExtension.Length];
    if(path.EndsWith(".json",StringComparison.OrdinalIgnoreCase))
        path=path[..^5];
    return path+ProjectExtension;
 }
 void Save(){
    view.Focus();
    using var d=new SaveFileDialog{Filter=ProjectFilter,DefaultExt=ProjectExtension[1..],AddExtension=true,
        FileName=ProjectPath(documentName),OverwritePrompt=true};
    if(revisionPath!=null)d.InitialDirectory=Path.GetDirectoryName(revisionPath);
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    try{
        string path=ProjectPath(d.FileName);
        if(!string.Equals(path,d.FileName,StringComparison.OrdinalIgnoreCase)&&File.Exists(path)&&
           MessageBox.Show(this,$"Файлът „{Path.GetFileName(path)}“ вече съществува. Да го заменя?","Contour",
               MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        string json=JsonSerializer.Serialize(doc);
        var warning=SaveRevision(path,json);
        revisionPath=Path.GetFullPath(path);
        savedSketch=json;
        ReleaseRecovery();
        documentName=Path.GetFileNameWithoutExtension(path);
        RememberFile(path);
        RefreshHeader();status.Text="    Запазено в "+path;
        if(warning!=null)MessageBox.Show(this,warning,"История на ревизиите",MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }catch(Exception e){MessageBox.Show(this,e.Message,"Contour");}
 }
 void LoadFile(){
    using var d=new OpenFileDialog{DefaultExt=ProjectExtension[1..],
        Filter="Поддържани файлове|*.cntr1;*.json;*.step;*.stp;*.stl;*.dxf|"+ProjectFilter+"|Стари проекти (*.json)|*.json|"+ExchangeFilter};
    if(d.ShowDialog(this)==DialogResult.OK)OpenSketch(d.FileName);
 }
 bool CanReplaceSketch(){
    if(!started||!Dirty(JsonSerializer.Serialize(doc)))return true;
    return MessageBox.Show(this,"Текущата скица има незапазени промени. Да продължа ли без запис?","Contour",
        MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
 }
 Sheet ReadProject(string json){
        using var data=JsonDocument.Parse(json);
        var root=data.RootElement;
        if(!root.TryGetProperty("w",out _)||!root.TryGetProperty("h",out _)||!root.TryGetProperty("list",out _))throw new JsonException();
        var next=root.Deserialize<Sheet>();
        if(next.w<=0||next.h<=0||next.list.Any(o=>!Valid(o)))throw new JsonException();
        next.Fields();
        SolveLinks(next.list,next.Links,[]);
        if(next.metal!=null&&!next.metal.Valid)throw new JsonException();
        if(next.part is {} part){
            if(next.metal!=null||part.Editing&&(part.Steps.Count==0||part.Draft==null))throw new JsonException();
            if(part.Editing&&part.EditIndex>=part.Steps.Count)throw new JsonException();
            if(part.Components!=null)Assemble(part);
            else part.Steps=BuildPart(part.Steps,part.Parameters).Resolved;
            part.NextId=Math.Max(part.NextId,part.Steps.Select(s=>s.Id).DefaultIfEmpty().Max()+1);
        }
        return next;
 }
 void OpenSketch(string path){
    var ext=Path.GetExtension(path).ToLowerInvariant();
    if(ext is ".step" or ".stp" or ".stl" or ".dxf"){ImportFile(path,ext);return;}
    Sheet next;
    try{
        next=ReadProject(File.ReadAllText(path));
    }catch(InvalidOperationException ex){
        MessageBox.Show(this,ex.Message,"Contour",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;
    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
        MessageBox.Show(this,$"Файлът е преместен, изтрит или недостъпен.\n{path}\n\nИзберете „Отвори файл“, за да го намерите отново.","Contour");
        return;
    }catch{
        MessageBox.Show(this,"Файлът не съдържа валидна скица на Contour.","Contour");return;
    }
    if(!CanReplaceSketch())return;
    savedSketch=JsonSerializer.Serialize(next);
    revisionPath=Path.GetFullPath(path);
    documentName=Path.GetFileNameWithoutExtension(path);
    doc=next;history.Clear();redo.Clear();Open();Fit();RememberFile(path);
 }
 bool Valid(Item o){
    if(!o.ContainsKey("t")||!o.ContainsKey("x")||!o.ContainsKey("y"))return false;
    if(o["t"]==9)return ValidCurve(o);
    return o["t"] switch{1=>o["d"]>0,2 or 6=>o.ContainsKey("x2")&&o.ContainsKey("y2")&&(o["t"]==6||o.ContainsKey("a")),3 or 4=>o["w"]>0&&o["h"]>0,5=>o["r"]>0&&o["n"]>=3&&o["n"]<=100&&o["n"]%1==0,_=>false};
 }
 readonly Stack<string> redo=new();
 void Push(){redo.Clear();history.Push(JsonSerializer.Serialize(doc));}
 void Undo()=>Recall(history,redo);
 void Redo()=>Recall(redo,history);
 void Recall(Stack<string> source,Stack<string> dest){if(source.TryPop(out string json)){
    dest.Push(JsonSerializer.Serialize(doc));
    bool wasPart=Part!=null,wasModel=inModel;
    doc=JsonSerializer.Deserialize<Sheet>(json);RestorePart();Choose(0);
    if((wasPart||Part!=null)&&wasModel!=inModel)Fit();
 }}
 protected override bool ProcessCmdKey(ref Message m,Keys k){
    if(curveDrag!=null){if(k==Keys.Escape)EndHandle(false);return true;}
    if(axisDrag!=null){if(k==Keys.Escape)CancelAxis();return true;}
    if(navMode!=null&&k==Keys.Escape){SetNavigation(null);return true;}
    if(!editor.Visible&&k==(Keys.Control|Keys.O)){LoadFile();return true;}
    if(editor.Visible){
        if(extra!=Extra.None){
            if(k==Keys.Escape){Choose(0);return true;}
            if(k==Keys.Enter&&extra==Extra.Spline){FinishSpline(false);return true;}
        }
        if(inspection!=null){
            if(k==Keys.Escape||k==Keys.I&&(m.LParam.ToInt64()&(1L<<30))==0){EndInspection();return true;}
            if(k==Keys.Home){Fit();return true;}
            if(k==Keys.Delete){StartInspection(inspection.Kind);return true;}
            if(k!=(Keys.Control|Keys.S))return base.ProcessCmdKey(ref m,k);
        }
        if(jointMode!=null){
            if(k==Keys.Escape){EndJoint(false);return true;}
            if(k==Keys.Enter){EndJoint(true);return true;}
            if(k==Keys.Home){FitModel();return true;}
            return k.HasFlag(Keys.Control)||base.ProcessCmdKey(ref m,k);
        }
        if(rim!=null){
            if(k==Keys.Escape){EndRims(false);return true;}
            if(k==Keys.Enter){EndRims(true);return true;}
            return base.ProcessCmdKey(ref m,k);
        }
        if(feature!=null){
            if(k==Keys.Escape){EndForm(false);return true;}
            if(k==Keys.Enter){EndForm(true);return true;}
            return base.ProcessCmdKey(ref m,k);
        }
        if(extension!=null){
            if(k==Keys.Escape){EndExtension(false);return true;}
            if(k==Keys.Enter){EndExtension(true);return true;}
            return base.ProcessCmdKey(ref m,k);
        }
        if(selectionDrag!=null){
            if(k==Keys.Escape)StopSelection();
            return true;
        }
        if(!inModel&&k==(Keys.Control|Keys.A)&&!right.ContainsFocus&&!dragging&&radiusDrag==null){
            SelectItems(Enumerable.Range(0,doc.list.Count).Where(i=>AcceptItem(doc.list[i])));return true;
        }
        if(pull!=null){
            if(k==Keys.Escape){ClosePull(false);return true;}
            if(k==Keys.Enter){ClosePull(true);return true;}
            if(k is Keys.Delete or Keys.Home||k.HasFlag(Keys.Control))return base.ProcessCmdKey(ref m,k);
        }
        if(radiusDrag!=null){
            if(k==Keys.Escape)CancelRadiusDrag();
            return true;
        }
        if(k is >=Keys.A and <=Keys.Z&&TryShortcut(k,(m.LParam.ToInt64()&(1L<<30))!=0))return true;
        if(k==(Keys.Control|Keys.S)){Save();return true;}
        if(k==(Keys.Control|Keys.Shift|Keys.H)&&exchangeButton.Enabled){RevisionDialog();return true;}
        if(k==(Keys.Control|Keys.P)&&CanExportDrawing){ExportDrawing();return true;}
        if(k==(Keys.Control|Keys.Y)){Redo();return true;}
        if(CornerMode&&k==Keys.Enter){ApplyCorners();return true;}
    if(k==(Keys.Control|Keys.Z)){
        if(ActiveControl is TextBox focused&&focused.CanUndo)return base.ProcessCmdKey(ref m,k);
        Undo();return true;
    }
        if(k==Keys.Home&&!right.ContainsFocus){Fit();return true;}
        if(k==Keys.Escape&&SelectingRegions){if(Reusing)HideSketches();else EditContours();return true;}
        if(k==(Keys.Control|Keys.A)&&SelectingRegions){SelectVisibleAreas();return true;}
        if(k==Keys.Escape&&choosingPlane){CancelPlaneChoice();return true;}
        if(k==Keys.Escape&&filter!=PickKind.All){SetFilter(PickKind.All);return true;}
        if(Parts!=null&&k==Keys.Escape){SelectComponent(0);return true;}
        if(k==Keys.Escape){requestedCut=null;if(Part!=null&&inModel){SelectOperation(-1);}else if(inModel)SwitchMetalView(false);else Choose(0);return true;}
        if(k==Keys.Delete&&sel>=0&&!right.ContainsFocus){Delete();return true;}
    }
    return base.ProcessCmdKey(ref m,k);
 }
 void Delete(){
    if(Multi){
        if(group.Any(OwnerLocked)){status.Text=LockedHint;return;}
        Push();foreach(int i in group.OrderDescending())RemoveSketchItem(i);Choose(0);return;
    }
    if(sel<0||Locked(Selected))return;
    Push();RemoveSketchItem(sel);Choose(0);
 }
 void Choose(int t,int index=-1,List<int> marks=null){
    selectedPole=-1;
    conflicts.Clear();constraintStamp=null;
    StopExtra();
    inspection=null;
    if(t>0)lastSketchCommand=t;
    hotSide=0;
    group=marks is {Count:>1}?marks:[];
    if(!CornerMode||t is not (7 or 8)){corners.Clear();cornerText=null;chamferRatio=1;customSweep=null;}
    dimensions.Clear();
    hovered=null;snap=null;
    sel=index;tool=t;dragging=false;view.Cursor=t==0?Cursors.Default:Cursors.Cross;
    foreach(var (i,button) in tools){button.Chosen=t==i;button.Invalidate();}
    status.Text=t==7?"    Влачете синята точка за промяна на радиуса    ·    Щракнете за избор на още ъгли":
        CornerMode?"    Щракнете върху размер за редакция    ·    Enter за прилагане    ·    Esc за изход":
        t==0?(index<0?"    Мащабирайте с колелцето. Задръжте го за преместване.":"    Влачете елемента или щракнете върху размер за редакция."):
        "    "+help.GetToolTip(tools[t])+"    ·    Esc за отказ";
    if(t==0&&OwnerLocked(index))status.Text=LockedHint;
    if(inModel){status.Text=ModelHint;view.Cursor=Cursors.Hand;}
    if(Part!=null&&inModel)status.Text=body.MeshOnly?"    STL   ·   Влачете за въртене   ·   Среден бутон за преместване":body.Faces.Count==0?"    Изберете равнина за първата скица.":"    Щракнете върху лице за избор   ·   Влачете за въртене   ·   Среден бутон за преместване";
    if(Part!=null&&!inModel&&t==0&&index<0)status.Text="    Начертайте затворен профил и натиснете „Завърши скицата“.";
    if(Parts!=null)status.Text="    Щракнете върху детайл за избор   ·   Влачете за въртене   ·   Среден бутон за преместване";
    if(SelectingRegions)status.Text="    Щракнете за избор   ·   Влачете контура за дълбочина   ·   "+(Reusing?"Esc за изход":"Esc за редакция");
    if(!inModel&&t==0&&!OwnerLocked(index)){
        if(Multi)status.Text="    Зеленото е образецът   ·   Ctrl + щракване за промяна   ·   Esc за изход";
        else if(index>=0)status.Text="    Ctrl или Shift + щракване за още елементи   ·   Влачете за преместване";
    }
    view.Focus();PanelFields();view.Invalidate();
 }
 void PanelFields(){
    if(browserSource!=body)ResetBrowser();
    hotBody=null;
    RefreshHeader();right.SuspendLayout();Clear(right);right.AutoScrollPosition=Point.Empty;
    if(inspection!=null)InspectionPanel();
    else if(feature!=null)FeatureInspector();
    else if(rim!=null)RimInspector();
    else if(extension!=null)ExtensionInspector();
    else if(pull!=null)PullInspector();
    else if(SelectingRegions)RegionInspector();
    else if(Part!=null&&inModel)PartInspector();
    else if(Multi){SelectionPanel();LinkPanel(false);ElementList();}
    else{
        if(Part!=null)SketchActions();
        if(CornerMode)CornerPanel();else ObjectPanel();
        ElementList();
    }
    right.ResumeLayout();
    RefreshFavorites();
 }
 void ObjectPanel(){
    var o=Selected??doc.Fields();
    Dictionary<string,TextBox> cornerInputs=[];
    Dictionary<string,TextBox> fields=[];
    string title=sel<0?(doc.metal==null?"Лист":"Ламарина"):ShapeName(o)+" "+(sel+1);
    if(Part!=null&&sel<0)title="Рамка";
    if(FullFold(o))title=AlongX(o)?"Сгъвка по X":"Сгъвка по Y";
    bool locked=OwnerLocked(sel);
    right.Controls.Add(LockRow(Title(title+"  ·  мм",180,title.Length>13?11:14),sel));
    foldPosition=null;
    var error=new Label{Width=220,Height=38,Visible=false,Font=Ui(13),ForeColor=warning};
    foreach(var key in o.Keys.Where(k=>labels.ContainsKey(k)||IsCornerKey(k))){
        if(FullFold(o)&&key!="a"&&key!="bendRadius"&&key!=PositionKey(o))continue;
        if(doc.metal!=null&&FullFold(o)&&o["a"]==180&&key is "a" or "bendRadius")continue;
        var row=new Surface{Width=220,Height=35};
        var label=Title(FieldName(o,key),116,IsCornerKey(key)||key=="bendRadius"?9:10);label.Height=34;
        if(key=="x")label.ForeColor=Color.FromArgb(172,67,16);
        if(key=="y")label.ForeColor=sideB;
        var box=new TextBox{Name="property_"+key,Text=Num(FieldValue(o,key)),ReadOnly=locked,ForeColor=locked?muted:navy};
        if(FullFold(o)&&key==PositionKey(o)){
            label.Text=ReferenceEdge(o)+" "+key.ToUpperInvariant();
            foldPosition=box;
        }
        var frame=new InputFrame(box,label.Text,103){Left=117};
        void Check(){
            if(!o.ContainsKey(key)||!box.Focused)return;
            string message="";
            if(!Parse(box.Text,out var value))message="Въведете число.";
            else if(MetalError(key,value) is string problem)message=problem;
            else if(sel<0&&WouldShiftLockedFold(key,value))message="Първо отключете сгъвката извън този размер.";
            else if(FullFold(o)&&key==PositionKey(o)&&(value<0||value>FoldLimit(o)))message=$"Допустим отстъп от 0 до {Num(FoldLimit(o))} мм.";
            else if(key is "w" or "h" or "r" or "d"&&value<=0)message="Размерът трябва да е положителен.";
            else if(key=="n"&&(value<3||value>100||value%1!=0))message="Въведете цяло число от 3 до 100.";
            else if(IsCornerKey(key)&&(value<0||value>FieldLimit(o,key)))message=$"Допустим размер от 0 до {Num(FieldLimit(o,key))} мм.";
            error.Text=message;error.Visible=message!="";frame.ShowError(error.Visible);
        }
        void Apply(){
            if(!o.ContainsKey(key)||box.Text==Num(FieldValue(o,key)))return;
            if(Parse(box.Text,out var v)&&SetValue(o,key,v)){UpdateBendInfo();RefreshHeader();
                if(doc.Links.Count>0)foreach(var (field,input) in fields)
                    if(!input.IsDisposed&&o.ContainsKey(field))input.Text=Num(FieldValue(o,field));
                view.Invalidate();
                if(key is "w" or "h" or "n" or "r"||IsCornerKey(key)){
                    foreach(var (k,input) in cornerInputs){
                        if(input.IsDisposed)continue;
                        input.Parent.Visible=o.ContainsKey(k);
                        if(o.ContainsKey(k))input.Text=Num(o[k]);
                    }
                }
            }
            box.Text=Num(FieldValue(o,key));
        }
        fields[key]=box;
        if(IsCornerKey(key))cornerInputs[key]=box;
        box.TextChanged+=(_,_)=>Check();
        box.Leave+=(_,_)=>{Apply();if(!error.IsDisposed)error.Visible=false;frame.ShowError(false);};
        box.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){if(!frame.Error){Apply();view.Focus();}e.SuppressKeyPress=true;}};
        row.Controls.AddRange([label,frame]);right.Controls.Add(row);
        if(key=="bendRadius")right.Controls.Add(new Label{
            Text="Радиус на дъгата от вътрешната страна на сгъвката. По-голям радиус дава по-плавна извивка.",
            Width=218,Height=76,ForeColor=muted,Font=Ui(13)});
    }
    right.Controls.Add(error);
    if(!locked&&TypeOf(o)==9&&CurveOf(o)==CurveType.Spline)SplineOptions(o);
    if(!locked&&TypeOf(o)==9&&CurveOf(o) is (CurveType.Spline or CurveType.Arc))EditCurvePoints(o);
    PinPanel(sel,o);LinkPanel(true);LinkPanel(false);
    if(Part==null)MetalControls(o,locked);
    if(sel>=0){
        if(locked)right.Controls.Add(ActionButton("Отключи елемента","\uE785",220,()=>ToggleLock(sel)));
        else{
            var del=ActionButton("Изтрий елемента","\uE74D",220,Delete);del.ForeColor=warning;
            right.Controls.Add(del);
        }
        right.Controls.Add(Btn((Part==null?"Лист":"Рамка")+$"   {Num(doc.w)} × {Num(doc.h)} мм",()=>Choose(0),220,true));
    }
 }
 bool SetValue(Item o,string k,double v){
    if(MetalError(k,v)!=null)return false;
    if(Locked(o)||TypeOf(o)==0&&(doc.locked||WouldShiftLockedFold(k,v)))return false;
    if(FullFold(o)&&k==PositionKey(o)){
        if(v<0||v>FoldLimit(o))return false;
        Push();PlaceFold(o,AlongX(o),FoldCoordinate(o,v));return true;
    }
    if((k is "w" or "h" or "r" or "d")&&v<=0||k=="n"&&(v<3||v>100||v%1!=0))return false;
    if(IsCornerKey(k)&&(v<0||v>FieldLimit(o,k)))return false;
    int itemIndex=doc.list.IndexOf(o);
    if(itemIndex>=0&&doc.Links.Any(l=>l.Uses(itemIndex))&&k is "x" or "y" or "x2" or "y2" or "d" or "w" or "h" or "r" or "n"){
        var trial=CopyItems(doc.list);
        trial[itemIndex][k]=v;
        return ResolveSketch(trial,doc.Links,[itemIndex],true);
    }
    Push();o[k]=v;
    if(IsCornerKey(k)&&k[0] is 'b' or 'c'){
        var paired=(k[0]=='c'?"b":"c")+k[1..];
        if(o.TryGetValue(paired,out double old)&&(v==0||old==0)){
            o[paired]=Math.Min(v,FieldLimit(o,paired));
            if(TypeOf(o)==0)doc.extra[paired]=JsonSerializer.SerializeToElement(o[paired]);
        }
    }
    if(k is "w" or "h" or "n" or "r")ResizeCorners(o);
    if(!o.ContainsKey("t")){
        var folds=doc.list.Where(FullFold).Select(f=>(f,offset:FoldOffset(f))).ToArray();
        doc.w=o["w"];doc.h=o["h"];
        if(doc.metal!=null){
            doc.metal.Thickness=o["thickness"];doc.metal.K=o["kFactor"];
            if(doc.metal.Rule is {} rule)doc.metal.Rule=rule with{Factor=doc.metal.K};
        }
        if(k is "w" or "h")foreach(var (fold,offset) in folds)PlaceFold(fold,AlongX(fold),FoldCoordinate(fold,offset));
        if(IsCornerKey(k))doc.extra[k]=JsonSerializer.SerializeToElement(v);
    }
    return true;
 }
 PointF ScreenPt(double x,double y)=>new((float)(ox+x*scale),(float)(oy+y*scale));
 PointF World(Point p)=>new((float)Math.Round((p.X-ox)/scale,2),(float)Math.Round((p.Y-oy)/scale,2));
 bool Inside(PointF p)=>p.X>=0&&p.X<=doc.w&&p.Y>=0&&p.Y<=doc.h;
 static int TypeOf(Item o)=>(int)o.GetValueOrDefault("t");
 Item Make(int t,PointF p){
    double s=Math.Min(doc.w,doc.h)/10;
    Item o=new(){{"t",t},{"x",p.X},{"y",p.Y}};
    switch(t){
        case 1:o["d"]=s;break;
        case 2:PlaceFold(o,true,Math.Round(p.Y,2));o["a"]=90;
            o["bendRadius"]=MetalSettings.InitialBendRadius;
            break;
        case 3:case 4:o["w"]=2*s;o["h"]=t==3?s/2:s;break;
        case 5:o["n"]=6;o["r"]=s;break;
        case 6:o["x2"]=p.X+s;o["y2"]=p.Y;break;
    }
    return o;
 }
 PointF[] Geometry(Item o,int owner=-2){
    int t=TypeOf(o);double x=o.GetValueOrDefault("x"),y=o.GetValueOrDefault("y");
    if(FullFold(o))return FoldEnds(o,FoldContour(o,FlatBox(),Outline(doc.Fields(),-1)));
    if(t is 2 or 6)return [ScreenPt(x,y),ScreenPt(o["x2"],o["y2"])];
    if(t==9)return CurvePoints(o).Select(v=>ScreenPt(v.x,v.y)).ToArray();
    if(t is 0 or 4 or 5)return Outline(o,owner);
    if(t==1){
        double r=o["d"]/2;
        return Enumerable.Range(0,96).Select(i=>ScreenPt(x+r*Math.Cos(i*Math.Tau/96),y+r*Math.Sin(i*Math.Tau/96))).ToArray();
    }
    double w=o["w"],h=o["h"],max=Math.Min(w,h)/2;
    x-=w/2;y-=h/2;
    List<PointF> pts=[];
    for(int k=0;k<4;k++){
        double r=max;
        double cx=x+(k is 1 or 2?w-r:r),cy=y+(k>=2?h-r:r);
        for(int i=0;i<=(r==0?0:24);i++){
            double a=Math.PI+(k+i/24d)*Math.PI/2;
            pts.Add(ScreenPt(cx+r*Math.Cos(a),cy+r*Math.Sin(a)));
        }
    }
    return pts.ToArray();
 }
 double zoom=1,panX,panY;
 bool panning;
 Point panStart;
 void Camera(){
    if(zoomValue!=null)zoomValue.Text=Num(zoom*100)+" %";
    scale=zoom*Math.Max(1e-10,Math.Min((view.Width-138)/doc.w,(view.Height-120)/doc.h));
    ox=(view.Width-doc.w*scale)/2+panX;oy=(view.Height-doc.h*scale)/2+panY;
 }
 void Fit(){
    if(inModel){FitModel();return;}
    hovered=null;snap=null;zoom=1;panX=panY=0;Camera();view.Invalidate();
 }
 void ZoomAt(Point p,int delta){
    if(inModel){ZoomModel(p,delta);return;}
    if(dragging||panning||radiusDrag!=null||selectionDrag!=null)return;
    double next=Math.Clamp(zoom*Math.Pow(1.18,delta/120d),.05,200);
    double factor=next/zoom;
    panX+=(p.X-view.Width/2d-panX)*(1-factor);
    panY+=(p.Y-view.Height/2d-panY)*(1-factor);
    zoom=next;Camera();hovered=null;snap=null;view.Invalidate();
 }
 void Pan(Point p){
    hovered=null;snap=null;panX+=p.X-panStart.X;panY+=p.Y-panStart.Y;panStart=p;Camera();view.Invalidate();
 }
 void StopPan(){panning=false;view.Cursor=tool==0?Cursors.Default:Cursors.Cross;}
 void Draw(){
    if(inModel){if(Part!=null)DrawPart();else DrawMetal();return;}
    UpdateFreedom();
    Camera();
    view.Grid(ox,oy);
    var box=FlatBox();
    var sheet=FlatSheet(box);
    view.PathGL(2,navy,sheet);
    DrawReference();
    sheetWidthLabel=view.LabelAt(Num(doc.w)+" мм",(float)(ox+doc.w*scale/2),(float)oy-22,paper,navy);
    sheetHeightLabel=view.LabelAt(Num(doc.h)+" мм",(float)ox-38,(float)(oy+doc.h*scale/2),paper,navy);
    void Plot(Item o,bool active,int owner=-2){
        if(AwaitingAxis&&o==Selected)return;
        var pts=FullFold(o)?FoldEnds(o,FoldContour(o,box,sheet)):Geometry(o,owner);int t=TypeOf(o);Color c=SketchInk(o,owner,active);
        if(o.GetValueOrDefault("guide")==1){
            for(int j=0;j<pts.Length-(OpenPath(o)?1:0);j++){
                var a=pts[j];var b=pts[(j+1)%pts.Length];double length=Math.Max(1,Math.Sqrt(Dist2(a,b)));
                PointF At(double u)=>new((float)(a.X+(b.X-a.X)*u/length),(float)(a.Y+(b.Y-a.Y)*u/length));
                for(double u=0;u<length;u+=Math.Max(12,length/1000))view.Line(c,At(u),At(Math.Min(u+7,length)));
            }
        }else if(t==9)view.PathGL(ClosedCurve(o)?2:3,c,pts,active?3:2);
        else if(t==2){
            var a=pts[0];var b=pts[1];double len=Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2));
            PointF At(double i)=>new((float)(a.X+(b.X-a.X)*i/len),(float)(a.Y+(b.Y-a.Y)*i/len));
            for(double i=0;i<len;i+=Math.Max(12,len/2000))view.Line(active?blue:Color.Chocolate,At(i),At(Math.Min(i+7,len)));
            bool vertical=FullFold(o)&&!AlongX(o);
            string direction=doc.metal==null?"":(BendSign(o)>0?"↑ ":"↓ ");
            float labelX=vertical?(box!=null&&o["x"]>box.BaseX?-35:35):0;
            float labelY=vertical?0:box!=null&&o["y"]<box.BaseY?18:-18;
            view.LabelAt(direction+Num(o["a"])+"°",(a.X+b.X)/2+labelX,(a.Y+b.Y)/2+labelY,Color.White,Color.Chocolate);
        }else if(t==6&&IsGuide(doc.list,doc.Links,owner)){
            var a=pts[0];var b=pts[1];
            double len=Math.Max(1,Math.Sqrt(Dist2(a,b)));
            PointF Along(double n)=>new((float)(a.X+(b.X-a.X)*n/len),(float)(a.Y+(b.Y-a.Y)*n/len));
            for(double i=0;i<len;i+=Math.Max(14,len/1500))view.Line(c,Along(i),Along(Math.Min(i+8,len)));
        }else if(t==6)view.Line(c,pts[0],pts[1]);
        else{view.PathGL(9,active?pale:paper,pts);view.PathGL(2,c,pts,active?3:2);}
    }
    for(int i=0;i<doc.list.Count;i++)Plot(doc.list[i],Marked(i),i);
    if(preview!=null)Plot(preview,true);
    rx=ry=Rectangle.Empty;
    if(Multi)return;
    DrawMarkers();
    var target=preview??Selected;
    if(target==null||AwaitingAxis)return;
    var p=ScreenPt(target["x"],target["y"]);
    var red=Color.FromArgb(188,70,10);var green=Color.FromArgb(0,120,93);
    if(FullFold(target)){DrawFoldDistance(target,FoldContour(target,box,sheet),red,green);return;}
    float l=(float)ox,u=(float)oy;
    view.Line(red,p,new(l,p.Y));view.PathGL(3,red,[new(l+7,p.Y-4),new(l,p.Y),new(l+7,p.Y+4)]);
    view.Line(green,p,new(p.X,u));view.PathGL(3,green,[new(p.X-4,u+7),new(p.X,u),new(p.X+4,u+7)]);
    DrawDistances(target,p,red,green);
 }
 void MoveAxis(string key,double v){
    if(Selected==null||Locked(Selected))return;
    if(doc.Links.Any(l=>l.Uses(sel))){
        var trial=CopyItems(doc.list);ShiftBy(trial[sel],key=="x",v-Selected[key]);
        if(ResolveSketch(trial,doc.Links,[sel],true))PanelFields();
        return;
    }
    Push();var o=Selected;
    if(FullFold(o))PlaceFold(o,AlongX(o),FoldCoordinate(o,v));
    else{
        if(o.ContainsKey(key+"2"))o[key+"2"]+=v-o[key];
        o[key]=v;
    }
    PanelFields();view.Invalidate();
 }
 void Begin(Point pos,int t,bool drop){
    if(drop)ResetFilter();
    view.Focus();
    if(!drop&&DimensionAt(pos) is Dimension dim){EditDimension(dim);return;}
    if(!drop&&Selected!=null&&(rx.Contains(pos)||ry.Contains(pos))){
        if(Locked(Selected)){status.Text=LockedHint;return;}
        string k=rx.Contains(pos)?"x":"y";
        string axis=FullFold(Selected)?ReferenceEdge(Selected)+" "+k.ToUpper():k.ToUpper();
        var v=Ask("Преместване",[axis+" (мм)"],[FieldValue(Selected,k)],a=>!FullFold(Selected)||a[0]>=0&&a[0]<=FoldLimit(Selected));
        if(v!=null)MoveAxis(k,v[0]);return;
    }
    down=World(pos);
    if(t is 0 or 7 or 8 && PickCorner(pos,t))return;
    int index=-1;
    if(t==0){
        index=ItemAt(pos);
    }else{
        if(t is 4 or 6||Part!=null&&t is 1 or 3 or 5){
            rectStart=SnapTo(pos)??(down.X,down.Y);
            down=new((float)rectStart.X,(float)rectStart.Y);
        }
        if(t==2&&!drop){
            double margin=8*view.DeviceDpi/(96*scale);
            if(down.X< -margin||down.X>doc.w+margin||down.Y< -margin||down.Y>doc.h+margin)return;
            down=new(Math.Clamp(down.X,0,(float)doc.w),Math.Clamp(down.Y,0,(float)doc.h));
            foldPress=pos;
        }else if(!Inside(down)&&!(t==4&&snap.HasValue))return;
        Push();index=doc.list.Count;doc.list.Add(Make(t,down));
        if(t is 4 or 6||Part!=null&&t is 1 or 3 or 5){doc.list[index]["x"]=rectStart.X;doc.list[index]["y"]=rectStart.Y;}
    }
    Choose(0,index);
    if(index>=0&&!drop&&!Locked(Selected)){original=new(Selected);drawTool=t;moved=false;dragging=true;view.Capture=true;}
 }
 int drawTool;
 bool AwaitingAxis=>dragging&&drawTool==2&&!moved;
 void Motion(Point pos){
    var p=World(pos);
    if(!dragging){
        if(tool is 4 or 6||Part!=null&&tool is 1 or 3 or 5)SnapTo(pos);
        bool label=DimensionAt(pos)!=null||rx.Contains(pos)||ry.Contains(pos);
        if(label&&Locked(Selected)){SetHover(null);view.Cursor=Cursors.No;return;}
        SetHover(!Multi&&!label&&(tool==0||CornerMode)?NearestCorner(pos):null);
        view.Cursor=tool==7&&hovered is Corner c?RadiusCursor(c):
            hovered!=null||label?Cursors.Hand:tool!=0?Cursors.Cross:Cursors.Default;
        return;
    }
    double dx=p.X-down.X,dy=p.Y-down.Y,r=Math.Sqrt(dx*dx+dy*dy);
    bool first=!moved;
    if(first){
        if(drawTool==2?Dist2(pos,foldPress)<9:r*scale<3)return;
        if(drawTool==0)Push();
        moved=true;
    }
    var o=Selected;
    switch(drawTool){
        case 0 when FullFold(o):
            PlaceFold(o,AlongX(o),Math.Round(original[PositionKey(o)]+(AlongX(o)?dy:dx),2));
            foldPosition.Text=Num(FoldOffset(o));break;
        case 0:
            LimitDrag([sel],ref dx,ref dy);
            var trial=doc.Links.Any(l=>l.Uses(sel))?CopyItems(doc.list):null;
            foreach(string k in new[]{"x","y","x2","y2"})if(original.ContainsKey(k))(trial==null?o:trial[sel])[k]=Math.Round(original[k]+(k[0]=='x'?dx:dy),2);
            if(trial!=null)ResolveSketch(trial,doc.Links,[sel],false);
            break;
        case 1:case 5:if(r>0)o[drawTool==1?"d":"r"]=Math.Max(.01,Math.Round(drawTool==1?2*r:r,2));break;
        case 2:
            int pixelX=pos.X-foldPress.X,pixelY=pos.Y-foldPress.Y;
            bool alongX=first?Math.Abs(pixelY)>=Math.Abs(pixelX):AlongX(o);
            if(first)o["fromEnd"]=(alongX?pixelY:pixelX)<0?1:0;
            PlaceFold(o,alongX,Math.Round(alongX?p.Y:p.X,2));
            if(first)PanelFields();
            else foldPosition.Text=Num(FoldOffset(o));
            break;
        case 6:
            var lineEnd=SnapTo(pos)??(p.X,p.Y);
            o["x2"]=lineEnd.X;o["y2"]=lineEnd.Y;break;
        case 4:
            var end=SnapTo(pos)??(p.X,p.Y);
            o["x"]=Math.Min(end.X,rectStart.X);o["y"]=Math.Min(end.Y,rectStart.Y);
            o["w"]=end.X==rectStart.X?original["w"]:Math.Abs(end.X-rectStart.X);
            o["h"]=end.Y==rectStart.Y?original["h"]:Math.Abs(end.Y-rectStart.Y);break;
        case 3:
            o["x"]=(p.X+down.X)/2;o["y"]=(p.Y+down.Y)/2;
            o["w"]=dx==0?original["w"]:Math.Abs(dx);o["h"]=dy==0?original["h"]:Math.Abs(dy);break;
    }
    view.Invalidate();
 }
 void Test(){
    TestRecovery(true);
    TestRevisions(true);
    if(updateButton.Right>home.Width-176||updateLabel.Right>updateButton.Left)
        throw new Exception("Update actions overlap");
    Open();view.Refresh();
    Point anchor=new(view.Width/3,view.Height/3);
    var before=World(anchor);ZoomAt(anchor,120);
    if(World(anchor)!=before||zoom<=1)throw new Exception("Zoom anchor");
    panStart=anchor;Pan(new Point(anchor.X+50,anchor.Y-30));
    if(World(panStart)!=before)throw new Exception("Pan");
    ZoomAt(panStart,-120);Fit();view.Refresh();
    doc=JsonSerializer.Deserialize<Sheet>("""{"w":500,"h":300,"list":[{"t":3,"x":40,"y":50,"w":30,"h":8}]}""");
    Choose(0);view.Refresh();Begin(Point.Round(ScreenPt(40,50)),0,true);
    if(sel!=0||!Valid(Selected))throw new Exception("Legacy slot selection");
    MoveAxis("x",55);view.Refresh();
    if(Selected["x"]!=55||Selected["w"]!=30)throw new Exception("Legacy slot edit");
    foreach(int i in new[]{1,2,4,5,6}){Begin(new Point(view.Width/2,view.Height/2),i,true);view.Refresh();if(!view.Ready||!Valid(Selected))throw new Exception("OpenGL test");}
    MoveAxis("x",23.39);MoveAxis("y",22.61);view.Refresh();
    if(!view.Ready||rx.IsEmpty||Math.Abs(Selected["x2"]-53.39)>.001)throw new Exception("Move test");
    Undo();TestCorners();TestDimensions();TestRadiusDrag();TestFolds();TestSnap();TestLocks();TestLayout();TestMetal();TestLinkUI();TestPartUI();TestAssembly(true);TestCanvasMenu();TestShortcuts();TestInspection(true);Close();
 }
}
