using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    void TestLayout(){
        doc=new(){part=new()};history.Clear();Open();Fit();
        BeginSketch(SketchPlane.Principal(0,500,100),500,100);
        doc.list=[new(){{"t",4},{"x",23},{"y",30},{"w",105},{"h",40},{"r0",5},{"uid",1}},
            new(){{"t",4},{"x",202},{"y",39},{"w",20},{"h",10},{"uid",2}},
            new(){{"t",4},{"x",305},{"y",35},{"w",100},{"h",49},{"uid",3}}];
        Choose(0);view.Refresh();history.Clear();
        Point At(double x,double y)=>Point.Round(ScreenPt(x,y));
        void Click(string name)=>((Button)right.Controls.Find(name,true).Single()).PerformClick();
        PointerDown(At(9,8));PointerMove(At(440,92));view.Refresh();EndSelection(At(440,92));view.Refresh();
        if(group.Count!=3||sel!=0||!view.Ready||!rx.IsEmpty)throw new Exception("Marquee selection");
        BeginSelection(At(212,44),true);
        if(!group.SequenceEqual(new[]{0,2}))throw new Exception("Toggle selection");
        BeginSelection(At(212,44),true);
        Click("matchShape");
        if(doc.list.Any(o=>o["w"]!=105||o["h"]!=40||o["r0"]!=5)||doc.list[1]["uid"]!=2||
           SketchSpan(doc.list[1],true).Center!=212)throw new Exception("Copy geometry");
        Click("alignY");
        if(doc.list.Any(o=>o["y"]!=30))throw new Exception("Align center");
        var before=JsonSerializer.Serialize(doc);
        right.Controls.OfType<Surface>().SelectMany(r=>r.Controls.OfType<InputFrame>()).Single().Field.Text="35,5";
        Click("spaceX");
        if(doc.list[0]["x"]!=23||doc.list[1]["x"]!=163.5||doc.list[2]["x"]!=304||history.Count!=3)
            throw new Exception("Edge spacing");
        Undo();if(JsonSerializer.Serialize(doc)!=before)throw new Exception("Atomic layout undo");
        Redo();if(doc.list[2]["x"]!=304)throw new Exception("Layout redo");
        doc=new();Open();Fit();
        doc.list=[Make(1,new(30,50)),Make(1,new(80,90)),Make(1,new(140,130))];
        doc.list[0]["d"]=10;doc.list[1]["d"]=20;doc.list[2]["d"]=30;
        SelectItems([1,0,2]);SpaceGroup(false,7.5,false);
        if(doc.list[0]["y"]!=67.5||doc.list[1]["y"]!=90||doc.list[2]["y"]!=122.5||doc.list.Any(o=>o["x"]!=80))
            throw new Exception("Mixed width edge spacing");
        SpaceGroup(false,30,true);
        if(doc.list[0]["y"]!=60||doc.list[2]["y"]!=120)throw new Exception("Center spacing");
        doc.list[0]["locked"]=1;
        string locked=JsonSerializer.Serialize(doc);AlignGroup(false,0);Delete();
        if(JsonSerializer.Serialize(doc)!=locked)throw new Exception("Locked group");
        doc.list[0].Remove("locked");
        PointerDown(At(80,90));EndSelection(At(90,110));
        if(Math.Abs(doc.list[0]["x"]-90)>1||doc.list[2]["y"]-doc.list[1]["y"]!=30)
            throw new Exception("Translate selection");
        doc.list=[Make(6,new(30,20)),Make(6,new(90,50))];
        SelectItems([0,1]);AlignGroup(true,-1);
        if(doc.list[1]["x"]!=30||doc.list[1]["x2"]!=60)throw new Exception("Translate both endpoints");
        var polygon=Make(5,new(100,50));polygon["n"]=4;polygon["r"]=25;polygon["r0"]=5;
        if(Math.Abs(SketchSpan(polygon,true).End-(130-5*Math.Sqrt(2)))>1e-8)
            throw new Exception("Spacing at rounded polygon");
        spacingText="10";Choose(0);
    }
}
