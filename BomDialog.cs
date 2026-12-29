using System.Globalization;

partial class Contour {
    void BomDialog(Action<Form> check=null){
        if(Parts is not {Count:>0}||jointMode!=null)return;
        view.Focus();
        var bill=MakeBill();
        using var dlg=new Form{Text="Contour · Спецификация",ClientSize=new(1130,635),MinimumSize=new(920,568),
            StartPosition=FormStartPosition.CenterParent,BackColor=Color.White,Font=Ui(14),ForeColor=navy,ShowInTaskbar=false};
        var title=Title("Спецификация   /   "+bill.Title,750,18);title.AutoEllipsis=true;
        var total=Caption("",1050,35);total.Font=Ui(15,true);total.ForeColor=navy;
        var note=Caption("",1050,36);
        var currency= new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=85,AccessibleName="Валута"};
        currency.Items.AddRange(["EUR","BGN","USD","GBP"]);currency.SelectedItem=bill.Currency;
        var caption=Caption("Валута",68);
        var grid=new DataGridView{ReadOnly=true,MultiSelect=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            AllowUserToResizeRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeight=42,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            SelectionMode=DataGridViewSelectionMode.FullRowSelect,BorderStyle=BorderStyle.None,BackgroundColor=Color.White,
            EnableHeadersVisualStyles=false,GridColor=divider,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal};
        grid.RowTemplate.Height=36;grid.ColumnHeadersDefaultCellStyle.BackColor=secondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=secondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=navy;
        grid.ColumnHeadersDefaultCellStyle.ForeColor=navy;grid.DefaultCellStyle.ForeColor=navy;
        grid.DefaultCellStyle.SelectionBackColor=pale;grid.DefaultCellStyle.SelectionForeColor=blue;
        foreach(var (text,w) in new[]{("№",40),("Детайл",238),("Материал",174),("Брой",60),("кг / бр.",110),("Общо кг",110),("Цена / бр.",109),("Стойност",120)}){
            int id=grid.Columns.Add("col"+grid.Columns.Count,text);
            var col=grid.Columns[id];col.FillWeight=w;col.SortMode=DataGridViewColumnSortMode.NotSortable;
            if(id>=3)col.HeaderCell.Style.Alignment=col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
        }
        foreach(var row in bill.Rows)grid.Rows.Add(grid.Rows.Count+1,row.Name);
        var pickedRow=Caption("",890,30);pickedRow.ForeColor=blue;pickedRow.AutoEllipsis=true;
        var material=new ComboBox{Name="material",MaxLength=60,DropDownStyle=ComboBoxStyle.DropDown};
        material.Items.AddRange(["Стомана","Неръждаема стомана","Алуминий","Мед","Месинг"]);
        var density=new TextBox{Name="density",PlaceholderText="кг/м³"};
        var weight=new TextBox{Name="mass",PlaceholderText="По обем"};
        var price=new TextBox{Name="price",PlaceholderText="Без цена"};
        Control[] inputs=[material,density,weight,price];
        string[] labels=["Материал","Плътност (кг/м³)","Ръчно тегло (кг/бр.)","Ед. себестойност"];
        var caps=labels.Select(t=>Caption(t,190)).ToArray();
        for(int i=0;i<4;i++){inputs[i].AccessibleName=labels[i];dlg.Controls.AddRange([caps[i],inputs[i]]);}
        int current=-1;bool loading=false;
        var cancel=Btn("Отказ",dlg.Close,105);dlg.CancelButton=cancel;
        var apply=ActionButton("Приложи","",122,()=>{StoreBill(bill);dlg.DialogResult=DialogResult.OK;},true);
        dlg.AcceptButton=apply;
        var pdf=Btn("PDF",()=>ExportFile("pdf",s=>s.Write(BomPdf(bill)),dlg," - спецификация"),95);
        var excel=Btn("Excel (.xlsx)",()=>ExportFile("xlsx",s=>BomExcel(bill,s),dlg," - спецификация"),135);
        var hint=Caption("Включени са и скритите детайли.",380);
        dlg.Controls.AddRange([title,total,caption,currency,grid,note,pickedRow,cancel,apply,pdf,excel,hint]);
        void UpdateTotals(){
            for(int i=0;i<bill.Rows.Count;i++){
                var r=bill.Rows[i];
                grid.Rows[i].SetValues(i+1,r.Name,r.Data.Material,r.Count,Kg(r.Unit),Kg(r.Weight),Money(r.Data.Price),Money(r.Cost));
            }
            total.Text=$"{bill.Rows.Count} позиции      {bill.Count} бр.      Общо тегло   {Kg(bill.Weight)} кг      Себестойност   {Money(bill.Cost)} {bill.Currency}";
            int mass=bill.Rows.Count(r=>r.Unit==null),cost=bill.Rows.Count(r=>r.Cost==null);
            note.ForeColor=mass+cost>0?warning:muted;
            note.Text=mass+cost>0?$"Позиции без тегло — {mass}. Без цена — {cost}. Общите стойности се показват при пълни данни.":
                "Ръчното тегло има предимство пред изчисленото. Промените важат за всички бройки от позицията.";
        }
        void SelectRow(){
            if(grid.CurrentRow==null||loading)return;
            loading=true;current=grid.CurrentRow.Index;
            var r=bill.Rows[current];var d=r.Data;
            material.Text=d.Material;density.Text=d.Density?.ToString(CultureInfo.InvariantCulture).Replace('.',',')??"";
            weight.Text=d.Weight?.ToString(CultureInfo.InvariantCulture).Replace('.',',')??"";
            price.Text=d.Price.HasValue?Money(d.Price):"";
            density.Enabled=r.Volume.HasValue;weight.PlaceholderText=r.Volume!=null?"По обем":"Въведете тегло";
            pickedRow.Text=$"№ {current+1}     {r.Name}     /     {r.Count} бр.     /     "+
                (r.Volume is double v?"Обем на брой "+Num(v/1000)+" см³":"Липсва точен обем");
            loading=false;
        }
        void Edit(bool changeMaterial=false){
            if(loading||current<0)return;
            if(changeMaterial){
                loading=true;double rho=StockDensity(material.Text.Trim());
                density.Text=rho>0?Num(rho):"";loading=false;
            }
            bool Positive(string text,out double v){
                v=0;return string.IsNullOrWhiteSpace(text)||Parse(text,out v)&&v>0;
            }
            bool ok=Positive(density.Text,out var rhoValue);
            ok&=Positive(weight.Text,out var massValue);
            bool blank=string.IsNullOrWhiteSpace(price.Text);
            decimal rate=0;
            ok&=blank||decimal.TryParse(price.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out rate)
                &&rate<=1e12m&&rate==decimal.Round(rate,4);
            apply.Enabled=pdf.Enabled=excel.Enabled=grid.Enabled=currency.Enabled=ok;
            if(!ok){note.ForeColor=warning;note.Text="Въведете положителна плътност и тегло, цена от 0 с до 4 десетични знака или оставете празно.";return;}
            bill.Rows[current].Data=new(material.Text.Trim(),rhoValue>0?rhoValue:null,massValue>0?massValue:null,blank?null:rate);
            UpdateTotals();
        }
        grid.CurrentCellChanged+=(_,_)=>SelectRow();
        material.TextChanged+=(_,_)=>Edit(true);
        foreach(var input in inputs.Skip(1))input.TextChanged+=(_,_)=>Edit();
        currency.SelectedIndexChanged+=(_,_)=>{bill=bill with{Currency=currency.Text};UpdateTotals();};
        void Arrange(){
            int w=dlg.ClientSize.Width,h=dlg.ClientSize.Height;
            title.SetBounds(22,10,w-230,36);caption.Location=new(w-177,17);currency.Location=new(w-109,19);
            total.SetBounds(22,50,w-44,34);grid.SetBounds(22,94,w-44,h-305);
            pickedRow.SetBounds(22,h-205,w-44,30);
            int col=(w-32)/5;
            for(int i=0;i<4;i++){
                int x=22+(i==0?0:i+1)*col;
                caps[i].Location=new(x,h-173);inputs[i].SetBounds(x,h-143,(i==0?2:1)*col-14,28);
            }
            note.SetBounds(22,h-110,w-44,38);hint.Location=new(22,h-54);
            excel.Location=new(w-504,h-59);pdf.Location=new(w-363,h-59);
            cancel.Location=new(w-258,h-59);apply.Location=new(w-144,h-59);
        }
        dlg.Resize+=(_,_)=>Arrange();Arrange();UpdateTotals();
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{SelectRow();if(check!=null){try{check(dlg);}finally{dlg.Close();}}};
        if(dlg.ShowDialog(this)==DialogResult.OK)PanelFields();
    }
}
