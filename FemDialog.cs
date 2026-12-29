using System.Numerics;

partial class Contour {
    bool CanFem=>CanStudio&&Parts==null;
    void FemDialog(Func<Form,Task> test=null){
        if(!CanFem)return;
        view.Focus();
        RenderMesh model;
        try{model=doc.metal!=null?BuildMetal():BrowserMesh(body);}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Якостен анализ");return;}
        using var dlg=new Form{Text="Contour · Якостен анализ  /  FEM · Предварителна оценка",Font=Ui(14),
            ClientSize=new(1110,715),MinimumSize=new(875,610),BackColor=Color.White,ForeColor=navy,
            StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var canvas=new PictureBox{Dock=DockStyle.Fill,BackColor=secondary,Cursor=Cursors.Hand};
        var side=new Panel{Dock=DockStyle.Right,Width=325,AutoScroll=true};
        var foot=new Panel{Dock=DockStyle.Bottom,Height=118};
        dlg.Controls.AddRange([canvas,foot,side]);
        void Place(Control c,int y,int x=18){c.Location=new(x,y);side.Controls.Add(c);}
        ComboBox Pick(string label,int y,string[] values,int index=0){
            Place(Caption(label,278),y);
            var b=new ComboBox{Width=278,AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList};
            b.Items.AddRange(values);b.SelectedIndex=index;Place(b,y+27);return b;
        }
        NumericUpDown Number(string name,int y,decimal value,decimal min,decimal max,int places){
            Place(Caption(name,155),y);
            var box=new NumericUpDown{Width=117,Minimum=min,Maximum=max,DecimalPlaces=places,Value=value,
                Increment=places==0?1:.01M,AccessibleName=name,TextAlign=HorizontalAlignment.Right};
            Place(box,y+2,179);return box;
        }
        Place(Title("Статично натоварване",285,17),9);
        string[] ends=["−X   ·   минимум","+X   ·   максимум","−Y   ·   минимум","+Y   ·   максимум","−Z   ·   минимум","+Z   ·   максимум"];
        var support=Pick("Фиксирана страна",47,ends);
        var load=Pick("Натоварена страна",106,ends,1);
        var dir=Pick("Вид и посока на товара",165,["Налягане навътре","Сила  −X","Сила  +X","Сила  −Y","Сила  +Y","Сила  −Z","Сила  +Z"],5);
        var force=Number("Обща сила (N)",225,100,.001M,100000000,3);
        var pressure=Number("Налягане (MPa)",225,1,.0001M,100000,4);
        var overlapping=side.Controls.OfType<Label>().Where(l=>l.Top==225).ToArray();
        void Units(){
            pressure.Visible=dir.SelectedIndex==0;force.Visible=dir.SelectedIndex!=0;
            foreach(var l in overlapping)l.Visible=l.Text.StartsWith("Налягане")==(dir.SelectedIndex==0);
        }
        Units();
        Place(Title("Материал · примерни данни",285,15),267);
        var young=Number("Модул E (MPa)",305,210000,1,10000000,0);
        var poisson=Number("Коеф. на Поасон",340,.30M,0,.49M,3);
        var yieldLimit=Number("Провлачване (MPa)",375,235,.01M,100000,2);
        var density=Pick("Мрежа · деления по дължина",414,["10   ·   груба","16   ·   средна","24   ·   фина","32   ·   много фина"],2);
        var field=Pick("Цветна карта",478,["Напрежение по фон Мизес (MPa)","Преместване (mm)","Коефициент на сигурност","Опора и натоварване"]);
        var run=Btn("Изчисли",()=>{},278,true);Place(run,550);
        var note=Caption("Линейна еластичност, малки деформации. Проверете мрежата и материала. Резултатите не удостоверяват безопасност.",278,102);
        Place(note,594);
        var summary=Title("",700,15);summary.Location=new(18,6);summary.Height=52;
        var hint=Caption("",700,55);hint.Location=new(18,56);
        foot.Controls.AddRange([summary,hint]);
        foot.Resize+=(_,_)=>summary.Width=hint.Width=Math.Max(1,foot.Width-36);
        Fem mesh=null;Fem.Result result=null;
        CancellationTokenSource job=null;
        double az=.7,el=.52,zoom=1;
        string MeshInfo()=> $"{mesh.Count} елемента   ·   {string.Join(" × ",mesh.N)}   ·   {mesh.Points.Count} възела";
        void Reset(bool rebuild=false){
            result=null;
            if(rebuild){
                mesh=null;
                try{mesh=new(model,new[]{10,16,24,32}[density.SelectedIndex]);}
                catch(Exception ex){summary.Text=ex.Message;}
            }
            if(mesh!=null)summary.Text=MeshInfo();
            run.Enabled=mesh!=null;
            hint.Text="Синьо — фиксирана страна. Оранжево — товар. Влачете за завъртане.\nМалки отвори и тънки стени може да липсват. Сравнете различни мрежи.";
            canvas.Invalidate();
        }
        foreach(var c in side.Controls.OfType<NumericUpDown>())c.ValueChanged+=(_,_)=>Reset();
        foreach(var c in new[]{support,load,dir,density})c.SelectedIndexChanged+=(_,_)=>{Units();Reset(c==density);};
        field.SelectedIndexChanged+=(_,_)=>canvas.Invalidate();
        async Task Calculate(){
            if(job!=null){job.Cancel();return;}
            if(mesh==null)return;
            var input=new Fem.Input(support.SelectedIndex,load.SelectedIndex,dir.SelectedIndex-1,
                (double)(dir.SelectedIndex==0?pressure.Value:force.Value),(double)young.Value,(double)poisson.Value,(double)yieldLimit.Value);
            using var cancel=new CancellationTokenSource();
            job=cancel;
            foreach(Control c in side.Controls)if(c is NumericUpDown or ComboBox)c.Enabled=false;
            run.Text="Спри";summary.Text="Изчисляване…";hint.Text=MeshInfo();
            try{
                var answer=await Task.Run(()=>mesh.Solve(input,cancel.Token));
                if(dlg.IsDisposed)return;
                cancel.Token.ThrowIfCancellationRequested();
                result=answer;
                double peak=result.Stress.Max(),factor=input.Yield/peak;
                summary.Text=$"Макс. {peak:G5} MPa    ·    {result.PeakMotion:G5} mm    ·    Мин. запас {factor:G4}\n"+
                    $"Товар {result.Force:G5} N    ·    Площ {result.Area:G5} mm²";
                hint.Text=MeshInfo()+"\n"+(factor<=1?"Достигната е границата на провлачване. Линейният модел е извън обхват.":"Запасът е границата на провлачване, разделена на напрежението по фон Мизес.");
                if(field.SelectedIndex==3)field.SelectedIndex=0;
                canvas.Invalidate();
            }catch(Exception ex){
                if(!dlg.IsDisposed){Reset();summary.Text=ex is OperationCanceledException?"Изчислението е спряно.":ex.Message;}
            }finally{
                job=null;
                if(!dlg.IsDisposed){
                    foreach(Control c in side.Controls)if(c is NumericUpDown or ComboBox)c.Enabled=true;
                    run.Text="Изчисли";
                }
            }
        }
        run.Click+=async(_,_)=>await Calculate();
        dlg.FormClosing+=(_,_)=>job?.Cancel();
        Point? last=null;
        canvas.MouseDown+=(_,e)=>last=e.Location;
        canvas.MouseUp+=(_,_)=>last=null;
        canvas.MouseMove+=(_,e)=>{
            if(last is not Point p)return;
            az+=(e.X-p.X)*.012;el=Math.Clamp(el+(e.Y-p.Y)*.012,-1.56,1.56);last=e.Location;canvas.Invalidate();
        };
        canvas.MouseWheel+=(_,e)=>{zoom=Math.Clamp(zoom*Math.Pow(1.12,e.Delta/120d),.3,6);canvas.Invalidate();};
        canvas.Paint+=(_,e)=>{
            if(mesh==null)return;
            int w=canvas.Width,H=canvas.Height;
            var right=new Vector3((float)Math.Cos(az),(float)Math.Sin(az),0);
            var up=Vector3.Cross(Vector3.UnitZ,right)*(float)Math.Sin(el)+Vector3.UnitZ*(float)Math.Cos(el);
            var eye=Vector3.Cross(right,up);
            float scale=(float)(zoom*.9*Math.Min(w,H-60)/mesh.Size.Length());
            var projected=mesh.Points.Select(p=>new PointF(w/2+scale*Vector3.Dot(p,right),H/2-scale*Vector3.Dot(p,up))).ToArray();
            int mode=result==null?3:field.SelectedIndex;
            double top=mode==0?result.Stress.Max():mode==1?result.PeakMotion:
                mode==2?Math.Max(5,Math.Ceiling(3*(double)yieldLimit.Value/result.Stress.Max())):1;
            Color Ramp(double t){
                t=Math.Clamp(t,0,1);
                Color[] ramp=[Color.RoyalBlue,Color.DeepSkyBlue,Color.MediumSeaGreen,Color.Gold,Color.OrangeRed];
                int i=Math.Min(3,(int)(4*t));double a=4*t-i;
                int Mix(int x,int y)=>(int)Math.Round(x*(1-a)+y*a);
                return Color.FromArgb(Mix(ramp[i].R,ramp[i+1].R),Mix(ramp[i].G,ramp[i+1].G),Mix(ramp[i].B,ramp[i+1].B));
            }
            var g=e.Graphics;
            using var outline=new Pen(Color.FromArgb(65,navy));
            using var brush=new SolidBrush(navy);
            foreach(var f in mesh.Surface.Where(f=>eye[f.Side/2]*Fem.Sign(f.Side)>0)
                .OrderBy(f=>f.Nodes.Sum(i=>Vector3.Dot(mesh.Points[i],eye)))){
                int k=f.Cell;
                brush.Color=mode switch{
                    0=>Ramp(result.Stress[k]/top),1=>Ramp(result.Motion[k]/top),
                    2=>Ramp(1-(double)yieldLimit.Value/result.Stress[k]/top),
                    _=>mesh.End(f,support.SelectedIndex)?blue:mesh.End(f,load.SelectedIndex)?Color.OrangeRed:Color.FromArgb(204,218,234)};
                PointF[] poly=f.Nodes.Select(i=>projected[i]).ToArray();
                g.FillPolygon(brush,poly);g.DrawPolygon(outline,poly);
            }
            void Label(string s,int x,int y)=>TextRenderer.DrawText(g,s,dlg.Font,new Point(x,y),navy,secondary);
            Label(mode==3?"Опора и натоварване":field.Text,16,15);
            if(mode!=3){
                for(int x=0;x<200;x++){brush.Color=Ramp(x/199d);g.FillRectangle(brush,19+x,43,1,10);}
                Label(mode==2?$"≥ {top:G4}":"0",16,57);Label(mode==2?"0":$"{top:G4}",191,57);
            }
            for(int i=0;i<3;i++){
                var end=new PointF(60+34*right[i],H-60-34*up[i]);
                g.DrawLine(Pens.SteelBlue,new PointF(60,H-60),end);
                Label("XYZ"[i].ToString(),(int)end.X-6,(int)end.Y-9);
            }
        };
        Reset(true);
        if(test!=null){
            dlg.Opacity=0;
            dlg.Shown+=async(_,_)=>{try{await Calculate();await test(dlg);}finally{dlg.Close();}};
        }
        dlg.ShowDialog(this);
    }
}
