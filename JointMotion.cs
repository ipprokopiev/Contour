partial class Contour {
    void JointMotionControls(Component c){
        var s=jointMode;
        s.Move=null;
        var travel=c.Joint.Travel;
        var mode=new ComboBox{Name="jointKind",AccessibleName="Тип връзка",Width=216,Font=Ui(15),
            DropDownStyle=ComboBoxStyle.DropDownList};
        mode.Items.Add("Фиксирана");
        foreach(var kind in Enum.GetValues<TravelKind>())mode.Items.Add(new JointTravel(kind,0,1).Name());
        mode.SelectedIndex=travel==null?0:(int)travel.Kind+1;
        mode.Enabled=c.Joint.Moving.Radius==0||c.Joint.Target.Radius>0;
        mode.SelectedIndexChanged+=(_,_)=>{
            if(mode.SelectedIndex<0||s!=jointMode)return;
            var current=s.Candidate;
            s.Axis=0;
            current=current with{Joint=current.Joint with{U=0,V=0}};
            var next=mode.SelectedIndex==0?null:JointTravel.Create((TravelKind)(mode.SelectedIndex-1),current);
            PreviewJoint(current with{Joint=current.Joint with{Travel=next}});
        };
        right.Controls.Add(mode);
        var info=Caption("",216,44);
        void ShowValues(){
            var current=s.Candidate;
            info.Text=$"{Num(current.Gap)} мм    ·    {Num(current.Joint.Twist)}°\nПосока   {(current.Joint.Flip?"обърната":"основна")}";
        }
        ShowValues();right.Controls.Add(info);
        if(travel==null)return;
        void SetTravel(JointTravel t){
            var current=s.Candidate;
            PreviewJoint(current with{Joint=current.Joint with{Travel=t}});
        }
        void Button(string caption,Action run)=>right.Controls.Add(ActionButton(caption,"",216,run,false,false));
        if(travel.Kind is TravelKind.Planar or TravelKind.Slot or TravelKind.Ball or TravelKind.Screw){
            Button("Отстояние по нормалата…",()=>{
                var current=s.Candidate;
                var a=Ask("Отстояние",["Разстояние (мм)"],[current.Gap],_=>true,"Измерва се по локалната ос на опората.");
                if(a!=null)PreviewJoint(current with{Gap=a[0]});
            });
        }
        if(travel.Kind==TravelKind.Screw){
            Button($"Ход   {Num(travel.Pitch)} мм/об.",()=>{
                var v=Ask("Винтова предавка",["Ход (мм/оборот)"],[travel.Pitch],a=>a[0]!=0,
                    "Отрицателна стойност обръща посоката. Текущото положение се запазва.");
                if(v!=null)SetTravel(travel with{Pitch=v[0]});
            });
        }
        if(travel.Kind is TravelKind.Planar or TravelKind.Slot){
            Button($"Посока на X   {Num(travel.Bearing)}°",()=>{
                var v=Ask("Посока на движение",["Посока (°)"],[travel.Bearing],a=>true,
                    "Ъгъл спрямо локалната ос X на опората. За канал задайте краищата му чрез „Граници“.");
                if(v!=null)SetTravel(travel with{Bearing=v[0]});
            });
        }
        int axis=s.Axis=Math.Clamp(s.Axis,0,travel.Count()-1);
        if(travel.Count()>1){
            var selector=new ComboBox{Name="motionAxis",AccessibleName="Движение",Width=216,Font=Ui(15),DropDownStyle=ComboBoxStyle.DropDownList};
            for(int i=0;i<travel.Count();i++)selector.Items.Add(travel.Label(i));
            selector.SelectedIndex=axis;
            selector.SelectedIndexChanged+=(_,_)=>{
                if(selector.SelectedIndex<0||s!=jointMode)return;
                s.Axis=selector.SelectedIndex;PanelFields();
            };
            right.Controls.Add(selector);
        }
        var range=travel.Range(axis);
        bool rotate=travel.Rotary(axis);
        string unit=rotate?"°":" мм";
        bool driven=travel.Drive?.Output==axis;
        const int steps=10000;
        int Tick(double value)=>(int)Math.Round(Math.Clamp((value-range.Min)/(range.Max-range.Min),0,1)*steps);
        var valueLabel=Caption("",216);
        void ShowPosition(){
            valueLabel.Text=travel.Label(axis)+"   "+Num(travel.Position(s.Candidate,axis))+unit;
        }
        ShowPosition();right.Controls.Add(valueLabel);
        var bar=new TrackBar{Name="jointPosition",AccessibleName=travel.Label(axis),Width=216,AutoSize=false,Height=32,
            Minimum=0,Maximum=steps,SmallChange=10,LargeChange=500,Value=Tick(travel.Position(c,axis)),
            TickStyle=TickStyle.None,BackColor=right.BackColor,Enabled=!driven};
        if(!driven)s.Move=value=>{
            var next=travel.At(s.Candidate,value,axis);
            if(next==s.Candidate)return;
            PreviewJoint(next,true);
            bar.Value=Tick(travel.Position(s.Candidate,axis));ShowValues();ShowPosition();
        };
        bar.Scroll+=(_,_)=>s.Move?.Invoke(bar.Value==steps?range.Max:range.Min+(range.Max-range.Min)*bar.Value/steps);
        right.Controls.Add(bar);
        var stop=new CheckBox{Text="Спирай при контакт",Font=Ui(14,true),Width=216,Height=27,Checked=s.StopAtContact};
        stop.CheckedChanged+=(_,_)=>s.StopAtContact=stop.Checked;
        right.Controls.Add(stop);
        var limits=ActionButton($"Граници   {Num(range.Min)}{unit} … {Num(range.Max)}{unit}","",216,()=>{
            var current=s.Candidate;
            double pos=travel.Position(current,axis);
            var v=Ask("Граници на движение",[$"Минимум ({unit.Trim()})",$"Максимум ({unit.Trim()})",travel.Label(axis)+" ("+unit.Trim()+")"],
                [range.Min,range.Max,pos],a=>a[0]<a[1]&&a[2]>=a[0]&&a[2]<=a[1]&&(!driven||a[0]<=pos&&pos<=a[1]),
                driven?"Положението се задава от водещата връзка. Диапазонът трябва да включва текущото положение.":
                "Минимумът трябва да е под максимума. Въведете положение в този диапазон.");
            if(v==null)return;
            var updated=travel.WithRange(axis,new(v[0],v[1]));
            PreviewJoint(updated.At(current with{Joint=current.Joint with{Travel=updated}},driven?pos:v[2],axis));
        },false,false);
        limits.Name="jointLimits";right.Controls.Add(limits);
        if(travel.Drive is {} drive){
            PartNote((drive.Gear()?$"Зъби   {drive.TeethIn} / {drive.TeethOut}":"Свързано движение")+
                $"   ·   №{drive.Source}\n{travel.Label(drive.Output)}   × {PressNumber(drive.Ratio)}",55);
            Button("Откачи предавката",()=>SetTravel(travel with{Drive=null}));
        }else{
            void Link(bool gear){
                var button=ActionButton(gear?"Зъбна предавка…":"Свържи движение…","",216,()=>ChooseDrive(gear,axis,SetTravel),false,false);
                right.Controls.Add(button);
            }
            if(travel.Axis(axis)==MotionAxis.Twist)Link(true);
            Link(false);
        }
    }

    void ChooseDrive(bool gear,int output,Action<JointTravel> apply){
        var s=jointMode;
        var current=s.Candidate;
        var travel=current.Joint.Travel;
        var menu=new ContextMenuStrip{Font=Ui(14)};
        for(int i=0;i<s.Id-1;i++){
            int id=i+1;
            var source=Parts[i];
            if(source.Joint?.Travel is not {} input)continue;
            for(int k=0;k<input.Count();k++){
                int axis=k;
                if(gear&&input.Axis(axis)!=MotionAxis.Twist)continue;
                menu.Items.Add($"№{id}  {source.Name}  ·  {input.Label(axis)}",null,(_,_)=>{
                    if(jointMode!=s)return;
                    double ratio;int teethIn=0,teethOut=0;
                    if(gear){
                        var a=Ask("Зъбна предавка",["Водещо (зъби)","Водено (зъби)","Посока (−1 / 1)"],[20,40,-1],
                            v=>v[0]>=1&&v[1]>=1&&v[0]%1==0&&v[1]%1==0&&Math.Abs(v[2])==1,
                            "Изберете −1 за противоположни или 1 за еднакви посоки спрямо локалните оси.");
                        if(a==null)return;
                        teethIn=(int)a[0];teethOut=(int)a[1];ratio=a[2]*a[0]/a[1];
                    }else{
                        string from=input.Rotary(axis)?"°":"мм",to=travel.Rotary(output)?"°":"мм";
                        var a=Ask("Свързано движение",[$"Вход ({from})",$"Изход ({to})"],[1,1],
                            v=>v[0]!=0&&v[1]!=0&&double.IsFinite(v[1]/v[0]),
                            "Колко да се движи воденият детайл при зададения вход. Отрицателен изход обръща посоката.");
                        if(a==null)return;
                        ratio=a[1]/a[0];
                    }
                    apply(travel with{Drive=new(id,axis,output,ratio,input.Position(source,axis),travel.Position(current,output),teethIn,teethOut)});
                });
            }
        }
        if(menu.Items.Count==0){
            menu.Dispose();status.Text=gear?"    Първо задайте въртяща връзка на по-ранен детайл.":"    Първо задайте подвижна връзка на по-ранен детайл.";return;
        }
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }
}
