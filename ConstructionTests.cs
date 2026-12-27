using System.Text.Json;

partial class Contour {
    static PartStep DatumStep(int id,string kind,DatumPick[] picks,double value=0)=>Block(0) with{
        Id=id,Form=new FormFeature("Datum",null,0,0,0){Datum=new(kind,picks,value)}};
    void TestConstruction(){
        doc=new(){part=new()};
        static void Near(double a,double b){
            if(Math.Abs(a-b)>1e-5)throw new Exception($"Construction {a} versus {b}");
        }
        var a=new DatumPick(new(0,0,3));var b=new DatumPick(new(20,0,3));var c=new DatumPick(new(0,20,3));
        var point=DatumStep(1,"Point",[a]);
        var plane=DatumStep(2,"ThreePoints",[a with{Source=1},b,c]);
        var basis=BuildPart([point,plane]).Resolved[1];
        Near(basis.Plane.N.Z,1);Near(basis.Plane.Origin.Z,3);
        var child=Block(0) with{Id=3,Plane=OnDatum(basis,100,60)};
        var rebuilt=BuildPart([DatumStep(1,"Point",[new(new(0,0,8))]),plane,child]);
        Near(rebuilt.Resolved[2].Plane.World(50,30).Z,8);
        CheckVolume(rebuilt,120000);
        try{BuildPart([point,DatumStep(2,"ThreePoints",[a,b,b])]);throw new Exception("Collinear datum");}
        catch(InvalidOperationException){}
        try{BuildPart([point,plane with{Suppressed=true},child]);throw new Exception("Missing plane");}
        catch(InvalidOperationException){}
        var block=Block(0) with{Id=1};
        var stock=BuildPart([block]);
        DatumPick Face(int sign)=>DatumFace(stock,stock.Planes.Single(p=>p.Plane.N.Z*sign>.99));
        var mid=DatumStep(2,"Midplane",[Face(1),Face(-1)]);
        Near(BuildPart([block,mid]).Resolved[1].Plane.Origin.Z,10);
        Near(BuildPart([block with{Depth=30},mid]).Resolved[1].Plane.Origin.Z,15);
        var tube=block with{Items=[CircleAt(50,30,20)]};
        var round=BuildPart([tube]);
        var cylinder=round.JointFaces.First(f=>f.Anchor.Radius>0).Anchor;
        var pick=new DatumPick(cylinder.Point,cylinder.Normal,cylinder.Radius,"1");
        var tangent=DatumStep(2,"Tangent",[pick],90);
        var axis=DatumStep(3,"Cylinder",[pick]);
        var ring=round.CircleRims.First();
        var path=DatumStep(4,"Path",[new(default,Edge:ring.Key)],25);
        var all=BuildPart([tube,tangent,axis,path]);
        Near(Math.Abs(all.Resolved[1].Plane.Distance(cylinder.Point)),10);
        Near(Math.Abs(all.Resolved[2].Plane.N.Z),1);
        var normal=all.Resolved[3].Plane;
        Near(normal.N.Dot(normal.Origin-ring.Value.Point),0);
        Near((normal.Origin-ring.Value.Point).Length(),10);
        var two=DatumStep(2,"TwoPoints",[a,b]);
        var pattern=block with{Id=3,Depth=150,Form=new FormFeature("Linear","1",0,0,2){ReferenceId=2}};
        var array=BuildPart([block,two,pattern]);Near(array.Extent.X,250);CheckVolume(array,240000);
        var holes=block with{Id=2,Cut=true,Items=[CircleAt(25,30,8),CircleAt(75,30,8)]};
        var drilled=BuildPart([block,holes]);
        var centers=drilled.CircleRims.Values.Where(p=>p.Point.Z>19).ToArray();
        var through=DatumStep(3,"Holes",centers);
        Near(Math.Abs(BuildPart([block,holes,through]).Resolved[2].Plane.N.X),1);
        var saved=JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(all.Resolved));
        var sweep=tube with{Items=[CircleAt(50,30,4)],Spec=new("Sweep",Rail:[default,new(0,0,1),new(40,0,1)])};
        var section=DatumStep(2,"Path",[new(default,Source:1)],50);
        var onPath=BuildPart([sweep,section]).Resolved[1].Plane;
        Near(onPath.Origin.X,10);Near(onPath.Origin.Z,20);Near(onPath.N.X,1);
        Near((BuildPart(saved).Resolved[3].Plane.Origin-normal.Origin).Length(),0);
    }
    void TestConstructionUI(){
        doc=new(){part=new()};history.Clear();Open();Fit();view.Refresh();
        StartDatum("Point");SetInputs(feature,[new(new(10,10,0))]);view.Refresh();
        if(!feature.Apply.Enabled)throw new Exception("Point preview");
        EndForm(true);view.Refresh();
        StartDatum("ThreePoints");SetInputs(feature,[new(new(10,10,0),Source:1),new(new(20,10,0)),new(new(10,25,0))]);
        EndForm(true);view.Refresh();
        var frame=OnDatum(Part.Steps[1],100,60);BeginSketch(frame,100,60);view.Refresh();
        if(!SketchDatumPoints().Any())throw new Exception("Datum snap");
        if(BuildRegions().Areas.Count!=1)throw new Exception("Initial frame on construction plane");
        doc.list=[CircleAt(50,30,10)];
        if(BuildRegions().Areas.Count!=2)throw new Exception("Frame and circle on construction plane");
        CommitProfile(false,20);view.Refresh();
        CheckVolume(body,500*Math.PI);
        var top=body.Planes.FindIndex(p=>p.Plane.N.Z>.99);picked=top+1;
        StartDatum("Midplane");
        if(feature.Step.Form.Datum.Inputs.Length!=1)throw new Exception("Face preselection");
        elevation=-Math.PI/2;yaw=0;view.Refresh();
        var click=new MouseEventArgs(MouseButtons.Left,1,view.Width/2,view.Height/2,0);
        ModelDown(click);PartMouseUp(click);view.Capture=false;
        if(feature.Preview==null)throw new Exception("Midplane pick "+feature.Note.Text);
        EndForm(true);
        StartForm("Datum",3);view.Refresh();EndForm(false);
        if(Part.Steps.Count!=4)throw new Exception("Edit plane");
        Undo();if(Part.Steps.Count!=3)throw new Exception("Undo plane");Redo();
        if(Part.Steps.Count!=4)throw new Exception("Redo plane");
    }
}
