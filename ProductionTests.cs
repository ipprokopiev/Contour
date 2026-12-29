using System.Text;
using System.Text.Json;
using PdfSharp.Pdf.IO;
partial class Contour {
    void TestProduction(){
        TestCam(false);
        TestNest(false);
        doc=new(){w=200,h=120,metal=new(){Thickness=2},list=[CircleAt(50,30,10)]};
        var a=Make(2,new(0,30));var b=Make(2,new(0,90));b["direction"]=-1;
        var off=Make(2,new(0,50));off["a"]=0;
        doc.list.AddRange([a,b,off,SegmentAt(25,60,55,60)]);
        var before=JsonSerializer.Serialize(doc);
        var job=PrepareJob();
        if(job.Bends.Count!=2||job.Bends[0].Number!=1||job.Bends[1].Up||job.TrimCut||
            job.Bends[0].Lines.Count!=2||Math.Abs(job.Bends[0].Length-190)>.001||job.Marks.Count!=1||
            Math.Abs(job.Mass(7850)-(24000-25*Math.PI)*2*7850/1e9)>.00001)
            throw new Exception($"Production sheet {job.Bends.Count} {job.Bends[0].Length} {job.Marks.Count} {job.TrimCut}");
        using var output=new MemoryStream();WriteDxf(output,true,job);
        string data=Encoding.ASCII.GetString(output.ToArray());
        if(!data.Contains("CIRCLE\r\n8\r\nCUT")||data.Split("8\r\nBEND_UP\r\n").Length!=3||
            data.Split("8\r\nBEND_DOWN\r\n").Length!=2||!data.Contains("8\r\nMARK\r\n")||before!=JsonSerializer.Serialize(doc))
            throw new Exception("Production layers");
        doc.list.Add(CircleAt(0,70,20));
        if(!PrepareJob().TrimCut)throw new Exception("Boundary cut");
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/ReturnBox.cntr1"));
        doc.list.AddRange([CircleAt(90,85,16),CircleAt(410,85,16),CircleAt(90,215,16),CircleAt(410,215,16),SegmentAt(220,150,280,150)]);
        doc.list[4]["direction"]=-1;
        job=PrepareJob() with{Title="Корпус · КТ-500",Stock="Стомана",Machine="Абкант 01"};
        if(Math.Abs(job.Area-BuildMetal().FlatArea)>.01||job.Bends.Count!=6||job.Bends.Any(row=>row.Length<=0))
            throw new Exception("Box schedule");
        var sample=OperatorPdf(job,7850);
        if(Environment.GetEnvironmentVariable("CONTOUR_SAMPLE_SHEET")=="1"){
            Directory.CreateDirectory("output/pdf");File.WriteAllBytes("output/pdf/Contour-operator.pdf",sample);
        }
        var many=job with{Bends=Enumerable.Range(1,13).Select(i=>job.Bends[0] with{Number=i}).ToList(),Warnings=["Проверка"]};
        using var file=new MemoryStream(OperatorPdf(many,7850));
        using var pdf=PdfReader.Open(file,PdfDocumentOpenMode.Import);
        if(pdf.PageCount!=3||Math.Abs(pdf.Pages[0].Width.Millimeter-297)>.01)throw new Exception("Operator pages");
    }
    void TestProductionUI(){
        TestCam(true);
        TestNest(true);
        LoadWallTestBox();history.Clear();Open();Fit();view.Refresh();
        ProductionView(dialog=>{
            var grid=dialog.Controls.OfType<DataGridView>().Single();
            if(grid.Rows.Count!=4)throw new Exception("Bend schedule");
            grid.Rows[2].Selected=true;dialog.Refresh();
            if(Environment.GetEnvironmentVariable("CONTOUR_SAMPLE_SHEET")=="1"){
                Directory.CreateDirectory("tmp/pdfs");
                using var buffer=new Bitmap(dialog.Width,dialog.Height);
                dialog.DrawToBitmap(buffer,new Rectangle(0,0,buffer.Width,buffer.Height));
                buffer.Save("tmp/pdfs/shop.png");
            }
            var density=dialog.Controls.OfType<InputFrame>().Single().Field;
            density.Text="7850";
            dialog.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("Запомни")).PerformClick();
        });
        if(doc.metal.Density!=7850)throw new Exception("Store density");
        Undo();if(doc.metal.Density!=null)throw new Exception("Undo density");
    }
}
