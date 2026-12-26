using System.Text;
using System.Text.Json;
partial class Contour {
    void TestExchange(){
        doc=new(){w=100,h=60,metal=new(){Thickness=2},list=[CircleAt(50,30,10)]};
        var up=Make(2,new(50,10));var down=Make(2,new(50,50));down["direction"]=-1;
        doc.list.AddRange([up,down]);
        using var dxf=new MemoryStream();
        WriteDxf(dxf,true);dxf.Position=0;
        var flat=ReadDxf(dxf,out var note);
        if(flat.w!=100||flat.h!=60||flat.list.Count!=7||flat.list[4]["d"]!=10||
            flat.list[5]["direction"]!=1||flat.list[6]["direction"]!=-1)throw new Exception("DXF sheet layers");
        using var poly=new MemoryStream(Encoding.ASCII.GetBytes("0\nSECTION\n2\nHEADER\n9\n$INSUNITS\n70\n1\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nLWPOLYLINE\n70\n1\n10\n0\n20\n0\n10\n2\n20\n0\n10\n2\n20\n1\n0\nENDSEC\n0\nEOF\n"));
        var inch=ReadDxf(poly,out _);
        if(inch.list.Count!=3||inch.w!=50.8||inch.h!=25.4)throw new Exception("DXF units");
        doc.list.Clear();
        using var metalStl=new MemoryStream();
        PartBody.WriteStl(BuildMetal(),metalStl);
        var metalCopy=RoundTrip(true,metalStl.ToArray());
        double mass=metalCopy.Faces.Sum(t=>(double)System.Numerics.Vector3.Dot(t.A,System.Numerics.Vector3.Cross(t.B,t.C)))/6;
        if(Math.Abs(mass-12000)>.1)throw new Exception("Sheet STL winding "+mass);
        using var faceted=new MemoryStream();
        PartBody.WriteFacetedStep(metalCopy,faceted);
        CheckVolume(RoundTrip(false,faceted.ToArray()),12000);
        doc=TwoPlates();
        using var step=new MemoryStream();
        var original=BuildPart(Part.Steps,stepOutput:step);
        PartBody RoundTrip(bool mesh,byte[] data){
            var s=Block(0) with{Id=1,Import=new(mesh,data)};
            return BuildPart([JsonSerializer.Deserialize<PartStep>(JsonSerializer.Serialize(s))]);
        }
        var copy=RoundTrip(false,step.ToArray());
        CheckVolume(copy,120000);
        if(copy.Bodies.Count!=2||copy.Planes.Count!=12)throw new Exception("STEP round trip");
        var cut=Plate(0,3) with{Operation=BodyMode.Cut,Cut=true,Depth=30,Items=[CircleAt(50,30,10)]};
        CheckVolume(BuildPart([copy.Resolved[0],cut]),120000-500*Math.PI);
        using var stl=new MemoryStream();
        PartBody.WriteStl(original,stl);
        var triangles=RoundTrip(true,stl.ToArray());
        if(!triangles.MeshOnly||triangles.Faces.Count!=original.Faces.Count||triangles.Extent!=original.Extent)throw new Exception("STL round trip");
        if(RoundTrip(true,Encoding.ASCII.GetBytes("solid test\nfacet normal 0 0 1\nouter loop\n vertex 0 0 0\n vertex 1 0 0\n vertex 0 1 0\nendloop\nendfacet\nendsolid test")).Faces.Count!=1)
            throw new Exception("ASCII STL");
    }
}
