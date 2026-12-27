using System.Numerics;

partial class Contour {
    static readonly string[] pullKinds=["Distance","Symmetric","Two","Offset","Next","Face","Both","Taper","Thin","Sweep","Hole","Counter","Sink","Tap","Stud"];
    void PullMenu(SoftButton anchor,PullPreview p){
        var menu=new ContextMenuStrip{Font=Ui(15)};
        foreach(string kind in pullKinds){
            var spec=new PullSpec(kind);
            if(kind is "Taper" or "Hole")menu.Items.Add(new ToolStripSeparator());
            var item=new ToolStripMenuItem(spec.Title){Checked=(p.Spec?.Kind??"Distance")==kind};
            item.Enabled=kind switch{
                "Both" or "Hole" or "Sink" or "Counter" or "Tap"=>p.Cut,
                "Stud"=>!p.InwardMode,"Next" or "Face"=>body.Planes.Count>0,_=>true};
            item.Click+=(_,_)=>ConfigurePull(p,kind);
            menu.Items.Add(item);
        }
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(anchor,0,anchor.Height);
    }
    void ConfigurePull(PullPreview p,string kind){
        if(p!=pull)return;
        if(Parse(p.Field.Text,out var depth)&&Math.Abs(depth)>=.001)p.Value=depth;
        if(kind=="Face"){
            if(p.Areas.Select(a=>a.Source?.Id).Distinct().Count()!=1){status.Text="    Изберете една скица.";return;}
            pullTimer.Stop();p.PickEnd=true;p.Apply.Enabled=false;
            p.Note.Text="Щракнете върху успоредно плоско лице. Esc за отказ.";
            status.Text="    До лице · щракнете върху крайното лице";view.Focus();view.Invalidate();return;
        }
        var basis=p.Spec?.Kind==kind?p.Spec:new PullSpec(kind);
        var spec=AskSpec(basis,p.Spec?.Kind==kind);
        if(spec==null)return;
        InstallSpec(p,spec);
    }
    void InstallSpec(PullPreview p,PullSpec spec){
        if(Parse(p.Field.Text,out var current)&&Math.Abs(current)>=.001)p.Value=current;
        p.PickEnd=false;p.Spec=spec.Kind=="Distance"?null:spec;
        p.Automatic=false;p.Through=false;p.LastValid=null;
        PanelFields();UpdatePull();view.Focus();
        status.Text="    "+spec.Title+"   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void PickEndFace(PullPreview p,Point pt){
        var hit=SurfaceHit(body,pt,p.Camera);
        int index=hit==null?0:body.Faces[hit.Triangle].BendId;
        if(index==0){p.Note.Text="Изберете плоско лице.";return;}
        var face=body.Planes[index-1];
        var basePlane=p.Handle.Source?.Plane??Part.Draft;
        if(Math.Abs(face.Plane.N.Dot(basePlane.N))<.99999999||Math.Abs(basePlane.Distance(face.Plane.Origin))<.001){
            p.Note.Text="Лицето трябва да е успоредно и на разстояние от скицата.";return;
        }
        var link=Locate(body.Resolved.Where(s=>body.Origins[face.BodyKey].Contains(s.Id)).SelectMany(s=>Supports(s,Profiles(s))),face.Plane);
        InstallSpec(p,new("Face",Target:face.Plane with{Link=link==null?null:link with{BodyKey=face.BodyKey}}));
    }
    PullSpec AskSpec(PullSpec spec,bool editing){
        if(spec.Drill)return HoleDialog(spec,editing);
        if(spec.Kind=="Sweep")return RailDialog(spec);
        string label=spec.Kind switch{"Two"=>"Обратно (мм)","Offset"=>"По нормала (мм)","Taper"=>"Наклон (°)","Thin"=>"Навътре (мм)",_=>null};
        if(label==null)return spec;
        double initial=spec.Kind switch{"Thin"=>1,"Two"=>10,_=>5};
        var a=Ask(spec.Title,[label],[editing?spec.A:initial],a=>spec.Kind switch{
            "Offset"=>true,"Taper"=>Math.Abs(a[0]) is >.001 and <89,_=>a[0]>0},
            spec.Kind=="Taper"?"Положителният ъгъл разширява профила, отрицателният го стеснява.":null);
        return a==null?null:spec with{A=a[0]};
    }
    void EditSpec(int index){
        var s=Part.Steps[index];
        var spec=AskSpec(s.Spec,true);if(spec==null)return;
        var steps=Part.Steps.ToList();steps[index]=s with{Spec=spec};
        try{ApplyHistory(steps,Part.Parameters,index);}
        catch(InvalidOperationException ex){MessageBox.Show(this,ex.Message,"Contour");}
    }
    PullSpec HoleDialog(PullSpec spec,bool editing){
        bool thread=spec.Kind is "Tap" or "Stud",head=spec.Kind is "Counter" or "Sink";
        using var dlg=new Form{Text=spec.Title,ClientSize=new(414,400),StartPosition=FormStartPosition.CenterParent,
            Font=Ui(15),BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
        var preset=new ComboBox{Bounds=new(18,18,376,36),DropDownStyle=ComboBoxStyle.DropDownList};
        preset.Items.Add("По размер");
        var sizes=new (double Major,double Pitch,double Clearance)[]{(3,.5,3.4),(4,.7,4.5),(5,.8,5.5),(6,1,6.6),(8,1.25,9),(10,1.5,11),(12,1.75,13.5),(16,2,17.5),(20,2.5,22)};
        foreach(var m in sizes)preset.Items.Add(thread?$"Метрична M{m.Major} × {Num(m.Pitch)}":$"За болт M{m.Major}   ·   Ø{Num(m.Clearance)} мм");
        preset.SelectedIndex=0;
        dlg.Controls.Add(preset);
        TextBox Input(string title,int y,double v){
            var box=new TextBox{Text=DepthText(v),Bounds=new(250,y,140,32)};
            dlg.Controls.AddRange([new Label{Text=title,Bounds=new(18,y,228,32)},box]);return box;
        }
        var diameter=Input(thread?"Номинален Ø (мм)":"Диаметър (мм)",68,editing?spec.A:thread?8:9);
        var second=thread||head?Input(thread?"Стъпка (мм)":"Горен Ø (мм)",111,editing?spec.B:thread?1.25:16):null;
        var third=head?Input(spec.Kind=="Sink"?"Включен ъгъл (°)":"Дълбочина на стъпало (мм)",154,editing?spec.C:spec.Kind=="Sink"?90:4):null;
        var model=new CheckBox{Bounds=new(18,156,365,31),Text="Моделирай винтовия профил",Checked=spec.Model,Visible=thread};
        dlg.Controls.Add(model);
        preset.SelectedIndexChanged+=(_,_)=>{
            if(preset.SelectedIndex==0)return;
            var m=sizes[preset.SelectedIndex-1];
            diameter.Text=DepthText(thread?m.Major:m.Clearance);
            if(thread)second.Text=DepthText(m.Pitch);
            if(head)second.Text=DepthText(2*m.Major);
        };
        dlg.Controls.Add(new Label{Bounds=new(18,204,372,89),ForeColor=muted,Text=thread?
            "Дясна метрична резба. Без отметка се показва условно. Моделираната резба е с опростен профил без допуски, от 1 до 80 навивки.":
            "Избраните кръгове определят центровете. Проверете размерите спрямо крепежа. Общата дълбочина се задава в панела вдясно."});
        var error=new Label{Bounds=new(18,293,375,37),ForeColor=warning};dlg.Controls.Add(error);
        PullSpec result=null;
        var ok=ActionButton("Преглед","",166,()=>{
            double b=0,c=0;
            if(!Parse(diameter.Text,out var a)||a<=0||second!=null&&(!Parse(second.Text,out b)||b<=0)||
                third!=null&&(!Parse(third.Text,out c)||c<=0)||head&&b<=a||thread&&b>=a/2||spec.Kind=="Sink"&&c>=180){
                error.Text="Проверете размерите и ъгъла.";return;
            }
            result=spec with{A=a,B=b,C=c,Model=model.Checked};dlg.DialogResult=DialogResult.OK;
        },true);
        var cancel=Btn("Отказ",dlg.Close,126);
        ok.Location=new(228,340);cancel.Location=new(90,340);
        dlg.Controls.AddRange([ok,cancel]);dlg.AcceptButton=ok;dlg.CancelButton=cancel;
        return dlg.ShowDialog(this)==DialogResult.OK?result:null;
    }
    PullSpec RailDialog(PullSpec spec){
        using var dlg=new Form{Text=spec.Title,ClientSize=new(482,472),StartPosition=FormStartPosition.CenterParent,
            Font=Ui(15),BackColor=Color.White,MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
        dlg.Controls.Add(new Label{Bounds=new(18,14,444,91),Text="Първият участък е перпендикулярен на скицата. Дължината му се задава със стрелката. Добавете следващи участъци като отмествания от предишната точка по местните оси на скицата."});
        var choices=new ComboBox{Bounds=new(18,108,446,34),DropDownStyle=ComboBoxStyle.DropDownList};
        choices.Items.Add("3D участъци");
        var items=pull!=null?pull.Handle.Source?.Items??doc.list:Part.Steps[activeStep].Items;
        var guides=items.Where(o=>OpenPath(o)&&TypeOf(o)!=2).ToList();
        foreach(var g in guides)choices.Items.Add($"{ShapeName(g)} · № {items.IndexOf(g)+1}");
        if(spec.Guide!=null){guides.Add(spec.Guide);choices.Items.Add("Запазена крива");}
        dlg.Controls.Add(choices);
        var grid=new DataGridView{Bounds=new(18,149,446,199),AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToOrderColumns=false,BackgroundColor=secondary,RowHeadersWidth=34};
        foreach(string axis in new[]{"X","Y","Z"})grid.Columns.Add(new DataGridViewTextBoxColumn{Name=axis,HeaderText="Δ"+axis+" (мм)",SortMode=DataGridViewColumnSortMode.NotSortable});
        var path=spec.Rail??[default,new(0,0,1),new(30,0,1)];
        for(int i=2;i<path.Length;i++){
            var delta=path[i]-path[i-1];grid.Rows.Add(DepthText(delta.X),DepthText(delta.Y),DepthText(delta.Z));
        }
        dlg.Controls.Add(grid);
        var error=new Label{Bounds=new(18,360,440,48),ForeColor=muted,Text="За изтриване изберете ред и натиснете Delete."};dlg.Controls.Add(error);
        choices.SelectedIndexChanged+=(_,_)=>{
            grid.Enabled=choices.SelectedIndex==0;
            error.Text=grid.Enabled?"За изтриване изберете ред и натиснете Delete.":"Копие на кривата в местната равнина XZ. Началната допирателна е перпендикулярна на скицата.";
        };
        choices.SelectedIndex=spec.Guide==null?0:guides.Count;
        PullSpec result=null;
        var ok=ActionButton("Приложи","",165,()=>{
            if(choices.SelectedIndex>0){
                result=spec with{Guide=new(guides[choices.SelectedIndex-1]),Rail=null};
                dlg.DialogResult=DialogResult.OK;return;
            }
            grid.EndEdit();List<P3> pts=[default,new(0,0,1)];
            foreach(DataGridViewRow row in grid.Rows){
                if(row.IsNewRow)continue;
                double[] v=new double[3];
                for(int j=0;j<3;j++)if(!Parse(row.Cells[j].Value?.ToString()??"0",out v[j])){error.Text="Въведете числа.";return;}
                var delta=new P3(v[0],v[1],v[2]);
                if(delta.Length()<.001){error.Text="Участък с нулева дължина.";return;}
                pts.Add(pts[^1]+delta);
            }
            if(pts.Count is <3 or >256){error.Text="Добавете от 1 до 254 участъка.";return;}
            result=spec with{Rail=pts.ToArray(),Guide=null};dlg.DialogResult=DialogResult.OK;
        },true);
        var cancel=Btn("Отказ",dlg.Close,136);
        ok.Location=new(298,416);cancel.Location=new(150,416);dlg.Controls.AddRange([ok,cancel]);dlg.CancelButton=cancel;
        return dlg.ShowDialog(this)==DialogResult.OK?result:null;
    }
}
