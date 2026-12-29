using System.Numerics;
using System.Text.Json;
using PdfSharp.Pdf.IO;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;

partial class GLView {
    [DllImport(GL)] static extern void glReadPixels(int x,int y,int width,int height,int format,int type,IntPtr data);
    public Bitmap TestFrame(){
        // DrawToBitmap does not include the OpenGL back buffer.
        var image=new Bitmap(Width,Height,PixelFormat.Format32bppRgb);
        var data=image.LockBits(ClientRectangle,ImageLockMode.WriteOnly,image.PixelFormat);
        var render=Render;
        try{
            Render=()=>{render();glReadPixels(0,0,Width,Height,0x80E1,0x1401,data.Scan0);};
            Refresh();
        }finally{Render=render;image.UnlockBits(data);}
        image.RotateFlip(RotateFlipType.RotateNoneFlipY);
        return image;
    }
}

partial class Contour {
    void TestExplosion(bool ui){
        var prior=doc;var saved=body;
        try{
            var plate=StockPlate();
            var holes=plate.part.Steps[1].Items;
            holes.Clear();holes.AddRange([CircleAt(20,30,6.6),CircleAt(80,30,6.6)]);
            doc=new(){part=new(){Components=[new("Основа",plate,Fixed:true)]}};
            body=Assemble(Part);
            var bolt=Catalog().First(c=>c.Size=="M6");
            foreach(var seat in body.Mounts)Parts.Add(StockComponent(bolt,StockSheet(bolt,25),25,seat,seat.Axis.Z>0?1:-1));
            if(Parts.Count!=3)throw new Exception("Test bores");
            Parts.Add(new("Долна планка",new(){metal=new(){Thickness=2},w=100,h=60},Hidden:true,Parent:1,Direction:-3));
            body=Assemble(Part);
            string before=JsonSerializer.Serialize(doc);
            var bill=MakeBill() with{Title="Монтажна плоча"};
            var scene=new ExplosionScene(this,bill);
            if(!scene.Numbers.SequenceEqual([1,2,2,3])||scene.Offsets[0]!=default||scene.Offsets[1].Z<=0||
                scene.Offsets[3].Z>=0||!Parts[3].Hidden)throw new Exception("Explosion layout");
            scene.Set(0);
            if(!scene.Frame.Faces.SequenceEqual(scene.Original.Faces)||!scene.Frame.Edges.SequenceEqual(scene.Original.Edges))
                throw new Exception("Exploded return");
            scene.Set(.5f);
            int i=scene.Frame.Faces.FindIndex(f=>f.BendId==2);
            if(Vector3.Distance(scene.Frame.Faces[i].A,scene.Original.Faces[i].A+scene.Offsets[1]*.5f)>.001)
                throw new Exception("Animation midpoint");
            scene.Set(1);
            if(before!=JsonSerializer.Serialize(doc))throw new Exception("Explosion changed joints");
            var path=Environment.GetEnvironmentVariable("CONTOUR_TEST_EXPLOSION");
            if(!ui){
                var data=ExplosionPdf(scene,bill,new(.65,.55),1);
                using var pdf=PdfReader.Open(new MemoryStream(data),PdfDocumentOpenMode.Import);
                if(pdf.PageCount!=1||pdf.Pages[0].Width.Millimeter<296)throw new Exception("Assembly PDF");
                if(path!=null)File.WriteAllBytes(path+".pdf",data);
                for(int j=0;j<scene.Offsets.Length;j++)scene.Offsets[j]+=new Vector3(150,0,0);
                scene.Set(1);
                var shifted=ExplosionPdf(scene,bill,new(.65,.55),1);
                if(path!=null)File.WriteAllBytes(path+"-shift.pdf",shifted);
                return;
            }
            history.Clear();redo.Clear();Open();Fit();view.Refresh();
            ExplosionDialog(dlg=>{
                Button Button(string name)=>dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).Single(b=>b.Text==name);
                var preview=dlg.Controls.OfType<GLView>().Single();
                var progress=dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TrackBar>()).Single();
                dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ListBox>()).Single().SelectedIndex=1;
                Button("Сглоби").PerformClick();
                if(!Button("Пауза").Enabled)throw new Exception("Animation playback");
                Button("Пауза").PerformClick();progress.Value=450;preview.Refresh();
                if(!preview.Ready)throw new Exception("Explosion OpenGL");
                dlg.Controls.Find("delta2",true).Single().Text="45,5";
                Button("Задай").PerformClick();
                if(progress.Value!=1000)throw new Exception("Manual displacement");
                if(path!=null){
                    using var bmp=new Bitmap(dlg.Width,dlg.Height);
                    dlg.DrawToBitmap(bmp,new(Point.Empty,bmp.Size));
                    using var frame=preview.TestFrame();
                    using(var g=Graphics.FromImage(bmp))g.DrawImageUnscaled(frame,preview.PointToScreen(Point.Empty)-new Size(dlg.Location));
                    bmp.Save(path+".png");
                }
                Button("Приложи").PerformClick();
            });
            var loaded=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            if(loaded.part.Components[1].ExplodedOffset?.Z!=45.5||loaded.part.Components[1].Joint==null||
                !loaded.part.Components[3].Hidden||loaded.part.Explosion==null)throw new Exception("Explosion persistence");
            Undo();if(Part.Explosion!=null||Parts.Any(c=>c.ExplodedOffset!=null))throw new Exception("Explosion undo");
        }finally{doc=prior;body=saved;}
    }
}
