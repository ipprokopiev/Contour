partial class Contour {
    void TestAdvancedUI(){
        doc=new(){part=new(){Steps=[Block(0) with{Id=1}],NextId=2}};
        Open();Fit();view.Refresh();
        BeginSketch(Block(0).Plane,100,60);
        doc.list=[CircleAt(25,30,4),CircleAt(75,30,4)];
        CompleteSketch();SelectVisibleAreas();
        Extrude(true);pull.Field.Text="-5";InstallSpec(pull,new("Counter",8,12,2));view.Refresh();
        if(pull.Result==null)throw new Exception("Counter preview "+pull.Value+" "+pull.Note.Text);
        CheckVolume(pull.Result,120000-240*Math.PI);
        ConfigurePull(pull,"Face");yaw=0;elevation=Math.PI/2;view.Refresh();
        var pixel=new Point(view.Width/2,view.Height/2);
        var click=new MouseEventArgs(MouseButtons.Left,1,pixel.X,pixel.Y,0);
        ModelDown(click);PartMouseUp(click);view.Capture=false;
        if(pull.PickEnd||pull.Spec.Kind!="Face"||pull.Result==null)throw new Exception("Face pick "+pull.Note.Text);
        CheckVolume(pull.Result,120000-160*Math.PI);
        InstallSpec(pull,new("Tap",8,1.25));ClosePull(true);view.Refresh();
        if(body.ThreadLines.Count!=2)throw new Exception("Thread preview");
        doc=System.Text.Json.JsonSerializer.Deserialize<Sheet>(System.Text.Json.JsonSerializer.Serialize(doc));
        Open();view.Refresh();
        if(body.ThreadLines.Count!=2||Part.Steps.Last().Spec.Kind!="Tap")throw new Exception("Thread save");
        doc=new(){part=new()};Open();Fit();BeginSketch(Block(0).Plane,100,60);
        doc.list=[CircleAt(50,30,8)];CompleteSketch();
        SetAreas(regionView.Areas.Where(a=>a.Profile!="frame").Select(a=>a.Key).ToArray());
        Extrude(false);InstallSpec(pull,new("Sweep",Rail:[default,new(0,0,1),new(20,0,1)]));
        if(pull.Result==null)throw new Exception("Sweep preview "+pull.Note.Text);
        ClosePull(true);view.Refresh();CheckVolume(body,640*Math.PI);
    }
    void TestAdvanced(){
        doc=new(){part=new()};
        var block=Block(0) with{Id=1};
        var circle=block with{Items=[CircleAt(50,30,8)],Depth=5};
        var cut=circle with{Id=2,Cut=true,Operation=BodyMode.Cut};
        PartBody Drill(PullSpec spec)=>BuildPart([block,cut with{Spec=spec}]);
        CheckVolume(Drill(new("Hole",8)),120000-80*Math.PI);
        CheckVolume(Drill(new("Counter",8,12,2)),120000-120*Math.PI);
        CheckVolume(Drill(new("Sink",8,12,90)),120000-(48+152d/3)*Math.PI);
        CheckVolume(BuildPart([block with{Spec=new("Symmetric")}]),120000);
        CheckVolume(BuildPart([block with{Spec=new("Two",10)}]),180000);
        CheckVolume(BuildPart([circle with{Spec=new("Thin",1)}]),35*Math.PI);
        CheckVolume(BuildPart([circle with{Spec=new("Taper",45)}]),5*Math.PI*(16+36+81)/3);
        CheckVolume(Drill(new("Both")),120000-320*Math.PI);
        CheckVolume(Drill(new("Next")),120000-320*Math.PI);
        CheckVolume(Drill(new("Face",Target:block.Plane with{Origin=block.Plane.Origin+new P3(0,0,20)})),120000-320*Math.PI);
        var path=new P3[]{default,new(0,0,1),new(20,0,1)};
        CheckVolume(BuildPart([circle with{Depth=20,Spec=new("Sweep",Rail:path)}]),640*Math.PI);
        var guide=CurveItem([new(0,0),new(20,20),new(40,0)],false,CurveType.Arc);
        CheckVolume(BuildPart([circle with{Spec=new("Sweep",Guide:guide)}]),320*Math.PI*Math.PI);
        var plain=Drill(new("Tap",8,1.25));
        var tapped=Drill(new("Tap",8,1.25,Model:true));
        if(tapped.Volume>=plain.Volume||tapped.Volume<=120000-80*Math.PI)throw new Exception("Internal thread");
        var rod=BuildPart([circle with{Spec=new("Stud",8,1.25,Model:true)}]);
        if(rod.Volume>=80*Math.PI||rod.Volume<=150)throw new Exception("External thread");
    }
}
