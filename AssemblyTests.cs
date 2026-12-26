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
            TestJointGeometry();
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
        SelectComponent(2);BeginJoint(null);view.Refresh();
        int Face(int owner,int sign)=>jointMode.Faces.FindIndex(f=>f.Owner==owner&&f.Anchor.Normal.Z*sign>.99);
        over=Face(2,-1);view.Refresh();PickJoint(over);over=Face(1,1);view.Refresh();PickJoint(over);view.Refresh();
        if(jointMode.Candidate==null||Parts[1].Joint!=null||Math.Abs(body.Extent.Z-20)>.001)throw new Exception("Joint preview");
        EndJoint(false);if(Math.Abs(body.Extent.Z-25)>.001)throw new Exception("Joint cancel");
        BeginJoint(null);PickJoint(Face(2,-1));PickJoint(Face(1,1));EndJoint(true);
        if(Parts[1].Joint==null)throw new Exception("Joint apply");
        Undo();if(Parts[1].Joint!=null||Parts[1].Gap!=5)throw new Exception("Joint undo");
        Redo();if(Parts[1].Joint==null)throw new Exception("Joint redo");
        var box=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Assembly.cntr1"));
        CommitAssembly(box.part.Components,2,true);BeginJoint(null);
        if(!jointMode.Faces.Any(f=>f.Owner==1)||!jointMode.Faces.Any(f=>f.Owner==2))throw new Exception("Sheet faces");
        EndJoint(false);
    }
    void TestJointGeometry(){
        var hole=Block(0) with{Id=2,Cut=true,Items=[CircleAt(70,30,12)]};
        Sheet support=new(){part=new(){Steps=[Block(0) with{Id=1},hole]}};
        Sheet pin=new(){part=new(){Steps=[Block(1) with{Id=1,Items=[CircleAt(50,30,10)]}]}};
        JointAnchor Axis(Sheet s)=>((PartBody)ComponentMesh(s)).JointFaces.First(f=>f.Anchor.Radius>0).Anchor;
        var target=Axis(support);var from=Axis(pin);
        if(Math.Abs(target.Radius-6)>.001||Math.Abs(from.Radius-5)>.001)throw new Exception("Cylinder axes");
        PartState state=new(){Components=[new("Base",support,new(5,3,-4)),new("Pin",pin,Parent:1,Gap:3){Joint=new(from,target,37)}]};
        foreach(var angles in new P3[]{default,new(15,27,83),new(0,90,0)}){
            state.Components[0]=state.Components[0] with{Rotation=angles};
            state=JsonSerializer.Deserialize<PartState>(JsonSerializer.Serialize(state));
            Assemble(state);
            var a=state.Components[0];var b=state.Components[1];
            var n=System.Numerics.Vector3.TransformNormal(target.Normal.Float(),Orientation(a.Rotation));
            var d=System.Numerics.Vector3.TransformNormal(from.Normal.Float(),Orientation(b.Rotation));
            var expected=a.Center.Float()+System.Numerics.Vector3.Transform(target.Point.Float()-ComponentMesh(a.Source).Center,Orientation(a.Rotation))+3*n;
            if((d-n).Length()>.0001||(b.Center.Float()-expected).Length()>.02)throw new Exception("Concentric joint");
        }
    }
}
