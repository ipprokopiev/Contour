using System.Text.Json;
using Clipper2Lib;

partial class Contour {
    void TestSeams(){
        void Near(double a,double b){
            if(Math.Abs(a-b)>.002)throw new Exception($"Seam {a} expected {b}");
        }
        doc=new(){metal=new(){Thickness=2},w=200,h=120};
        var blank=BuildMetal();
        Near(Math.Abs(Clipper.Area(new Seam("Rect",2,"X",.5,4).Cut(0,0))),32);
        try{
            AddFlanges(blank,[1,2],75,180,0,1,BendPlacement.Outside);
            throw new Exception("Overlapping hems accepted");
        }catch(InvalidOperationException){}
        foreach(var gap in new[]{0d,3d}){
            var hem=AddFlanges(blank,[1],12,180,gap/2,1,BendPlacement.Outside);
            Near(hem.Mesh.Extent.Z,4+gap);
            Near(hem.Mesh.FreeEdges.First(e=>e.Side==1).Direction.Y,1);
            Near(hem.Sheet.h,132+Math.PI*(gap/2+.8));
            if(!double.IsNaN(BendData.For(doc.metal,Math.PI,gap/2).BD))throw new Exception("Hem deduction");
        }
        var pair=AddFlanges(blank,[1,3],12,180,0,1,BendPlacement.Outside);
        Near(pair.Mesh.Extent.Z,4);
        var box=AddFlanges(blank,[1,2,3,4],30,90,2,1,BendPlacement.Outside);
        doc=box.Sheet;
        var areas=new List<double>();
        foreach(string shape in new[]{"Rect","Round","Bevel"}){
            doc.metal.Seams=ChangeSeams(-1,new(shape,3,"X",.7),null);
            var mesh=BuildMetal();var layout=FlatBox();
            var perimeter=layout.Boundary(SheetPath());
            double area=Math.Abs(Clipper.Area(perimeter));
            Near(layout.Panels(SheetPath()).Sum(p=>Math.Abs(Clipper.Area(p))),area);
            double meshArea=Math.Abs(Clipper.Area(layout.Clip([SheetPath()],true)))+Math.Abs(Clipper.Area(layout.Clip([SheetPath()],false)));
            Near(meshArea,mesh.FlatArea);
            if(Math.Abs(area-meshArea)>.002)throw new Exception($"Area {shape} {area} vs {meshArea}  sheet {doc.w} {doc.h} scale {scale}");
            areas.Add(mesh.FlatArea);
            using var output=new MemoryStream();WriteDxf(output,true);
            if(output.Length<400)throw new Exception("Relief DXF");
        }
        if(!(areas[0]<areas[1]&&areas[1]<areas[2]&&areas[2]<box.Mesh.FlatArea))throw new Exception("Relief profiles");
        foreach(var joint in new[]{"X","Y","Weld"}){
            doc.metal.Seams=ChangeSeams(0,new("Auto",0,joint,.7),null);
            var mesh=BuildMetal();
            var x=mesh.FreeEdges.First(e=>e.Side==1);var y=mesh.FreeEdges.First(e=>e.Side==3);
            double dx=Math.Min(x.A.X,x.B.X)-Math.Max(y.A.X,y.D.X);
            double dy=Math.Min(y.A.Y,y.B.Y)-Math.Max(x.A.Y,x.D.Y);
            if(joint=="Weld")Near(Math.Sqrt(dx*dx+dy*dy),.7);
            else{Near(joint=="X"?dy:dx,.7);Near(joint=="X"?dx:dy,-2);}
        }
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(doc.metal.Corner(0).Joint!="Weld"||doc.metal.Corner(1)!=null)throw new Exception("Saved seam");
        var turn=AddFlanges(BuildMetal(),[1],10,180,1,1,BendPlacement.Outside);
        Near(turn.Mesh.FreeEdges.First(e=>e.Side==1).Direction.Z,-1);
        var rule=new PressRule("Test","Press",.4,0,0,0,[new(2,180,0,"BA",3.1)]);
        rule.Validate();doc.metal.Rule=rule;
        Near(BendData.For(doc.metal,Math.PI,0).BA,3.1);
    }
    void TestSeamsUI(){
        LoadWallTestBox();history.Clear();Open();Fit();SwitchMetalView(true);view.Refresh();
        SeamDialog(dialog=>{
            var boxes=dialog.Controls.OfType<ComboBox>().ToArray();
            boxes[0].SelectedIndex=1;boxes[1].SelectedIndex=2;boxes[2].SelectedIndex=3;
            boxes[0].SelectedIndex=2;boxes[1].SelectedIndex=1;
            dialog.AcceptButton.PerformClick();
        });
        if(doc.metal.Corner(0)?.Shape!="Round"||doc.metal.Corner(1)?.Shape!="Rect")throw new Exception("Seam dialog");
        Undo();view.Refresh();
        if(doc.metal.Seams!=null)throw new Exception("Undo seams");
        BeginFlange(model.FreeEdges.First(e=>e.Side==1),true);
        if(!extension.Apply.Enabled||extension.Next.list[^1]["bendRadius"]!=0)throw new Exception("Closed hem");
        right.Controls.OfType<ComboBox>().First().SelectedIndex=1;
        extension.Radius.Field.Text="2,6";
        EndExtension(true);view.Refresh();
        if(doc.list[^1]["a"]!=180||doc.list[^1]["bendRadius"]!=1.3)throw new Exception("Open hem");
        SwitchMetalView(false);Choose(0,doc.list.Count-1);view.Refresh();
        if(!bendInfo.Text.Contains("—"))throw new Exception("Hem dimensions");
    }
}
