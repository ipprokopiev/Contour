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
        CheckVolume(drilled,120000-20*25*48*Math.Sin(Math.PI/48),.2);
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
            throw new Exception("Saved multi-plane part");
    }
    void TestPartUI(){
        doc=new(){part=new()};history.Clear();Open();Fit();view.Refresh();
        if(!view.Ready||planeCards.Count!=3||!partTools.Visible)throw new Exception("Part mode");
        for(int i=0;i<3;i++){
            var p=planeCards[i];
            if(PartHit(new((int)p.Average(a=>a.X),(int)p.Average(a=>a.Y)))!=i+1)throw new Exception("Plane selection");
        }
        BeginSketch(Block(0).Plane,100,60);
        CommitProfile(false,20);
        elevation=Math.PI/2;yaw=0;view.Refresh();
        var mid=new Point(view.Width/2,view.Height/2);
        var click=new MouseEventArgs(MouseButtons.Left,1,mid.X,mid.Y,0);
        ModelDown(click);PartMouseUp(click);
        if(picked==0||body.Planes[picked-1].Plane.N.Z<.99)throw new Exception("Face pick");
        OnFace();view.Refresh();
        if(reference.Count!=1||inModel||tools[2].Visible)throw new Exception("Face sketch");
        Choose(1);PointerDown(mid);view.Capture=false;
        CommitProfile(true,-25);view.Refresh();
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
    }
}
