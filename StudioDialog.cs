using System.Drawing.Imaging;

partial class Contour {
    bool CanStudio=>extension==null&&jointMode==null&&inspection==null&&rim==null&&feature==null&&pull==null&&!SelectingRegions&&
        (doc.metal!=null||Part!=null&&inModel&&body?.Faces.Count>0);
    FinishStyle StyleFor(int id)=>Parts!=null&&id>0&&id<=Parts.Count?
        Parts[id-1].Appearance??Parts[id-1].Source.Appearance??doc.Appearance:doc.Appearance;
    // Approximate screen swatches, not colorimetric references.
    static readonly (string Name,int Color)[] paints=[
        ("RAL 2004   Оранжево",0xE25303),("RAL 3020   Червено",0xBB1E10),("RAL 5005   Синьо",0x005387),
        ("RAL 5010   Тъмносиньо",0x004F7C),("RAL 6005   Зелено",0x114232),("RAL 7016   Антрацит",0x383E42),
        ("RAL 9016   Бяло",0xF1F0EA)];
    void StudioDialog(Action<Form> check=null){
        if(!CanStudio)return;
        view.Focus();
        StudioRender scene;
        try{scene=new(doc.metal!=null?BuildMetal():BrowserMesh(body),Parts!=null);}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Визуализация");return;}
        var camera=doc.Studio??new StudioView(inModel?yaw:.7,inModel?elevation:.55);
        var styles=Enumerable.Range(0,(Parts?.Count??0)+1).Select(i=>StyleFor(i)??new FinishStyle()).ToArray();
        using var dlg=new Form{Text="Contour · Визуализация",BackColor=Color.White,Font=Ui(14),ForeColor=navy,
            ClientSize=new(1190,720),MinimumSize=new(950,625),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var canvas=new PictureBox{Dock=DockStyle.Fill,BackColor=secondary,SizeMode=PictureBoxSizeMode.Zoom};
        var side=new Panel{Dock=DockStyle.Right,Width=292,AutoScroll=true};
        var bar=new Panel{Dock=DockStyle.Bottom,Height=66};
        dlg.Controls.AddRange([canvas,side,bar]);
        void Place(Control c,int y){c.Location=new(18,y);side.Controls.Add(c);}
        ComboBox Pick(string label,int y,string[] values){
            Place(Caption(label,246),y);
            var box=new ComboBox{Width=246,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=label};
            box.Items.AddRange(values);box.SelectedIndex=0;Place(box,y+28);return box;
        }
        Place(Title("Външен вид",247,17),9);
        List<int> ids=[0];
        if(Parts!=null)ids.AddRange(Enumerable.Range(1,Parts.Count).Where(i=>!Parts[i-1].Hidden));
        var target=Pick("Покритие за",51,ids.Select(i=>i==0?(Parts==null?"Целия модел":"Всички видими детайли"):$"{i}   {Parts[i-1].Name}").ToArray());
        if(Parts!=null&&picked>0&&ids.Contains(picked))target.SelectedIndex=ids.IndexOf(picked);
        var finish=Pick("Повърхност",112,["Стандартна","Матирана стомана","Полирана стомана","Поцинкована ламарина","Боя"]);
        var paint=Pick("Цвят по RAL (приблизителен)",173,[..paints.Select(p=>p.Name),"Друг цвят"]);
        var swatch=Btn("",()=>{},246);Place(swatch,237);swatch.Height=32;
        var alpha=Caption("",245);Place(alpha,273);
        var opacity=new TrackBar{Maximum=95,TickFrequency=10,Width=250,Height=36,AutoSize=false,AccessibleName="Прозрачност"};Place(opacity,303);
        CheckBox Option(string text,int y,bool initial){
            var box=new CheckBox{Text=text,Width=242,Checked=initial};Place(box,y);return box;
        }
        var perspective=Option("Перспектива",347,camera.Perspective);
        var shadow=Option("Сенки",378,camera.Shadows);
        var reflect=Option("Отражения",409,camera.Reflections);
        var wire=Option("Телена рамка",440,camera.Wire);
        int[] widths=[1920,2560,3840];
        var size=Pick("Размер на PNG",476,["1920 × 1080","2560 × 1440","3840 × 2160   (4K)"]);size.SelectedIndex=2;
        var hint=Caption("Влачете за въртене. Колелцето променя мащаба, а средният бутон мести изгледа.",246,72);Place(hint,545);
        var state=Caption("",400,42);state.Location=new(18,12);bar.Controls.Add(state);
        CancellationTokenSource active=null;
        using var lifetime=new CancellationTokenSource();
        using var wait=new System.Windows.Forms.Timer{Interval=140};
        bool loading=false,closed=false;
        async void Preview(bool quick=false){
            if(closed||check!=null)return;
            active?.Cancel();
            using var work=new CancellationTokenSource();active=work;
            var settings=camera;var snapshot=styles.ToArray();
            int w=quick?320:Math.Clamp(canvas.Width/16*16,480,1536);
            try{
                state.Text="Изчисляване на изгледа…";
                var image=await Task.Run(()=>scene.Render(w,w*9/16,settings,snapshot,work.Token));
                if(closed||work.IsCancellationRequested){image.Dispose();return;}
                var old=canvas.Image;canvas.Image=image;old?.Dispose();
                state.Text=quick?"Преглед":"Готово   ·   "+size.Text;
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!closed)state.Text=ex.Message;}
            finally{if(active==work)active=null;}
        }
        void Schedule(){
            if(closed)return;
            wait.Stop();wait.Start();
        }
        wait.Tick+=(_,_)=>{wait.Stop();Preview();};
        int rgb=0;
        int Current()=>ids[target.SelectedIndex];
        void Display(){
            alpha.Text="Прозрачност   "+opacity.Value+" %";
            paint.Enabled=finish.SelectedIndex==4;swatch.Enabled=paint.Enabled;
            var color=Color.FromArgb(255,Color.FromArgb(rgb));
            swatch.BackColor=color;swatch.ForeColor=color.GetBrightness()<.55f?Color.White:navy;
            swatch.Text="#"+rgb.ToString("X6")+"    Избери цвят…";swatch.Invalidate();
        }
        void Select(){
            loading=true;
            var style=styles[Current()];
            finish.SelectedIndex=Math.Clamp(style.Kind,0,4);rgb=style.Rgb&0xffffff;
            int id=Array.FindIndex(paints,p=>p.Color==rgb);
            paint.SelectedIndex=id<0?paints.Length:id;
            opacity.Value=Math.Clamp(style.Transparency,0,95);Display();loading=false;
        }
        void ApplyStyle(){
            if(loading)return;
            var style=new FinishStyle(finish.SelectedIndex,rgb,opacity.Value);
            if(Current()==0)foreach(int id in ids)styles[id]=style;
            else styles[Current()]=style;
            Display();Schedule();
        }
        void Custom(){
            using var color=new ColorDialog{Color=Color.FromArgb(rgb),FullOpen=true};
            if(color.ShowDialog(dlg)==DialogResult.OK){
                rgb=color.Color.ToArgb()&0xffffff;finish.SelectedIndex=4;ApplyStyle();
            }
            Select();
        }
        target.SelectedIndexChanged+=(_,_)=>Select();
        finish.SelectedIndexChanged+=(_,_)=>ApplyStyle();
        paint.SelectedIndexChanged+=(_,_)=>{
            if(loading)return;
            if(paint.SelectedIndex==paints.Length){Custom();return;}
            rgb=paints[paint.SelectedIndex].Color;ApplyStyle();
        };
        swatch.Click+=(_,_)=>Custom();opacity.ValueChanged+=(_,_)=>ApplyStyle();
        foreach(var option in new[]{perspective,shadow,reflect,wire})option.CheckedChanged+=(_,_)=>{
            camera=camera with{Perspective=perspective.Checked,Shadows=shadow.Checked,Reflections=reflect.Checked,Wire=wire.Checked};
            Schedule();
        };
        size.SelectedIndexChanged+=(_,_)=>Schedule();
        Point? drag=null;
        canvas.MouseDown+=(_,e)=>{drag=e.Location;canvas.Capture=true;};
        canvas.MouseUp+=(_,_)=>{drag=null;canvas.Capture=false;Schedule();};
        canvas.MouseCaptureChanged+=(_,_)=>drag=null;
        canvas.MouseMove+=(_,e)=>{
            if(drag is not Point p)return;
            int dx=e.X-p.X,dy=e.Y-p.Y;drag=e.Location;
            double width=Math.Max(1,Math.Min(canvas.Width,canvas.Height*16d/9));
            camera=e.Button==MouseButtons.Middle?camera with{X=camera.X+dx/width,Y=camera.Y+dy/width*16/9}:
                camera with{Az=camera.Az+dx*.012,El=Math.Clamp(camera.El+dy*.012,-1.55,1.55)};
            if(active==null)Preview(true);Schedule();
        };
        canvas.MouseWheel+=(_,e)=>{camera=camera with{Zoom=Math.Clamp(camera.Zoom*Math.Pow(1.15,e.Delta/120d),.15,15)};Schedule();};
        var fit=Btn("Цял модел",()=>{camera=camera with{Zoom=1,X=0,Y=0};Schedule();},116);
        SoftButton png=null;
        png=Btn("Запази PNG",async ()=>{
            using var file=new SaveFileDialog{FileName=documentName+" - изглед.png",Filter="PNG|*.png",DefaultExt="png"};
            if(file.ShowDialog(dlg)!=DialogResult.OK)return;
            string path=file.FileName;
            if(!Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase)){state.Text="Изберете файл с разширение .png.";return;}
            string tmp=path+"."+Guid.NewGuid()+".tmp";
            int w=widths[size.SelectedIndex];
            var settings=camera;var snapshot=styles.ToArray();var token=lifetime.Token;
            png.Enabled=false;png.Text="Запис…";
            try{
                await Task.Run(()=>{
                    using var image=scene.Render(w,w*9/16,settings,snapshot,token);
                    image.Save(tmp,ImageFormat.Png);
                });
                if(!closed){File.Move(tmp,path,true);state.Text="Записано   "+Path.GetFileName(path);}
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!closed)MessageBox.Show(dlg,ex.Message,"Запис на PNG");}
            finally{
                try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}
                if(!closed){png.Enabled=true;png.Text="Запази PNG";}
            }
        },140);
        var cancel=Btn("Отказ",dlg.Close,98);dlg.CancelButton=cancel;
        var apply=ActionButton("Приложи","",122,()=>dlg.DialogResult=DialogResult.OK,true);
        dlg.FormClosing+=(_,e)=>{
            if(!png.Enabled&&MessageBox.Show(dlg,"Записът на PNG още не е завършил. Да го прекъсна ли?","Визуализация",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)e.Cancel=true;
        };
        bar.Controls.AddRange([fit,png,cancel,apply]);
        void LayoutBar(){
            int w=bar.Width;
            fit.Location=new(w-530,12);png.Location=new(w-403,12);cancel.Location=new(w-251,12);apply.Location=new(w-141,12);
            state.Width=Math.Max(1,w-560);
        }
        bar.Resize+=(_,_)=>LayoutBar();LayoutBar();Select();
        canvas.Resize+=(_,_)=>Schedule();
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{if(check==null)Preview();else try{check(dlg);}finally{dlg.Close();}};
        var result=dlg.ShowDialog(this);
        closed=true;lifetime.Cancel();wait.Stop();active?.Cancel();canvas.Image?.Dispose();canvas.Image=null;
        if(result!=DialogResult.OK)return;
        Push();doc.Studio=camera;
        if(Parts==null)doc.Appearance=styles[0];
        else foreach(int i in ids.Skip(1))if(styles[i]!=(StyleFor(i)??new FinishStyle()))Parts[i-1]=Parts[i-1] with{Appearance=styles[i]};
        PanelFields();view.Invalidate();
    }
}
