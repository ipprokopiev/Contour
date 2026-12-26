partial class Contour {
    void JointMotionControls(Component c){
        var s=jointMode;
        var travel=c.Joint.Travel;
        var mode=new ComboBox{Name="jointKind",AccessibleName="Тип връзка",Width=216,Font=Ui(15),
            DropDownStyle=ComboBoxStyle.DropDownList};
        mode.Items.AddRange(["Фиксирана","Панта / въртяща ос","Плъзгач"]);
        mode.SelectedIndex=travel==null?0:travel.Kind==TravelKind.Revolute?1:2;
        mode.SelectedIndexChanged+=(_,_)=>{
            if(mode.SelectedIndex<0||s!=jointMode)return;
            var current=s.Candidate;
            JointTravel next=null;
            if(mode.SelectedIndex>0){
                bool turn=mode.SelectedIndex==1;
                double center=turn?current.Joint.Twist:current.Gap;
                double radius=turn?180:50;
                next=new(turn?TravelKind.Revolute:TravelKind.Slider,Math.Max(-1e8,center-radius),Math.Min(1e8,center+radius));
            }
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
        bool rotate=travel.Kind==TravelKind.Revolute;
        string unit=rotate?"°":" мм";
        const int steps=10000;
        int Tick(double value)=>(int)Math.Round(Math.Clamp((value-travel.Min)/(travel.Max-travel.Min),0,1)*steps);
        var bar=new TrackBar{Name="jointPosition",AccessibleName=rotate?"Ъгъл":"Отстояние",Width=216,AutoSize=false,Height=32,
            Minimum=0,Maximum=steps,SmallChange=10,LargeChange=500,Value=Tick(travel.Position(c)),
            TickStyle=TickStyle.None,BackColor=right.BackColor};
        s.Move=value=>{
            var next=travel.At(s.Candidate,value);
            if(next==s.Candidate)return;
            PreviewJoint(next,true);
            bar.Value=Tick(travel.Position(s.Candidate));ShowValues();
        };
        bar.Scroll+=(_,_)=>s.Move(bar.Value==steps?travel.Max:travel.Min+(travel.Max-travel.Min)*bar.Value/steps);
        right.Controls.Add(bar);
        var stop=new CheckBox{Text="Спирай при контакт",Font=Ui(14,true),Width=216,Height=27,Checked=s.StopAtContact};
        stop.CheckedChanged+=(_,_)=>s.StopAtContact=stop.Checked;
        right.Controls.Add(stop);
        var limits=ActionButton($"Граници   {Num(travel.Min)}{unit} … {Num(travel.Max)}{unit}","",216,()=>{
            var current=s.Candidate;
            var v=Ask("Граници на движение",[$"Минимум ({unit.Trim()})",$"Максимум ({unit.Trim()})",rotate?"Ъгъл (°)":"Отстояние (мм)"],
                [travel.Min,travel.Max,travel.Position(current)],a=>a[0]<a[1]&&a[2]>=a[0]&&a[2]<=a[1],
                "Минимумът трябва да е под максимума. Въведете положение в този диапазон.");
            if(v==null)return;
            var updated=travel with{Min=v[0],Max=v[1]};
            PreviewJoint(updated.At(current with{Joint=current.Joint with{Travel=updated}},v[2]));
        },false,false);
        limits.Name="jointLimits";right.Controls.Add(limits);
    }
}
