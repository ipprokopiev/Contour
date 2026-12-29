partial class Contour {
    sealed class FeatureEdit {
        public int Index;
        public PartStep Step;
        public PartStep DraftSection;
        public PartBody DirectBase;
        public PartBody Preview;
        public Label Note;
        public SoftButton Apply;
        public Action Update;
        public TextBox Amount;
        public Rectangle Label;
        public Point? Press;
        public double Initial,Scale;
        public bool Angle=>Step.Form.Kind is "Revolve" or "Circular" or "Draft"||Step.Form.Datum?.Kind=="Tangent";
    }
    void DrawFeatureSize(RenderMesh camera){
        var e=feature;
        if(e.Amount==null||e.Step.Form is {Kind:"Shell",Opening:null})return;
        string value=Parse(e.Amount.Text,out var size)?Num(size):"…";
        string prefix=e.Step.Form.Kind=="Loft"?"↕  Последен профил   ":"↕  ";
        bool scale=e.Step.Form.Kind=="Scale";
        e.Label=view.LabelAt(prefix+value+(scale?" ×":e.Angle?"°":e.Step.Form.Datum!=null?" %":" мм"),view.Width/2,view.Height-40,blue,Color.White,view.AxisFont);
        if(e.Press==null)e.Scale=scale?.01:e.Angle?1:1/Math.Max(.01,view.Basis(camera,yaw,elevation,modelZoom).Factor);
    }
    bool FeatureDown(MouseEventArgs mouse){
        if(feature is not {} e||mouse.Button!=MouseButtons.Left||!e.Label.Contains(mouse.Location))return false;
        e.Press=mouse.Location;Parse(e.Amount.Text,out e.Initial);
        view.Capture=true;view.Cursor=Cursors.SizeNS;return true;
    }
    void FeatureMove(Point pt){
        var e=feature;
        var change=e.Press.Value.Y-pt.Y;
        double value=Math.Round(e.Initial+change*e.Scale,2);
        if(e.Angle)value=Math.Clamp(value,-360,360);
        if(e.Step.Form.Datum?.Kind=="Path")value=Math.Clamp(value,0,100);
        if(e.Step.Form.Kind=="Shell")value=Math.Max(.01,value);
        e.Amount.Text=DepthText(value);
        view.Invalidate();
    }
    FeatureEdit feature;
    SoftButton formsTool;
    readonly System.Windows.Forms.Timer featureTimer=new(){Interval=220};
    void FeatureMenu(){
        var menu=FeatureOptions();
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(formsTool,0,formsTool.Height);
    }
    ContextMenuStrip FeatureOptions(){
        var menu=new ContextMenuStrip{Font=Ui(15)};
        if(!SelectingRegions)ConstructionMenu(menu);
        if(!SelectingRegions&&body.Bodies.Count>0){
            var group=new ToolStripMenuItem("Директна редакция");
            foreach(var kind in directKinds){
                var button=group.DropDownItems.Add(new FormFeature(kind,null,0,0,2).Title,null,(_,_)=>StartDirect(kind));
                button.Enabled=kind!="Combine"||body.Bodies.Count>1;
            }
            menu.Items.Add(group);menu.Items.Add(new ToolStripSeparator());
        }
        var loft=menu.Items.Add("Преход между профили (Loft)",null,(_,_)=>StartForm("Loft"));
        loft.Enabled=!Part.Editing&&(SelectingRegions||Part.Steps.Any(IsSourceSketch));
        if(SelectingRegions&&SelectedKeys.Length>0){
            foreach(var kind in new[]{"Hole","Counter","Sink","Tap","Stud","Sweep"}){
                bool cut=kind is not ("Stud" or "Sweep");
                var command=menu.Items.Add(new PullSpec(kind).Title,null,(_,_)=>{
                    Extrude(cut);if(pull!=null)ConfigurePull(pull,kind);
                });
                command.Enabled=!cut||HasProfileSteps;
            }
            menu.Items.Add(new ToolStripSeparator());
        }
        foreach(var kind in new[]{"Revolve","Shell","Mirror","Linear","Circular"}){
            var title=new FormFeature(kind,null,0,0,2).Title;
            var item=menu.Items.Add(title,null,(_,_)=>StartForm(kind));
            item.Enabled=kind=="Revolve"?SelectingRegions&&SelectedKeys.Length>0:!SelectingRegions&&body.Bodies.Count>0;
        }
        return menu;
    }
    void StartForm(string kind,int index=-1){
        if(kind=="Datum"){StartDatum(Part.Steps[index].Form.Datum.Kind,index);return;}
        if(directKinds.Contains(kind)){StartDirect(kind,index);return;}
        if(kind=="Loft"){StartLoft(index);return;}
        PartStep step;
        if(index>=0)step=Part.Steps[index];
        else if(kind=="Revolve"){
            var sources=ChosenAreas().Select(a=>a.Source).Distinct().ToArray();
            if(sources.Length!=1||Part.Editing){status.Text="    Изберете контури от една нова или запазена скица.";return;}
            var source=sources[0];
            step=new(source?.Plane??Part.Draft,source?.Width??doc.w,source?.Height??doc.h,source?.Items??doc.list,360,false,source?.Frame??doc.Fields()){
                SketchSource=source?.Id??0,Regions=ChosenAreas().Select(a=>a.Profile).ToArray(),
                Id=Part.NextId,Operation=BodyMode.New,Form=new(kind,null,0,0,2),Links=source?.Links??doc.Links.ToList()};
        }else{
            var face=picked>0?body.Planes[picked-1]:null;
            var key=face?.BodyKey??body.Bodies.Keys.First();
            double value=kind switch{"Shell"=>2,"Mirror"=>body.Center.X+body.Extent.X*.6,"Linear"=>body.Extent.X*1.2,_=>360};
            step=new(SketchPlane.Principal(0,1,1),1,1,[],value,false,new()){
                Id=Part.NextId,Form=new(kind,key,kind=="Circular"?2:0,kind=="Circular"?body.Center.X+body.Extent.X*1.3:0,
                    kind=="Circular"?6:kind=="Linear"?3:2,0,kind=="Shell"?face?.Plane:null)};
        }
        feature=new(){Index=index,Step=step};
        picked=over=0;choosingPlane=false;Choose(0);
        status.Text="    Влачете синия размер нагоре или надолу   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void EndForm(bool apply){
        var e=feature;featureTimer.Stop();
        if(apply&&!e.Apply.Enabled){e.Update();if(e.Preview==null)return;}
        feature=null;view.Capture=false;
        if(e.Step.Form.Datum!=null){hoverEdge=null;hoverVertex=null;over=0;}
        if(apply){Push();FinishSketch(e.Preview);}else Choose(0);
    }
    void FeatureInspector(){
        var e=feature;var step=e.Step;var f=step.Form;
        if(f.Datum!=null){DatumInspector(e);return;}
        if(f.Direct!=null){DirectInspector(e);return;}
        if(f.Kind=="Loft"){LoftInspector(e);return;}
        bool shell=f.Kind=="Shell",mirror=f.Kind=="Mirror",rev=f.Kind=="Revolve",circle=f.Kind=="Circular";
        right.Controls.Add(Title(f.Title,218,14));
        void Changed(object sender,EventArgs args){
            if(e.Press==null)e.Preview=null;
            e.Apply.Enabled=false;featureTimer.Stop();featureTimer.Start();
        }
        ComboBox Options(string label,string[] options,int selected){
            right.Controls.Add(Caption(label,216));
            var field=new ComboBox{Width=212,Font=Ui(15),DropDownStyle=ComboBoxStyle.DropDownList};
            field.Items.AddRange(options);field.SelectedIndex=selected;
            field.SelectedIndexChanged+=Changed;right.Controls.Add(field);return field;
        }
        TextBox Input(string label,double initial){
            right.Controls.Add(Caption(label,216));
            var field=new TextBox{Text=DepthText(initial)};
            right.Controls.Add(new InputFrame(field,label,212));field.TextChanged+=Changed;return field;
        }
        var keys=body.Bodies.Keys.ToArray();
        var target=rev||shell||e.Index>=0?null:Options("Тяло",keys.Select(k=>"Тяло "+k).ToArray(),Array.IndexOf(keys,f.Body));
        if(shell)PartNote(f.Opening==null?"Посочете и щракнете върху плоското лице, което да се премахне.":"Отворено лице на тяло "+f.Body,64);
        var refs=Part.Steps.Take(e.Index<0?Part.Steps.Count:e.Index)
            .Where(s=>!s.Suppressed&&s.Form?.Datum is {} d&&(mirror?d.Plane:d.Axis)).ToArray();
        string[] standard=mirror?["YZ","XZ","XY"]:rev?["X  ·  по ширината","Y  ·  по височината"]:["X","Y","Z"];
        int selected=f.ReferenceId>0?standard.Length+Array.FindIndex(refs,s=>s.Id==f.ReferenceId):f.Axis;
        var axis=shell?null:Options(mirror?"Равнина":"Ос",
            [..standard,..refs.Select(s=>$"D{s.Id} · {OperationName(s)}")],selected);
        bool Custom()=>axis!=null&&axis.SelectedIndex>=standard.Length;
        var amount=Input(shell?"Дебелина навътре (мм)":mirror?"Координата на равнината (мм)":rev||circle?"Ъгъл (°)":"Стъпка (мм)",step.Depth);
        e.Amount=amount;
        var count=circle||f.Kind=="Linear"?Input("Брой с оригинала",f.Count):null;
        var offset=rev||circle?Input(rev?"Отстъп от началото (мм)":"Център 1 (мм)",f.Offset):null;
        var second=circle?Input("Център 2 (мм)",f.Second):null;
        if(circle){
            var hint=Caption("",218);
            void Hint()=>hint.Text=Custom()?"Център от конструктивната ос":"Координати на центъра   "+new[]{"Y, Z","X, Z","X, Y"}[axis.SelectedIndex];
            Hint();axis.SelectedIndexChanged+=(_,_)=>Hint();right.Controls.Add(hint);
        }
        if(axis!=null){
            void RefreshReference(){
                if(offset!=null)offset.Enabled=!Custom();
                if(second!=null)second.Enabled=!Custom();
                if(mirror){amount.Enabled=!Custom();e.Amount=Custom()?null:amount;e.Label=Rectangle.Empty;}
                view.Invalidate();
            }
            axis.SelectedIndexChanged+=(_,_)=>RefreshReference();RefreshReference();
        }
        if(rev)PartNote("Изберете ос в равнината на скицата. Дръжте профила от едната ѝ страна.",74);
        e.Note=Caption("",218,82);right.Controls.Add(e.Note);
        e.Apply=ActionButton("Приложи","\uE73E",216,()=>EndForm(true),true);right.Controls.Add(e.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",216,()=>EndForm(false)));
        double Read(TextBox t)=>Parse(t.Text,out var value)?value:throw new InvalidOperationException("Въведете число.");
        e.Update=()=>{
            featureTimer.Stop();e.Preview=null;
            try{
                if(shell&&f.Opening==null)throw new InvalidOperationException("Изберете лице.");
                double n=count==null?2:Read(count);
                if(n!=Math.Truncate(n)||n<2||n>100)throw new InvalidOperationException("Броят трябва да е цяло число от 2 до 100.");
                var next=step with{Depth=mirror&&Custom()?step.Depth:Read(amount),Form=f with{
                    ReferenceId=Custom()?refs[axis.SelectedIndex-standard.Length].Id:0,Opening=shell?f.Opening:null,
                    Axis=Custom()?0:axis?.SelectedIndex??0,Count=(int)n,Body=target==null?f.Body:keys[target.SelectedIndex],
                    Offset=offset==null||Custom()?0:Read(offset),Second=second==null||Custom()?0:Read(second)}};
                var steps=Part.Steps.ToList();
                if(e.Index<0)steps.Add(next);else steps[e.Index]=next;
                e.Preview=BuildPart(steps);
                e.Note.ForeColor=muted;e.Note.Text=$"Тела   {e.Preview.Bodies.Count}\nОбем   {Num(e.Preview.Volume/1000)} см³";
            }catch(InvalidOperationException ex){e.Note.Text=ex.Message;e.Note.ForeColor=warning;}
            e.Apply.Enabled=e.Preview!=null;view.Invalidate();
        };
        e.Update();
    }
}
