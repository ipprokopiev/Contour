using System.Numerics;
using System.Text.Json;

partial class Contour {
    void TestManipulator(bool ui){
        var source=new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}};
        Component moving=new("A",source);
        var stop=new Component("B",source,new(140,0,0),Fixed:true,Hidden:true);
        var before=doc;
        if(!ui){
            try{
                doc=new(){part=new(){Components=[moving,stop]}};
                var basis=Assemble(Part);
                var contact=SweepAssembly(1,basis,0,160,t=>AxisPose(moving,1,t*160),out var fraction);
                if(contact!=new ContactPair(1,2)||Math.Abs(160*fraction-40)>.002)throw new Exception("Free motion contact");
                var start=moving with{Rotation=new(30,40,-20)};
                for(int i=1;i<=3;i++){
                    var turned=AxisPose(start,-i,-37.5);
                    var expect=Orientation(start.Rotation)*Matrix4x4.CreateFromAxisAngle(worldAxes[i-1],-37.5f*MathF.PI/180);
                    foreach(var v in worldAxes)if(Vector3.Distance(Vector3.Transform(v,expect),Vector3.Transform(v,Orientation(turned.Rotation)))>1e-5)
                        throw new Exception("World rotation");
                }
            }finally{doc=before;}
            return;
        }
        doc=new(){part=new(){Components=[moving]}};
        history.Clear();redo.Clear();Open();Fit();SelectComponent(1);view.Refresh();
        Point Pixel(Vector2 a)=>new((int)Math.Round(a.X),(int)Math.Round(a.Y));
        foreach(var handle in Handles()){
            var press=Pixel(handle.Grip);
            if(HandleAt(press)?.Key!=handle.Key)throw new Exception("Handle hit "+handle.Key);
            if(!BeginAxis(press))throw new Exception("Begin axis");
            var target=handle.Turn?Pixel(handle.Points[^1]):Pixel(handle.Grip+handle.Scale*12);
            MoveAxisHandle(target);view.Refresh();
            if(axisDrag?.Preview==null||Parts[0]!=moving||Math.Abs(axisDrag.Amount)<5)throw new Exception("Axis preview "+handle.Key);
            Message m=default;ProcessCmdKey(ref m,Keys.Escape);
            if(axisDrag!=null||history.Count!=0||view.Capture)throw new Exception("Cancel motion");
        }
        var x=Handles().First();var pixel=Pixel(x.Grip);
        BeginAxis(pixel);MoveAxisHandle(Pixel(x.Grip+x.Scale*5));ReleaseAxis(Pixel(x.Grip+x.Scale*10));
        if(Math.Abs(Parts[0].Center.X-10)>.5||history.Count!=1)throw new Exception("Single motion commit");
        Undo();if(Parts[0].Center!=default)throw new Exception("Motion undo");
        Redo();if(Parts[0].Center.X<9)throw new Exception("Motion redo");
        CommitAssembly([moving,stop],1,true);view.Refresh();
        var drag=new AxisMove(Handles().First(),default,moving);
        PreviewAxis(drag,100);
        if(drag.Contact==null||Math.Abs(drag.Amount-40)>.002)throw new Exception("Drag stop");
        PreviewAxis(drag,15);
        if(drag.Contact!=null||Math.Abs(drag.Amount-15)>.002)throw new Exception("Drag retreat");
        SelectComponent(2);if(CanManipulate)throw new Exception("Fixed handle");
        CommitAssembly([moving,new("Child",source,Parent:1,Direction:3,Gap:2)],2);
        if(CanManipulate)throw new Exception("Linked handle");
        SelectComponent(1);
        drag=new(Handles().First(),default,moving);
        PreviewAxis(drag,22.61);
        if(Math.Abs(drag.Items[1].Center.X-22.61)>1e-6)throw new Exception("Child motion");
    }
}
