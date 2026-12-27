using System.Numerics;
using System.Text.Json;

partial class Contour {
    void LoadWallTestBox(){
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/ReturnBox.cntr1"));
        doc.list.RemoveRange(4,2);
        doc.list.Add(Make(1,new(130,100)));
    }
    void TestWallGrowth(){
        TestFlanges();
        LoadWallTestBox();
        var original=JsonSerializer.Serialize(doc);
        var m=BuildMetal();
        if(m.FreeEdges.Select(e=>e.Side).Distinct().Count()!=4)throw new Exception("Missing box rims");
        for(int side=1;side<=4;side++){
            var (next,mesh,shift)=ExtendWall(side,20);
            if(Vector3.Distance(mesh.Extent,m.Extent+Vector3.UnitZ*20)>.002||
                next.list[4]["x"]!=130+shift.X||next.list[4]["y"]!=100+shift.Y||
                next.w!=(side>2?520:500)||next.h!=(side<=2?320:300)||
                JsonSerializer.Serialize(doc)!=original)throw new Exception($"Wall preview {side}");
            foreach(var old in m.FreeEdges){
                var edge=mesh.FreeEdges.First(e=>e.Side==old.Side);
                var expected=old.Mid+(old.Side==side?old.Direction*20:Vector3.Zero);
                if(Vector3.Distance(edge.Mid-shift,expected)>.002)throw new Exception($"Wall {side} moved rim {old.Side}");
            }
        }
        void Reject(double amount){
            try{ExtendWall(1,amount);}
            catch(InvalidOperationException){return;}
            throw new Exception("Invalid extension accepted");
        }
        Reject(0);Reject(-4);
        doc.locked=true;Reject(1);doc.locked=false;
        doc.list[0]["locked"]=1;Reject(10);
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/ReturnBox.cntr1"));
        var lip=BuildMetal().FreeEdges.First(e=>e.Side==3);
        var raised=ExtendWall(3,5);
        var end=raised.Mesh.FreeEdges.First(e=>e.Side==3);
        if(Vector3.Distance(end.Mid-raised.Shift,lip.Mid+5*Vector3.UnitX)>.002)
            throw new Exception("Return flange direction");
        doc=ExtendWall(1,400).Sheet;
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(Math.Abs(BuildMetal().Extent.Z-m.Extent.Z-400)>.002)throw new Exception("Floor after reload");
    }

    void TestFlanges(){
        doc=new(){w=200,h=120,metal=new(){Thickness=2,K=.4}};
        doc.list.Add(Make(1,new(50,45)));
        var source=BuildMetal();
        double width=Math.PI/2*2.8;
        void Check(double x,double expected){
            if(Math.Abs(x-expected)>.001)throw new Exception($"Flange {x} expected {expected}");
        }
        foreach(var mode in Enum.GetValues<BendPlacement>()){
            double growth=30+width*(1-(int)mode*.5);
            var (sheet,mesh,shift)=AddFlanges(source,[1,2,3,4],30,90,2,1,mode);
            Check(sheet.h,120+2*growth);Check(sheet.w,200+2*growth);
            Check(mesh.Allowance,4*width);Check(mesh.Extent.Z,34);
            Check(sheet.list[0]["x"],50+growth);Check(shift.Y,growth);
            Check(sheet.list[1]["y"],30+width/2);Check(sheet.list[4]["x"],sheet.w-30-width/2);
            Check(doc.list.Count,1);Check(doc.h,120);
        }
        foreach(int side in new[]{1,2,3,4}){
            var trial=AddFlanges(source,[side],250,90,2,-1,BendPlacement.Outside);
            Check(trial.Mesh.FreeEdges.Select(e=>e.Side).Distinct().Count(),4);
            Check(trial.Mesh.FreeEdges.First(e=>e.Side==side).Direction.Z,-1);
            Check(trial.Mesh.Extent.Z,254);
        }
        doc=AddFlanges(source,[1],30,90,2,1,BendPlacement.Outside).Sheet;
        doc=AddFlanges(BuildMetal(),[1],15,90,2,1,BendPlacement.Outside).Sheet;
        Check(BuildMetal().FreeEdges.First(e=>e.Side==1).Direction.Y,1);
        doc=AddFlanges(BuildMetal(),[3,4],35,60,3,1,BendPlacement.Outside).Sheet;
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        Check(BuildMetal().Allowance,2*width+2*Math.PI/3*3.8);
        Check(BuildMetal().FreeEdges.First(e=>e.Side==1).Direction.Y,1);
        try{AddFlanges(BuildMetal(),[1],10,90,50,1,BendPlacement.Inside);}
        catch(InvalidOperationException){return;}
        throw new Exception("Overlapping bend accepted");
    }

