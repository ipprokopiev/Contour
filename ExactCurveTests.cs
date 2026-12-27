using Clipper2Lib;
using System.Text;
using System.Text.Json;

partial class Contour {
    void TestExactCurves(){
        var oval=EllipseItem(new(50,30),20,40);
        var part=Block(0) with{Id=1,Items=[oval]};
        using var step=new MemoryStream();
        var result=BuildPart([part],stepOutput:step);
        CheckVolume(result,4000*Math.PI,.01);
        if(result.Planes.Count!=2||!Encoding.ASCII.GetString(step.ToArray()).Contains("ELLIPSE("))throw new Exception("Analytic STEP ellipse");
        CheckVolume(BuildPart([Block(0) with{Import=new(false,step.ToArray())}]),4000*Math.PI,.01);
        var spline=CurveItem([new(10,30),new(30,10),new(60,20),new(40,45)],true,CurveType.Spline);
        spline["wt1"]=1.7;
        using var step2=new MemoryStream();
        var curved=BuildPart([part with{Items=[spline]}],stepOutput:step2);
        if(!Encoding.ASCII.GetString(step2.ToArray()).Contains("B_SPLINE_CURVE"))throw new Exception("Spline STEP");
        CheckVolume(BuildPart([Block(0) with{Import=new(false,step2.ToArray())}]),curved.Volume,.02);
        doc=new(){w=100,h=60,list=[oval,spline]};
        using var buffer=new MemoryStream();WriteDxf(buffer,false);
        var text=Encoding.ASCII.GetString(buffer.ToArray());
        if(!text.Contains("ELLIPSE")||!text.Contains("SPLINE")||text.Contains("\r\nLINE\r\n"))throw new Exception("Exact DXF");
        buffer.Position=0;var copy=ReadDxf(buffer,out var note);
        if(note!=""||copy.list.Count!=2||copy.list[1]["wt1"]!=1.7)throw new Exception("DXF spline reload "+note);
        CheckVolume(BuildPart([part with{Items=[copy.list[1]]}]),curved.Volume,.001);
        var half=CutMath(oval,new(59,30),false,[SegmentAt(50,0,50,60)]).Single();
        CheckVolume(BuildPart([part with{Items=[half,SegmentAt(50,10,50,50)]}]),2000*Math.PI,.001);
        var extend=CutMath(half,CurvePoints(half)[1],true,[SegmentAt(55,0,55,60)]).Single();
        if(extend["sweep"]<=Math.PI)throw new Exception("Ellipse extension");
        var arc=CurveItem([new(0,10),new(10,0),new(20,10)],false,CurveType.Arc);
        var quarter=CutMath(arc,new(3,3),false,[SegmentAt(10,-10,10,30)]).Single();
        if(Math.Abs(ControlsOf(quarter)[0].x-10)>1e-6)throw new Exception("Trim arc");
        var path=CurveItem([new(0,10),new(10,5),new(20,10)],false,CurveType.Spline);
        var rail=CurveItem([new(0,0),new(30,2),new(60,8)],false,CurveType.Spline);
        var swept=BuildPart([part with{Items=[CircleAt(50,30,4)],Spec=new("Sweep",Guide:rail)}]);
        CheckVolume(swept,swept.Resolved[0].Depth*4*Math.PI,.1);
        CheckVolume(BuildPart([part with{Items=[Transformed(spline,p=>MirrorPoint(p,new(50,0),new(50,60)))]}]),curved.Volume,.02);
        CheckVolume(BuildPart([part with{Items=[Transformed(oval,p=>TurnPoint(p,new(50,30),.4))]}]),4000*Math.PI,.01);
        path["wt1"]=2;
        var oldKey=string.Join("+",Enumerable.Range(0,40).Select(i=>"line.1.edge"+i).Append("line.2").Order(StringComparer.Ordinal));
        var enclosed=part with{Items=[path,SegmentAt(20,10,0,10)],Regions=[oldKey]};
        if(BuildPart([enclosed]).Volume<=0)throw new Exception("Legacy spline region");
        var trimmed=CutMath(path,new(10,5),false,[SegmentAt(5,0,5,20),SegmentAt(15,0,15,20)]);
        if(trimmed.Count!=2||Math.Abs(Net(trimmed[0]).Poles[^1].x-5)>1e-5)throw new Exception("Trim spline");
        var longer=CutMath(path,new(19,9),true,[SegmentAt(25,0,25,30)]).Single();
        if(Math.Abs(Net(longer).Poles[^1].x-25)>1e-5)throw new Exception("Extend spline");
        var saved=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(!saved.list.All(Valid))throw new Exception("NURBS persistence");
    }
    void TestHandleUI(){
        var spline=CurveItem([new(10,30),new(40,10),new(80,30)],false,CurveType.Spline);
        doc=new(){w=100,h=60,list=[spline]};Open();Fit();Choose(0,0);view.Refresh();
        Point At(double x,double y)=>Point.Round(ScreenPt(x,y));
        PointerDown(At(40,10));PointerMove(At(45,15));EndHandle(true);
        if(Math.Abs(ControlsOf(Selected)[1].x-45)>.5)throw new Exception("Drag spline");
        var net=Net(Selected);var arm=net.Poles[4];
        PointerDown(At(arm.x,arm.y));PointerMove(At(58,21));EndHandle(true);
        net=Net(Selected);
        if(Math.Abs(net.Poles[4].y-21)>.5||Length2D(Mix(net.Poles[2],net.Poles[4],.5),net.Poles[3])>.001)throw new Exception("Smooth tangent");
        Undo();Undo();
        if(ControlsOf(doc.list[0])[1].x!=40)throw new Exception("Curve drag undo");
    }
}
