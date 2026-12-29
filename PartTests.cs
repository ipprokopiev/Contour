using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;
partial class Contour {
    static void CheckVolume(PartBody b,double expected,double tolerance=.1){
        if(Math.Abs(b.Volume-expected)>tolerance)throw new Exception($"Volume {b.Volume} vs {expected}");
    }
    static PartStep Block(int i)=>new(SketchPlane.Principal(i,100,60),100,60,[],20,false,new(){{"w",100},{"h",60}});
    void TestPartGeometry(){
        doc=new(){part=new()};
        for(int i=0;i<3;i++){
            var b=BuildPart([Block(i)]);
            CheckVolume(b,120000);
            if(b.Planes.Count!=6)throw new Exception("Block walls");
            foreach(var wall in b.Planes){
                var plane=FaceFrame(wall,out double w,out double h);
                Item rect=new(){{"t",4},{"x",w/2-5},{"y",h/2-3},{"w",10},{"h",6}};
                var step=new PartStep(plane,w,h,[rect],5,false,new());
                CheckVolume(BuildPart([Block(i),step]),120300);
                CheckVolume(BuildPart([Block(i),step with{Cut=true,Depth=-5}]),119700);
            }
        }
        var block=BuildPart([Block(0)]);
        var top=FaceFrame(block.Planes.First(f=>f.Plane.N.Z>.99),out var width,out var height);
        var hole=Make(1,new(50,30));hole["d"]=10;
        var drill=new PartStep(top,width,height,[hole],-30,true,new());
        var drilled=BuildPart([Block(0),drill]);
        CheckVolume(drilled,120000-20*25*Math.PI,.00001);
        TestRegions();
        var through=BuildPart([Block(0),drill with{Depth=-1,Through=true}]);
        var saved=JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(through.Resolved));
        saved[0]=saved[0] with{Depth=60};
        var deeper=BuildPart(saved);
        CheckVolume(deeper,360000-60*25*Math.PI,.00001);
        if(deeper.Resolved[1].Depth>=-60)throw new Exception("Through cut did not follow base");
        var tilted=Tilt(top,width,height,-10,25,15);
        Item recess=new(){{"t",4},{"x",46},{"y",26},{"w",8},{"h",8}};
        CheckVolume(BuildPart([Block(0),new PartStep(tilted,width,height,[recess],-3,true,new())]),120000-192);
        var lines=new List<Item>();
        foreach(var (x,y,x2,y2) in new[]{(5,5,45,5),(5,25,45,5),(5,25,5,5)})
            lines.Add(new(){{"t",6},{"x",x},{"y",y},{"x2",x2},{"y2",y2}});
        CheckVolume(BuildPart([Block(0) with{Items=lines}]),8000);
        var polygon=Make(5,new(50,30));polygon["r"]=25;
        var hex=Block(0) with{Items=[polygon]};
        var hexBody=BuildPart([hex]);
        var angled=FaceFrame(hexBody.Planes.First(f=>Math.Abs(f.Plane.N.X)>.5&&Math.Abs(f.Plane.N.Y)>.3),out width,out height);
        var slot=Make(4,new(6,5));slot["w"]=8;slot["h"]=8;
        var step2=new PartStep(angled,width,height,[slot],-4,true,new());
        CheckVolume(BuildPart([hex,step2]),hexBody.Volume-256);
        doc.part.Steps=[hex,step2];
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        CheckVolume(BuildPart(doc.part.Steps),hexBody.Volume-256);
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Part.json"));
        var sample=BuildPart(doc.part.Steps);
        if(doc.part.Steps.Count!=5||Math.Abs(sample.Extent.Z-50)>.001||Math.Abs(sample.Volume-372860)>30)
            throw new Exception($"Saved multi-plane part {sample.Volume}, {sample.Extent}");
        if(sample.Resolved[4].Plane.Link?.Source!=3||sample.Resolved[1].Plane.Link?.Source!=1)throw new Exception("Legacy face migration");
        var legacy=sample.Resolved.ToList();
        legacy[0]=legacy[0] with{Depth=30};
        var rebuilt=BuildPart(legacy);
        if(Math.Abs(rebuilt.Resolved[4].Plane.Origin.Z-62)>.001||Math.Abs(rebuilt.Extent.Z-62)>.001)
            throw new Exception("Legacy dependent faces");
        TestHistory();
    }
    void TestRegions(){
        Item rect=new(){{"t",4},{"x",10},{"y",10},{"w",80},{"h",40}};
        Item circle=new(){{"t",1},{"x",50},{"y",30},{"d",10}};
        var s=Block(0) with{Items=[rect,circle],Regions=["4.1"]};
        CheckVolume(BuildPart([s]),(3200-25*Math.PI)*20,.0001);
        CheckVolume(BuildPart([s with{Regions=["1.2|4.1"]}]),25*Math.PI*20,.0001);
        CheckVolume(BuildPart([s with{Regions=["4.1","1.2|4.1"]}]),64000);
        var crossed=s with{Items=[rect,new(){{"t",4},{"x",40},{"y",0},{"w",10},{"h",60}}],Regions=["4.1|4.2"]};
        CheckVolume(BuildPart([crossed]),8000);
        CheckVolume(BuildPart([crossed with{Regions=["4.1#0"]}]),24000);
        CheckVolume(BuildPart([crossed with{Regions=["4.1#1"]}]),32000);
        var edited=JsonSerializer.Deserialize<PartStep>(JsonSerializer.Serialize(s));
        edited.Items[1]["d"]=20;
        CheckVolume(BuildPart([edited]),(3200-100*Math.PI)*20,.0001);
    }
    void TestHistory(){
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Parametric.json"));
        var vars=new Dictionary<string,string>(Part.Parameters){["Дебелина"]="2 * (16 + 4)",["Диаметър"]="12,5"};
        var steps=Part.Steps.ToList();
        steps[0]=steps[0] with{Expressions=new(steps[0].Expressions){{"w","200"}}};
        var b=BuildPart(steps,vars);
        var holes=b.Resolved[1];
        if(holes.Depth!=-43||holes.Items[2]["x"]!=184.5||holes.Items.Any(o=>o["d"]!=12.5)||
           Math.Abs(b.Extent.Z-72)>.001||Math.Abs(b.Resolved[4].Plane.Origin.Z-72)>.001||
           Math.Abs(b.Resolved[3].Depth+75)>.001||b.Resolved[2].Items[0]["x"]!=57)
            throw new Exception("Recompute linked parameters");
        static void Reject(Action run){
            try{run();}catch(InvalidOperationException){return;}
            throw new Exception("Invalid change accepted");
        }
        Reject(()=>DimensionValues(new(){{"А","Б+1"},{"Б","А/2"}}));
        Reject(()=>DimensionValues(new(){{"Тест","1/0"}}));
        Reject(()=>BuildPart(steps.Skip(1),vars));
        steps[2]=steps[2] with{Suppressed=true};
        Reject(()=>BuildPart(steps,vars));
        steps[2]=steps[2] with{Suppressed=false};
        steps[4]=steps[4] with{Suppressed=true};
        if(BuildPart(steps,vars).Volume<=b.Volume)throw new Exception("Suppression");
        var ring=Block(0) with{Items=[new(){{"t",1},{"x",40},{"y",20},{"d",24}},new(){{"t",1},{"x",40},{"y",20},{"d",12}}]};
        CheckVolume(BuildPart([ring]),Math.PI*(144-36)*20,.0001);
    }
    void TestPartUI(){
        TestDraftUI();
        TestConstructionUI();
        TestAdvancedUI();
        TestLoftUI();
        TestDirectUI();
        TestBodiesUI();
        TestFrameSelection();
        TestRegionUI();
        TestSavedSketchUI();
        doc=new(){part=new()};history.Clear();Open();Fit();view.Refresh();
        if(!view.Ready||planeCards.Count!=3||!partTools.Visible)throw new Exception("Part mode");
        for(int i=0;i<3;i++){
            var p=planeCards[i];
            if(PartHit(new((int)p.Average(a=>a.X),(int)p.Average(a=>a.Y)))!=i+1)throw new Exception("Plane selection");
        }
        BeginSketch(Block(0).Plane,100,60);
        StartFeature(false);view.Refresh();
        if(pull?.Result==null||!view.Ready||StepCount!=0)throw new Exception("Preview extrusion");
        CheckVolume(pull.Result,120000);
        var tip=pull.Arrow;
        ModelDown(new(MouseButtons.Left,1,(int)tip.X,(int)tip.Y,0));
        if(!pull.Drag)throw new Exception("Depth drag");
        PartMouseUp(new(MouseButtons.Left,1,(int)tip.X,(int)tip.Y-28,0));view.Capture=false;
        if(pull.Value<=20||pull.Result.Volume<=120000)throw new Exception("Drag depth");
        pull.Field.Text="0";UpdatePull();ClosePull(true);
        if(pull==null||pull.Apply.Enabled||StepCount!=0)throw new Exception("Invalid depth");
        pull.Field.Text="20,5";UpdatePull();CheckVolume(pull.Result,123000);
        ClosePull(false);
        if(inModel||StepCount!=0||Part.Draft==null)throw new Exception("Cancel preview");
        StartFeature(false);ClosePull(true);view.Refresh();
        var topFace=cubeFaces.Single(f=>f.Id==5).Corners;
        var cubePoint=new Point((int)topFace.Average(v=>v.X),(int)topFace.Average(v=>v.Y));
        ModelDown(new(MouseButtons.Left,1,cubePoint.X,cubePoint.Y,0));view.Refresh();
        if(elevation!=Math.PI/2||yaw!=0)throw new Exception("View cube");
        var mid=new Point(view.Width/2,view.Height/2);
        var click=new MouseEventArgs(MouseButtons.Left,1,mid.X,mid.Y,0);
        ModelDown(click);PartMouseUp(click);
        if(picked==0||body.Planes[picked-1].Plane.N.Z<.99)throw new Exception("Face pick");
        sketchTool.PerformClick();view.Refresh();
        if(inModel||Part.Draft?.Link?.Source!=1||Part.Draft.N.Z<.99||sketchTool.Enabled)
            throw new Exception("Sketch on preselected face");
        CancelSketch();view.Refresh();
        sketchTool.PerformClick();view.Refresh();
        if(!choosingPlane||!sketchTool.Chosen||!inModel||
           !Enumerable.Range(0,3).All(i=>right.Controls["plane"+i]?.Text==planeNames[i]))
            throw new Exception("Choose sketch plane");
        Message escape=new();ProcessCmdKey(ref escape,Keys.Escape);
        if(choosingPlane||Part.Draft!=null||sketchTool.Chosen)throw new Exception("Cancel plane selection");
        sketchTool.PerformClick();
        ModelDown(click);PartMouseUp(click);view.Refresh();
        if(inModel||choosingPlane||Part.Draft?.Link?.Source!=1||Part.Draft.N.Z<.99)
            throw new Exception("Sketch before face selection");
        CancelSketch();view.Refresh();
        ModelDown(click);PartMouseUp(click);
        StartFeature(true);view.Refresh();
        if(reference.Count!=1||inModel||tools[2].Visible)throw new Exception("Face sketch");
        Choose(1);PointerDown(Point.Round(ScreenPt(doc.w/2,doc.h/2)));view.Capture=false;
        StartFeature(true);view.Refresh();
        if(pull?.Result==null||pull.Result.Volume>=body.Volume||StepCount!=1)throw new Exception("Preview cut");
        pull.ThroughButton.PerformClick();ClosePull(true);view.Refresh();
        if(!Part.Steps.Last().Through)throw new Exception("Through cut control");
        elevation=Math.PI/2;yaw=0;view.Refresh();
        if(PartHit(mid)!=0||!view.Ready)throw new Exception("Through hole");
        Undo();view.Refresh();
        if(inModel||doc.list.Count!=1||StepCount!=1)throw new Exception("Undo feature");
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        Open();Fit();view.Refresh();
        if(inModel||doc.list.Count!=1||reference.Count==0)throw new Exception("Resume face sketch");
        CommitProfile(true,-25);
        var last=Part.Steps[^1];
        BeginSketch(last.Plane,last.Width,last.Height,last);
        CommitProfile(true,-4);
        if(StepCount!=2||PartHit(mid)==0)throw new Exception("Replace hole with blind pocket");
        var first=Part.Steps[0];
        BeginSketch(first.Plane,first.Width,first.Height,first);
        if(StepCount!=0||Part.EditIndex!=0)throw new Exception("Rollback sketch");
        CommitProfile(false,40);
        if(StepCount!=2||Part.Steps[1].Plane.Origin.Z!=40)throw new Exception("Edit base");
        Undo();Redo();view.Refresh();
        if(!inModel||Part.Steps.Count!=2||body.Extent.Z!=40)throw new Exception("Replay edit");
        SelectOperation(0,true);
        CheckVolume(body,240000);
        SelectOperation(-1);
        if(body.Volume>=240000)throw new Exception("Preview restore");
        string before=JsonSerializer.Serialize(doc);
        try{ApplyHistory([Part.Steps[1]],Part.Parameters,0);}catch(InvalidOperationException){}
        if(JsonSerializer.Serialize(doc)!=before)throw new Exception("Rollback failed edit");
    }
    void TestFrameSelection(){
        doc=new(){part=new()};history.Clear();Open();Fit();
        BeginSketch(SketchPlane.Principal(0,100,100),100,100);
        doc.list=[CircleAt(12,13,10),CircleAt(86,11,10),CircleAt(12,90,10),CircleAt(88,90,10)];
        addTool.PerformClick();view.Refresh();
        if(!SelectingRegions||regionView.Areas.Count!=5)throw new Exception("Missing frame around circles");
        int Hit(double x,double y)=>RegionHit(Point.Round(RegionPoint(new(x,y))))-1;
        int frame=Hit(50,50),circle=Hit(12,13);
        if(regionView.Areas[frame].Profile!="frame"||regionView.Areas[circle].Profile!="1.1")
            throw new Exception("Frame and circle hit testing");
        ToggleArea(frame);addTool.PerformClick();view.Refresh();
        CheckVolume(pull.Result,(10000-100*Math.PI)*pull.Value);
        if(pull.Result.Bodies.Count!=1)throw new Exception("Expected one perforated plate");
        ClosePull(false);ToggleArea(circle);addTool.PerformClick();
        CheckVolume(pull.Result,(10000-75*Math.PI)*pull.Value);
        ClosePull(false);ToggleArea(circle);addTool.PerformClick();
        var depth=pull.Value;ClosePull(true);
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));Open();Fit();
        CheckVolume(body,(10000-100*Math.PI)*depth);
        ShowSketches();if(regionView.Areas.Count!=5)throw new Exception("Saved frame missing");
        HideSketches();
    }
    void TestRegionUI(){
        doc=new(){part=new()};history.Clear();Open();Fit();
        BeginSketch(Block(0).Plane,100,60);
        doc.list=[new(){{"t",4},{"x",10},{"y",10},{"w",80},{"h",40}},
            new(){{"t",1},{"x",50},{"y",30},{"d",10}}];
        finishTool.PerformClick();view.Refresh();
        if(!SelectingRegions||addTool.Enabled||cutTool.Enabled||regionView.Areas.Count!=3||!view.Ready)
            throw new Exception("Finish sketch for selection");
        elevation=Math.PI/2;yaw=0;view.Refresh();
        var origin=Point.Round(RegionPoint(new(20,30)));
        MouseEventArgs Drag(int y)=>new(MouseButtons.Left,1,origin.X,origin.Y+y,0);
        ModelDown(Drag(0));ModelMove(Drag(-2));
        if(pull!=null)throw new Exception("Drag threshold");
        ModelMove(Drag(-32));view.Refresh();
        if(pull is not {Drag:true,Cut:false,Value:>0}||pull.Axis.Y>=0||pull.Targets.Count!=1)
            throw new Exception("Top view direct extrusion");
        PartMouseUp(Drag(-32));view.Capture=false;view.Refresh();
        CheckVolume(pull.Result,(3200-25*Math.PI)*pull.Value);
        ClosePull(false);SetAreas([]);FitModel();view.Refresh();
        void Pick(double x){
            var pt=Point.Round(RegionPoint(new(x,30)));
            var e=new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0);
            ModelDown(e);PartMouseUp(e);
        }
        Pick(20);Pick(50);
        if(Part.SelectedRegions.Length!=2)throw new Exception("Select multiple areas");
        Pick(50);
        if(!Part.SelectedRegions.SequenceEqual(new[]{"4.1"})||!addTool.Enabled)throw new Exception("Select outer area");
        addTool.PerformClick();CheckVolume(pull.Result,(3200-25*Math.PI)*20);
        ClosePull(false);
        if(!SelectingRegions||Part.SelectedRegions.Length!=1)throw new Exception("Back to contours");
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));Open();Fit();view.Refresh();
        if(!SelectingRegions||!addTool.Enabled)throw new Exception("Reopen finished sketch");
        addTool.PerformClick();ClosePull(true);view.Refresh();
        if(SelectingRegions||Part.Steps.Single().Items.Count!=2)throw new Exception("Store full sketch");
        Undo();view.Refresh();
        if(!SelectingRegions||Part.SelectedRegions.Length!=1)throw new Exception("Undo extrusion");
        Redo();view.Refresh();
        var step=Part.Steps.Single();
        BeginSketch(step.Plane,step.Width,step.Height,step);
        finishTool.PerformClick();view.Refresh();
        if(!Part.SelectedRegions.SequenceEqual(new[]{"4.1"}))throw new Exception("Restore edited regions");
        Pick(50);addTool.PerformClick();ClosePull(true);
        CheckVolume(body,64000);
        picked=body.Planes.FindIndex(p=>p.Plane.N.Z>.99)+1;
        OnFace();doc.list=[new(){{"t",1},{"x",20},{"y",20},{"d",10}},
            new(){{"t",1},{"x",60},{"y",20},{"d",8}}];
        finishTool.PerformClick();view.Refresh();
        ToggleArea(1);cutTool.PerformClick();
        CheckVolume(pull.Result,64000-16*Math.PI*10);
        ClosePull(true);
        CheckVolume(body,64000-16*Math.PI*10);
        SelectOperation(1);
        ((SoftButton)right.Controls["copySketch"]).PerformClick();
        if(Part.Editing||StepCount!=2||doc.list.Count!=2||inModel)throw new Exception("Copy sketch");
        finishTool.PerformClick();ToggleArea(0);cutTool.PerformClick();ClosePull(true);
        CheckVolume(body,64000-41*Math.PI*10);
        if(Part.Steps.Count!=3||Part.Steps[1].Regions.SequenceEqual(Part.Steps[2].Regions))
            throw new Exception("Reuse separate profiles");
    }
}
