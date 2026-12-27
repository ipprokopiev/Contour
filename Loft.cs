using OCC.Core.BRepOffsetAPI;
using OCC.Core.TopoDS;
using OCC.Core.BRepCheck;

record LoftSection(int Source,string Profile,double Offset=0);

sealed partial class PartBody {
    TopoDS_Shape LoftShape(FormFeature f){
        if(f.Sections==null||f.Sections.Length<2)throw InvalidProfile("Изберете поне два профила.");
        using var maker=new BRepOffsetAPI_ThruSections(true,f.Ruled,1e-6);
        SketchPlane previous=null;
        foreach(var section in f.Sections){
            var source=Resolved.FirstOrDefault(s=>s.Id==section.Source&&Contour.IsLoftSource(s))
                ??throw InvalidProfile($"Липсва активна скица D{section.Source} преди прехода.");
            var plane=source.Plane with{Origin=source.Plane.Origin+source.Plane.N*section.Offset};
            if(previous!=null&&Math.Abs(previous.N.Dot(plane.N))>.999999999&&Math.Abs(previous.Distance(plane.Origin))<.00001)
                throw InvalidProfile("Съседните профили са в една равнина. Променете отстоянието.");
            var loop=Contour.LoftLoop(source,section.Profile);
            using var wire=ProfileWire(source with{Plane=plane},loop);
            maker.AddWire(wire);
            previous=plane;
        }
        maker.CheckCompatibility(true);
        maker.Build();
        if(!maker.IsDone())throw InvalidProfile("Проверете реда и формата на профилите.");
        var shape=maker.Shape();
        using var check=new BRepCheck_Analyzer(shape);
        if(!check.IsValid()||Mass(shape)<=MinVolume){
            shape.Dispose();throw InvalidProfile("Невалиден преход. Проверете за пресичания.");
        }
        return shape;
    }
}

