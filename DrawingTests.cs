using PdfSharp.Pdf.IO;
using System.Text.Json;

partial class Contour {
    void TestDrawingPdf(){
        void Verify(DrawingPdf drawing,string format,int width,int height,bool hidden){
            var info=new DrawingInfo("Контролен детайл","T-01",Format:format,Hidden:hidden,Thickness:doc.metal?.Thickness);
            using var stream=new MemoryStream(drawing.Generate(info));
            using var pdf=PdfReader.Open(stream,PdfDocumentOpenMode.Import);
            var page=pdf.Pages[0];
            if(pdf.PageCount!=1||Math.Abs(page.Width.Millimeter-width)>.01||
                Math.Abs(page.Height.Millimeter-height)>.01||page.Contents.Elements.Count==0)
                throw new Exception($"PDF page {format}");
        }
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Box.json"));
        var before=JsonSerializer.Serialize(doc);
        var mesh=BuildMetal();
        var left=DrawingProjection.Left(mesh);
        if(!left.Lines.Any(s=>!s.Hidden&&Math.Abs(s.A.Y-s.B.Y)<.001&&
                Math.Abs(s.A.Y-left.Center.Y-left.Height/2)<.001&&Math.Abs(s.A.X-s.B.X)>10))
            throw new Exception("Missing projected floor");
        var sheet=new DrawingPdf(mesh);
        Verify(sheet,"A3",420,297,true);
        Verify(sheet,"A4",210,297,false);
        if(sheet.Arrange("A3").Scale!=.5||before!=JsonSerializer.Serialize(doc))throw new Exception("Sheet export");
        doc=new(){part=new()};
        var solid=BuildPart([Block(0)],measure:true);
        if((solid.DrawingSize-new P3(100,60,20)).Length()>.00001)throw new Exception("Solid dimensions");
        var view=DrawingProjection.Front(solid);
        if(!view.Lines.Any(s=>s.Hidden)||Math.Abs(view.Width-100)>.001||Math.Abs(view.Height-20)>.001)
            throw new Exception("Solid projection");
        Verify(new DrawingPdf(solid),"A2",594,420,true);
        var circle=Make(1,new(50,30));circle["d"]=25;
        var cylinder=BuildPart([Block(0) with{Items=[circle]}],measure:true);
        if((cylinder.DrawingSize-new P3(25,25,20)).Length()>.00001)throw new Exception("Cylinder dimensions");
        if(DrawingProjection.Front(cylinder).Lines.Count(s=>!s.Hidden&&Math.Abs(s.A.Y-s.B.Y)>19.9)<2)
            throw new Exception("Cylinder outline");
    }
}
