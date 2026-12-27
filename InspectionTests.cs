using System.Numerics;
using System.Text.Json;

partial class Contour {
    void TestInspection(bool ui){
        var source=new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}};
        if(!ui){
            doc=source;RestorePart();
            static double Area(SectionMesh mesh)=>mesh.Faces.Skip(mesh.CapStart).Sum(f=>
                .5*(Vector3.Cross(f.B-f.A,f.C-f.A).Length()+Vector3.Cross(f.C-f.A,f.D-f.A).Length()));
            var flat=new SectionMesh(body,Vector3.UnitZ,0,false,true,false);
            if(flat.OpenContour||Math.Abs(Area(flat)-6000)>.01||flat.Hatch.Count==0)throw new Exception("Block section");
            var plate=BuildPart([Block(0) with{Id=1},Block(0) with{Id=2,Cut=true,Items=[CircleAt(50,30,20)]}]);
            var cut=new SectionMesh(plate,Vector3.UnitZ,2,true,false,false);
            if(cut.OpenContour||Math.Abs(Area(cut)-5686)>2||cut.Hatch.Count!=0)throw new Exception($"Section hole {Area(cut)}");
            var edges=body.Rims.Keys.Where(k=>k.A.Z==1&&k.B.Z==1&&k.A.Y==k.B.Y).ToArray();
            BuildPart(Part.Steps,inspect:m=>{
                if(Math.Abs(m.SurfaceArea()-18400)>.001)throw new Exception("Surface area");
                InspectionHit Face(P3 n)=>new(default,m.JointFaces.First(f=>f.Anchor.Normal.Dot(n)>.99).Start);
                var top=Face(new(0,0,1));var bottom=Face(new(0,0,-1));
                if(Math.Abs(m.Inspect(top).Value-6000)>.001||Math.Abs(m.Inspect(top,bottom).Value-20)>.001)
                    throw new Exception("Plane distance");
                if(!m.Inspect(top,Face(new(1,0,0))).Detail.Contains("90"))throw new Exception("Face angle");
                if(Math.Abs(m.Inspect(new(default,Edge:edges[0]),new(default,Edge:edges[1])).Value-60)>.001)
                    throw new Exception("Edge distance");
            });
            var circles=Block(0) with{Items=[CircleAt(20,30,10),CircleAt(80,30,10)]};
            var rings=BuildPart([circles]).Rims.Where(k=>k.Value.Length>2&&k.Value[0].Z>19).Select(k=>k.Key).ToList();
            BuildPart([circles],inspect:m=>{
                var measured=m.Inspect(new(default,Edge:rings[0]),new(default,Edge:rings[1]),true);
                if(Math.Abs(measured.Value-60)>.001)throw new Exception("Circle center distance");
                if(Math.Abs(m.Inspect(new(default,Edge:rings[0])).Value-10*Math.PI)>.001)throw new Exception("Circumference");
            });
            var model=Assemble(new(){Components=[new("A",source),new("B",source,new(0,0,26.5))]});
            if(Math.Abs(Area(new(model,Vector3.UnitX,0,false,true,true))-2400)>.1)throw new Exception("Assembly section");
            CollisionMesh Mesh(int i)=>new(model.Faces.Where(f=>f.BendId==i),false);
            if(Math.Abs(Mesh(1).Clearance(Mesh(2)).Value-6.5)>.001)throw new Exception("Clearance");
            return;
        }
        doc=new(){w=100,h=60,list=[CircleAt(20,30,10),CircleAt(80,30,10)]};Open();Fit();view.Refresh();
        var original=JsonSerializer.Serialize(doc);
        if(viewBar.Visible)throw new Exception("View toolbar in sketch");
        if(timeline.Visible)throw new Exception("Timeline in sketch");
        StartInspection(InspectKind.Centers);
        InspectAt(Point.Round(ScreenPt(20,30)));InspectAt(Point.Round(ScreenPt(80,30)));view.Refresh();
        if(inspection.Result?.Value!=60||!view.Ready)throw new Exception("2D centers");
        EndInspection();
        if(original!=JsonSerializer.Serialize(doc)||!left.Enabled)throw new Exception("Inspection changed sketch");
        doc=source;Open();Fit();view.Refresh();
        if(!viewBar.Visible||viewBar.Bottom>view.Height)throw new Exception("View toolbar");
        panButton.PerformClick();navLast=new(10,20);Navigate(new(24,22));SetNavigation(null);
        if(modelPan.X!=14||modelPan.Y!=2||navMode!=null)throw new Exception("View pan");
        orbitButton.PerformClick();navLast=new(10,20);Navigate(new(30,40));SetNavigation(null);
        var angle=yaw;FrameModel();
        if(yaw!=angle||angle==Math.PI/4||modelZoom<=0)throw new Exception("Frame orientation");
        Fit();view.Refresh();
        original=JsonSerializer.Serialize(doc);
        StartInspection(InspectKind.Section);view.Refresh();
        if(timeline.Visible)throw new Exception("Timeline during inspection");
        var grip=Slice.Handle;
        if(!SectionDown(new(MouseButtons.Left,1,(int)grip.X,(int)grip.Y,0)))throw new Exception("Section grip");
        var target=grip+Vector2.Normalize(Slice.Axis)*20;
        SectionMove(new((int)target.X,(int)target.Y));view.Capture=false;view.Refresh();
        if(Slice.Offset<=0)throw new Exception("Section drag");
        SetSectionPlane("YZ",Vector3.UnitX);UpdateSection(-12);view.Refresh();
        EndInspection();
        if(original!=JsonSerializer.Serialize(doc))throw new Exception("Section changed part");
        StartInspection(InspectKind.Geometry);
        InspectAt(new(view.Width/2,view.Height/2));view.Refresh();
        if(inspection.Result==null||Math.Abs(inspection.Result.Value-6000)>.01)throw new Exception("3D face");
        StartInspection(InspectKind.Properties);view.Refresh();
        if(inspection.Result.Value!=18400)throw new Exception("Properties overlay");
        Message msg=default;ProcessCmdKey(ref msg,Keys.Escape);
        if(inspection!=null||!partTools.Enabled||!inModel)throw new Exception("Exit inspection");
        doc=new(){part=new(){Components=[new("A",source),new("B",source,new(125,0,0))]}};
        Open();Fit();yaw=0;elevation=Math.PI/2;view.Refresh();
        if(timeline.Visible)throw new Exception("Timeline in assembly");
        ProcessCmdKey(ref msg,Keys.I);
        var scale3=view.Basis(body,yaw,elevation,modelZoom).Factor;
        foreach(int sign in new[]{-1,1})InspectAt(new(view.Width/2+sign*(int)(62.5*scale3),view.Height/2));
        view.Refresh();
        if(inspection?.Result?.Value!=25)throw new Exception("Assembly selection distance");
        StartInspection(InspectKind.Properties);
        if(Math.Abs(inspection.Result.Value-36800)>.001||!inspection.Result.Detail.Contains("240"))throw new Exception("Assembly totals");
        EndInspection();
        SetComponentVisibility(2);
        if(!Parts[0].Hidden||Parts[1].Hidden||body.Faces.Any(f=>f.BendId!=2))throw new Exception("Isolate component");
        SetComponentVisibility(0);
        if(Parts.Any(c=>c.Hidden))throw new Exception("Show components");
    }
}
