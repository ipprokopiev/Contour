using PdfSharp.Pdf.IO;
using System.Text.Json;

partial class Contour {
    void TestDrawingPdf(){
        TestBook();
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
    void TestBook(){
        var saved=doc;
        try{
            doc=StockPlate();
            doc.part.Steps[1].Items.Clear();
            doc.part.Steps[1].Items.AddRange([CircleAt(25,30,10),CircleAt(75,30,10)]);
            var drawing=ModelDrawing();
            var l=drawing.Arrange("A3");
            var page=new DraftPage();
            var top=drawing.Panels(l,page)[2];
            var a=drawing.Snap(top,top.X-25*top.S,top.Y,1,true);
            var b=drawing.Snap(top,top.X+25*top.S,top.Y,1,false,true);
            if(a==null||b==null)throw new Exception("Hole snap");
            page.Marks.Add(new("D",a,b,top.X/l.W,(top.Y-17*top.S)/l.H,"±0,1"));
            page.Marks.Add(new("Ø",b,null,(top.X+33*top.S)/l.W,(top.Y+18*top.S)/l.H,"H7"));
            page.Marks.Add(new("Ra",top.Pin(top.X-top.W/2,top.Y),null,(top.X-40*top.S)/l.W,(top.Y-15)/l.H,"3,2"));
            doc.Drawing=new(new("Монтажна плоча","ПЛ-01",Material:"S235"),[page,new(){A=0,B=.25},new(){Detail=a,Factor=4}]);
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            var bytes=drawing.Generate(doc.Drawing);
            using var pdf=PdfReader.Open(new MemoryStream(bytes),PdfDocumentOpenMode.Import);
            if(pdf.PageCount!=3||doc.Drawing.Pages[0].Marks.Count!=3)throw new Exception("Drawing pages");
            if(Environment.GetEnvironmentVariable("CONTOUR_BOOK_SAMPLE") is {} path)File.WriteAllBytes(path,bytes);
            doc.part.Steps[1].Items[0]["d"]=12;
            drawing=ModelDrawing();
            drawing.Resolve(drawing.Panels(l,page)[2],a,out var r);
            if(Math.Abs(r/top.S-6)>.001)throw new Exception("Associative diameter");
            var assembly=Assemble(new(){Components=[new("Plate",doc,Fixed:true)]});
            new DrawingPdf(assembly).Generate(new DrawingBook(doc.Drawing.Info,[new(){A=0}]));
        }finally{doc=saved;}
    }
    void TestDraftUI(){
        doc=StockPlate();history.Clear();Open();Fit();view.Refresh();
        DraftEditor(dlg=>{
            dlg.Refresh();
            var surface=dlg.Controls.OfType<Surface>().Single();
            using var capture=new Bitmap(surface.Width,surface.Height);
            surface.DrawToBitmap(capture,surface.ClientRectangle);
            if(Environment.GetEnvironmentVariable("CONTOUR_BOOK_SAMPLE") is {} path)capture.Save(path+".png");
            double scale=Math.Min((surface.Width-26d)/420,(surface.Height-26d)/297);
            int x=(int)(surface.Width/2+208*scale),y=(int)(surface.Height/2+146*scale);
            if(capture.GetPixel(x,y).GetBrightness()>.35)throw new Exception("Drawing preview scale");
            Button Button(string text)=>dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).Single(b=>b.Text==text);
            Button("+ Лист").PerformClick();
            dlg.Refresh();
            if(Button("Приложи").Right>dlg.ClientSize.Width||Button("Приложи").Left<510||
                dlg.Controls.OfType<Label>().Any(l=>l.ForeColor==warning))throw new Exception("Drawing editor preview");
            Button("Приложи").PerformClick();
        });
        if(doc.Drawing?.Pages.Count!=2)throw new Exception("Apply book");
        Undo();if(doc.Drawing!=null)throw new Exception("Undo drawing");
    }
}
