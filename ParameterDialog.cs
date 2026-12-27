using Item=System.Collections.Generic.Dictionary<string,double>;
partial class Contour {
    void ParameterDialog(int index){
        bool global=index<0;
        var old=global?null:Part.Steps[index];
        using var dlg=new Form{Text="Contour",ClientSize=new Size(610,540),MaximizeBox=false,MinimizeBox=false,
            FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,
            BackColor=Color.White,Font=Ui(14),ForeColor=navy};
        var title=Title(global?"Параметри на детайла":$"Размери и формули   ·   D{old.Id}",560,17);
        title.Location=new(20,7);
        var hint=Caption(global?"Въведете име и стойност, например Ширина = 160. Ползвайте имената във формулите на операциите.":
            "W и H са размерите на рамката. D1, W1 и H1 сочат към операция D1. Пример за центриране на кръг е W / 2.",562,48);
        hint.Location=new(22,51);
        var grid=new DataGridView{Location=new(22,global?110:147),Size=new(566,global?310:273),
            BackgroundColor=secondary,BorderStyle=BorderStyle.None,GridColor=divider,RowHeadersVisible=global,
            RowHeadersWidth=30,AllowUserToResizeRows=false,AllowUserToAddRows=global,AllowUserToDeleteRows=global,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,EnableHeadersVisualStyles=false,
            EditMode=DataGridViewEditMode.EditOnEnter,ColumnHeadersHeight=34,MultiSelect=false};
        grid.RowTemplate.Height=32;
        grid.DefaultCellStyle.Padding=new Padding(5,0,2,0);
        grid.DefaultCellStyle.SelectionBackColor=pale;grid.DefaultCellStyle.SelectionForeColor=navy;
        grid.ColumnHeadersDefaultCellStyle.BackColor=secondary;grid.ColumnHeadersDefaultCellStyle.Font=Ui(14,true);
        grid.Columns.Add("key",global?"Име":"Размер");grid.Columns.Add("value","Стойност или формула");grid.Columns.Add("result","Резултат");
        grid.Columns[0].ReadOnly=!global;grid.Columns[2].ReadOnly=true;
        grid.Columns[0].FillWeight=117;grid.Columns[1].FillWeight=128;grid.Columns[2].FillWeight=65;
        grid.Columns[2].DefaultCellStyle.ForeColor=sideB;
        foreach(DataGridViewColumn col in grid.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
        var name=new TextBox{Text=global?"":OperationName(old),MaxLength=42};
        var inputs=new List<(string Key,Func<PartStep,double> Value)>();
        if(global){
            var current=DimensionValues(Part.Parameters);
            foreach(var (key,expr) in Part.Parameters)grid.Rows.Add(key,expr,Num(current[key]));
        }else{
            var label=Caption("Име",74);label.Location=new(23,105);
            var frame=new InputFrame(name,"Име",470){Left=117,Top=100};dlg.Controls.AddRange([label,frame]);
            void Add(string key,string label,Func<PartStep,double> fn){
                inputs.Add((key,fn));
                grid.Rows.Add(label,old.Expressions.GetValueOrDefault(key,ExactSize(fn(old))),Num(fn(old)));
            }
            Add("depth",old.Through?"Проходен изрез":"Дълбочина",s=>s.Inward?-s.Depth:s.Depth);
            if(old.SketchSource!=0){
                hint.Text=$"Контурите следват скица D{old.SketchSource}. Променете размерите им в изходната скица.";
            }else if(old.Plane.Link==null){
                Add("w","Ширина W",s=>s.Width);Add("h","Височина H",s=>s.Height);
            }else{
                Add("offset","Отместване на равнина",s=>s.Plane.Link.Offset);
                Add("angleX","Завъртане X (°)",s=>s.Plane.Link.AngleX);
                Add("angleY","Завъртане Y (°)",s=>s.Plane.Link.AngleY);
            }
            if(old.SketchSource==0)foreach(var key in old.Frame.Keys.Where(IsCornerKey))Add(key,FieldName(old.Frame,key),s=>s.Frame[key]);
            for(int j=0;old.SketchSource==0&&j<old.Items.Count;j++){
                int i=j;var item=old.Items[i];int t=TypeOf(item);
                foreach(var k in item.Keys.Where(k=>labels.ContainsKey(k)||IsCornerKey(k))){
                    string caption=$"{ShapeName(item)} {i+1} · {FieldName(item,k)}";
                    Add(ItemKey(item,k),caption,s=>s.Items[i][k]);
                }
            }
        }
        var error=new Label{Left=22,Top=427,Width=566,Height=47,ForeColor=warning,Font=Ui(14)};
        void Calculate(bool apply){
            try{
                grid.EndEdit();
                var parameters=new Dictionary<string,string>(Part.Parameters,StringComparer.OrdinalIgnoreCase);
                var steps=Part.Steps.ToList();
                string TextAt(int row,int column)=>grid.Rows[row].Cells[column].Value?.ToString()?.Trim()??"";
                if(global){
                    parameters.Clear();
                    foreach(DataGridViewRow row in grid.Rows){
                        if(row.IsNewRow)continue;
                        var key=TextAt(row.Index,0);var expr=TextAt(row.Index,1);
                        if(key==""&&expr=="")continue;
                        if(!parameters.TryAdd(key,expr))throw new InvalidOperationException($"Повторено име „{key}“.");
                    }
                }else{
                    var expressions=new Dictionary<string,string>(old.Expressions);
                    for(int i=0;i<inputs.Count;i++){
                        var (key,fn)=inputs[i];string text=TextAt(i,1);
                        if(text==ExactSize(fn(old)))expressions.Remove(key);
                        else expressions[key]=text;
                    }
                    steps[index]=old with{Name=name.Text.Trim(),Expressions=expressions,Through=old.Through&&!expressions.ContainsKey("depth")};
                }
                if(apply){
                    ApplyHistory(steps,parameters,index);
                    dlg.DialogResult=DialogResult.OK;return;
                }
                var candidate=BuildPart(steps,parameters);
                if(global){
                    var vals=DimensionValues(parameters);
                    foreach(DataGridViewRow row in grid.Rows)
                        if(!row.IsNewRow&&vals.TryGetValue(TextAt(row.Index,0),out double x))row.Cells[2].Value=Num(x);
                }else for(int i=0;i<inputs.Count;i++)grid.Rows[i].Cells[2].Value=Num(inputs[i].Value(candidate.Resolved[index]));
                error.ForeColor=sideB;error.Text="Проверката е успешна. Приложете промените за обновяване на модела.";
            }catch(InvalidOperationException ex){error.ForeColor=warning;error.Text=ex.Message;}
        }
        var check=ActionButton("Провери","\uE73E",130,()=>Calculate(false),false,false);
        var cancel=Btn("Отказ",dlg.Close,116);
        var save=ActionButton("Приложи","",153,()=>Calculate(true),true);
        check.Location=new(20,480);cancel.Location=new(309,480);save.Location=new(435,480);
        dlg.Controls.AddRange([title,hint,grid,error,check,cancel,save]);dlg.CancelButton=cancel;
        dlg.ShowDialog(this);
    }
}
