using Clipper2Lib;
using System.Drawing.Drawing2D;

partial class Contour {
    void CamDialog(Action<Form> check=null){
        if(!CanCam)return;
        view.Focus();
        CamStock stock;
        try{
            stock=CamSource();
            if(stock.Material.Count==0)throw new InvalidOperationException("Няма затворен контур.");
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"CAM");return;}
        using var dlg=new Form{Text="Contour · CAM  /  Общ профил · XY",ClientSize=new(1130,704),
            MinimumSize=new(945,645),BackColor=Color.White,Font=Ui(14),ForeColor=navy,
            StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var canvas=new PictureBox{Dock=DockStyle.Fill,BackColor=secondary};
        var foot=new Panel{Dock=DockStyle.Bottom,Height=118};
        var side=new Panel{Dock=DockStyle.Right,Width=325,AutoScroll=true};
        dlg.Controls.AddRange([canvas,foot,side]);
        void Place(Control c,int y,int x=18){c.Location=new(x,y);side.Controls.Add(c);}
        ComboBox Pick(string label,int y,string[] values){
            Place(Caption(label,278),y);
            var b=new ComboBox{Width=278,AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList};
            b.Items.AddRange(values);b.SelectedIndex=0;Place(b,y+27);return b;
        }
        NumericUpDown Number(string name,int y,decimal value,int decimals=2){
            Place(Caption(name,155),y);
            var box=new NumericUpDown{Width=115,Minimum=decimals==0?1:.01M,Maximum=100000,DecimalPlaces=decimals,
                Increment=decimals==0?10:.1M,Value=Math.Clamp(value,.01M,100000M),AccessibleName=name,TextAlign=HorizontalAlignment.Right};
            Place(box,y+2,181);return box;
        }
        Place(Title("CAM · Общ профил",280,17),9);
        var library=Pick("Библиотека с инструменти",55,cutters.Select(c=>c.Name).ToArray());
        var scope=Pick("Контури за обработка",118,["Всички · отвътре навън","Само вътрешни","Само външни"]);
        var width=Number("Срез (мм)",184,.15M);
        var widthLabel=side.Controls.OfType<Label>().Single(l=>l.Top==184);
        var feed=Number("Подаване (мм/мин)",221,1200,0);
        var depth=Number("Дълбочина (мм)",258,(decimal)stock.Depth);
        var step=Number("На проход (мм)",295,1);
        var info=Title("",278,12);info.Height=77;Place(info,337);
        var description=Caption("",278,88);Place(description,415);
        var save=Btn("Експорт на DXF",()=>{},278,true);Place(save,512);
        Place(Caption("DXF съдържа осовите линии след компенсация или центровете за пробиване. Не прилагайте компенсация повторно. Без G-код и проверка за сблъсъци.",278,114),560);
        var play=Btn("Старт",()=>{},95,true);play.Location=new(15,13);
        var reset=Btn("Начало",()=>{},82);reset.Location=new(114,13);
        var speed=new ComboBox{Width=77,Location=new(202,21),DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Скорост"};
        speed.Items.AddRange(["×1","×5","×10","×50"]);speed.SelectedIndex=2;
        var slider=new TrackBar{Maximum=10000,TickStyle=TickStyle.None,Location=new(289,17),AccessibleName="Ход на симулацията"};
        var statusLine=Caption("",700,45);statusLine.Location=new(19,58);
        foot.Controls.AddRange([play,reset,speed,slider,statusLine]);
        void ResizeBar(){slider.Width=foot.Width-311;statusLine.Width=foot.Width-38;}
        foot.Resize+=(_,_)=>ResizeBar();ResizeBar();
        using var timer=new System.Windows.Forms.Timer{Interval=33};
        var watch=new System.Diagnostics.Stopwatch();
        CamProgram plan=null;CamTool tool=null;double seconds=0;
        var bounds=Clipper.GetBounds(stock.Material);
        void Stop(){timer.Stop();watch.Reset();play.Text="Старт";}
        void Seek(double time){
            seconds=Math.Clamp(time,0,plan.Seconds);
            if(seconds>=plan.Seconds)Stop();
            slider.Value=(int)Math.Round(seconds/plan.Seconds*slider.Maximum);
            canvas.Invalidate();
        }
        timer.Tick+=(_,_)=>{
            double change=watch.Elapsed.TotalSeconds*new[]{1,5,10,50}[speed.SelectedIndex];watch.Restart();
            Seek(seconds+change);
        };
        slider.ValueChanged+=(_,_)=>{
            if(plan==null||slider.Value==(int)Math.Round(seconds/plan.Seconds*slider.Maximum))return;
            Stop();Seek(slider.Value*plan.Seconds/slider.Maximum);
        };
        reset.Click+=(_,_)=>{Stop();Seek(0);};
        play.Click+=(_,_)=>{
            if(timer.Enabled){Stop();return;}
            if(seconds>=plan.Seconds)Seek(0);
            play.Text="Пауза";watch.Restart();timer.Start();
        };
        save.Click+=(_,_)=>ExportFile("dxf",s=>CamDxf(s,plan,stock),dlg,"-CAM");
        bool loading=false;
        void RefreshPlan(){
            if(loading)return;
            Stop();seconds=0;slider.Value=0;plan=null;statusLine.Text="";
            tool=cutters[library.SelectedIndex] with{Diameter=(double)width.Value,Feed=(double)feed.Value,Step=(double)step.Value};
            description.Text=tool.Kind==3?"Само кръгли отвори с избрания диаметър. DXF записва центровете като точки.":
                "Външно и вътрешно отместване с "+Num(tool.Diameter/2)+" мм. Нулата е долу вляво на детайла.";
            try{
                plan=PlanCam(stock,tool,scope.SelectedIndex,(double)depth.Value);
                info.ForeColor=navy;
                string unit=tool.Kind==3?(plan.Routes.Count==1?"отвор":"отвора"):(plan.Routes.Count==1?"контур":"контура");
                info.Text=$"{plan.Routes.Count} {unit}   ·   {plan.Passes} {(plan.Passes==1?"проход":"прохода")}\nРаботен ход {Num(plan.Length)} мм\nОриентировъчно {Num(plan.Seconds)} сек";
            }catch(Exception ex){info.ForeColor=Color.Firebrick;info.Text=ex.Message;}
            play.Enabled=reset.Enabled=slider.Enabled=save.Enabled=plan!=null;
            canvas.Invalidate();
        }
        void SelectTool(){
            loading=true;
            var t=cutters[library.SelectedIndex];
            widthLabel.Text=t.Kind<2?"Срез (мм)":"Диаметър (мм)";
            width.Value=(decimal)t.Diameter;feed.Value=(decimal)t.Feed;
            step.Enabled=t.Kind==2;depth.Enabled=t.Kind>=2;scope.Enabled=t.Kind!=3;
            if(t.Kind==2)step.Value=(decimal)t.Step;
            loading=false;RefreshPlan();
        }
        library.SelectedIndexChanged+=(_,_)=>SelectTool();
        scope.SelectedIndexChanged+=(_,_)=>RefreshPlan();
        foreach(var n in new[]{width,feed,depth,step})n.ValueChanged+=(_,_)=>RefreshPlan();
        canvas.Paint+=(_,e)=>{
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int w=canvas.Width,h=canvas.Height;
            double margin=tool.Diameter;
            double scale=Math.Min((w-78)/(bounds.Width+2*margin),(h-148)/(bounds.Height+2*margin));
            PointF P(PointD p)=>new((float)(w/2+(p.x-(bounds.left+bounds.right)/2)*scale),
                (float)(h/2+(p.y-(bounds.top+bounds.bottom)/2)*scale));
            void TextAt(string s,int x,int y,Color color)=>TextRenderer.DrawText(g,s,dlg.Font,new Point(x,y),color);
            TextAt(stock.Source,18,16,navy);
            TextAt($"{Num(bounds.Width)} × {Num(bounds.Height)} мм",18,40,muted);
            using var shape=new GraphicsPath();
            foreach(var path in stock.Material)shape.AddPolygon(path.Select(P).ToArray());
            using var fill=new SolidBrush(Color.FromArgb(218,229,242));
            g.FillPath(fill,shape);g.DrawPath(Pens.SlateGray,shape);
            if(plan==null)return;
            using var rapid=new Pen(Color.DarkOrange,1.3f){DashStyle=DashStyle.Dash};
            using var cut=new Pen(blue,2);
            using var done=new Pen(Color.SeaGreen,2.4f);
            float radius=(float)Math.Max(4,scale*tool.Diameter/2);
            foreach(var route in plan.Routes){
                if(route.Drill){
                    var p=P(route.Points[0]);
                    g.DrawEllipse(cut,p.X-radius,p.Y-radius,2*radius,2*radius);
                }else g.DrawPolygon(cut,route.Points.Select(P).ToArray());
            }
            var active=plan.Moves[^1];
            foreach(var move in plan.Moves){
                if(move.Start>seconds)break;
                active=move;
                double ratio=Math.Min(1,(seconds-move.Start)/(move.End-move.Start));
                var a=P(move.A);var b=P(Mix(move.A,move.B,ratio));
                if(a!=b)g.DrawLine(move.Rapid?rapid:done,a,b);
                else if(!move.Rapid&&tool.Kind==3&&ratio>0)g.DrawEllipse(done,a.X-radius,a.Y-radius,radius*2,radius*2);
            }
            double t=Math.Clamp((seconds-active.Start)/(active.End-active.Start),0,1);
            var tip=Mix(active.A,active.B,t);var pos=P(tip);
            using var dot=new SolidBrush(Color.FromArgb(205,Color.OrangeRed));
            g.FillEllipse(dot,pos.X-radius,pos.Y-radius,radius*2,radius*2);
            TextAt("●  Траектория",18,h-38,blue);TextAt("●  Обработено",151,h-38,Color.SeaGreen);
            TextAt("┄  Преход",297,h-38,Color.DarkOrange);
            statusLine.Text=$"{Num(seconds)} / {Num(plan.Seconds)} сек    ·    {active.Route+1} от {plan.Routes.Count}    ·    "+
                $"X {Num(tip.x-bounds.left)}    Y {Num(bounds.bottom-tip.y)}    Z {Num(0d-active.Z0-t*(active.Z1-active.Z0))} мм\n"+
                "Условни преходи 3000 мм/мин. Без време за повдигане над заготовката и пробив на среза.";
        };
        SelectTool();
        if(check!=null){dlg.Opacity=0;dlg.Shown+=(_,_)=>{try{check(dlg);}finally{dlg.Close();}};}
        dlg.ShowDialog(this);Stop();
    }
}
