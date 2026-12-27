using System.Globalization;
using System.Text;
using System.Text.Json;

partial class Contour {
    static string PressNumber(double x)=>x.ToString("G15",CultureInfo.InvariantCulture).Replace('.',',');
    static PressRow ReadPressRow(string[] fields,int line){
        if(fields.Length!=5||!Parse(fields[0],out var t)||!Parse(fields[1],out var a)||
            !Parse(fields[2],out var r)||!Parse(fields[4],out var value))
            throw new InvalidOperationException($"Проверете петте колони на ред {line}.");
        return new(t,a,r,fields[3].Trim().ToUpperInvariant(),value);
    }
    static PressRow[] ParseTable(IEnumerable<string> lines){
        List<PressRow> rows=[];
        int line=0;
        foreach(var text in lines){
            if(string.IsNullOrWhiteSpace(text))continue;
            line++;
            var fields=text.Split(text.Contains(';')?';':text.Contains('\t')?'\t':',');
            if(line==1&&fields.Length==5&&fields[0].Trim().ToLowerInvariant() is "thickness" or "дебелина")continue;
            rows.Add(ReadPressRow(fields,line));
        }
        if(rows.Count==0)throw new InvalidOperationException("Таблицата е празна.");
        new PressRule("CSV","CSV",.4,0,0,0,rows.ToArray()).Validate();
        return rows.ToArray();
    }
    static string[] PressCells(PressRow row)=>[PressNumber(row.Thickness),PressNumber(row.Angle),
        PressNumber(row.InnerRadius),row.Method,PressNumber(row.Value)];
    static string[] PressCsv(PressRow[] rows)=>["Thickness;Angle;Radius;Method;Value",..rows.Select(r=>string.Join(";",PressCells(r)))];

