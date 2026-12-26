using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static Item CircleAt(double x,double y,double d)=>new(){{"t",1},{"x",x},{"y",y},{"d",d}};
    static Item SegmentAt(double x,double y,double x2,double y2)=>new(){{"t",6},{"x",x},{"y",y},{"x2",x2},{"y2",y2}};
    void TestLinks(){
        static void Near(double a,double b){
            if(Math.Abs(a-b)>1e-6)throw new Exception($"Relation {a} versus {b}");
        }
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Symmetry.cntr1"));
        doc.list[0]["x"]=30;
        SolveLinks(doc.list,doc.Links,[0]);Near(doc.list[1]["x"],150);
        var fromSketch=new PartStep(SketchPlane.Principal(0,doc.w,doc.h),doc.w,doc.h,doc.list,10,false,doc.Fields()){Links=doc.Links};
        CheckVolume(BuildPart([fromSketch]),4500*Math.PI);
        List<Item> items=[CircleAt(10,20,10),CircleAt(30,40,4),CircleAt(60,40,8)];
        List<SketchRelation> equal=[new("equal",0,1),new("equal",0,2)];
        SolveLinks(items,equal,[2]);Near(items[1]["d"],8);Near(items[0]["d"],8);
        SolveLinks(items,[new("touch",0,1)],[0]);Near((Pos(items[0])-Pos(items[1])).Length(),8);
        SolveLinks(items,[new("center",0,1)],[1]);Near((Pos(items[0])-Pos(items[1])).Length(),0);
        SolveLinks(items,[new("distance",0,1,Value:34)],[1]);Near((Pos(items[0])-Pos(items[1])).Length(),34);
        items=[SegmentAt(0,0,20,0),SegmentAt(10,5,14,8),CircleAt(2,8,6)];
        SolveLinks(items,[new("parallel",0,1)],[0]);Near(items[1]["y2"],5);
        SolveLinks(items,[new("normal",0,1),new("joint",0,1,Ends:1)],[0]);
        Near(items[1]["x2"],20);Near(items[1]["x"],20);Near(items[1]["y"],0);
        SolveLinks(items,[new("angle",0,1,Value:45)],[0]);Near(UnitOf(VectorOf(items[1])).X,Math.Sqrt(.5));
        SolveLinks(items,[new("touch",0,2)],[0]);Near(items[2]["y"],3);
        SolveLinks(items,[new("middle",0,2)],[0]);Near(items[2]["x"],10);Near(items[2]["y"],0);
        items=[CircleAt(20,30,10),CircleAt(50,50,5),SegmentAt(50,0,50,60)];
        SolveLinks(items,[new("mirror",0,1,2)],[0]);Near(items[1]["x"],80);Near(items[1]["y"],30);
        items.RemoveAt(2);
        var step=Block(0) with{Items=items,Links=[new("equal",0,1)],Expressions=new(){{"i2.d","12"}}};
        doc=new(){part=new()};
        var result=BuildPart([step]);CheckVolume(result,2*36*Math.PI*20);
        var saved=JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(result.Resolved));
        CheckVolume(BuildPart(saved),result.Volume);
        try{SolveLinks(items,[new("center",0,1),new("distance",0,1,Value:20)],[0]);throw new Exception("Conflicting constraints");}
        catch(InvalidOperationException){}
    }
    void TestLinkUI(){
        doc=new(){list=[CircleAt(40,40,10),CircleAt(80,40,20),CircleAt(120,40,30)]};
        history.Clear();redo.Clear();Open();Fit();SelectItems([0,1,2]);
        if(right.Controls["addRelation"]==null)throw new Exception("Relation menu");
        AddLink(new("equal",0,1));Choose(0,2);
        if(!SetValue(Selected,"d",16)||doc.list.Any(o=>o["d"]!=16))throw new Exception("Linked resize");
        Undo();if(doc.list.Any(o=>o["d"]!=10))throw new Exception("Undo linked resize");
        Redo();Choose(0,1);Delete();
        if(doc.Links.Count!=1||doc.Links[0].B!=1)throw new Exception("Delete link");
        Choose(0,0);doc.list[1]["locked"]=1;
        if(SetValue(Selected,"d",24)||Selected["d"]!=16)throw new Exception("Locked link");
        doc.list[1].Remove("locked");SelectItems([0,1]);AddLink(new("center",0,1));
        Choose(0,1);MoveAxis("x",77);
        if(doc.list.Any(o=>o["x"]!=77))throw new Exception("Linked movement");
    }
}
