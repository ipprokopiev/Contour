using PdfSharp.Drawing;

partial class Contour {
    void ProductionView(Action<Form> check=null){
        if(doc.metal==null||extension!=null)return;
        view.Focus();
        FlatJob job;
        try{job=PrepareJob();}
        catch(InvalidOperationException ex){
            MessageBox.Show(this,ex.Message,"Производствена разгъвка",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;
        }
        using var dlg=new Form{Text="Contour · Производствена разгъвка",BackColor=Color.White,ForeColor=navy,
            Font=Ui(14),StartPosition=FormStartPosition.CenterParent,MinimumSize=new(924,576),ClientSize=new(1160,685),
            ShowInTaskbar=false,MinimizeBox=false,KeyPreview=true};
        var title=Title("Производствена разгъвка",410,18);
        var name=Caption(job.Title,420);name.AutoEllipsis=true;
        var drawing=new Surface{BackColor=Color.FromArgb(248,250,253),TabStop=true};
        var metrics=Caption("",420,68);metrics.Font=Ui(14,true);metrics.ForeColor=navy;
        var densityCaption=Caption("Плътност (кг/м³)",150);
        double rho=0;
        double initial=doc.metal.Density??StockDensity(job.Stock);
        var density=new TextBox{Text=initial>0?PressNumber(initial):"",PlaceholderText="кг/м³"};
        var field=new InputFrame(density,"Плътност (кг/м³)",114);
        var mass=Caption("",160,34);mass.Font=Ui(15,true);mass.ForeColor=blue;
        var count=Caption($"Сгъвки   ·   {job.Bends.Count}",210);
        var grid=new DataGridView{ReadOnly=true,RowHeadersVisible=false,AllowUserToResizeRows=false,AllowUserToAddRows=false,
            AllowUserToDeleteRows=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
            BorderStyle=BorderStyle.None,BackgroundColor=Color.White,GridColor=divider,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,EnableHeadersVisualStyles=false,ColumnHeadersHeight=34,
            ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing};
        grid.RowTemplate.Height=34;
        grid.DefaultCellStyle.SelectionBackColor=pale;grid.DefaultCellStyle.SelectionForeColor=navy;
        grid.ColumnHeadersDefaultCellStyle.BackColor=secondary;grid.ColumnHeadersDefaultCellStyle.ForeColor=navy;
        foreach(var (caption,width) in new[]{("№",40),("Посока",86),("Ъгъл",64),("R (мм)",67),("Дълж. (мм)",107)}){
            grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=caption,FillWeight=width,SortMode=DataGridViewColumnSortMode.NotSortable});
        }
        foreach(var b in job.Bends){
            int index=grid.Rows.Add(b.Number,b.Direction,Num(b.Angle)+"°",Num(b.Radius),Num(b.Length));
            grid.Rows[index].Cells[1].Style.ForeColor=b.Up?blue:Color.FromArgb(183,64,5);
            grid.Rows[index].Cells[0].ToolTipText="Елемент "+b.Element+" в скицата";
        }
        var legend=Caption("Синьо · нагоре      Оранжево · надолу      Зелено · маркиране",540);
        legend.AutoEllipsis=true;
        var note=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,
            ScrollBars=ScrollBars.Vertical,ForeColor=job.Warnings.Count>0?warning:muted,Font=Ui(13)};
        note.Lines=[..job.Warnings,"Номерата не определят реда на огъване. Дължината изключва изрезите. Проверете плътността за конкретната сплав."];
        double zoom=1,dx=0,dy=0;
        Point? drag=null;
        void Reset(){
            zoom=1;dx=dy=0;grid.ClearSelection();drawing.Invalidate();
        }
        int SelectedNumber()=>grid.SelectedRows.Count==0?0:grid.SelectedRows[0].Index+1;
        drawing.Paint+=(_,e)=>{
            if(drawing.Width<130||drawing.Height<130)return;
            double unit=1/1.35;
            var size=new XSize(drawing.Width*unit,drawing.Height*unit);
            // PDFsharp owns its GDI target. Keep the WinForms paint surface alive.
            using var buffer=new Bitmap(drawing.Width,drawing.Height);
            buffer.SetResolution(e.Graphics.DpiX,e.Graphics.DpiY);
            using(var target=Graphics.FromImage(buffer))
            using(var g=XGraphics.FromGraphics(target,size,XGraphicsUnit.Point)){
                target.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.ScaleTransform(1/unit);
                FlatDiagram(g,job,new XRect(0,0,size.Width,size.Height),SelectedNumber(),zoom:zoom,dx:dx*unit,dy:dy*unit);
            }
            e.Graphics.DrawImageUnscaled(buffer,0,0);
        };
        grid.SelectionChanged+=(_,_)=>drawing.Invalidate();
        drawing.MouseDown+=(_,e)=>{drawing.Focus();drag=e.Location;drawing.Capture=true;};
        drawing.MouseMove+=(_,e)=>{
            if(drag is not Point p)return;
            dx+=e.X-p.X;dy+=e.Y-p.Y;drag=e.Location;drawing.Invalidate();
        };
        drawing.MouseCaptureChanged+=(_,_)=>drag=null;
        drawing.MouseUp+=(_,_)=>{drag=null;drawing.Capture=false;};
        drawing.MouseWheel+=(_,e)=>{
            double next=Math.Clamp(zoom*Math.Pow(1.18,e.Delta/120d),.3,40);
            dx+=(e.X-drawing.Width/2-dx)*(1-next/zoom);
            dy+=(e.Y-drawing.Height/2-dy)*(1-next/zoom);
            zoom=next;drawing.Invalidate();
        };
        var fit=Btn("Цял лист",Reset,110);
        var close=Btn("Затвори",dlg.Close,110);dlg.CancelButton=close;
        var pdf=ActionButton("PDF за оператора","",200,()=>ExportFile("pdf",s=>s.Write(OperatorPdf(job,rho)),dlg," - оператор"),true);
        var dxf=ActionButton("DXF  1:1","\uE74E",165,()=>ExportFile("dxf",s=>WriteDxf(s,true,job),dlg," - разгъвка"),false,false);
        SoftButton saveDensity=null;
        saveDensity=Btn("Запомни за този лист",()=>{Push();doc.metal.Density=rho;Density();RefreshHeader();},205);
        void Density(){
            bool ok=Parse(density.Text,out rho)&&rho>0;
            field.ShowError(!ok&&density.Text.Length>0);pdf.Enabled=ok;
            mass.Text=ok?"≈ "+MassLabel(job,rho):"Задайте плътност";
            saveDensity.Enabled=ok&&!doc.locked&&doc.metal.Density!=rho;
        }
        density.TextChanged+=(_,_)=>Density();
        metrics.Text=$"{job.Stock}   ·   {job.Size}\nНетна площ   {Num(job.Area)} мм²";
        metrics.AutoEllipsis=true;
        dlg.Controls.AddRange([title,name,drawing,metrics,densityCaption,field,mass,grid,count,legend,note,fit,close,pdf,dxf,saveDensity]);
        void Layout(){
            int w=dlg.ClientSize.Width,h=dlg.ClientSize.Height,x=w-438;
            title.Location=new(21,9);name.SetBounds(x,17,410,28);
            drawing.SetBounds(21,67,x-42,h-177);
            legend.SetBounds(23,h-103,x-161,36);fit.Location=new(x-132,h-105);
            metrics.Location=new(x,56);densityCaption.Location=new(x,125);field.Location=new(x+145,122);mass.Location=new(x+272,122);
            count.Location=new(x,167);saveDensity.Location=new(w-228,161);
            grid.SetBounds(x,210,415,h-368);note.SetBounds(x,h-150,415,80);
            close.Location=new(21,h-56);dxf.Location=new(w-400,h-56);pdf.Location=new(w-222,h-56);
            drawing.Invalidate();
        }
        dlg.Resize+=(_,_)=>Layout();Layout();Density();
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{Reset();if(check!=null){try{check(dlg);}finally{dlg.Close();}}};
        dlg.ShowDialog(this);
    }
}
