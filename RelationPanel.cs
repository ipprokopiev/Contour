partial class Contour {
    void LinkPanel(bool add){
        var ids=CurrentMarks();
        if(ids.Count==0)return;
        var rows=doc.Links.Where(l=>ids.Any(l.Uses)).ToArray();
        if(!add){
            if(rows.Length==0)return;
            right.Controls.Add(Caption("Активни зависимости   ·   "+rows.Length,218));
            foreach(var l in rows){
                string text=l.Title+"   "+(l.A+1)+(l.B<0?"":" ↔ "+(l.B+1))+(l.Axis<0?"":" / "+(l.Axis+1));
                if(l.Kind=="pin")text=pinNames[l.Ends]+"   ·   "+Num(l.Value)+" мм";
                var row=new Surface{Width=218,Height=36,Margin=new Padding(3,0,3,1)};
                if(l.Kind=="pin"&&!Locked(doc.list[l.A])){
                    var edit=ActionButton(text,"\uE70F",177,()=>{
                        var value=Ask("Фиксиран размер",[pinNames[l.Ends]+" (мм)"],[l.Value],v=>l.Ends<4||v[0]>0);
                        if(value==null)return;
                        var next=doc.Links.Select(k=>k==l?k with{Value=value[0]}:k).ToList();
                        var trial=CopyItems(doc.list);
                        trial[l.A][pinKeys[l.Ends]]=value[0];
                        if(ResolveSketch(trial,next,[l.A],true))Choose(0,sel,group);
                    });
                    edit.Height=35;row.Controls.Add(edit);
                }else if(l.Kind is "distance" or "angle"){
                    bool angle=l.Kind=="angle";
                    var edit=ActionButton($"{l.A+1} ↔ {l.B+1}   ·   {Num(l.Value)}"+(angle?"°":" мм"),"\uE70F",177,()=>{
                        var value=Ask(l.Title,[angle?"Насочен ъгъл (°)":"Разстояние (мм)"],[l.Value],
                            v=>angle?Math.Abs(v[0])<=360:v[0]>=0);
                        if(value==null)return;
                        var next=doc.Links.Select(k=>k==l?k with{Value=value[0]}:k).ToList();
                        if(ResolveSketch(CopyItems(doc.list),next,[l.A],true))Choose(0,sel,group);
                    });
                    edit.Height=35;help.SetToolTip(edit,"Редактирай "+text);row.Controls.Add(edit);
                }else{
                    var label=Caption(text,180,35);label.Font=Ui(13,true);
                    help.SetToolTip(label,text);row.Controls.Add(label);
                }
                var remove=ActionButton("","\uE711",36,()=>{
                    Push();doc.Links.Remove(l);Choose(0,sel,group);
                });
                remove.Bounds=new(180,0,36,35);remove.AccessibleName="Премахни "+text;
                help.SetToolTip(remove,remove.AccessibleName);row.Controls.Add(remove);
                right.Controls.Add(row);
            }
            return;
        }
        int a=ids[0],b=ids.Count>1?ids[1]:-1;
        var source=doc.list[a];
        int t=TypeOf(source);
        List<SketchRelation> options=[];
        if(ids.Count==1&&t==6){
            options.Add(new("horizontal",a));options.Add(new("vertical",a));
        }
        if(ids.Count>1&&SameKind&&t is 1 or 4 or 5 or 6)options.Add(new("equal",a,b));
        if(ids.Count>1&&ids.All(i=>TypeOf(doc.list[i])==6)){
            options.Add(new("parallel",a,b));options.Add(new("normal",a,b));
        }
        if(ids.Count>1&&ids.All(i=>TypeOf(doc.list[i])==1))options.Add(new("center",a,b));
        if(ids.Count==2){
            var other=doc.list[b];int second=TypeOf(other);
            if(t==6&&second==6)options.Add(new("angle",a,b));
            if(t is 1 or 6&&second is 1 or 6&&(t==1||second==1))options.Add(new("touch",a,b));
            if(t is 1 or 4 or 5 or 6&&second is 1 or 4 or 5 or 6){
                if(t==6||second==6){
                    int ends=Enumerable.Range(0,4).MinBy(k=>(Pos(source,(k&1)!=0)-Pos(other,(k&2)!=0)).Length());
                    options.Add(new("joint",a,b,Ends:ends));options.Add(new("middle",a,b));
                }
                options.Add(new("distance",a,b));
            }
        }
        if(ids.Count==3&&TypeOf(doc.list[ids[2]])==6&&t==TypeOf(doc.list[b])&&t is 1 or 4 or 6)
            options.Add(new("mirror",a,b,ids[2]));
        if(options.Count==0)return;
        var button=ActionButton("Добави зависимост","\uE71B",218,()=>{
            var menu=new ContextMenuStrip{Font=Ui(14)};
            foreach(var option in options){
                var l=option;
                var entry=menu.Items.Add(l.Title,null,(_,_)=>AddLink(l));
                entry.ToolTipText=l.Kind switch{
                    "mirror"=>"Третият избран елемент е оста на симетрия.",
                    "distance"=>"Между центровете или началата на линиите.",
                    "joint"=>"Свързва най-близките краища или центрове.",
                    "touch"=>"Външно допиране на кръгове или допиране до права.",
                    _=>"Запазва връзката при редакция."};
            }
            menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
            menu.Show(System.Windows.Forms.Cursor.Position);
        },false,false);
        button.Name="addRelation";right.Controls.Add(button);
    }
    void AddLink(SketchRelation l){
        if(l.Kind is "angle" or "distance"){
            bool angle=l.Kind=="angle";
            var size=Ask(l.Title,[angle?"Насочен ъгъл (°)":"Разстояние (мм)"],
                [angle?45:(Pos(doc.list[l.A])-Pos(doc.list[l.B])).Length()],
                v=>angle?Math.Abs(v[0])<=360:v[0]>=0);
            if(size==null)return;
            l=l with{Value=size[0]};
        }
        var links=doc.Links.ToList();
        IEnumerable<int> others=l.Kind is "equal" or "center" or "parallel" or "normal"?CurrentMarks().Skip(1):[l.B];
        foreach(var i in others){
            var next=l with{B=i};
            if(!links.Contains(next))links.Add(next);
        }
        if(links.Count==doc.Links.Count){status.Text="    Зависимостта вече е добавена.";return;}
        if(!ResolveSketch(CopyItems(doc.list),links,[l.A],true))return;
        Choose(0,sel,group);
        status.Text="    "+l.Title+"   ·   Връзката се запазва при редакция.";
    }
}
