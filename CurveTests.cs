using Clipper2Lib;
using System.Text.Json;

partial class Contour {
    void TestCurves(){
        TestExactCurves();
        doc=new(){part=new()};
        var arc=CurveItem([new(10,30),new(20,20),new(30,30)],false,CurveType.Arc);
        var chord=SegmentAt(10,30,30,30);
        var guide=CircleAt(20,25,2);guide["guide"]=1;
        CheckVolume(BuildPart([Block(0) with{Items=[arc,chord,guide]}]),1000*Math.PI);
        var ellipse=EllipseItem(new(50,30),40,20);
        CheckVolume(BuildPart([Block(0) with{Items=[ellipse]}]),4000*Math.PI,6);
        var spline=CurveItem([new(10,20),new(30,10),new(60,20),new(35,45)],true,CurveType.Spline);
        if(BuildPart([Block(0) with{Items=[spline]}]).Volume<1000)throw new Exception("Closed spline");
        var letters=LetterPaths("О",new(10,10),15);
        if(letters.Count!=2||BuildPart([Block(0) with{Items=letters}]).Volume<=0)throw new Exception("Text profile");
        var shifted=OffsetItems(ellipse,2).Single();
        if(Math.Abs(SketchSpan(shifted,true).Size-44)>.02)throw new Exception("Ellipse offset");
        if(Transformed(arc,p=>MirrorPoint(p,new(50,0),new(50,50)))["x"]!=90)throw new Exception("Mirror");
        doc.list=[arc,ellipse,spline,guide];
        var copy=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(!copy.list.All(Valid))throw new Exception("Curve load");
        using var buffer=new MemoryStream();WriteDxf(buffer,false);
        var dxf=System.Text.Encoding.ASCII.GetString(buffer.ToArray());
        if(!dxf.Contains("ARC")||dxf.Contains("CIRCLE"))throw new Exception("DXF arc / guide");
    }
    void TestCurveUI(){
        TestHandleUI();
        doc=new(){w=100,h=60};Open();Fit();view.Refresh();
        Point At(double x,double y)=>Point.Round(ScreenPt(x,y));
        StartExtra(Extra.Arc);PointerDown(At(10,30));PointerDown(At(20,20));PointerDown(At(30,30));view.Refresh();
        if(Selected==null||CurveOf(Selected)!=CurveType.Arc)throw new Exception("Arc tool");
        StartExtra(Extra.Ellipse);PointerDown(At(60,30));PointerDown(At(75,40));view.Refresh();
        if(!ClosedCurve(Selected)||Math.Abs(Selected["w"]-30)>1)throw new Exception("Ellipse tool");
        StartExtra(Extra.Guide);if(!Selected.ContainsKey("guide"))throw new Exception("Guide toggle");
        StartExtra(Extra.Guide);
        if(PatternItems(4,10,0).Count()!=3||PatternItems(5,72,0,new(50,30)).Count()!=4)throw new Exception("Pattern");
        StartExtra(Extra.Mirror);PointerDown(At(50,0));PointerDown(At(50,60));view.Refresh();
        if(doc.list.Count!=3)throw new Exception("Mirror tool");
        StartExtra(Extra.Spline);PointerDown(At(5,5));PointerDown(At(30,6));PointerDown(At(45,12));
        FinishSpline(false);view.Refresh();
        if(Selected==null||CurveOf(Selected)!=CurveType.Spline)throw new Exception("Spline tool");
        doc.list=[SegmentAt(5,20,80,20),SegmentAt(20,0,20,40),SegmentAt(60,0,60,40)];
        Choose(0);StartExtra(Extra.Trim);PointerDown(At(40,20));
        if(doc.list.Count!=4||doc.list[0]["x2"]!=20)throw new Exception("Trim tool");
        StartExtra(Extra.Extend);PointerDown(At(19,20));
        if(Math.Abs(doc.list[0]["x2"]-60)>1e-8)throw new Exception($"Extend tool {doc.list[0]["x2"]} {status.Text}");
        doc=new(){part=new(){Steps=[Block(0) with{Id=1}]}};Open();Fit();
        BeginSketch(Block(0).Plane,100,60);view.Refresh();
        StartExtra(Extra.Project);PointerDown(At(50,0));view.Refresh();
        if(doc.list.Count!=1||TypeOf(Selected)!=6)throw new Exception("Project tool");
        doc.list.Clear();CancelSketch();
    }
}
