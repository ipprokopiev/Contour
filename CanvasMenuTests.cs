partial class Contour {
    void TestCanvasMenu(){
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
        using(var face=CanvasMenu(middle))if(!Find(face,"Нова скица").Enabled||picked==0)throw new Exception("Face menu");
        var (r,d,_,factor)=view.Basis(body,yaw,elevation,modelZoom);
        var edge=body.Rims.Values.Select(points=>(points.First()+points.Last())/2-body.Center)
            .Select(p=>new Point(middle.X+(int)(System.Numerics.Vector3.Dot(p,r)*factor),middle.Y+(int)(System.Numerics.Vector3.Dot(p,d)*factor)))
            .First(pt=>DrawOrHitRims(pt)!=null);
        Run(edge,"Закръгляне");
        if(rim?.Selected.Count!=1)throw new Exception("Edge menu");
        Run(edge,"Отказ");
        doc=new(){part=new(){Components=[new("Test",source)]}};Open();Fit();view.Refresh();
        Run(middle,"Фиксирай");
        if(!Parts[0].Fixed)throw new Exception("Assembly menu");
        Undo();if(Parts[0].Fixed)throw new Exception("Undo assembly menu");
        doc=new(){metal=new(){Thickness=2}};Open();SwitchMetalView(true);view.Refresh();
        Run(middle,"Разгъвка");if(inModel)throw new Exception("Flat pattern menu");
    }
}