    void ApplyPressRule(PressRule rule){
        if(doc.locked)return;
        rule?.Validate();
        Push();
        if(doc.metal.Rule?.Material!=rule?.Material)doc.metal.Density=null;
        doc.metal.Rule=rule;
        if(rule!=null)doc.metal.K=rule.Factor;
        Choose(0,sel);
    }
    void PressDialog()=>PressDialog(null);
    void PressDialog(Action<Form> check){
        var m=doc.metal;
        using var dlg=new Form{Text="Contour · Ламарина",ClientSize=new(818,594),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,
            MinimizeBox=false,ShowInTaskbar=false,Font=Ui(14),ForeColor=navy,AutoScroll=true};
        void Place(Control c,int x,int y){c.Location=new(x,y);dlg.Controls.Add(c);}
        void Hint(string title,int x,int y,int w)=>Place(Caption(title,w),x,y);
        void Run(Action action){
            try{action();}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException){
                MessageBox.Show(dlg,ex.Message,"Правила за ламарина",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        SoftButton Button(string title,int x,int y,int width,Action run,bool primary=false){
            var b=ActionButton(title,"",width,()=>Run(run),primary,false);
            Place(b,x,y);return b;
        }
        TextBox Entry(string title,int x,int y,int w){
            Hint(title,x,y,w);var field=new TextBox{MaxLength=60};
            Place(new InputFrame(field,title,w),x,y+28);return field;
        }
        Place(Title("Производствени правила",440,17),20,6);
        Hint($"Лист   {Num(m.Thickness)} мм    ·    Всички размери са в мм",479,13,320);
        var library=new ComboBox{Width=421,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Библиотека"};
        Place(library,20,60);
        var material=new ComboBox{Width=248,AccessibleName="Материал"};
        material.Items.AddRange(["Стомана","Неръждаема стомана","Алуминий","Мед","Месинг"]);
        Hint("Материал",20,101,248);Place(material,20,131);
        var machine=Entry("Абкант и инструмент",20,163,248);machine.TextAlign=HorizontalAlignment.Left;
        var k=Entry("Резервен K",20,233,115);
        var rad=Entry("Мин. радиус",147,233,121);
        var straight=Entry("Мин. права част на борда",20,304,248);
        var clearance=Entry("Мин. разстояние изрез – зона",20,375,248);
        Place(Caption("0 изключва съответния минимум. Въведете данни за вашия материал и инструмент.",248,72),20,444);
        var tabs=new TabControl{Width=505,Height=411};
        var table=new TabPage("Таблица на абканта"){BackColor=Color.White};
        var report=new TabPage("Проверки на листа"){BackColor=Color.White};
        tabs.TabPages.AddRange([table,report]);Place(tabs,292,106);
        var results=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,
            BackColor=Color.White,BorderStyle=BorderStyle.None,ForeColor=navy,Font=Ui(14)};
        report.Padding=new Padding(12);report.Controls.Add(results);
        var help=Caption("BA е добавка, BD е приспадане по външни размери. При липса на точен ред се ползва K-факторът.",474,48);
        help.Location=new(9,2);table.Controls.Add(help);
        var grid=new DataGridView{Location=new(9,55),Size=new(474,266),BackgroundColor=Color.White,
            RowHeadersWidth=42,AllowUserToResizeRows=false,AllowUserToOrderColumns=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
            BorderStyle=BorderStyle.FixedSingle,GridColor=Color.FromArgb(224,229,236),AccessibleName="Измервания от абканта"};
        foreach(string title in new[]{"Дебелина","Ъгъл °","Радиус","BA / BD","Стойност"}){
            DataGridViewColumn col=title=="BA / BD"?new DataGridViewComboBoxColumn{DataSource=new[]{"BA","BD"}}:new DataGridViewTextBoxColumn();
            col.HeaderText=title;col.SortMode=DataGridViewColumnSortMode.NotSortable;
            grid.Columns.Add(col);
        }
        grid.DefaultValuesNeeded+=(_,e)=>{e.Row.Cells[0].Value=PressNumber(m.Thickness);e.Row.Cells[1].Value="90";e.Row.Cells[3].Value="BA";};
        table.Controls.Add(grid);
        void LoadRows(PressRow[] rows){
            grid.Rows.Clear();
            foreach(var row in rows)grid.Rows.Add(PressCells(row).Cast<object>().ToArray());
        }
        PressRule Current(){
            grid.EndEdit();
            double Read(TextBox field){
                if(!Parse(field.Text,out double v)){field.Focus();throw new InvalidOperationException("Въведете число за „"+field.AccessibleName+"“.");}
                return v;
            }
            var rows=grid.Rows.Cast<DataGridViewRow>().Where(row=>!row.IsNewRow)
                .Select(row=>ReadPressRow(row.Cells.Cast<DataGridViewCell>().Select(c=>c.Value?.ToString()??"").ToArray(),row.Index+1)).ToArray();
            var rule=new PressRule(material.Text.Trim(),machine.Text.Trim(),Read(k),Read(rad),Read(straight),Read(clearance),rows);
            rule.Validate();return rule;
        }
        void LoadRule(PressRule rule){
            material.Text=rule.Material;machine.Text=rule.Machine;k.Text=PressNumber(rule.Factor);
            rad.Text=PressNumber(rule.MinRadius);straight.Text=PressNumber(rule.MinStraight);clearance.Text=PressNumber(rule.Clearance);
            LoadRows(rule.Rows);tabs.SelectedIndex=0;
        }
        void RefreshRules(){
            var options=new List<PressRule>{m.Rule??new("Без материал","Моята машина",m.K,0,0,0,[])};
            foreach(string name in material.Items)options.Add(new(name,"Без калибриране",m.K,0,0,0,[]));
            if(check==null)Run(()=>options.AddRange(ReadRules(PressLibrary).OrderBy(r=>r.Name)));
            library.Items.Clear();library.Items.Add(m.Rule==null?"Нов профил · без измервания":"От файла · "+m.Rule.Name);
            foreach(var r in options.Skip(1))library.Items.Add(r.Name);
            library.Tag=options;library.SelectedIndex=0;
        }
        library.SelectedIndexChanged+=(_,_)=>{
            if(library.SelectedIndex>=0)LoadRule(((List<PressRule>)library.Tag)[library.SelectedIndex]);
        };
        RefreshRules();
        Button("Нов профил",453,51,136,()=>{library.SelectedIndex=-1;LoadRule(new(material.Text,"Моята машина",m.K,0,0,0,[]));});
        Button("Запази в библиотека",597,51,200,()=>{
            var rule=Current();
            if(ReadRules(PressLibrary).Any(r=>string.Equals(r.Name,rule.Name,StringComparison.OrdinalIgnoreCase))&&
               MessageBox.Show(dlg,"Да се замени ли профилът „"+rule.Name+"“?","Библиотека",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            WriteRule(PressLibrary,rule);RefreshRules();
            library.SelectedIndex=((List<PressRule>)library.Tag).FindLastIndex(r=>r.Name==rule.Name);
        });
        void TableButton(string name,int x,Action action){
            var b=ActionButton(name,"",148,()=>Run(action),false,false);b.Location=new(x,331);table.Controls.Add(b);
        }
        TableButton("Внеси CSV",9,()=>{
            using var file=new OpenFileDialog{Filter="Таблица|*.csv;*.tsv;*.txt"};
            if(file.ShowDialog(dlg)!=DialogResult.OK)return;
            var rows=ParseTable(File.ReadLines(file.FileName));
            if(grid.Rows.Count>1&&MessageBox.Show(dlg,"Да се заменят ли редовете в редактора?","Внос",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            LoadRows(rows);
        });
        TableButton("Запиши CSV",169,()=>{
            var rule=Current();
            using var file=new SaveFileDialog{Filter="Таблица|*.csv",FileName="Contour-bends.csv"};
            if(file.ShowDialog(dlg)==DialogResult.OK)File.WriteAllLines(file.FileName,PressCsv(rule.Rows),new UTF8Encoding(true));
        });
        TableButton("Изтрий ред",329,()=>{if(grid.CurrentRow is {IsNewRow:false} row)grid.Rows.Remove(row);});
        void Preview(){
            var rule=Current();
            var old=m.Rule;double oldK=m.K;
            try{
                m.Rule=rule;m.K=rule.Factor;
                var issues=PressWarnings(doc);
                var lines=new List<string>();
                if(rule.MinRadius+rule.MinStraight+rule.Clearance==0)lines.Add("Няма зададени производствени минимуми.");
                lines.Add(issues.Count==0?"Няма отклонения по активните проверки.":$"Предупреждения · {issues.Count}");
                lines.AddRange(issues);lines.Add("");
                for(int i=0;i<doc.list.Count;i++){
                    var o=doc.list[i];if(!FullFold(o)||o["a"]==0)continue;
                    var data=BendData.For(m,o["a"]*Math.PI/180,o["bendRadius"]);
                    lines.Add($"Сгъвка {i+1}    BA {Num(data.BA)} мм    BD {data.Deduction}    ·    {data.Method}");
                }
                results.Lines=lines.ToArray();
            }finally{m.Rule=old;m.K=oldK;}
        }
        tabs.Selecting+=(_,e)=>{
            if(e.TabPage!=report)return;
            bool valid=false;Run(()=>{Preview();valid=true;});e.Cancel=!valid;
        };
        foreach(var field in new Control[]{material,machine,k,rad,straight,clearance})
            field.TextChanged+=(_,_)=>{if(tabs.SelectedIndex==1)results.Text="Има промени. Натиснете „Провери“ за нов отчет.";};
        Button("Само K-фактор",20,535,166,()=>{ApplyPressRule(null);dlg.Close();}).Enabled=!doc.locked;
        Button("Провери",298,535,138,()=>{if(tabs.SelectedIndex==1)Preview();else tabs.SelectedIndex=1;});
        Button("Отказ",477,535,135,dlg.Close);
        Button("Приложи",625,535,172,()=>{ApplyPressRule(Current());dlg.Close();},true).Enabled=!doc.locked;
        dlg.CancelButton=dlg.Controls.OfType<SoftButton>().First(b=>b.Text=="Отказ");
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{
            if(m.Rule!=null)tabs.SelectedIndex=1;
            if(check!=null){try{check(dlg);}finally{dlg.Close();}}
        };
        dlg.ShowDialog(this);
    }
}
