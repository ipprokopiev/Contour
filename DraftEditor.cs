using PdfSharp.Drawing;
using System.Text.Json;

partial class Contour {
    DrawingPdf ModelDrawing()=>new(doc.metal!=null?BuildMetal():Parts!=null?body:BuildPart(Part.Steps,Part.Parameters,measure:true));
    void DraftEditor(Action<Form> check=null){
        if(!CanExportDrawing||dragging||jointMode!=null)return;
        view.Focus();
        try{
            UseWaitCursor=true;
            var model=ModelDrawing();
            UseWaitCursor=false;
            EditBook(model,check);
        }catch(Exception e) when(check==null){
            MessageBox.Show(this,e.Message,"Чертеж",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{UseWaitCursor=false;}
    }
    void EditBook(DrawingPdf model,Action<Form> check){
        var json=JsonSerializer.Serialize(doc.Drawing);
        var book=JsonSerializer.Deserialize<DrawingBook>(json)??new(new(documentName,"001",Material:doc.metal?.Rule?.Material??""),[new()]);
        book=book with{Info=book.Info with{Thickness=doc.metal?.Thickness}};
        using var dlg=new Form{Text="Contour · Чертеж",ClientSize=new(1230,765),MinimumSize=new(920,595),
            StartPosition=FormStartPosition.CenterParent,BackColor=Color.White,Font=Ui(14),ForeColor=navy,KeyPreview=true,ShowInTaskbar=false};
        var canvas=new Surface{Dock=DockStyle.Fill,BackColor=Color.FromArgb(229,236,245),TabStop=true};
        var side=new Panel{Dock=DockStyle.Right,Width=261,AutoScroll=true};
        var bar=new Panel{Dock=DockStyle.Top,Height=57};
        var hint=Caption("",900,42);hint.Dock=DockStyle.Bottom;hint.Padding=new(12,0,0,0);
        dlg.Controls.AddRange([canvas,side,bar,hint]);
        void Place(Control parent,Control c,int x,int y){c.Location=new(x,y);parent.Controls.Add(c);}
        ComboBox Pick(string[] names,int width,int initial=0){
            var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=width};
            box.Items.AddRange(names);box.SelectedIndex=initial;return box;
        }
        var tabs=Pick([],114,-1);
        var format=Pick(["A4","A3","A2"],70,Array.IndexOf(new[]{"A4","A3","A2"},book.Info.Format));
        Place(bar,tabs,12,16);Place(bar,format,136,16);
        int index=0;
        DraftPage Page()=>book.Pages[index];
        var layout=model.Arrange(book.Info.Format);
        var tool=Pick(["Избор / преместване","Размер по X","Размер по Y","Разстояние","Между отвори","Диаметър  Ø","Радиус  R","Грапавост  Ra","Ъглова заварка","Бележка","Разрез  A–A","Разрез  B–B","Увеличен детайл"],216);
        string[] kinds=["","X","Y","D","D","Ø","R","Ra","W","T","A","B","+"];
        Place(side,Title("Инструмент",216,16),16,5);Place(side,tool,16,45);
        var label=Caption("Допуск / сглобка",215);Place(side,label,16,78);
        var value=new TextBox{Width=215,MaxLength=36,PlaceholderText="±0,1   или   H7/g6"};Place(side,value,16,108);
        var factor=Pick(["×2","×4","×10"],215);Place(side,factor,16,108);factor.Hide();
        var auto=new CheckBox{Text="Габаритни размери",Width=220};
        var centers=new CheckBox{Text="Центрови линии",Width=220};
        var hidden=new CheckBox{Text="Скрити ръбове",Width=220,Checked=book.Info.Hidden};
        Place(side,auto,16,151);Place(side,centers,16,181);Place(side,hidden,16,211);
        Place(side,Title("Означения",216,16),16,245);
        var marks=new ListBox{Width=215,Height=105,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle};
        Place(side,marks,16,286);
        Place(side,Title("Основен надпис",216,16),16,439);
        int row=480;
        void Field(string name,string initial,Func<DrawingInfo,string,DrawingInfo> update){
            var f=new TextBox{Text=initial,Width=215,MaxLength=48};
            Place(side,Caption(name,215),16,row);Place(side,f,16,row+28);row+=62;
            f.TextChanged+=(_,_)=>{book=book with{Info=update(book.Info,f.Text)};canvas.Invalidate();};
        }
        Field("Наименование",book.Info.Title,(i,s)=>i with{Title=s});
        Field("Номер",book.Info.Number,(i,s)=>i with{Number=s});
        Field("Материал",book.Info.Material,(i,s)=>i with{Material=s});
        Field("Изработил",book.Info.Author,(i,s)=>i with{Author=s});
        Field("Ревизия",book.Info.Revision,(i,s)=>i with{Revision=s});
        Field("Одобрил",book.Info.Approved,(i,s)=>i with{Approved=s});
        Field("Собственик",book.Info.Owner,(i,s)=>i with{Owner=s});
        double zoom=1,dx=0,dy=0;
        double Scale()=>Math.Max(.01,zoom*Math.Min((canvas.Width-26d)/layout.W,(canvas.Height-26d)/layout.H));
        double LeftEdge()=>(canvas.Width-layout.W*Scale())/2+dx;
        double TopEdge()=>(canvas.Height-layout.H*Scale())/2+dy;
        XPoint Paper(Point p)=>new((p.X-LeftEdge())/Scale(),(p.Y-TopEdge())/Scale());
        Point? pan=null;
        DraftPoint first=null,last=null,hover=null;
        bool loading=false;
        void Note(string s,bool error=false){hint.Text=s;hint.ForeColor=error?warning:muted;}
        void Reset(){
            first=last=hover=null;
            Note(tool.SelectedIndex switch{
                0=>"Изберете означение от списъка и щракнете за ново място.   ·   Колелце за мащаб   ·   Среден бутон за местене",
                4=>"Изберете центровете на два отвора и после мястото на размера.",
                5 or 6=>"Щракнете върху кръг или дъга, после поставете надписа.",
                7 or 8 or 9=>"Въведете текст, изберете точка от изгледа и поставете надписа.",
                10 or 11=>"Изберете позиция в изгледа отгоре. Разрезът замества съответния изглед на този лист.",
                12=>"Щракнете в основен изглед за увеличен детайл на нов лист.",
                _=>"Изберете две точки от един изглед и после мястото на размера.   ·   Esc за отказ"});
            canvas.Invalidate();
        }
        void RefreshPage(){
            loading=true;
            tabs.Items.Clear();
            for(int i=1;i<=book.Pages.Count;i++)tabs.Items.Add("Лист "+i);
            tabs.SelectedIndex=index;
            auto.Enabled=Page().Detail==null;auto.Checked=auto.Enabled&&Page().Auto;centers.Checked=Page().Centers;
            marks.Items.Clear();
            foreach(var m in Page().Marks)marks.Items.Add(m.Kind+"   "+m.Text+"    ·    "+(marks.Items.Count+1));
            if(Page().A!=null)marks.Items.Add("Разрез A–A");
            if(Page().B!=null)marks.Items.Add("Разрез B–B");
            loading=false;Reset();
        }
        void FitPage(){zoom=1;dx=dy=0;Reset();}
        void NewPage(DraftPoint detail=null){
            book.Pages.Add(new(){Detail=detail,Factor=new[]{2,4,10}[factor.SelectedIndex]});
            index=book.Pages.Count-1;tool.SelectedIndex=0;RefreshPage();FitPage();
        }
        Place(bar,Btn("+ Лист",()=>NewPage(),78),212,8);
        Place(bar,Btn("Изтрий лист",()=>{
            if(book.Pages.Count==1){Note("Оставете поне един лист.",true);return;}
            if(MessageBox.Show(dlg,"Да изтрия ли текущия лист?","Чертеж",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            book.Pages.RemoveAt(index);index=Math.Max(0,index-1);RefreshPage();FitPage();
        },120),293,8);
        Place(bar,Btn("Цял лист",FitPage,95),415,8);
        var apply=ActionButton("Приложи","",115,()=>{
            if(json!=JsonSerializer.Serialize(book)){Push();doc.Drawing=book;SyncDraft();}
            dlg.DialogResult=DialogResult.OK;
        },true);
        void SyncDraft(){status.Text="    Чертежът е приложен. Запазете проекта с Ctrl+S.";undoButton.Enabled=true;}
        Place(bar,apply,bar.Width-130,8);apply.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        var pdf=ActionButton("PDF","\uE8A5",85,()=>ExportFile("pdf",s=>s.Write(model.Generate(book)),dlg," - чертеж"));
        Place(bar,pdf,bar.Width-220,8);pdf.Anchor=apply.Anchor;
        var cancel=Btn("Отказ",dlg.Close,80);Place(bar,cancel,bar.Width-305,8);cancel.Anchor=apply.Anchor;
        Place(side,Btn("Промени",()=>{
            int i=marks.SelectedIndex;if(i<0||i>=Page().Marks.Count)return;
            Page().Marks[i]=Page().Marks[i] with{Text=value.Text};RefreshPage();
        },107),14,394);
        Place(side,Btn("Изтрий",()=>{
            int i=marks.SelectedIndex;if(i<0)return;
            if(i<Page().Marks.Count)Page().Marks.RemoveAt(i);
            else if(i==Page().Marks.Count&&Page().A!=null)Page().A=null;else Page().B=null;
            RefreshPage();
        },104),126,394);
        marks.SelectedIndexChanged+=(_,_)=>{
            if(loading||marks.SelectedIndex<0)return;
            tool.SelectedIndex=0;
            if(marks.SelectedIndex<Page().Marks.Count)value.Text=Page().Marks[marks.SelectedIndex].Text;
            canvas.Invalidate();
        };
        tabs.SelectedIndexChanged+=(_,_)=>{if(!loading){index=tabs.SelectedIndex;RefreshPage();FitPage();}};
        format.SelectedIndexChanged+=(_,_)=>{book=book with{Info=book.Info with{Format=format.Text}};layout=model.Arrange(format.Text);FitPage();};
        auto.CheckedChanged+=(_,_)=>{if(!loading)Page().Auto=auto.Checked;canvas.Invalidate();};
        centers.CheckedChanged+=(_,_)=>{if(!loading)Page().Centers=centers.Checked;canvas.Invalidate();};
        hidden.CheckedChanged+=(_,_)=>{book=book with{Info=book.Info with{Hidden=hidden.Checked}};canvas.Invalidate();};
        tool.SelectedIndexChanged+=(_,_)=>{
            int id=tool.SelectedIndex;
            label.Text=id switch{7=>"Грапавост Ra (µm)",8=>"Размер на шева",9=>"Текст",12=>"Увеличение",_=>"Допуск / сглобка / текст"};
            factor.Visible=id==12;value.Visible=id!=12;value.Enabled=id<10;
            value.PlaceholderText=id switch{7=>"3,2",8=>"a4",9=>"Бележка",_=>"±0,1   или   H7/g6"};
            value.Clear();if(id!=0)marks.ClearSelected();Reset();
        };
        canvas.Paint+=(_,e)=>{
            if(canvas.Width<20||canvas.Height<20)return;
            using var image=new Bitmap(canvas.Width,canvas.Height);
            image.SetResolution(e.Graphics.DpiX,e.Graphics.DpiY);
            try{
                using(var target=Graphics.FromImage(image))
                using(var g=XGraphics.FromGraphics(target,new XSize(image.Width,image.Height),XGraphicsUnit.Point)){
                    target.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.TranslateTransform(LeftEdge(),TopEdge());g.ScaleTransform(Scale());
                    model.Render(g,book,index);
                }
            }catch(Exception ex){Note(ex.Message,true);}
            e.Graphics.DrawImage(image,canvas.ClientRectangle,0,0,image.Width,image.Height,GraphicsUnit.Pixel);
            void Dot(XPoint p){
                e.Graphics.FillEllipse(Brushes.DodgerBlue,(float)(LeftEdge()+p.X*Scale())-4,(float)(TopEdge()+p.Y*Scale())-4,8,8);
            }
            foreach(var p in new[]{first,last,hover})if(p!=null)Dot(model.Panels(layout,Page()).First(v=>v.Id==p.View).At(p));
            if(marks.SelectedIndex>=0&&marks.SelectedIndex<Page().Marks.Count){
                var m=Page().Marks[marks.SelectedIndex];Dot(new(m.X*layout.W,m.Y*layout.H));
            }
        };
        canvas.Resize+=(_,_)=>canvas.Invalidate();
        canvas.MouseWheel+=(_,e)=>{
            double next=Math.Clamp(zoom*Math.Pow(1.18,e.Delta/120d),.5,30);
            dx+=(e.X-canvas.Width/2-dx)*(1-next/zoom);dy+=(e.Y-canvas.Height/2-dy)*(1-next/zoom);
            zoom=next;canvas.Invalidate();
        };
        DraftPoint PickPoint(XPoint p){
            int id=tool.SelectedIndex;
            var v=model.Panels(layout,Page()).FirstOrDefault(v=>v.Id!=3&&Math.Abs(p.X-v.X)<=v.W/2+7/Scale()&&Math.Abs(p.Y-v.Y)<=v.H/2+7/Scale());
            if(v==null||id==0)return null;
            if(id>=7)return v.Pin(p.X,p.Y);
            return model.Snap(v,p.X,p.Y,11/Scale(),id is 5 or 6,id==4);
        }
        canvas.MouseMove+=(_,e)=>{
            if(pan is Point start){dx+=e.X-start.X;dy+=e.Y-start.Y;pan=e.Location;canvas.Invalidate();return;}
            var next=tool.SelectedIndex<=6&&last==null?PickPoint(Paper(e.Location)):null;
            if(hover!=next){hover=next;canvas.Invalidate();}
        };
        canvas.MouseCaptureChanged+=(_,_)=>pan=null;
        canvas.MouseUp+=(_,_)=>{pan=null;canvas.Capture=false;};
        canvas.MouseDown+=(_,e)=>{
            canvas.Focus();
            if(e.Button==MouseButtons.Middle){pan=e.Location;canvas.Capture=true;return;}
            if(e.Button!=MouseButtons.Left){Reset();return;}
            var p=Paper(e.Location);var page=Page();
            if(p.X<21||p.Y<11||p.X>layout.W-11||p.Y>layout.H-11)return;
            int id=tool.SelectedIndex;
            if(id==0){
                int i=marks.SelectedIndex;
                if(i>=0&&i<page.Marks.Count){page.Marks[i]=page.Marks[i] with{X=p.X/layout.W,Y=p.Y/layout.H};canvas.Invalidate();}
                return;
            }
            if(first!=null&&(last!=null||id>=5)){
                if(id is 7 or 8 or 9&&string.IsNullOrWhiteSpace(value.Text)){Note("Въведете стойност или текст.",true);return;}
                page.Marks.Add(new(kinds[id],first,last,p.X/layout.W,p.Y/layout.H,value.Text.Trim()));RefreshPage();return;
            }
            var point=PickPoint(p);
            if(point==null){Note("Изберете точка в ортогонален изглед.",true);return;}
            if(id>=10){
                if(page.Detail!=null){Note("Изберете основен лист.",true);return;}
                if(id==12){NewPage(point);return;}
                if(point.View!=2||Math.Abs(point.U)>=.5||Math.Abs(point.V)>=.5){Note("Щракнете вътре в изгледа отгоре.",true);return;}
                if(id==10)page.A=point.V;else page.B=point.U;
                RefreshPage();return;
            }
            if(first==null){first=point;Note(id>=5?"Изберете място за надписа.":"Изберете втора точка в същия изглед.");}
            else{
                bool sameX=Math.Abs(first.U-point.U)<1e-8,sameY=Math.Abs(first.V-point.V)<1e-8;
                if(first.View!=point.View||(id==1?sameX:id==2?sameY:sameX&&sameY))
                    Note("Изберете друга точка в същия изглед.",true);
                else{last=point;hover=null;Note("Щракнете за поставяне на размера.");}
            }
            canvas.Invalidate();
        };
        dlg.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){Reset();tool.SelectedIndex=0;e.Handled=true;}};
        RefreshPage();
        if(check!=null){dlg.Opacity=0;dlg.Shown+=(_,_)=>{try{check(dlg);}finally{dlg.Close();}};}
        dlg.ShowDialog(this);
    }
}
