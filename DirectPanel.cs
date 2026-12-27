partial class Contour {
    static readonly string[] directKinds=["PressPull","MoveFace","DeleteFace","SplitFace","Draft","SplitBody","Combine","Scale"];
    static bool FaceEdit(string kind)=>kind is "PressPull" or "MoveFace" or "DeleteFace" or "SplitFace" or "Draft";
    static int DefaultAxis(P3 normal)=>Math.Abs(normal.Z)<.00001?2:Math.Abs(normal.X)<.00001?0:1;
    static double Coord(P3 p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    void StartDirect(string kind,int index=-1){
        PartStep step;
        var basis=index<0?body:BuildPart(Part.Steps.Take(index));
        if(basis.Bodies.Count==0)return;
        if(index>=0)step=Part.Steps[index];
        else{
            var triangle=picked>0?basis.Faces.FindIndex(t=>t.BendId==picked):-1;
            var face=FaceEdit(kind)&&triangle>=0?basis.FaceReference(triangle):null;
            var key=triangle>=0?basis.Faces[triangle].BodyKey:chosenBody??hotBody;
            if(key==null||!basis.Bodies.ContainsKey(key))key=basis.Bodies.Keys.First();
            int axis=face==null?0:DefaultAxis(face.Normal);
            var center=face?.Center??new P3(basis.Center.X,basis.Center.Y,basis.Center.Z);
            var amount=kind switch{"Scale"=>1.2,"SplitFace" or "SplitBody"=>Coord(center,axis),"Combine" or "DeleteFace"=>1,_=>5};
            step=new(SketchPlane.Principal(0,1,1),1,1,[],amount,false,new()){
                Id=Part.NextId,Form=new FormFeature(kind,key,axis,Coord(center,axis),2){
                    Direct=new(face,kind=="Combine"?basis.Bodies.Keys.FirstOrDefault(k=>k!=key):null)}};
        }
        feature=new(){Index=index,Step=step,DirectBase=basis};
        picked=over=0;hotBody=null;choosingPlane=false;Choose(0);
        status.Text="    "+step.Form.Title+"   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void DirectPick(FeatureEdit e,Point pixel){
        var mesh=e.DirectBase;
        var hit=SurfaceHit(mesh,pixel);
        if(hit==null)return;
        var face=mesh.FaceReference(hit.Triangle);
        var f=e.Step.Form;
        if(face.Normal.Length()<.99&&f.Kind is not ("DeleteFace" or "SplitFace")){
            e.Note.Text="Изберете плоско лице.";return;
        }
        int axis=DefaultAxis(face.Normal);
        double value=Coord(face.Center,axis);
        e.Step=e.Step with{Depth=f.Kind=="SplitFace"?value:e.Step.Depth,Form=f with{
            Direct=f.Direct with{Face=face},Body=mesh.Faces[hit.Triangle].BodyKey,Axis=axis,Offset=value}};
        over=0;PanelFields();
    }
    void DirectInspector(FeatureEdit e){
        var step=e.Step;var f=step.Form;var d=f.Direct;
        var keys=e.DirectBase.Bodies.Keys.ToArray();
        bool face=FaceEdit(f.Kind),combine=f.Kind=="Combine";
        right.Controls.Add(Title(f.Title,218,14));
        void Change(object sender,EventArgs args){
            e.Apply.Enabled=false;featureTimer.Stop();featureTimer.Start();
        }
        ComboBox Pick(string caption,string[] labels,int index){
            right.Controls.Add(Caption(caption,216));
            var field=new ComboBox{Width=213,Font=Ui(15),DropDownStyle=ComboBoxStyle.DropDownList};
            field.Items.AddRange(labels);field.SelectedIndex=index;field.SelectedIndexChanged+=Change;
            right.Controls.Add(field);return field;
        }
        TextBox Input(string caption,double v){
            right.Controls.Add(Caption(caption,216));
            var field=new TextBox{Text=DepthText(v)};
            right.Controls.Add(new InputFrame(field,caption,212));field.TextChanged+=Change;return field;
        }
        var names=keys.Select(k=>BrowserName("B"+k,"Тяло "+k)).ToArray();
        var target=face?null:Pick("Тяло",names,Array.IndexOf(keys,f.Body));
        if(face){
            if(d.Face==null)PartNote(f.Kind=="DeleteFace"?"Щракнете върху лицето за премахване. За отвор изберете вътрешната стена.":"Щракнете върху лице на детайла.",78);
            else right.Controls.Add(ActionButton($"Тяло {f.Body} · Смени лицето","",216,()=>{
                featureTimer.Stop();e.Preview=null;e.Step=e.Step with{Form=e.Step.Form with{Direct=d with{Face=null}}};PanelFields();
            }));
        }
        var tool=combine?Pick("Второ тяло",names,Array.IndexOf(keys,d.Tool)):null;
        var axis=combine?Pick("Операция",["Обединение","Изваждане","Пресичане"],f.Axis):
            f.Kind is "SplitBody" or "SplitFace" or "Draft" or "MoveFace"?
            Pick(f.Kind=="MoveFace"?"Посока на наклона":"Равнина",["YZ   ·   X","XZ   ·   Y","XY   ·   Z"],f.Axis):null;
        var keep=combine?new CheckBox{Width=218,Height=34,Font=Ui(14),Text="Запази второто тяло",Checked=d.Keep}:null;
        if(combine){right.Controls.Add(keep);keep.CheckedChanged+=Change;}
        var amount=f.Kind is "Combine" or "DeleteFace"?null:Input(f.Kind switch{
            "Scale"=>"Коефициент","Draft"=>"Ъгъл (°)","SplitBody" or "SplitFace"=>"Координата (мм)",_=>"По нормалата (мм)"},step.Depth);
        var second=f.Kind=="MoveFace"?Input("Завъртане (°)",f.Second):null;
        var offset=f.Kind=="Draft"?Input("Неутрална равнина (мм)",f.Offset):null;
        e.Amount=amount;e.Label=Rectangle.Empty;
        if(f.Kind=="Scale")PartNote("Равномерно спрямо центъра на габарита. 2 удвоява размерите.",64);
        if(f.Kind=="MoveFace")PartNote("Завъртането е спрямо центъра на лицето. Изберете посока в равнината му.",80);
        if(f.Kind=="PressPull")PartNote("Положителен размер добавя материал, отрицателен отнема.",62);
        e.Note=Caption("",218,82);right.Controls.Add(e.Note);
        e.Apply=ActionButton("Приложи","\uE73E",216,()=>EndForm(true),true);right.Controls.Add(e.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",216,()=>EndForm(false)));
        double Read(TextBox input,double fallback)=>input==null?fallback:
            Parse(input.Text,out var value)&&double.IsFinite(value)?value:throw new InvalidOperationException("Въведете число.");
        e.Update=()=>{
            featureTimer.Stop();e.Preview=null;
            try{
                if(face&&d.Face==null)throw new InvalidOperationException("Очаква се избор на лице.");
                var next=step with{Depth=Read(amount,step.Depth),Form=f with{
                    Axis=axis?.SelectedIndex??f.Axis,Offset=Read(offset,f.Offset),Second=Read(second,f.Second),
                    Body=target==null?f.Body:keys[target.SelectedIndex],
                    Direct=combine?d with{Tool=keys[tool.SelectedIndex],Keep=keep.Checked}:d}};
                var steps=Part.Steps.ToList();
                if(e.Index<0)steps.Add(next);else steps[e.Index]=next;
                e.Step=next;e.Preview=BuildPart(steps);
                e.Note.ForeColor=muted;e.Note.Text=$"Тела   {e.Preview.Bodies.Count}\nОбем   {Num(e.Preview.Volume/1000)} см³";
            }catch(InvalidOperationException ex){e.Note.Text=ex.Message;e.Note.ForeColor=warning;}
            e.Apply.Enabled=e.Preview!=null;view.Invalidate();
        };
        e.Update();
    }
}
