using System.Numerics;
using System.Globalization;

partial class Contour {
    sealed class PullPreview(bool cut,double value){
        public PullSpec Spec;
        public bool PickEnd;
        public bool Driven=>Spec?.Guide!=null||Spec?.Kind is "Both" or "Next" or "Face";
        public BodyMode Mode=cut?BodyMode.Cut:BodyMode.Auto;
        public bool Cut=>Mode==BodyMode.Cut;
        public bool InwardMode=>Cut||Mode==BodyMode.Intersect;
        public bool Automatic;
        public string[] TargetKeys;
        public readonly Dictionary<BodyMode,SoftButton> Modes=[];
        public readonly Dictionary<string,SoftButton> BodyButtons=[];
        public SketchArea[] Areas;
        public SketchArea Handle;
        public readonly Dictionary<int,int> Inward=[];
        public int SenseFor(SketchArea a)=>InwardMode?Inward[a.Source?.Id??0]:1;
        public int Sense=>SenseFor(Handle);
        public readonly List<(SketchArea Area,PointF[][] Base,PointF[][] Cap)> Targets=[];
        public double Value=value,StartValue;
        public PartBody Result,LastValid;
        public RenderMesh Camera;
        public TextBox Field;
        public InputFrame Frame;
        public Label Note;
        public SoftButton Apply,ThroughButton;
        public bool Through,Sync;
        public Vector2 Start;
        public Vector2 Arrow,Axis,DragAxis;
        public Rectangle Label;
        public bool Drag;
        public Point Press;
    }
    PullPreview pull;
    readonly System.Windows.Forms.Timer pullTimer=new(){Interval=100};
    static string DepthText(double value)=>value.ToString("G15",CultureInfo.InvariantCulture).Replace('.',',');
    void Extrude(bool cut,SketchArea grabbed=null){
        if(CornerMode&&corners.Count>0){if(previewSize==null)return;ApplyCorners();}
        if(!Reusing&&HasProfileSteps&&doc.list.Count==0){
            status.Text="    Първо начертайте затворен контур върху равнината.";
            RefreshPartTools();return;
        }
        var previous=Part.Editing?Part.Steps[StepCount]:null;
        double initial=previous!=null&&previous.Inward==cut?(cut?-previous.Depth:previous.Depth):cut?10:20;
        RegionView regions;
        try{regions=regionView??BuildRegions();}
        catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
        var areas=SelectingRegions?ChosenAreas().ToArray():regions.Areas.ToArray();
        var first=grabbed??areas[0];
        var plane=first.Source?.Plane??Part.Draft;
        pull=new(cut,grabbed==null?initial:0){
            Areas=areas,Handle=first,Camera=regions.Camera,
            Automatic=grabbed!=null&&requestedCut==null&&HasProfileSteps,
            Through=grabbed==null&&cut&&previous?.Through==true};
        if(previous!=null&&previous.Inward==cut){
            pull.Mode=previous.Mode;
            pull.Spec=previous.Spec;
            pull.TargetKeys=previous.TargetBodies;
        }
        foreach(var source in areas.Select(a=>a.Source).DistinctBy(s=>s?.Id))
            pull.Inward[source?.Id??0]=-CutSense(source);
        inModel=true;over=0;requestedCut=cut;position.Text="";
        Choose(0);
        if(regionView==null){
            FitModel();
            var n=plane.N;
            if(Math.Abs(n.Z)<.9)yaw=Math.Atan2(n.X,n.Y)+.62;
            if(n.Z<-.1)elevation=-.62;
        }
        status.Text="    Влачете стрелката или контура   ·   Enter за прилагане   ·   Esc за връщане";
        if(grabbed!=null){BeginPullDrag(pull,partPress);return;}
        UpdatePull();pull.Field.Focus();pull.Field.SelectAll();
    }
    void PullInspector(){
        var p=pull;
        PullModes(p);
        SoftButton options=null;
        options=ActionButton((p.Spec?.Title??"По разстояние")+" ▾","",216,()=>PullMenu(options,p),false,false);
        options.Name="pullOptions";options.Chosen=p.Spec!=null;right.Controls.Add(options);
        if(p.Spec is {} spec){
            var hint=spec.Kind switch{
                "Tap" or "Stud"=>$"M{Num(spec.A)} × {Num(spec.B)} · "+(spec.Model?"3D":"условна"),
                "Hole" or "Counter" or "Sink"=>$"Ø {Num(spec.A)} мм",
                "Two" or "Thin" or "Offset"=>Num(spec.A)+" мм","Taper"=>Num(spec.A)+"°",
                "Sweep"=>spec.Guide!=null?"Помощна крива":"Участъци · "+(spec.Rail.Length-1),_=>""};
            if(hint!="")right.Controls.Add(ActionButton(hint+"   ✎","",216,()=>ConfigurePull(p,spec.Kind)));
        }
        right.Controls.Add(Caption($"Дълбочина (мм)   ·   {p.Areas.Length} контур"+(p.Areas.Length==1?"":"а"),218));
        p.Field=new TextBox{Text=DepthText(p.Value),ReadOnly=p.Driven};
        p.Frame=new InputFrame(p.Field,"Дълбочина (мм)",214);
        right.Controls.Add(p.Frame);
        p.Field.TextChanged+=(_,_)=>{
            if(p.Sync)return;
            p.Through=false;
            pullTimer.Stop();
            p.Result=null;
            p.Note.Text="Преизчисляване…";
            pullTimer.Interval=140;pullTimer.Start();
        };
        right.Controls.Add(ActionButton("Обърни посоката","\uE8AB",216,()=>{
            if(Parse(p.Field.Text,out var value)){
                p.Sync=true;p.Field.Text=DepthText(-value);p.Sync=false;UpdatePull();
            }
        },false,false));
        p.ThroughButton=null;
        if(p.Cut&&(p.Spec==null||p.Spec.Drill)){
            p.ThroughButton=ActionButton("През целия детайл","\uE74B",216,()=>{
                p.Through=!p.Through;
                if(p.Through&&(!Parse(p.Field.Text,out var d)||Math.Abs(d)<.001)){
                    p.Sync=true;p.Field.Text="1";p.Sync=false;
                }
                UpdatePull();
            },false,false);
            right.Controls.Add(p.ThroughButton);
        }
        PullBodies(p);RefreshTargets(p);
        p.Note=Caption("",214,78);p.Note.Font=Ui(14);
        right.Controls.Add(p.Note);
        p.Apply=ActionButton("Приложи","\uE73E",216,()=>ClosePull(true),true);
        right.Controls.Add(p.Apply);
        right.Controls.Add(ActionButton(regionView==null?"Към скицата":"Към контурите","\uE72B",216,()=>ClosePull(false)));
    }
    void UpdatePull(){
        pullTimer.Stop();
        if(pull is not {} p)return;
        if(p.PickEnd)return;
        p.Result=null;
        try{
            bool valid=Parse(p.Field.Text,out double value);
            p.Value=valid?value:0;
            if(!valid||Math.Abs(value)<.001)
                throw new InvalidOperationException("Въведете число с абсолютна стойност поне 0,001 мм.");
            p.Result=PreviewProfile(p.Cut,p.InwardMode?-value:value,p.Through,p.Mode,
                p.Mode==BodyMode.New?null:p.TargetKeys);
            if(p.Through||p.Driven){
                p.Value=p.Sense*PullDepth(p,p.Handle);
                p.Sync=true;p.Field.Text=DepthText(p.Value);p.Sync=false;
            }
            if(regionView==null&&p.LastValid==null)p.Camera=p.Result;
            p.LastValid=p.Result;
            var size=p.Result.Extent;
            p.Note.Text=$"Тела   {p.Result.Bodies.Count}    ·    {Num(p.Result.Volume/1000)} см³\n{Num(size.X)} × {Num(size.Y)} × {Num(size.Z)} мм";
            p.Note.ForeColor=muted;
        }catch(InvalidOperationException ex){
            p.Note.Text=ex.Message;p.Note.ForeColor=warning;
        }
        RefreshTargets(p);
        if(p.ThroughButton!=null){p.ThroughButton.Chosen=p.Through;p.ThroughButton.Invalidate();}
        p.Frame.ShowError(p.Result==null);p.Apply.Enabled=p.Result!=null;
        view.Invalidate();
    }
    void ClosePull(bool apply){
        if(pull is not {} p)return;
        if(p.PickEnd){p.PickEnd=false;UpdatePull();return;}
        if(apply&&p.Result==null){UpdatePull();if(p.Result==null)return;}
        pullTimer.Stop();pull=null;view.Capture=false;requestedCut=null;
        if(apply){Push();FinishSketch(p.Result);}
        else{inModel=regionView!=null;Choose(0);}
    }
}
