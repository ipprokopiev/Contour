using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static PartStep Plate(double z,int id)=>Block(0) with{
        Id=id,Depth=10,Operation=BodyMode.New,
        Plane=Block(0).Plane with{Origin=new(-50,-30,z)}
    };
    static Sheet TwoPlates()=>new(){w=100,h=60,part=new(){Steps=[Plate(0,1),Plate(10,2)],NextId=3}};
    void TestBodiesUI(){
        doc=new(){part=new()};history.Clear();redo.Clear();Open();Fit();
        BeginSketch(Block(0).Plane,100,60);
        CompleteSketch();SelectVisibleAreas();StartForm("Revolve");view.Refresh();
        var label=feature.Label;
        var mouse=new MouseEventArgs(MouseButtons.Left,1,label.X+8,label.Y+8,0);
        ModelDown(mouse);PartMouseUp(new(MouseButtons.Left,1,mouse.X,mouse.Y+90,0));view.Capture=false;
        CheckVolume(feature.Preview,Math.PI*270000);
        EndForm(true);StartForm("Revolve",0);feature.Amount.Text="180";EndForm(true);
        CheckVolume(body,Math.PI*180000);
        Undo();CheckVolume(body,Math.PI*270000);
        doc=TwoPlates();history.Clear();redo.Clear();Open();Fit();view.Refresh();
        var beforeBrowsing=JsonSerializer.Serialize(doc);
        if(!timeline.Visible||timeline.Top<view.Bottom||stages.Controls.Count!=2)throw new Exception("Timeline layout");
        int snapshots=history.Count;
        ((SoftButton)stages.Controls["stage1"]).PerformClick();view.Refresh();
        if(!reviewing||activeStep!=0||!nextStage.Enabled||previousStage.Enabled||body.Bodies.Count!=1)
            throw new Exception("Timeline first");
        nextStage.PerformClick();view.Refresh();
        if(reviewing||activeStep!=1||body.Bodies.Count!=2)throw new Exception("Timeline next");
        previousStage.PerformClick();lastStage.PerformClick();
        if(reviewing||activeStep!=-1||body.Bodies.Count!=2)throw new Exception("Timeline full");
        firstStage.PerformClick();Message escape=default;ProcessCmdKey(ref escape,Keys.Escape);
        if(reviewing||body.Bodies.Count!=2||history.Count!=snapshots||JsonSerializer.Serialize(doc)!=beforeBrowsing)
            throw new Exception("Timeline changed history");
        stages.Width=54;ShowStages(0);pageForward.PerformClick();
        if(stages.Controls["stage2"]==null||!pageBack.Visible)throw new Exception("Timeline paging");
        pageBack.PerformClick();RefreshTimeline();
        yaw=0;elevation=Math.PI/2;
        var centerPixel=new Point(view.Width/2,view.Height/2);
        if(body.Planes[PartHit(centerPixel)-1].BodyKey!="2")throw new Exception("Top plate");
        SetBodyVisibility("1",true);view.Refresh();
        var visible=BrowserMesh(body);
        if(visible.Faces.Count==0||visible.Faces.Any(f=>f.BodyKey!="1")||visible.Edges.Count*2!=body.Edges.Count||
            body.Planes[PartHit(centerPixel)-1].BodyKey!="1")throw new Exception("Isolated plate");
        SetBodyVisibility(null,true);
        ToggleSketch(Part.Steps[0]);view.Refresh();
        if(!visibleSketches.ContainsKey(1))throw new Exception("Sketch eye");
        ToggleSketch(Part.Steps[0]);
        ((SoftButton)right.Controls["groupИстория"]).PerformClick();
        if(right.Controls["step0"]!=null)throw new Exception("Collapse history");
        ((SoftButton)right.Controls["groupИстория"]).PerformClick();
        if(right.Controls["step0"]==null||JsonSerializer.Serialize(doc)!=beforeBrowsing)throw new Exception("Browser changed model");
        Fit();
        foreach(var kind in new[]{"Shell","Mirror","Linear","Circular"}){
            if(kind=="Shell")picked=body.Planes.FindIndex(f=>f.Plane.N.Z>.99&&f.BodyKey=="2")+1;
            StartForm(kind);view.Refresh();
            if(feature.Preview==null)throw new Exception(feature.Note.Text);
            EndForm(true);
            CheckVolume(BuildPart(JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(Part.Steps))),body.Volume);
            Undo();CheckVolume(body,120000);
        }
        doc=TwoPlates();history.Clear();redo.Clear();Open();Fit();view.Refresh();
        foreach(bool bevel in new[]{false,true}){
            (bevel?bevelTool:filletTool).PerformClick();view.Refresh();
            var (r,d,_,k)=view.Basis(body,yaw,elevation,modelZoom);
            foreach(var pts in body.Rims.Values.Where(a=>a.All(v=>v.Z>19.99)).Take(2)){
                var p=((pts[0]+pts[^1])/2-body.Center)*k;
                var click=new MouseEventArgs(MouseButtons.Left,1,(int)(view.Width/2+System.Numerics.Vector3.Dot(p,r)),(int)(view.Height/2+System.Numerics.Vector3.Dot(p,d)),0);
                ModelDown(click);PartMouseUp(click);view.Capture=false;view.Refresh();
            }
            if(rim.Selected.Count!=2||rim.Result==null)throw new Exception("Pick two edges");
            var h=rim.Handle;
            ModelDown(new(MouseButtons.Left,1,(int)h.X,(int)h.Y,0));
            RimUp(new((int)h.X,(int)h.Y-6));view.Capture=false;
            if(rim.Result.Resolved.Last().Depth<=2)throw new Exception("Drag edge");
            rim.Field.Text="1,5";EndRims(true);
            if(Part.Steps.Last().Depth!=1.5)throw new Exception("Manual edge size");
            CheckVolume(BuildPart(JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(Part.Steps))),body.Volume);
            StartRims(bevel,2);EndRims(false);Undo();view.Refresh();
        }
        doc=TwoPlates();history.Clear();redo.Clear();Open();Fit();view.Refresh();
        picked=body.Planes.FindIndex(f=>f.Plane.N.Z>.99&&f.BodyKey=="2")+1;
        OnFace();doc.list=[new(){{"t",1},{"x",28},{"y",30},{"d",20}},new(){{"t",1},{"x",72},{"y",30},{"d",20}}];
        CompleteSketch();SelectVisibleAreas();StartFeature(true);view.Refresh();
        pull.ThroughButton.PerformClick();
        CheckVolume(pull.Result,120000-4000*Math.PI);
        pull.BodyButtons["1"].PerformClick();
        if(!pull.BodyButtons["2"].Chosen||pull.BodyButtons["1"].Chosen||pull.Value>10.1)
            throw new Exception("Targeted through cut");
        CheckVolume(pull.Result,120000-2000*Math.PI);
        pull.BodyButtons["2"].PerformClick();
        if(pull.Apply.Enabled||pull.Result!=null)throw new Exception("No targets selected");
        pull.BodyButtons["2"].PerformClick();
        pull.Modes[BodyMode.New].PerformClick();
        if(pull.Result.Bodies.Count!=4||pull.BodyButtons.Count!=0)throw new Exception("New bodies");
        pull.Modes[BodyMode.Join].PerformClick();
        if(pull.Result.Bodies.Count!=2||pull.Result.Volume<=120000)throw new Exception("Join selected plate");
        pull.Modes[BodyMode.Intersect].PerformClick();view.Refresh();
        CheckVolume(pull.Result,60000+2000*Math.PI);
        pull.Modes[BodyMode.Cut].PerformClick();pull.ThroughButton.PerformClick();
        ClosePull(true);view.Refresh();
        if(Part.Steps.Last().TargetBodies.Single()!="2"||body.Bodies.Count!=2)throw new Exception("Store targets");
        Undo();CheckVolume(body,120000);
        Redo();CheckVolume(body,120000-2000*Math.PI);
        var saved=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        doc=saved;Open();Fit();view.Refresh();
        CheckVolume(body,120000-2000*Math.PI);
        var last=Part.Steps.Last();
        BeginSketch(last.Plane,last.Width,last.Height,last);
        CompleteSketch();StartFeature(true);
        if(pull.TargetKeys.Single()!="2"||!pull.Through)throw new Exception("Edit targets");
        ClosePull(false);
    }
    void TestBodies(){
        var block=Block(0) with{Id=1};
        PartStep Feature(string kind,double value,int axis=0,int count=2)=>Block(0) with{
            Id=2,Depth=value,Form=new(kind,"1",axis,0,count,0,new("Лице",new(0,0,20),new(1,0,0),new(0,1,0)))};
        var revolved=BuildPart([Feature("Revolve",360) with{Operation=BodyMode.New}]);
        CheckVolume(revolved,Math.PI*360000);
        CheckVolume(BuildPart([block,Feature("Shell",2)]),120000-96*56*18);
        var mirrored=BuildPart([block,Feature("Mirror",60)]);
        CheckVolume(mirrored,240000);
        if(mirrored.Bodies.Count!=2||Math.Abs(mirrored.Extent.X-220)>.01)throw new Exception("Mirror");
        var run=BuildPart([block,Feature("Linear",120,0,4)]);
        if(run.Bodies.Count!=4||Math.Abs(run.Extent.X-460)>.01)throw new Exception("Linear");
        var radial=Feature("Circular",360,2,6);
        CheckVolume(BuildPart([block,radial with{Form=radial.Form with{Offset=120}}]),720000);
        var basis=BuildPart([Block(0)]);
        var edges=basis.Rims.Where(x=>x.Value.All(v=>v.Z>19.99)).Select(x=>x.Key).Take(2).ToArray();
        foreach(bool bevel in new[]{false,true}){
            var treated=BuildPart([Block(0),Block(0) with{Depth=2,Treatment=new(bevel,edges)}]);
            if(edges.Length!=2||treated.Volume>=basis.Volume)throw new Exception("Edge treatment");
        }
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Plates.cntr1"));
        var example=BuildPart(Part.Steps);
        CheckVolume(example,120000-2000*Math.PI);
        var resized=example.Resolved.ToList();
        resized[1]=resized[1] with{Depth=15};
        var taller=BuildPart(resized);
        CheckVolume(taller,150000-3000*Math.PI);
        if(Math.Abs(taller.Bodies["1"]-60000)>.001||taller.Resolved[2].Plane.Link.BodyKey!="2")
            throw new Exception("Resize selected plate");
        doc=TwoPlates();
        var a=Plate(0,1);var b=Plate(10,2);
        var plates=BuildPart([a,b],measure:true);
        CheckVolume(plates,120000);
        if(plates.Bodies.Count!=2||plates.Planes.Count!=12||Math.Abs(plates.DrawingSize.Z-20)>.001)
            throw new Exception("Separate touching plates");
        Item rect=new(){{"t",4},{"x",40},{"y",20},{"w",20},{"h",20}};
        var tool=Plate(-5,3) with{Depth=30,Items=[rect],Operation=BodyMode.Cut,Cut=true,TargetBodies=["2"]};
        var one=BuildPart([a,b,tool]);
        CheckVolume(one,116000);
        if(Math.Abs(one.Bodies["1"]-60000)>.001||!one.Affected[3].SetEquals(["2"]))
            throw new Exception("Cut target");
        var saved=JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(one.Resolved));
        CheckVolume(BuildPart(saved),116000);
        CheckVolume(BuildPart([b,a,tool]),116000);
        CheckVolume(BuildPart([a,b,tool with{TargetBodies=null}]),112000);
        var common=tool with{Operation=BodyMode.Intersect,Cut=false};
        CheckVolume(BuildPart([a,b,common]),64000);
        CheckVolume(BuildPart([a,b,common with{TargetBodies=null}]),8000);
        var join=tool with{Operation=BodyMode.Join,Cut=false,TargetBodies=null};
        var fused=BuildPart([a,b,join]);
        CheckVolume(fused,124000);
        if(fused.Bodies.Count!=1||!fused.Affected[3].SetEquals(["1","2"]))throw new Exception("Join targets");
        CheckVolume(BuildPart([a,b,join with{TargetBodies=["1"]}]),128000);
        CheckVolume(BuildPart([a,b,join with{Operation=BodyMode.New}]),132000);
        var split=BuildPart([a,tool with{TargetBodies=null,Items=[new(rect){["y"]=-1,["h"]=62}]}]);
        CheckVolume(split,48000);
        if(split.Bodies.Count!=2)throw new Exception("Split body");
        var pair=Plate(0,1) with{Items=[new(rect){["x"]=5},new(rect){["x"]=75}]};
        var both=BuildPart([pair]);
        if(both.Bodies.Count!=2)throw new Exception("Two new bodies");
        var group=common with{TargetBodies=null,Batch=3};
        CheckVolume(BuildPart([a,b,group,group with{Id=4,Items=[new(rect){["x"]=5}]}]),16000);
        foreach(var invalid in new[]{tool with{TargetBodies=[]},tool with{TargetBodies=["missing"]},
            join with{Plane=Plate(50,1).Plane},common with{Plane=Plate(50,1).Plane}}){
            try{BuildPart([a,b,invalid]);throw new Exception("Accepted invalid targets");}
            catch(InvalidOperationException){}
        }
    }
}
