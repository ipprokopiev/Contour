using Clipper2Lib;
using System.Text;
using System.Text.Json;

partial class Contour {
    void TestCam(bool ui){
        var old=doc;
        try{
            doc=new(){w=150,h=95,list=[CircleAt(20,25,10),CircleAt(127,23,10),CircleAt(20,75,10),CircleAt(130,75,10),
                CircleAt(75,47.5,35),SegmentAt(10,45,138,45)]};
            if(ui){
                Open();Fit();view.Refresh();
                CamDialog(form=>{
                    var fields=form.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).ToArray();
                    var library=fields.Single(c=>c.AccessibleName.StartsWith("Библиотека"));
                    library.SelectedIndex=3;
                    var bar=form.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<SoftButton>()).ToArray();
                    bar.Single(b=>b.Text=="Старт").PerformClick();
                    bar.Single(b=>b.Text=="Пауза").PerformClick();
                    form.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TrackBar>()).Single().Value=4200;
                    form.Refresh();
                    if(Environment.GetEnvironmentVariable("CONTOUR_CAM_TEST") is {} path){
                        using var bitmap=new Bitmap(form.Width,form.Height);
                        form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));
                        bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    library.SelectedIndex=4;
                    if(bar.Single(b=>b.Text=="Експорт на DXF").Enabled)throw new Exception("Unavailable drill");
                    library.SelectedIndex=8;
                    if(!bar.Single(b=>b.Text=="Експорт на DXF").Enabled)throw new Exception("Drill selection");
                });
                return;
            }
            var before=JsonSerializer.Serialize(doc);
            var stock=CamSource();
            var mill=PlanCam(stock,cutters[3],0,5);
            if(mill.Routes.Count!=6||mill.Routes[^1].Inner||mill.Passes!=3||mill.Moves.Max(m=>m.Z1)!=5||
                Math.Abs(Clipper.GetBounds(new PathsD{mill.Routes[^1].Points}).Width-156)>.001||
                Math.Abs(Clipper.GetBounds(new PathsD{mill.Routes[0].Points}).Width-4)>.01)
                throw new Exception("CAM compensation");
            var drills=PlanCam(stock,cutters[^1],0,4);
            if(drills.Routes.Count!=4||drills.Length!=16||drills.Moves[^1].Z1!=0)throw new Exception("CAM drill");
            using var ms=new MemoryStream();CamDxf(ms,drills,stock);
            string dxf=Encoding.ASCII.GetString(ms.ToArray());
            if(dxf.Split("DRILL_CENTER").Length!=5||!dxf.Contains("10\r\n20\r\n20\r\n70\r\n"))throw new Exception("DXF drill origin");
            using var paths=new MemoryStream();CamDxf(paths,mill,stock);
            string data=Encoding.ASCII.GetString(paths.ToArray());
            if(data.Split("CAM_OUTER").Length!=2||data.Split("CAM_INNER").Length!=6||data.Split("LWPOLYLINE").Length!=7)
                throw new Exception("DXF CAM layers");
            if(PlanCam(stock,cutters[0],1,1).Routes.Count!=5||PlanCam(stock,cutters[1],2,1).Routes.Count!=1||
                JsonSerializer.Serialize(doc)!=before)throw new Exception("CAM scope");
            try{PlanCam(stock,cutters[3] with{Diameter=11},0,3);throw new Exception("Oversize mill");}
            catch(InvalidOperationException){}
            doc.metal=new(){Thickness=2};
            if(CamSource().Material.Count!=6)throw new Exception("CAM blank");
            var projected=CamProjection(ComponentMesh(StockPlate()));
            if(projected.Material.Count!=2)throw new Exception($"CAM projection {projected.Material.Count}");
        }finally{doc=old;}
    }
}
