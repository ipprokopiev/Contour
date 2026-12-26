using System.Text.Json;

partial class Contour {
    void TestAssembly(bool ui){
        var source=new Sheet{part=new(){Steps=[new(SketchPlane.Principal(0,80,40),80,40,[],10,false,new()){Id=1}]}};
        Component plate=new("Планка",source,Fixed:true);
        Component top=new("Капак",source,Rotation:new(0,0,90),Parent:1,Direction:3,Gap:5);
        var project=new Sheet{part=new(){Components=[plate,top]}};
        var shape=Assemble(project.part);
        if(Math.Abs(shape.Extent.Z-25)>.001||Math.Abs(shape.Extent.Y-80)>.001)
            throw new Exception("Assembly rotation and gap");
        var copy=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(project));
        copy.part.Components[0]=plate with{Center=new(8,-4,3),Hidden=true};
        var visible=Assemble(copy.part);
        if(visible.Faces.Any(f=>f.BendId!=2)||Math.Abs(visible.Center.Z-18)>.001||visible.Center.X!=8)
            throw new Exception("Assembly constraint persistence");
        if(!ui){
            var sample=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Assembly.cntr1"));
            if(Math.Abs(Assemble(sample.part).Extent.Z-69.0155)>.01)throw new Exception("Box and lid");
            foreach(var file in new[]{"Examples/Box.json","Examples/Plates.cntr1"}){
                var item=JsonSerializer.Deserialize<Sheet>(File.ReadAllText(file));
                if(Assemble(new(){Components=[new(file,item)]}).Faces.Count==0)throw new Exception("Assembly input");
            }
            return;
        }
        doc=new(){part=new(){Components=[]}};history.Clear();redo.Clear();Open();Fit();view.Refresh();
        CommitAssembly([plate],1,true);view.Refresh();
        if(PartHit(new(view.Width/2,view.Height/2))!=1||partTools.Visible)throw new Exception("Assembly selection");
        CommitAssembly([plate,top],2,true);view.Refresh();
        Undo();if(Parts.Count!=1)throw new Exception("Assembly undo");
        Redo();if(Parts.Count!=2)throw new Exception("Assembly redo");
    }
}