partial class Contour {
    internal static bool IsLoftSource(PartStep s)=>IsSourceSketch(s);
    static List<List<Segment>> LoftPaths(PartStep s){
        var paths=Profiles(s with{Regions=null});
        if(s.Items.Count>0)paths.AddRange(Profiles(s with{Items=[],Regions=null}));
        return paths;
    }
    internal static List<Segment> LoftLoop(PartStep s,string key)=>
        LoftPaths(s).FirstOrDefault(loop=>ProfileKeys.Loop(loop)==key)
        ??throw new InvalidOperationException($"В D{s.Id} липсва целият контур. Изберете отделен затворен профил.");
    PartStep DraftSection()=>new(Part.Draft,doc.w,doc.h,doc.list,1,false,doc.Fields()){
        Id=Part.NextId,SketchOnly=true,Links=doc.Links.ToList()};
    void SaveSection(){
        try{
            var next=BuildPart(Part.Steps.Append(DraftSection()));
            Push();FinishSketch(next);
            status.Text="    Скицата е запазена. Създайте друга скица или изберете Операции → Преход.";
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
    }
    void StartLoft(int index){
        var draft=index<0&&SelectingRegions&&!Reusing?EvaluateStep(DraftSection(),[]):null;
        PartStep step;
        if(index>=0)step=Part.Steps[index];
        else{
            var sources=Part.Steps.Where(IsSourceSketch).ToList();
            if(draft!=null)sources.Add(draft);
            if(sources.Count==0)return;
            LoftSection First(PartStep s)=>new(s.Id,ProfileKeys.Loop(LoftPaths(s)[0]));
            List<LoftSection> list=[];
            if(SelectingRegions)foreach(var a in ChosenAreas()){
                var source=a.Source??draft;
                if(!LoftPaths(source).Any(loop=>ProfileKeys.Loop(loop)==a.Profile)){
                    status.Text="    Изберете цял контур за прехода, без разделени области.";return;
                }
                list.Add(new(source.Id,a.Profile));
            }
            if(list.Count==0)list.AddRange(sources.TakeLast(2).Select(First));
            if(list.Count==1){
                var other=sources.LastOrDefault(s=>s.Id!=list[0].Source);
                if(other!=null)list.Insert(0,First(other));
                else list.Add(list[0]);
            }
            for(int i=1;i<list.Count;i++){
                var prev=sources.First(s=>s.Id==list[i-1].Source).Plane;
                var cur=sources.First(s=>s.Id==list[i].Source).Plane;
                if(Math.Abs(prev.N.Dot(cur.N))>.999999&&Math.Abs(prev.Distance(cur.Origin))<.00001)
                    list[i]=list[i] with{Offset=list[i-1].Offset+30};
            }
            step=new(SketchPlane.Principal(0,1,1),1,1,[],1,false,new()){
                Id=Part.NextId+(draft==null?0:1),Operation=BodyMode.New,
                Form=new("Loft",null,0,0,list.Count){Sections=list.ToArray()}};
        }
        feature=new(){Index=index,Step=step,DraftSection=draft};
        picked=over=0;choosingPlane=false;Choose(0);
        status.Text="    Преход по цели контури   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void LoftInspector(FeatureEdit e){
        var step=e.Step;
        var sections=step.Form.Sections.ToList();
        var sources=Part.Steps.Take(e.Index<0?Part.Steps.Count:e.Index).Where(IsSourceSketch).ToList();
        if(e.DraftSection!=null)sources.Add(e.DraftSection);
        var choices=new List<(LoftSection Section,string Name)>();
        foreach(var s in sources){
            int number=0;
            foreach(var loop in LoftPaths(s)){
                number++;
                var key=ProfileKeys.Loop(loop);
                var item=s.Items.FirstOrDefault(o=>key==$"{TypeOf(o)}.{o.GetValueOrDefault("uid",-1)}");
                var name=key=="frame"?"Рамка":item==null?"Контур":ShapeName(item);
                choices.Add((new(s.Id,key),$"D{s.Id} · {name}"+(key=="frame"?"":" "+number)));
            }
        }
        right.Controls.Add(Title("Преход (Loft)",218,14));
        PartNote("Изберете цели контури по ред. Отстоянието е в мм по нормалата на всяка скица.",80);
        void Change(){
            featureTimer.Stop();e.Apply.Enabled=false;featureTimer.Start();
        }
        var offsets=new List<TextBox>();
        bool ReadOffsets(){
            for(int i=0;i<sections.Count;i++){
                if(!Parse(offsets[i].Text,out var d)||!double.IsFinite(d))return false;
                sections[i]=sections[i] with{Offset=d};
            }
            return true;
        }
        void Rebuild(Action change){
            if(!ReadOffsets()){e.Note.Text="Проверете отстоянията.";return;}
            change();featureTimer.Stop();
            e.Step=e.Step with{Form=e.Step.Form with{Sections=sections.ToArray(),Count=sections.Count}};
            PanelFields();
        }
        for(int i=0;i<sections.Count;i++){
            int n=i;
            var field=new ComboBox{Width=214,Font=Ui(15),DropDownStyle=ComboBoxStyle.DropDownList};
            field.Items.AddRange(choices.Select(c=>c.Name).ToArray());
            field.SelectedIndex=choices.FindIndex(c=>c.Section==sections[n] with{Offset=0});
            field.SelectedIndexChanged+=(_,_)=>{
                sections[n]=choices[field.SelectedIndex].Section with{Offset=sections[n].Offset};Change();
            };
            right.Controls.Add(field);
            var row=new Surface{Width=216,Height=37};
            var input=new TextBox{Text=DepthText(sections[i].Offset),AccessibleName=$"Отстояние {i+1} (мм)"};
            offsets.Add(input);input.TextChanged+=(_,_)=>Change();
            row.Controls.Add(new InputFrame(input,"мм",119));
            var up=ActionButton("↑","",42,()=>Rebuild(()=>(sections[n],sections[n-1])=(sections[n-1],sections[n])));
            up.Enabled=n>0;up.Bounds=new(124,0,42,35);help.SetToolTip(up,"Премести нагоре");
            var remove=ActionButton("×","",42,()=>Rebuild(()=>sections.RemoveAt(n)));
            remove.Enabled=sections.Count>2;remove.Bounds=new(169,0,42,35);help.SetToolTip(remove,"Премахни профила");
            row.Controls.AddRange([up,remove]);right.Controls.Add(row);
        }
        e.Amount=offsets[^1];
        right.Controls.Add(ActionButton("+ Добави профил","",214,()=>Rebuild(()=>sections.Add(sections[^1] with{Offset=sections[^1].Offset+30}))));
        var ruled=new CheckBox{Width=216,Height=32,Text="Прави участъци",Checked=step.Form.Ruled,Font=Ui(14)};
        ruled.CheckedChanged+=(_,_)=>{e.Step=e.Step with{Form=e.Step.Form with{Ruled=ruled.Checked}};Change();};
        right.Controls.Add(ruled);
        BodyMode[] modes=body.Bodies.Count==0?[BodyMode.New]:[BodyMode.New,BodyMode.Join,BodyMode.Cut,BodyMode.Intersect];
        var mode=new ComboBox{Width=214,Font=Ui(15),DropDownStyle=ComboBoxStyle.DropDownList};
        mode.Items.AddRange(modes.Select(ModeName).ToArray());mode.SelectedIndex=Array.IndexOf(modes,step.Mode);
        mode.SelectedIndexChanged+=(_,_)=>{e.Step=e.Step with{Operation=modes[mode.SelectedIndex],Cut=false};Change();};
        right.Controls.Add(mode);
        e.Note=Caption("",218,76);right.Controls.Add(e.Note);
        e.Apply=ActionButton("Приложи","\uE73E",216,()=>EndForm(true),true);right.Controls.Add(e.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",216,()=>EndForm(false)));
        e.Update=()=>{
            featureTimer.Stop();e.Preview=null;
            try{
                if(!ReadOffsets())throw new InvalidOperationException("Проверете отстоянията.");
                var next=e.Step with{Form=e.Step.Form with{Sections=sections.ToArray()}};
                var steps=Part.Steps.ToList();
                if(e.DraftSection!=null)steps.Add(e.DraftSection);
                if(e.Index<0)steps.Add(next);else steps[e.Index]=next;
                e.Preview=BuildPart(steps);
                e.Note.ForeColor=muted;e.Note.Text=$"{sections.Count} профила · Обем на модела\n{Num(e.Preview.Volume/1000)} см³";
            }catch(InvalidOperationException ex){e.Note.Text=ex.Message;e.Note.ForeColor=warning;}
            e.Apply.Enabled=e.Preview!=null;view.Invalidate();
        };
        e.Update();
    }
}
