using System.Text.Json;
using System.IO.Compression;
using System.Drawing.Drawing2D;
using Clipper2Lib;

partial class Contour {
    void NestDialog(Action<Form> check=null){
        if(extension!=null||jointMode!=null)return;
        view.Focus();
        List<Blank> items;
        try{items=NestInputs();}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Разкрой");return;}
        using var dlg=new Form{Text="Contour · Разкрой на листове",BackColor=Color.White,Font=Ui(14),ForeColor=navy,
            ClientSize=new(1230,710),MinimumSize=new(974,638),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var canvas=new Surface{BackColor=secondary};
        var heading=Title("Разкрой на листове",340,18);
        var summary=Title("",700,15);summary.AutoEllipsis=true;
        var caption=Caption("",700,35);caption.AutoEllipsis=true;
        var note=Caption("",700,53);
        var pages=new ComboBox{Width=142,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Лист"};
        var grain=new ComboBox{Width=213,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Посока на листа"};
        grain.Items.AddRange(["Без посока","По ширина (X)","По височина (Y)"]);grain.SelectedIndex=0;
        var turn=new CheckBox{Text="Завъртане 90°",Width=162,Checked=true};
        var grid=new DataGridView{AllowUserToAddRows=false,AllowUserToDeleteRows=false,MultiSelect=false,RowHeadersVisible=false,
            AllowUserToResizeRows=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BorderStyle=BorderStyle.None,
            BackgroundColor=secondary,GridColor=divider,ColumnHeadersHeight=34,EnableHeadersVisualStyles=false,
            EditMode=DataGridViewEditMode.EditOnEnter,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal};
        grid.RowTemplate.Height=34;grid.ColumnHeadersDefaultCellStyle.BackColor=secondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=secondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=navy;
        grid.DefaultCellStyle.SelectionBackColor=pale;grid.DefaultCellStyle.SelectionForeColor=navy;
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Детайл",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill});
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Брой",Width=55});
        var axis=new DataGridViewComboBoxColumn{HeaderText="Посока",Width=115};
        axis.Items.AddRange(["Свободна","X","Y"]);grid.Columns.Add(axis);
        foreach(DataGridViewColumn col in grid.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
        void Place(Control c,int x,int y){c.Location=new(x,y);dlg.Controls.Add(c);}
        Place(heading,21,10);
        TextBox Input(string title,string text,int x,int y){
            Place(Caption(title,180),x,y);
            var f=new TextBox{Text=text};Place(new InputFrame(f,title,171),x,y+29);return f;
        }
        var width=Input("Ширина (мм)","2500",22,59);
        var height=Input("Височина (мм)","1250",214,59);
        var margin=Input("От края (мм)","10",22,133);
        var gap=Input("Между детайли (мм)","3",214,133);
        Place(Caption("Посока на листа",215),22,205);Place(grain,22,234);Place(turn,249,234);
        Place(Title("Детайли от ламарина",340,15),20,274);
        var partNote=Caption("",365,43);
        SoftButton compute;
        var close=Btn("Затвори",dlg.Close,110);dlg.CancelButton=close;
        List<CutSheet> plan=[];
        var dxf=Btn("DXF  1:1",()=>{
            int index=pages.SelectedIndex;
            if(index>=0)ExportFile("dxf",s=>WriteDxf(s,true,layout:plan[index]),dlg," - лист "+(index+1));
        },112);
        var zip=Btn("Всички DXF (.zip)",()=>ExportFile("zip",s=>{
            using var archive=new ZipArchive(s,ZipArchiveMode.Create,true);
            for(int i=0;i<plan.Count;i++){
                using var file=archive.CreateEntry($"Contour-{i+1:D3}.dxf").Open();
                WriteDxf(file,true,layout:plan[i]);
            }
        },dlg," - разкрой"),171);
        void ClearPlan(){
            plan=[];pages.Items.Clear();pages.Enabled=dxf.Enabled=zip.Enabled=false;
            caption.Text="";summary.Text="Преглед на листа";note.ForeColor=muted;
            note.Text="Задайте броя и посоката за всеки детайл и натиснете „Изчисли разкроя“.";
            canvas.Invalidate();
        }
        void Error(string text){ClearPlan();note.Text=text;note.ForeColor=warning;}
        void Calculate(){
            try{
                grid.EndEdit();ClearPlan();
                if(!Parse(width.Text,out var w)||!Parse(height.Text,out var h)||!Parse(margin.Text,out var m)||!Parse(gap.Text,out var g))
                    throw new InvalidOperationException("Въведете размерите и отстоянията в мм.");
                for(int i=0;i<items.Count;i++){
                    var row=grid.Rows[i];
                    if(!int.TryParse(row.Cells[1].Value?.ToString(),out int count)||count<1)
                        throw new InvalidOperationException($"Проверете броя на ред {i+1}.");
                    items[i]=items[i] with{Count=count,Grain=axis.Items.IndexOf(row.Cells[2].Value)};
                }
                dlg.UseWaitCursor=true;
                plan=Nest(items,new(w,h,g,m,turn.Checked,grain.SelectedIndex));
                double waste=100*(1-plan.Sum(s=>s.Area)/(plan.Count*w*h));
                summary.Text=$"{plan.Count} листа     /     {items.Sum(b=>b.Count)} бр.     /     Отпадък {Num(waste)} %";
                for(int i=0;i<plan.Count;i++)pages.Items.Add($"Лист {i+1} / {plan.Count}");
                pages.Enabled=dxf.Enabled=zip.Enabled=true;pages.SelectedIndex=0;
            }catch(Exception e){Error(e.Message);}finally{dlg.UseWaitCursor=false;}
        }
        compute=ActionButton("Изчисли разкроя","",207,Calculate,true);
        void Add(Blank item){
            int i=grid.Rows.Add(item.Job.Title,item.Count,"Свободна");
            grid.Rows[i].Cells[0].ToolTipText=item.Job.Size+"   "+item.Job.Stock;
        }
        var add=Btn("+ От файл…",()=>{
            using var file=new OpenFileDialog{Filter="Ламарина|*.cntr1;*.json",Multiselect=true};
            if(file.ShowDialog(dlg)!=DialogResult.OK)return;
            try{
                var extra=file.FileNames.Select(p=>PrepareBlank(JsonSerializer.Deserialize<Sheet>(File.ReadAllBytes(p)),Path.GetFileNameWithoutExtension(p),1)).ToList();
                foreach(var b in extra){items.Add(b);Add(b);}ClearPlan();
            }catch(Exception e){Error(e.Message);}
        },144);
        var remove=Btn("Махни",()=>{
            if(grid.CurrentRow is not {} row)return;
            int i=row.Index;items.RemoveAt(i);grid.Rows.RemoveAt(i);ClearPlan();
        },100);
        dlg.Controls.AddRange([summary,caption,canvas,grid,partNote,compute,close,dxf,zip,pages,note,add,remove]);
        foreach(var b in items)Add(b);
        void Detail(){
            int i=grid.CurrentCell?.RowIndex??-1;
            partNote.Text=i>=0&&i<items.Count?items[i].Job.Size+"   /   "+items[i].Job.Stock:"Добавете файл с ламарина.";
            canvas.Invalidate();
        }
        grid.CurrentCellChanged+=(_,_)=>Detail();
        grid.CellValueChanged+=(_,_)=>ClearPlan();
        grid.CurrentCellDirtyStateChanged+=(_,_)=>{
            if(!grid.IsCurrentCellDirty)return;
            ClearPlan();
            if(grid.CurrentCell is DataGridViewComboBoxCell)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        foreach(var input in new[]{width,height,gap,margin})input.TextChanged+=(_,_)=>ClearPlan();
        grain.SelectedIndexChanged+=(_,_)=>ClearPlan();turn.CheckedChanged+=(_,_)=>ClearPlan();
        pages.SelectedIndexChanged+=(_,_)=>{
            if(pages.SelectedIndex<0)return;
            var sheet=plan[pages.SelectedIndex];var first=sheet.Items[0].Item.Job;
            caption.Text=$"{first.Stock}   /   {Num(first.Thickness)} мм   /   {sheet.Items.Count} бр.   /   Отпадък {Num(sheet.Waste)} %";
            note.Text=string.Join("   ",sheet.Items.GroupBy(i=>i.Item.Job.Title).Select(g=>g.Key+" × "+g.Count()));
            canvas.Invalidate();
        };
        canvas.Paint+=(_,e)=>{
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            if(pages.SelectedIndex<0){
                TextRenderer.DrawText(g,"Няма изчислен разкрой",dlg.Font,canvas.ClientRectangle,muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
            }
            var page=plan[pages.SelectedIndex];var s=page.Size;
            float k=(float)Math.Min((canvas.Width-45)/s.W,(canvas.Height-45)/s.H);
            if(k<=0)return;
            float x=(canvas.Width-k*(float)s.W)/2,y=(canvas.Height-k*(float)s.H)/2;
            g.FillRectangle(Brushes.White,x,y,(float)s.W*k,(float)s.H*k);
            using var border=new Pen(navy);using var dash=new Pen(muted){DashStyle=DashStyle.Dash};
            g.DrawRectangle(border,x,y,(float)s.W*k,(float)s.H*k);
            g.DrawRectangle(dash,x+(float)s.Margin*k,y+(float)s.Margin*k,(float)(s.W-2*s.Margin)*k,(float)(s.H-2*s.Margin)*k);
            using var up=new Pen(blue){DashStyle=DashStyle.Dash};using var down=new Pen(Color.OrangeRed){DashStyle=DashStyle.Dash};
            using var fill=new SolidBrush(Color.FromArgb(208,227,245));using var hot=new SolidBrush(Color.FromArgb(146,198,255));
            foreach(var p in page.Items){
                PointF Map(PointD pt){var q=p.Map(pt);return new(x+k*(float)q.x,y+k*(float)q.y);}
                using var path=new GraphicsPath(FillMode.Alternate);
                foreach(var loop in p.Item.Job.Material)path.AddPolygon(loop.Select(Map).ToArray());
                int i=grid.CurrentCell?.RowIndex??-1;
                g.FillPath(i>=0&&i<items.Count&&ReferenceEquals(items[i],p.Item)?hot:fill,path);g.DrawPath(border,path);
                foreach(var b in p.Item.Job.Bends)foreach(var line in b.Lines)g.DrawLines(b.Up?up:down,line.Select(Map).ToArray());
                foreach(var line in p.Item.Job.Marks)g.DrawLines(Pens.Teal,line.Select(Map).ToArray());
            }
        };
        void Arrange(){
            int w=dlg.ClientSize.Width,h=dlg.ClientSize.Height;
            grid.SetBounds(22,318,364,h-478);partNote.Location=new(22,h-159);add.Location=new(21,h-115);remove.Location=new(171,h-115);
            compute.Location=new(21,h-58);summary.SetBounds(414,11,w-600,38);pages.Location=new(w-165,18);
            caption.SetBounds(415,51,w-440,32);canvas.SetBounds(415,90,w-438,h-215);
            note.SetBounds(415,h-121,w-438,56);close.Location=new(w-133,h-58);zip.Location=new(w-319,h-58);dxf.Location=new(w-443,h-58);
            canvas.Invalidate();
        }
        dlg.Resize+=(_,_)=>Arrange();Arrange();
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{Detail();Calculate();if(check!=null){try{check(dlg);}finally{dlg.Close();}}};
        dlg.ShowDialog(this);
    }
}
