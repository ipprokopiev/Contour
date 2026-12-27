partial class Contour {
    static string OperationName(PartStep s)=>!string.IsNullOrWhiteSpace(s.Name)?s.Name:s.Spec!=null?s.Spec.Title:s.Import!=null?"Импорт STEP":s.Form!=null?s.Form.Title:s.Treatment is {} t?t.Bevel?"Фаска":"Закръгляне":
        s.SketchOnly?"Скица":s.Mode switch{BodyMode.Auto=>"Изтегляне",BodyMode.Cut=>"Изрез",_=>ModeName(s.Mode)};
    void SelectOperation(int index,bool previewOnly=false){
        ResetFilter();
        if(reviewing||previewOnly)body=BuildPart(Part.Steps.Take(previewOnly?index+1:Part.Steps.Count));
        reviewing=previewOnly;
        picked=over=0;activeStep=index;
        Choose(0);
        if(index>=0)status.Text="    Редактирайте скицата или размерите. Следващите операции ще се преизчислят.    ·    Ctrl+Y за повторение";
    }
    void ApplyHistory(List<PartStep> steps,Dictionary<string,string> parameters,int select){
        var next=BuildPart(steps,parameters);
        if(steps.Count!=0&&next.Faces.Count==0&&!steps.Any(s=>(s.SketchOnly||s.Form?.Datum!=null)&&!s.Suppressed))throw new InvalidOperationException("Оставете поне една активна операция.");
        Push();
        Part.Parameters=parameters;Adopt(next);body=next;
        reviewing=false;SelectOperation(select);
    }
    void ChangeOrder(int direction){
        int i=activeStep;
        var all=Part.Steps.ToList();
        var s=all[i];
        if(direction==2){
            if(MessageBox.Show(this,$"Да изтрия ли D{s.Id} · {OperationName(s)}?","Contour",MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            all.RemoveAt(i);i=-1;
        }else if(direction==0)all[i]=s with{Suppressed=!s.Suppressed};
        else{
            (all[i],all[i+direction])=(all[i+direction],all[i]);i+=direction;
        }
        try{ApplyHistory(all,Part.Parameters,i);}
        catch(InvalidOperationException e){MessageBox.Show(this,e.Message+"\nМоделът е запазен без промяна.","Contour");}
    }
    void OperationActions(){
        int index=activeStep;
        var s=Part.Steps[index];
        right.Controls.Add(Caption($"D{s.Id}   {OperationName(s)}",220));
        if(s.Import!=null){PartNote("Внесена основа без история на изходния модел.");return;}
        if(!s.Suppressed&&s.Form!=null){
            if(!reviewing&&s.Form.Datum!=null)DatumActions(s);
            if(!reviewing)right.Controls.Add(ActionButton("Редактирай операцията","\uE70F",216,()=>StartForm(s.Form.Kind,index),true));
        }else if(!s.Suppressed&&s.Treatment is {} t){
            if(!reviewing)right.Controls.Add(ActionButton("Редактирай ръбове","\uE70F",216,()=>StartRims(t.Bevel,index),true));
        }else if(!s.Suppressed){
            if(!reviewing&&s.Spec is {} spec&&spec.Kind is not ("Symmetric" or "Next" or "Face" or "Both"))
                right.Controls.Add(ActionButton("Настройки на профила","",216,()=>EditSpec(index),false,false));
            right.Controls.Add(ActionButton("Размери и формули","\uE9D9",220,()=>ParameterDialog(index),true));
            int source=s.SketchSource==0?s.Id:s.SketchSource;
            if(!reviewing)right.Controls.Add(ActionButton($"Покажи скица D{source}","\uE7B3",220,()=>ShowSketches(source),false,false));
            var edit=ActionButton(s.SketchSource==0?"Редактирай скицата":$"Редактирай скица D{source}","\uE70F",220,()=>EditSourceSketch(source),false,false);
            edit.Name="editSource";right.Controls.Add(edit);
            if(s.SketchSource!=0)right.Controls.Add(ActionButton($"Към източника D{source}","\uE72B",220,()=>
                SelectOperation(Part.Steps.FindIndex(step=>step.Id==source))));
            if(!reviewing&&s.Items.Count>0){
                var copy=ActionButton("Копирай скицата","\uE8C8",220,()=>BeginSketch(s.Plane,s.Width,s.Height,s,true));
                copy.Name="copySketch";
                help.SetToolTip(copy,"Нова операция с независимо копие на контурите в същата равнина.");
                right.Controls.Add(copy);
            }
            right.Controls.Add(ActionButton(reviewing?"Целият детайл":"Преглед до тук","\uE890",220,()=>SelectOperation(index,!reviewing)));
        }
        var row=new Surface{Width=220,Height=38};
        void Button(int x,int w,string icon,string label,int action,bool enabled=true){
            var b=ActionButton("",icon,w,()=>ChangeOrder(action),false,false);
            b.Bounds=new(x,0,w,36);b.Enabled=enabled;b.AccessibleName=label;help.SetToolTip(b,label);row.Controls.Add(b);
        }
        Button(0,51,"\uE74A","Премести нагоре",-1,index>0);
        Button(54,51,"\uE74B","Премести надолу",1,index<Part.Steps.Count-1);
        Button(108,51,s.Suppressed?"\uE768":"\uE769",s.Suppressed?"Активирай":"Потисни временно",0);
        Button(162,51,"\uE74D","Изтрий операцията",2);
        right.Controls.Add(row);
    }
    void KernelInfo(){
        using var dlg=new Form{Text="Contour · Open CASCADE Technology 8.0.1",ClientSize=new Size(650,480),
            StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var assembly=typeof(Contour).Assembly;
        string Read(string key){
            using var reader=new StreamReader(assembly.GetManifestResourceStream(key));
            return reader.ReadToEnd();
        }
        var text=string.Join("\r\n\r\n",assembly.GetManifestResourceNames().Where(n=>n.Contains(".Licenses.")).Order().Select(Read));
        dlg.Controls.Add(new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
            Text=text.ReplaceLineEndings(),Font=Ui(14),BackColor=Color.White});
        dlg.ShowDialog(this);
    }
}
