using System.Text.Json;
using System.Drawing.Imaging;

partial class Contour {
    void TestStudio(bool ui){
        var saved=doc;var savedBody=body;
        try{
            doc=StockPlate();
            var scene=new StudioRender(ComponentMesh(doc),false);
            var camera=new StudioView(.7,.61);
            var path=Environment.GetEnvironmentVariable("CONTOUR_STUDIO_TEST");
            if(!ui){
                var colors=new HashSet<int>();
                for(int i=0;i<5;i++){
                    using var bmp=scene.Render(320,180,camera,[new(i)]);
                    colors.Add(bmp.GetPixel(160,105).ToArgb());
                }
                if(colors.Count!=5)throw new Exception("Surface finishes");
                using var wire=scene.Render(320,180,camera with{Perspective=false,Wire=true},[new()]);
                using var clear=scene.Render(320,180,camera,[new(4,0xBB1E10,85)]);
                using var solid=scene.Render(320,180,camera,[new(4,0xBB1E10)]);
                if(clear.GetPixel(160,105)==solid.GetPixel(160,105))throw new Exception("Transparency");
                if(path!=null){
                    doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Assembly.cntr1"));
                    var assembly=new StudioRender(Assemble(Part),true);
                    using var image=assembly.Render(3840,2160,camera,Enumerable.Range(0,Parts.Count+1).Select(i=>new FinishStyle(i%2==1?4:2,0x005387)).ToArray());
                    image.Save(path+".png",ImageFormat.Png);
                }
                return;
            }
            history.Clear();redo.Clear();Open();Fit();view.Refresh();
            FemDialog(dlg=>{
                if(!dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Label>()).Any(l=>l.Text.StartsWith("Макс.")))throw new Exception("FEM dialog");
                var output=Environment.GetEnvironmentVariable("CONTOUR_FEM_TEST");
                if(output!=null){
                    using var bmp=new Bitmap(dlg.Width,dlg.Height);
                    dlg.DrawToBitmap(bmp,new Rectangle(Point.Empty,dlg.Size));bmp.Save(output,ImageFormat.Png);
                }
                return Task.CompletedTask;
            });
            StudioDialog(dlg=>{
                var choices=dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).ToArray();
                choices.Single(c=>c.AccessibleName=="Повърхност").SelectedIndex=4;
                choices.Single(c=>c.AccessibleName.StartsWith("Цвят")).SelectedIndex=1;
                dlg.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).Single(b=>b.Text=="Приложи").PerformClick();
            });
            var loaded=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            if(loaded.Appearance?.Rgb!=0xBB1E10||loaded.Studio==null)throw new Exception("Save appearance");
            Undo();if(doc.Appearance!=null)throw new Exception("Appearance undo");
        }finally{doc=saved;body=savedBody;}
    }
}
