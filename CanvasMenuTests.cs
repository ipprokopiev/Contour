partial class Contour {
    void TestCanvasMenu(){
        TestCurveUI();
        ToolStripMenuItem Find(ContextMenuStrip menu,string name)=>menu.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text==name);
        void Run(Point p,string name){
            using var menu=CanvasMenu(p);
            var item=Find(menu,name);
            if(!item.Enabled)throw new Exception(name+" disabled");
            item.PerformClick();
        }
        doc=new(){w=100,h=100,list=[CircleAt(25,25,10),new(){{"t",4},{"x",40},{"y",40},{"w",30},{"h",40}}]};
        history.Clear();redo.Clear();Open();Fit();view.Refresh();
        var circle=Point.Round(ScreenPt(25,25));
        SetFilter(PickKind.Points);PointerDown(circle);view.Refresh();
        if(chosenPoint!=(25d,25d)||sel!=-1)throw new Exception("Point filter");
        SetFilter(PickKind.Circles);
        if(ItemAt(circle)!=0||ItemAt(Point.Round(ScreenPt(50,50)))!=-1)throw new Exception("Circle filter");
        PointerDown(Point.Round(ScreenPt(5,5)));EndSelection(Point.Round(ScreenPt(95,95)));
        if(sel!=0||Multi)throw new Exception("Filtered marquee");
        SetFilter(PickKind.Lines);
        doc.list.Add(new(){{"t",6},{"x",10},{"y",25},{"x2",50},{"y2",25}});
        Message key=default;ProcessCmdKey(ref key,Keys.Control|Keys.A);
        if(Multi||sel!=2||ItemAt(circle)!=2)throw new Exception("Filtered Ctrl+A");
        ProcessCmdKey(ref key,Keys.Escape);
        if(filter!=PickKind.All)throw new Exception("Clear selection filter");
        doc.list.RemoveAt(2);Choose(0);view.Refresh();
        Run(circle,"Диаметър…");
        if(sel!=0||!right.Controls.Find("property_d",true).Single().Focused)throw new Exception("Circle field");
        Run(circle,"Дублирай");
        if(doc.list.Count!=3||sel!=2||Selected["x"]!=35)throw new Exception("Duplicate circle");
        Undo();Run(circle,"Заключи");
        using(var locked=CanvasMenu(circle))if(Find(locked,"Изтрий").Enabled)throw new Exception("Locked deletion");
        Run(circle,"Отключи");
        SelectItems([0,1]);Run(circle,"Дублирай");
        if(!Multi||doc.list.Count!=4)throw new Exception("Group duplicate");
        Undo();Run(Point.Round(ScreenPt(40,40)),"Фаска");
        if(!Chamfer||!corners.Contains(new(1,0)))throw new Exception("Corner menu");
        Choose(0);
        var source=new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}};
        doc=source;Open();Fit();view.Refresh();
        var middle=new Point(view.Width/2,view.Height/2);
        SetFilter(PickKind.Bodies);FilterClick(middle);view.Refresh();
        if(chosenBody==null||PartHit(middle)!=0||!modelFilter.Visible)throw new Exception("Body filter");
        SetFilter(PickKind.Faces);
        if(PartHit(middle)==0)throw new Exception("Face filter");
        SetFilter(PickKind.All);
        using(var face=CanvasMenu(middle))if(!Find(face,"Нова скица").Enabled||picked==0)throw new Exception("Face menu");
        var (r,d,_,factor)=view.Basis(body,yaw,elevation,modelZoom);
        var edge=body.Rims.Values.Select(points=>(points.First()+points.Last())/2-body.Center)
            .Select(p=>new Point(middle.X+(int)(System.Numerics.Vector3.Dot(p,r)*factor),middle.Y+(int)(System.Numerics.Vector3.Dot(p,d)*factor)))
            .First(pt=>DrawOrHitRims(pt)!=null);
        Point Project(System.Numerics.Vector3 p)=>new(middle.X+(int)(System.Numerics.Vector3.Dot(p-body.Center,r)*factor),
            middle.Y+(int)(System.Numerics.Vector3.Dot(p-body.Center,d)*factor));
        SetFilter(PickKind.Points);
        foreach(var pts in body.Rims.Values){FilterClick(Project(pts[0]));if(chosenVertex!=null)break;}
        if(chosenVertex==null)throw new Exception("Vertex filter");
        SetFilter(PickKind.Sketches);view.Refresh();
        var path=filterLoops[1].First();
        var sketchPoint=Project((path[0]+path[1])/2);
        if(SketchAt(sketchPoint)!=1)throw new Exception("Sketch filter");
        FilterClick(sketchPoint);
        if(!Reusing)throw new Exception("Select source sketch");
        HideSketches();view.Refresh();
        SetFilter(PickKind.Edges);
        foreach(var pts in body.Rims.Values){
            var pixel=Project((pts[0]+pts[^1])/2);
            if(DrawOrHitRims(pixel)!=null)FilterClick(pixel);
            if(pickedEdges.Count==2)break;
        }
        StartRims(true);
        if(rim.Selected.Count!=2)throw new Exception("Edge preselection");
        EndRims(false);view.Refresh();
        Run(edge,"Закръгляне");
        if(rim?.Selected.Count!=1)throw new Exception("Edge menu");
        Run(edge,"Отказ");
        doc=new(){part=new(){Components=[new("Test",source)]}};Open();Fit();view.Refresh();
        Run(middle,"Фиксирай");
        if(!Parts[0].Fixed)throw new Exception("Assembly menu");
        SetFilter(PickKind.Free);if(PartHit(middle)!=0)throw new Exception("Exclude fixed");
        SetFilter(PickKind.Fixed);if(PartHit(middle)!=1)throw new Exception("Include fixed");
        SetFilter(PickKind.All);
        Undo();if(Parts[0].Fixed)throw new Exception("Undo assembly menu");
        doc=new(){metal=new(){Thickness=2}};Open();SwitchMetalView(true);view.Refresh();
        Run(middle,"Разгъвка");if(inModel)throw new Exception("Flat pattern menu");
    }
}
