using System.Numerics;
using System.Text.Json;

partial class Contour {
    static Sheet StockPlate(){
        var cut=Block(0) with{Id=2,Cut=true,Items=[CircleAt(50,30,6.6)]};
        return new(){part=new(){Steps=[Block(0) with{Id=1},cut],NextId=3}};
    }
    void TestHardware(){
        var previous=doc;var saved=body;
        try{
            var catalog=Catalog().ToArray();
            if(catalog.Length!=90||catalog.Select(s=>s.Kind).Distinct().Count()!=8)throw new Exception("Hardware catalog");
            foreach(var item in catalog){
                try{
                    var sheet=StockSheet(item,item.Kind==StockKind.Section?150:25);
                    var shape=(PartBody)ComponentMesh(sheet);
                    if(!(shape.Volume>0)||shape.Faces.Count==0)throw new Exception("No solid");
                    if(item.Kind==StockKind.Bolt&&Math.Abs(shape.Extent.Z-(25+item.B))>.002)throw new Exception("Bolt length");
                    if(item.Kind==StockKind.Bolt&&shape.Bores.Count!=0)throw new Exception("External cylinder");
                    if(item.Kind==StockKind.Rivet&&Math.Abs(shape.Extent.Z-25-item.B)>.002)throw new Exception("Rivet height");
                    if(item.Kind==StockKind.Bearing&&shape.Bodies.Count!=3)throw new Exception("Bearing rings");
                    if(item.Kind==StockKind.Section&&item.Series=="Тръба")
                        CheckVolume(shape,150*(item.A*item.B-(item.A-2*item.T)*(item.B-2*item.T)));
                }catch(Exception e){throw new Exception("Catalog "+item.Title,e);}
            }
            var plate=StockPlate();
            var items=new List<Component>{new("Plate",plate,new(45,-38,15),new(25,10,75),Fixed:true)};
            doc=new(){part=new(){Components=items}};body=Assemble(Part);
            if(body.Mounts.Count!=1)throw new Exception("Hole count "+body.Mounts.Count);
            var seat=body.Mounts.Single();
            var options=catalog.Where(q=>q.Fits(seat.Local.Radius*2)).ToArray();
            if(options.Length!=5||options.Any(o=>o.Size!="M6"))throw new Exception("M6 suggestions");
            var bolt=options.First(q=>q.Series=="ISO 4017");
            var hardware=StockComponent(bolt,StockSheet(bolt,30),30,seat,1);
            items.Add(hardware);Assemble(Part);
            var loaded=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            Assemble(loaded.part);
            var installed=loaded.part.Components[1];
            if(installed.Parent!=1||installed.Joint==null)throw new Exception("Stock link");
            var axis=Vector3.TransformNormal(Vector3.UnitZ,Orientation(installed.Rotation));
            // The head and shaft have different widths, so the rotated bounding box need not be centered on the axis.
            var mesh=ComponentMesh(installed.Source);
            var rotation=Orientation(installed.Rotation);
            Dimensions(mesh,rotation,out var midpoint);
            var underHead=installed.Center.Float()-midpoint-Vector3.TransformNormal(mesh.Center,rotation);
            if(Vector3.Distance(axis,seat.Axis)>.0001||
                Vector3.Distance(underHead,seat.Center+seat.Axis*(float)(seat.Local.Depth/2))>.002)
                throw new Exception("Mount placement");
            doc=new(){metal=new(),w=200,h=120,list=[CircleAt(50,40,9)]};
            if(BuildMetal().Bores.Count!=1)throw new Exception("Sheet mounting hole");
            doc.list.Add(Make(2,new(0,40)));
            if(BuildMetal().Bores.Count!=0)throw new Exception("Bend mistaken for cylindrical hole");
        }finally{doc=previous;body=saved;}
    }
    void TestHardwareUI(){
        var plate=StockPlate();CommitAssembly([new("Plate",plate,Fixed:true)],1,true);view.Refresh();
        elevation=Math.PI/2;yaw=0;view.Refresh();
        var pt=new Point(view.Width/2,view.Height/2);
        SelectAtHole(pt,PartHit(pt));
        if(mount==null)throw new Exception("Select hole in 3D");
        HardwareDialog(mount,dialog=>{
            var list=dialog.Controls.OfType<ListBox>().Single();
            if(list.Items.Count!=5)throw new Exception("Filtered catalog");
            var display=dialog.Controls.OfType<GLView>().Single();display.Refresh();
            if(!display.Ready)throw new Exception("Stock preview");
            dialog.AcceptButton.PerformClick();
        });
        if(Parts.Count!=2||Parts[1].Parent!=1)throw new Exception("Place bolt");
        Undo();if(Parts.Count!=1)throw new Exception("Undo stock");
        Redo();if(Parts.Count!=2)throw new Exception("Redo stock");
        HardwareDialog(null,dialog=>{
            var group=dialog.Controls.OfType<ComboBox>().Single(q=>q.AccessibleName=="Категория");
            group.SelectedIndex=(int)StockKind.Section+1;
            dialog.AcceptButton.PerformClick();
        });
        if(Parts.Count!=3||Parts[2].Parent!=0)throw new Exception("Free profile");
    }
}
