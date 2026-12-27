using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    readonly HashSet<int> conflicts=[];
    SoftButton freedomButton;
    bool inferLinks=true;
    int? constraintStamp;
    HashSet<int> mobile=[];
    int degrees;
    void ShowConflict(HashSet<int> ids,List<SketchRelation> links){
        conflicts.Clear();conflicts.UnionWith(ids);
        foreach(var l in links.Where(l=>ids.Any(l.Uses))){
            conflicts.Add(l.A);if(l.B>=0)conflicts.Add(l.B);if(l.Axis>=0)conflicts.Add(l.Axis);
        }
        constraintStamp=null;view.Invalidate();
    }
    void InitFreedom(){
        freedomButton=ActionButton("","",223,ConstraintMenu,false,false);
        freedomButton.Name="freedom";freedomButton.Dock=DockStyle.Right;
        freedomButton.Font=Ui(13,true);
        help.SetToolTip(freedomButton,"Свободни степени на скицата · Цветове и автоматични зависимости");
    }
    void ConstraintMenu(){
        var menu=new ContextMenuStrip{Font=Ui(14)};
        var toggle=new ToolStripMenuItem("Автоматични зависимости"){Checked=inferLinks};
        toggle.Click+=(_,_)=>{inferLinks=!inferLinks;constraintStamp=null;view.Invalidate();};
        menu.Items.Add(toggle);
        menu.Items.Add("Разпознай в цялата скица",null,(_,_)=>InferAll());
        menu.Items.Add(new ToolStripSeparator());
        void Legend(string label,Color c)=>menu.Items.Add(new ToolStripMenuItem("●   "+label){ForeColor=c});
        Legend("Свободна геометрия",blue);Legend("Напълно определена",Color.Black);
        Legend("Проекция",projectionInk);Legend("Конфликт",warning);Legend("Избор",selectionInk);
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(freedomButton,Point.Empty,ToolStripDropDownDirection.AboveRight);
    }
    static readonly Color projectionInk=Color.FromArgb(134,61,195),selectionInk=Color.FromArgb(0,132,78);
    Color SketchInk(Item o,int index,bool active)=>conflicts.Contains(index)?warning:active?selectionInk:
        Projected(o)?projectionInk:mobile.Contains(index)?blue:Color.Black;
    void UpdateFreedom(){
        var hash=new HashCode();
        foreach(var o in doc.list){
            hash.Add(o);
            foreach(var pair in o){hash.Add(pair.Key);hash.Add(pair.Value);}
        }
        foreach(var l in doc.Links)hash.Add(l);
        hash.Add(Part?.EditIndex);hash.Add(Part?.NextId);hash.Add(conflicts.Count);
        int stamp=hash.ToHashCode();
        if(constraintStamp==stamp)return;
        constraintStamp=stamp;
        bool Held(int i,string key)=>Part?.Editing==true&&doc.list[i].ContainsKey("uid")&&
            Part.Steps[StepCount].Expressions.ContainsKey(ItemKey(doc.list[i],key));
        try{
            var matrix=new ConstraintMatrix(doc.list,doc.Links,Held);
            mobile=matrix.Mobile;degrees=matrix.Freedom;
        }catch(InvalidOperationException){
            mobile=[];degrees=0;foreach(var l in doc.Links)conflicts.Add(l.A);
        }
        string name=Part==null?"Скица":$"Скица D{(Part.Editing?Part.Steps[StepCount].Id:Part.NextId)}";
        var text=conflicts.Count>0?"Конфликт":degrees==0&&doc.list.Count>0?"Определена":degrees==1?"1 свободна степен":degrees+" свободни степени";
        freedomButton.Text=$"{name} · {text} ▾";
        freedomButton.ForeColor=conflicts.Count>0?warning:degrees==0?navy:blue;
        freedomButton.Invalidate();
    }
    void PinPanel(int i,Item o){
        if(i<0||Locked(o)||TypeOf(o) is not (1 or 4 or 5 or 6))return;
        var button=ActionButton("Фиксирай размер ▾","",218,()=>{
            var menu=new ContextMenuStrip{Font=Ui(14)};
            for(int j=0;j<pinKeys.Length;j++){
                int k=j;
                if(!o.TryGetValue(pinKeys[k],out var value))continue;
                var pin=doc.Links.FirstOrDefault(l=>l.Kind=="pin"&&l.A==i&&l.Ends==k);
                var entry=new ToolStripMenuItem($"{pinNames[k]}   ·   {Num(value)} мм"){Checked=pin!=null};
                entry.Click+=(_,_)=>{
                    Push();
                    if(pin!=null)doc.Links.Remove(pin);
                    else doc.Links.Add(new("pin",i,Ends:k,Value:value));
                    Choose(0,i);
                };
                menu.Items.Add(entry);
            }
            menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(Cursor.Position);
        },false,false);
        button.Name="pinDimension";right.Controls.Add(button);
    }
    void LimitDrag(IEnumerable<int> ids,ref double dx,ref double dy){
        foreach(int i in ids){
            foreach(var pin in doc.Links.Where(l=>l.Kind=="pin"&&l.A==i)){
                if(pin.Ends is 0 or 2)dx=0;
                if(pin.Ends is 1 or 3)dy=0;
            }
        }
    }
    static IEnumerable<SketchRelation> Recognize(List<Item> items,int i,double tolerance){
        var o=items[i];int type=TypeOf(o);
        if(Locked(o)||type is not (1 or 4 or 6))yield break;
        if(type==6){
            var v=VectorOf(o);
            if(v.Length()<1e-6)yield break;
            double eps=Math.Min(tolerance,v.Length()*.025);
            if(Math.Abs(v.Y)<=eps)yield return new("horizontal",i);
            else if(Math.Abs(v.X)<=eps)yield return new("vertical",i);
        }
        var axes=Enumerable.Range(0,items.Count).Where(k=>k!=i&&TypeOf(items[k])==6&&
            items[k].GetValueOrDefault("guide")==1&&VectorOf(items[k]).Length()>1e-6).ToArray();
        for(int j=0;j<i;j++){
            var a=items[j];int t=TypeOf(a);
            if(t is not (1 or 4 or 6)||t==6&&VectorOf(a).Length()<1e-6)continue;
            if(type==6||t==6){
                int ends=Enumerable.Range(0,4).MinBy(k=>(Pos(a,(k&1)!=0)-Pos(o,(k&2)!=0)).Length());
                if((Pos(a,(ends&1)!=0)-Pos(o,(ends&2)!=0)).Length()<=tolerance)
                    yield return new("joint",j,i,Ends:ends);
            }else if(type==1&&t==1&&(Pos(a)-Pos(o)).Length()<=tolerance)
                yield return new("center",j,i);
            if(type==1&&t is 1 or 6||type==6&&t==1){
                var touch=new SketchRelation("touch",j,i);
                bool within=true;
                if(type==6||t==6){
                    var line=t==6?a:o;
                    var v=VectorOf(line);
                    double p=(Pos(t==6?o:a)-Pos(line)).Dot(v)/v.Dot(v);
                    within=p>=0&&p<=1;
                }
                if(within&&Math.Abs(Residual(items,touch)[0])<=tolerance)yield return touch;
            }
            if(type!=t)continue;
            foreach(int k in axes){
                if(k==j)continue;
                var mirror=new SketchRelation("mirror",j,i,k);
                if((Pos(a)-Pos(o)).Length()>tolerance*2&&Residual(items,mirror).All(r=>Math.Abs(r)<=tolerance))
                    yield return mirror;
            }
        }
    }
    int Infer(int i,double tolerance,bool save){
        var links=doc.Links.ToList();
        var trial=CopyItems(doc.list);
        int count=0;
        foreach(var link in Recognize(doc.list,i,tolerance)){
            if(links.Contains(link)||links.Any(l=>l.Kind==link.Kind&&l.A==link.B&&l.B==link.A))continue;
            var attempt=CopyItems(trial);
            links.Add(link);
            try{
                SolveLinks(attempt,links,Enumerable.Range(0,attempt.Count).Where(j=>j!=i));
                if(Variables(attempt[i]).Any(k=>Math.Abs(attempt[i][k]-doc.list[i][k])>tolerance*2+.00001))
                    throw new InvalidOperationException();
                trial=attempt;count++;
            }catch(InvalidOperationException){links.RemoveAt(links.Count-1);}
        }
        if(count==0)return 0;
        if(save)Push();
        doc.Links=links;
        foreach(var pair in trial[i])doc.list[i][pair.Key]=pair.Value;
        return count;
    }
    void InferAll(){
        var found=doc.Links.ToHashSet();
        var added=new List<SketchRelation>();
        for(int i=0;i<doc.list.Count;i++)
            foreach(var link in Recognize(doc.list,i,1e-8)){
                if(found.Contains(link)||Math.Abs(ErrorNorm(doc.list,[link]))>1e-18)continue;
                if(link.B>=0&&found.Contains(link with{A=link.B,B=link.A,Ends=(link.Ends&1)*2+(link.Ends&2)/2}))continue;
                found.Add(link);added.Add(link);
            }
        int total=added.Count;
        if(total>0){Push();doc.Links.AddRange(added);}
        Choose(0,sel,group);status.Text=$"    Добавени зависимости   ·   {total}";
    }
    void InferNew(){
        if(!inferLinks||sel<0||drawTool is not (1 or 4 or 6)||!moved||(ModifierKeys&Keys.Alt)!=0)return;
        int start=doc.Links.Count;
        if(Infer(sel,Math.Min(.5,3/scale),false)>0)
            status.Text="    Автоматично   ·   "+string.Join(", ",doc.Links.Skip(start).Select(l=>l.Title));
    }
}
