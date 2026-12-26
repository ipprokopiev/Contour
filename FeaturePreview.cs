using System.Numerics;
using System.Globalization;

partial class Contour {
    sealed class PullPreview(bool cut,double value){
        public readonly bool Cut=cut;
        public double Value=value,StartValue;
        public PartBody Result,LastValid;
        public RenderMesh Camera;
        public TextBox Field;
        public InputFrame Frame;
        public Label Note;
        public SoftButton Apply,ThroughButton;
        public bool Through,Sync;
        public Vector3 Anchor,Direction;
        public int Sense=1;
        public Vector2 Arrow,Axis,DragAxis;
        public Rectangle Label;
        public bool Drag;
        public Point Press;
    }
    PullPreview pull;
    readonly System.Windows.Forms.Timer pullTimer=new(){Interval=100};
    static string DepthText(double value)=>value.ToString("G15",CultureInfo.InvariantCulture).Replace('.',',');
    void Extrude(bool cut){
        if(CornerMode&&corners.Count>0){if(previewSize==null)return;ApplyCorners();}
        if(!Reusing&&StepCount>0&&doc.list.Count==0){
            status.Text="    Първо начертайте затворен контур върху равнината.";
            RefreshPartTools();return;
        }
        var previous=Part.Editing?Part.Steps[StepCount]:null;
        double initial=previous!=null&&previous.Cut==cut?(cut?-previous.Depth:previous.Depth):cut?10:20;
        var first=SelectingRegions?ChosenAreas().First():null;
        var plane=first?.Source?.Plane??Part.Draft;
        double x=doc.w/2,y=doc.h/2;
        if(first!=null){
            var anchor=first.Anchor();
            x=anchor.x;y=anchor.y;
        }else if(doc.list.Count>0){
            var o=doc.list[0];
            x=o["x"];y=o["y"];
            if(TypeOf(o)==4){x+=o["w"]/2;y+=o["h"]/2;}
            if(TypeOf(o)==6){x=doc.list.Average(l=>l["x"]);y=doc.list.Average(l=>l["y"]);}
        }
        int sense=cut?-CutSense(first?.Source):1;
        pull=new(cut,initial){Anchor=plane.World(x,y).Float(),Through=cut&&previous?.Through==true,
            Direction=plane.N.Float()*sense,Sense=sense};
        inModel=true;over=0;requestedCut=cut;position.Text="";
        Choose(0);
        if(!Reusing){
            FitModel();
            var n=plane.N;
            if(Math.Abs(n.Z)<.9)yaw=Math.Atan2(n.X,n.Y)+.62;
            if(n.Z<-.1)elevation=-.62;
        }
        status.Text="    Влачете стрелката за дълбочина   ·   Enter за прилагане   ·   Esc за връщане";
        UpdatePull();pull.Field.Focus();pull.Field.SelectAll();
    }
    void PullInspector(){
        var p=pull;
        right.Controls.Add(Title(p.Cut?"Изрязване":"Изтегляне",220,16));
        right.Controls.Add(Caption(Reusing?$"Скици   ·   {ChosenAreas().Select(a=>a.Source.Id).Distinct().Count()}":$"Скица   ·   {Part.Draft.Name}",216));
        PartNote(SelectedKeys is {} keys?$"Избрани контури   ·   {keys.Length}":doc.list.Count==0?"Цялата рамка":$"Елементи в скицата   ·   {doc.list.Count}",31);
        if(Reusing)PartNote("Размерът важи за всички избрани контури.",51);
        right.Controls.Add(Rule(215));
        right.Controls.Add(Caption("Дълбочина (мм)",218));
        p.Field=new TextBox{Text=DepthText(p.Value)};
        p.Frame=new InputFrame(p.Field,"Дълбочина (мм)",214);
        right.Controls.Add(p.Frame);
        p.Field.TextChanged+=(_,_)=>{
            if(p.Sync)return;
            p.Through=false;
            if(!p.Drag)pullTimer.Stop();
            p.Result=null;
            p.Note.Text="Преизчисляване…";
            if(!pullTimer.Enabled){pullTimer.Interval=p.Drag?40:140;pullTimer.Start();}
        };
        right.Controls.Add(ActionButton("Обърни посоката","\uE8AB",216,()=>{
            if(Parse(p.Field.Text,out var value)){
                p.Sync=true;p.Field.Text=DepthText(-value);p.Sync=false;UpdatePull();
            }
        },false,false));
        if(p.Cut){
            p.ThroughButton=ActionButton("През целия детайл","\uE74B",216,()=>{
                p.Through=!p.Through;
                if(p.Through&&(!Parse(p.Field.Text,out var d)||Math.Abs(d)<.001)){
                    p.Sync=true;p.Field.Text="1";p.Sync=false;
                }
                UpdatePull();
            },false,false);
            right.Controls.Add(p.ThroughButton);
        }
        p.Note=Caption("",214,Reusing?105:86);p.Note.Font=Ui(14);
        right.Controls.Add(p.Note);
        p.Apply=ActionButton("Приложи","\uE73E",216,()=>ClosePull(true),true);
        right.Controls.Add(p.Apply);
        right.Controls.Add(ActionButton(regionView==null?"Към скицата":"Към контурите","\uE72B",216,()=>ClosePull(false)));
    }
    void UpdatePull(){
        pullTimer.Stop();
        if(pull is not {} p)return;
        p.Result=null;
        try{
            if(!Parse(p.Field.Text,out double value)||Math.Abs(value)<.001)
                throw new InvalidOperationException("Въведете число с абсолютна стойност поне 0,001 мм.");
            p.Value=value;
            p.Result=PreviewProfile(p.Cut,p.Cut?-value:value,p.Through);
            if(p.Through){
                p.Value=p.Sense*p.Result.Resolved[StepCount].Depth;
                p.Sync=true;p.Field.Text=DepthText(p.Value);p.Sync=false;
            }
            p.LastValid=p.Result;
            if(!p.Drag||p.Camera==null)p.Camera=p.Result;
            var size=p.Result.Extent;
            p.Note.Text=$"Габарити\n{Num(size.X)} × {Num(size.Y)} × {Num(size.Z)} мм\nОбем   {Num(p.Result.Volume/1000)} см³";
            p.Note.ForeColor=muted;
        }catch(InvalidOperationException ex){
            p.Note.Text=ex.Message;p.Note.ForeColor=warning;
        }
        if(p.ThroughButton!=null){p.ThroughButton.Chosen=p.Through;p.ThroughButton.Invalidate();}
        p.Frame.ShowError(p.Result==null);p.Apply.Enabled=p.Result!=null;
        view.Invalidate();
    }
    void ClosePull(bool apply){
        if(pull is not {} p)return;
        if(apply&&p.Result==null){UpdatePull();if(p.Result==null)return;}
        pullTimer.Stop();view.Capture=false;pull=null;
        if(apply){Push();FinishSketch(p.Result);}
        else{inModel=regionView!=null;Choose(0);}
    }
    void DrawPull(PullPreview p,RenderMesh camera){
        p.Label=Rectangle.Empty;p.Axis=Vector2.Zero;
        if(p.Result==null&&!p.Drag)return;
        var (r,d,_,factor)=view.Basis(camera,yaw,elevation,modelZoom);
        Vector2 Project(Vector3 v)=>new(Vector3.Dot(r,v)*factor,Vector3.Dot(d,v)*factor);
        var center=new Vector2(view.Width*.5f+modelPan.X,view.Height*.5f+modelPan.Y);
        var start=center+Project(p.Anchor-camera.Center);
        p.Axis=Project(p.Direction);
        if(p.Axis.Length()<factor*.03f){
            p.Axis=Vector2.Zero;
            p.Label=view.LabelAt(DepthText(p.Value)+" мм",start.X,start.Y,p.Cut?warning:blue,Color.White);
            return;
        }
        var dir=Vector2.Normalize(p.Axis)*Math.Sign(p.Value);
        var side=new Vector2(-dir.Y,dir.X);
        var end=start+p.Axis*(float)p.Value;
        var tip=end+dir*42;
        if(!p.Drag&&view.Width>60&&view.Height>60){
            // Keep the handle reachable for long cuts that extend beyond the stock.
            float length=Vector2.Distance(start,tip);
            if(dir.X!=0)length=Math.Min(length,((dir.X>0?view.Width-22:22)-start.X)/dir.X);
            if(dir.Y!=0)length=Math.Min(length,((dir.Y>0?view.Height-22:22)-start.Y)/dir.Y);
            if(length>0)tip=start+dir*length;
        }
        p.Arrow=tip;
        var color=p.Cut?Color.FromArgb(188,63,18):blue;
        PointF At(Vector2 v)=>new(v.X,v.Y);
        view.PathGL(1,Color.White,[At(start),At(tip)],6);
        view.PathGL(1,color,[At(start),At(tip)],3);
        view.PathGL(4,color,[At(tip+dir*3),At(tip-dir*16+side*9),At(tip-dir*16-side*9)]);
        var mark=tip-dir*10+side*67;
        p.Label=view.LabelAt(DepthText(p.Value)+" мм",mark.X,mark.Y,color,Color.White);
    }
    bool PullDown(MouseEventArgs e){
        if(pull is not {} p||e.Button!=MouseButtons.Left)return false;
        if(p.Label.Contains(e.Location)){p.Field.Focus();p.Field.SelectAll();return true;}
        if(p.Axis==Vector2.Zero||Vector2.Distance(p.Arrow,new(e.X,e.Y))>21)return false;
        p.Press=e.Location;p.StartValue=p.Value;p.DragAxis=p.Axis;p.Drag=true;
        view.Focus();view.Capture=true;view.Cursor=Cursors.SizeAll;return true;
    }
    void PullMove(Point pt){
        var p=pull;
        var delta=new Vector2(pt.X-p.Press.X,pt.Y-p.Press.Y);
        double value=p.StartValue+Vector2.Dot(delta,p.DragAxis)/p.DragAxis.LengthSquared();
        p.Value=Math.Round(value,2);
        p.Field.Text=DepthText(p.Value);
        view.Invalidate();
    }
}
