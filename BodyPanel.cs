partial class Contour {
    string hotBody;
    static string ModeName(BodyMode mode)=>mode switch{
        BodyMode.New=>"Ново тяло",BodyMode.Join=>"Обединение",
        BodyMode.Cut=>"Изрязване",BodyMode.Intersect=>"Пресичане",_=>"Авто"};
    void HighlightBody(string key){hotBody=key;view.Invalidate();}
    void BodyList(){
        if(hiddenBodies.Count>0)right.Controls.Add(ActionButton("Покажи всички","\uE7B3",216,()=>SetBodyVisibility(null,true)));
        string selected=chosenBody;
        List<SoftButton> rows=[];
        foreach(var (id,volume) in body.Bodies){
            string name=BrowserName("B"+id,"Тяло "+id);
            void Rename()=>RenameNode("B"+id,name);
            var row=BrowserButton(name,()=>{
                selected=selected==id?null:id;
                if(SelectionKind==PickKind.Bodies)chosenBody=selected;
                foreach(var b in rows){b.Chosen=b.Name=="body"+selected;b.Invalidate();}
                HighlightBody(selected);
            },Rename);
            row.Name="body"+id;row.Height=34;row.Margin=new Padding(3,0,3,0);
            row.Chosen=id==selected;
            help.SetToolTip(row,$"{name} · {Num(volume/1000)} см³\nДесен бутон за изолиране или преименуване");
            BrowserMenu(row,("Изолирай",()=>SetBodyVisibility(id,true)),("Покажи всички",()=>SetBodyVisibility(null,true)),("Преименувай",Rename));
            row.TextAlign=ContentAlignment.MiddleLeft;
            row.MouseEnter+=(_,_)=>HighlightBody(id);
            row.MouseLeave+=(_,_)=>HighlightBody(selected);
            rows.Add(row);BrowserLine(row,!hiddenBodies.Contains(id),()=>SetBodyVisibility(id));
        }
        right.Controls.Add(Rule(215));
    }
    void ChangeMode(PullPreview p,BodyMode mode){
        if(Parse(p.Field.Text,out var value))p.Value=value;
        else p.Value=0;
        p.Mode=mode;p.Automatic=mode==BodyMode.Auto&&body.Bodies.Count>0;
        p.Through=false;
        p.Spec=null;
        if(mode==BodyMode.Auto)p.TargetKeys=null;
        requestedCut=p.InwardMode;
        PanelFields();UpdatePull();
    }
    void PullModes(PullPreview p){
        p.Modes.Clear();
        var group=new Surface{Width=218,Height=112};
        var heading=Title("Операция",130,14);
        heading.Bounds=new(2,0,130,34);group.Controls.Add(heading);
        int index=0;
        foreach(var mode in new[]{BodyMode.New,BodyMode.Join,BodyMode.Cut,BodyMode.Intersect,BodyMode.Auto}){
            var btn=ActionButton(ModeName(mode),"",106,()=>ChangeMode(p,mode),false,false);
            btn.Bounds=mode==BodyMode.Auto?new(142,0,76,32):new(index%2*110,36+index/2*38,108,37);
            btn.Font=Ui(13,true);btn.Name="mode"+mode;
            btn.Enabled=mode is BodyMode.New or BodyMode.Auto||body.Bodies.Count>0;
            help.SetToolTip(btn,mode switch{
                BodyMode.New=>"Създава самостоятелно тяло дори при допир с друго.",
                BodyMode.Join=>"Добавя материал към избраните тела при допир по лице или застъпване.",
                BodyMode.Cut=>"Отнема материал от избраните тела.",
                BodyMode.Intersect=>"Запазва само общия обем на профила и засегнатите тела.",
                _=>"При влачене навътре изрязва. Навън добавя материал или създава отделно тяло."
            });
            p.Modes.Add(mode,btn);group.Controls.Add(btn);index++;
        }
        right.Controls.Add(group);
    }
    void PullBodies(PullPreview p){
        p.BodyButtons.Clear();
        if(body.Bodies.Count==0||p.Mode==BodyMode.New)return;
        right.Controls.Add(Caption("Тела за операцията",214,24));
        foreach(string id in body.Bodies.Keys){
            var row=ActionButton("Тяло "+id,"",216,()=>{
                HighlightBody(null);
                var keys=(p.TargetKeys??body.Bodies.Keys.ToArray()).ToHashSet();
                if(!keys.Add(id))keys.Remove(id);
                p.TargetKeys=body.Bodies.Keys.Where(keys.Contains).ToArray();
                if(p.Mode==BodyMode.Auto){p.Mode=BodyMode.Join;p.Automatic=false;}
                UpdatePull();
            });
            row.Name="target"+id;row.Height=32;row.Margin=new Padding(3,0,3,0);
            row.TextAlign=ContentAlignment.MiddleLeft;
            row.MouseEnter+=(_,_)=>HighlightBody(id);
            row.MouseLeave+=(_,_)=>HighlightBody(null);
            p.BodyButtons[id]=row;right.Controls.Add(row);
        }
    }
    void RefreshTargets(PullPreview p){
        HashSet<string> affected=[];
        if(p.Result!=null){
            int count=Reusing?p.Result.Resolved.Count-StepCount:1;
            foreach(var step in p.Result.Resolved.Skip(StepCount).Take(count))
                if(p.Result.Affected.TryGetValue(step.Id,out var ids))affected.UnionWith(ids);
        }
        foreach(var (mode,b) in p.Modes){
            b.Chosen=p.Mode==mode||p.Mode==BodyMode.Auto&&p.Result!=null&&
                mode==(affected.Count==0?BodyMode.New:BodyMode.Join);
            b.Invalidate();
        }
        foreach(var (id,row) in p.BodyButtons){
            bool enabled=p.TargetKeys==null||p.TargetKeys.Contains(id);
            row.Symbol=enabled?"\uE73A":"\uE739";
            row.Chosen=enabled&&affected.Contains(id);
            row.Text="Тяло "+id+(p.Result==null?"":row.Chosen?"   ·   засегнато":"   ·   без промяна");
            row.Invalidate();
        }
    }
}