    void TestWallUI(){
        LoadWallTestBox();history.Clear();Open();Fit();SwitchMetalView(true);view.Refresh();
        var (r,d,_,factor)=view.Basis(model,yaw,elevation,modelZoom);
        MouseEventArgs At(int side){
            var v=model.FreeEdges.First(e=>e.Side==side).Mid-model.Center;
            var pixel=Point.Round(new PointF(view.Width/2f+Vector3.Dot(r,v)*factor,view.Height/2f+Vector3.Dot(d,v)*factor));
            if(RimAt(pixel)?.Side!=side)throw new Exception($"Cannot pick rim {side}");
            return new(MouseButtons.Left,1,pixel.X,pixel.Y,0);
        }
        for(int i=1;i<=4;i++)At(i);
        var press=At(1);
        ModelDown(press);view.Refresh();
        if(extension is not {Dragging:true}||pdfButton.Enabled)throw new Exception("Wall drag");
        var delta=extension.Axis*15;
        var move=new MouseEventArgs(MouseButtons.Left,1,press.X+(int)Math.Round(delta.X),press.Y+(int)Math.Round(delta.Y),0);
        ModelMove(move);EdgeUp(move);view.Refresh();
        if(Math.Abs(extension.Amount-15)>1||extension.Preview==null)throw new Exception("Drag distance");
        extension.Field.Text="12,5";
        if(extension.Next.h!=312.5||doc.h!=300)throw new Exception("Wall input");
        Message message=default;
        ProcessCmdKey(ref message,Keys.Escape);
        if(extension!=null||doc.h!=300||history.Count!=0)throw new Exception("Cancel extension");
        ModelDown(press);EdgeUp(press);extension.Field.Text="12.5";
        ProcessCmdKey(ref message,Keys.Enter);view.Refresh();
        if(extension!=null||doc.h!=312.5||history.Count!=1||!pdfButton.Enabled)throw new Exception("Apply extension");
        Undo();view.Refresh();
        if(doc.h!=300)throw new Exception("Undo wall");
        Redo();view.Refresh();
        if(doc.h!=312.5)throw new Exception("Redo wall");
        BeginFlange(model.FreeEdges.First(e=>e.Side==1));
        ToggleFlange(2);view.Refresh();
        if(extension.Next?.list.Count!=7)throw new Exception("Two flange preview");
        extension.Angle.Field.Text="180";
        if(extension.Apply.Enabled)throw new Exception("Invalid bend");
        extension.Angle.Field.Text="75";extension.Radius.Field.Text="1,8";
        extension.Field.Text="22,5";
        ProcessCmdKey(ref message,Keys.Enter);view.Refresh();
        if(doc.list.Count!=7||doc.list[^1]["bendRadius"]!=1.8||doc.list[^2]["a"]!=75)throw new Exception("Apply flange");
        Undo();view.Refresh();
        if(doc.list.Count!=5)throw new Exception("Undo flanges");
        SwitchMetalView(false);view.Refresh();
        doc=new(){w=300,h=180,metal=new()};history.Clear();Open();Fit();SwitchMetalView(true);view.Refresh();
        (r,d,_,factor)=view.Basis(model,yaw,elevation,modelZoom);
        var top=At(1);
        ModelDown(top);EdgeUp(top);view.Refresh();
        if(extension?.Amount!=30)throw new Exception("Default flange");
        EndExtension(false);
        ModelDown(top);
        var drag=extension.Axis*25;
        EdgeUp(new(MouseButtons.Left,1,top.X+(int)Math.Round(drag.X),top.Y+(int)Math.Round(drag.Y),0));
        if(Math.Abs(extension.Amount-25)>1)throw new Exception("Drag flange");
        EndExtension(false);SwitchMetalView(false);view.Refresh();
    }
}
