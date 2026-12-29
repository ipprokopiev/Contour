using PdfSharp.Pdf.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

partial class Contour {
    void TestBom(bool ui){
        var saved=doc;
        var path=Environment.GetEnvironmentVariable("CONTOUR_TEST_BOM");
        try{
            var plate=new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}};
            var steel=new Sheet{metal=new(){Thickness=2,Density=7850},w=200,h=120};
            var bracket=new Component("Планка",plate);
            var project=new Sheet{part=new(){Components=[bracket,bracket with{Name="Планка · копие",Hidden=true,Rotation=new(30,0,90)},
                new("Основа",steel),new("Болт M6 × 30",StockSheet(Catalog().First(x=>x.Size=="M6"),30))]}};
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(project));
            if(ui){
                history.Clear();redo.Clear();Open();Fit();view.Refresh();
                BomDialog(dlg=>{
                    var grid=dlg.Controls.OfType<DataGridView>().Single();
                    if(grid.Rows.Count!=3)throw new Exception("BOM rows");
                    dlg.Controls["material"].Text="Стомана";
                    dlg.Controls["price"].Text="-1";
                    if(((Button)dlg.AcceptButton).Enabled)throw new Exception("BOM invalid price");
                    dlg.Controls["price"].Text="3,50";
                    grid.CurrentCell=grid.Rows[1].Cells[0];
                    dlg.Controls["price"].Text="4";
                    grid.CurrentCell=grid.Rows[2].Cells[0];
                    dlg.Controls["mass"].Text="0,013";
                    dlg.Controls["price"].Text="0,25";
                    dlg.Refresh();
                    if(path!=null){
                        using var bitmap=new Bitmap(dlg.Width,dlg.Height);
                        dlg.DrawToBitmap(bitmap,new(Point.Empty,bitmap.Size));bitmap.Save(path+".png");
                    }
                    dlg.AcceptButton.PerformClick();
                });
                if(MakeBill().Cost!=11.25m||Parts[1].Specification?.Density!=7850)throw new Exception("BOM edits");
                Undo();if(Parts.Any(c=>c.Specification!=null))throw new Exception("BOM undo");
                return;
            }
            var bill=MakeBill() with{Title="Монтажна сглобка",Currency="BGN"};
            if(bill.Rows.Count!=3||bill.Count!=4||bill.Rows[0].Count!=2||bill.Weight!=null||bill.Cost!=null||
                Math.Abs(bill.Rows[1].Unit.Value-.3768)>.00001)throw new Exception("BOM grouping and mass");
            bill.Rows[0].Data=new("S235JR",7850,null,3.5m);
            bill.Rows[1].Data=new("Стомана",7850,null,4);
            bill.Rows[2].Data=new("8.8",null,.013,.25m);
            StoreBill(bill);
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            bill=MakeBill() with{Title=bill.Title};
            if(bill.Currency!="BGN"||Math.Abs(bill.Weight.Value-2.2738)>.000001||bill.Cost!=11.25m)throw new Exception("BOM totals");
            using var stream=new MemoryStream();BomExcel(bill,stream);
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,true)){
                using var sheet=zip.GetEntry("xl/worksheets/sheet1.xml").Open();
                var xml=XDocument.Load(sheet);XNamespace ns=xml.Root.Name.Namespace;
                var cell=xml.Descendants(ns+"c").Single(x=>(string)x.Attribute("r")=="I9");
                if(cell.Element(ns+"f")==null||(decimal)cell.Element(ns+"v")!=11.25m)throw new Exception("BOM spreadsheet");
            }
            var bytes=BomPdf(bill);
            if(path!=null){File.WriteAllBytes(path+".xlsx",stream.ToArray());File.WriteAllBytes(path+".pdf",bytes);}
            using var pdf=PdfReader.Open(new MemoryStream(BomPdf(bill with{Rows=Enumerable.Repeat(bill.Rows[0],17).ToList()})),PdfDocumentOpenMode.Import);
            if(pdf.PageCount!=2)throw new Exception("BOM pagination");
            Parts[1]=Parts[1] with{Specification=new("Мед",8960,null,0)};
            if(MakeBill().Rows.Count!=4)throw new Exception("BOM material split");
            Parts[1]=Parts[1] with{Specification=Parts[0].Specification,Source=StockPlate()};
            if(MakeBill().Rows.Count!=4)throw new Exception("BOM geometry split");
        }finally{doc=saved;}
    }
}
