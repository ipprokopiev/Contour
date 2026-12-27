using Item=System.Collections.Generic.Dictionary<string,double>;

record SketchRelation(string Kind,int A,int B=-1,int Axis=-1,double Value=0,int Ends=0){
    public bool Uses(int i)=>i>=0&&(A==i||B==i||Axis==i);
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title=>Kind switch{
        "pin"=>"Фиксиран размер",
        "equal"=>"Равни размери","parallel"=>"Успоредност","normal"=>"Перпендикулярност",
        "center"=>"Концентричност","touch"=>"Допиране","mirror"=>"Симетрия",
        "horizontal"=>"Хоризонтална","vertical"=>"Вертикална","joint"=>"Съвпадение",
        "middle"=>"Средна точка","distance"=>"Разстояние","angle"=>"Ъгъл",
        _=>throw new InvalidOperationException("Непозната зависимост.")};
}

partial class Contour {
    static bool IsGuide(List<Item> items,List<SketchRelation> links,int i){
        if(i<0||links==null||!links.Any(l=>l.Axis==i&&l.Kind=="mirror"))return false;
        // A line already connected at both ends can still bound a closed profile.
        bool Connected(P3 p)=>items.Any(o=>o!=items[i]&&TypeOf(o)==6&&
            ((Pos(o)-p).Length()<.001||(Pos(o,true)-p).Length()<.001));
        return !Connected(Pos(items[i]))||!Connected(Pos(items[i],true));
    }
    static P3 Pos(Item o,bool end=false)=>TypeOf(o) switch{
        4=>new(o["x"]+o["w"]/2,o["y"]+o["h"]/2,0),
        6 when end=>new(o["x2"],o["y2"],0),
        _=>new(o["x"],o["y"],0)};
    static P3 VectorOf(Item o)=>Pos(o,true)-Pos(o);
    static P3 Perp(P3 v)=>new(-v.Y,v.X,0);
    static P3 UnitOf(P3 v)=>v.Length()<1e-10?throw new InvalidOperationException("Линия с нулева дължина."):v.Unit();
    static void PropagateLinks(List<Item> items,List<SketchRelation> links,IEnumerable<int> drivers){
        if(links==null||links.Count==0)return;
        // Solve outwards from the edited elements. Locked geometry is never moved.
        var fixedIds=drivers.ToHashSet();
        var rank=Enumerable.Repeat(int.MaxValue,items.Count).ToArray();
        foreach(var i in fixedIds)rank[i]=0;
        for(int i=0;i<items.Count;i++)if(Locked(items[i]))rank[i]=-1;
        for(int pass=0;pass<items.Count;pass++){
            bool changed=false;
            foreach(var l in links){
                if(l.B<0)continue;
                int a=l.A,b=l.B;
                if(rank[a]>rank[b])(a,b)=(b,a);
                if(rank[a]!=int.MaxValue&&rank[b]>rank[a]+1){rank[b]=rank[a]+1;changed=true;}
            }
            if(!changed)break;
        }
        var order=links.OrderBy(l=>l.B<0?-2:Math.Min(rank[l.A],rank[l.B])).ToArray();
        SketchRelation conflict=null;
        for(int pass=0;pass<32;pass++){
            conflict=null;
            foreach(var l in order){
                int a=l.A,b=l.B;
                bool flip=b>=0&&rank[b]<rank[a];
                if(flip)(a,b)=(b,a);
                if(b<0)b=a;
                var src=items[a];var dst=items[b];
                bool CanChange()=>!Locked(dst)&&(!fixedIds.Contains(b)||a==b);
                void Set(string key,double value){
                    if(!double.IsFinite(value)||Math.Abs(value)>1e8)throw new InvalidOperationException("Недопустим размер.");
                    if(Math.Abs(dst[key]-value)<1e-8)return;
                    conflict=l;
                    if(CanChange())dst[key]=value;
                }
                void Translate(P3 delta){
                    foreach(string k in new[]{"x","y","x2","y2"})
                        if(dst.ContainsKey(k))Set(k,dst[k]+(k[0]=='x'?delta.X:delta.Y));
                }
                void Line(P3 v){Set("x2",dst["x"]+v.X);Set("y2",dst["y"]+v.Y);}
                var x=Pos(src);var y=Pos(dst);
                var u=VectorOf(src);var v=VectorOf(dst);
                var delta=y-x;
                P3 direction=delta.Length()<1e-9?new(1,0,0):delta.Unit();
                switch(l.Kind){
                    case "pin":
                        if(Math.Abs(dst[pinKeys[l.Ends]]-l.Value)>1e-8)conflict=l;
                        break;
                    case "horizontal":case "vertical":{
                        bool h=l.Kind=="horizontal";
                        double len=v.Length();
                        if(len<1e-10)throw new InvalidOperationException("Линия с нулева дължина.");
                        Line(h?new(Math.CopySign(len,v.X),0,0):new(0,Math.CopySign(len,v.Y),0));break;
                    }
                    case "equal":
                        switch(TypeOf(src)){
                            case 1:Set("d",src["d"]);break;
                            case 4:Set("w",src["w"]);Set("h",src["h"]);Translate(y-Pos(dst));break;
                            case 5:Set("r",src["r"]);Set("n",src["n"]);break;
                            case 6:Line(UnitOf(v)*u.Length());break;
                        }
                        break;
                    case "center":Translate(x-y);break;
                    case "distance":Translate(direction*(l.Value-delta.Length()));break;
                    case "joint":
                        Translate(Pos(src,(l.Ends&(flip?2:1))!=0)-Pos(dst,(l.Ends&(flip?1:2))!=0));break;
                    case "middle":Translate((x+u*.5)-(y+v*.5));break;
                    case "parallel":case "normal":case "angle":{
                        var t=UnitOf(u);double angle=l.Kind=="angle"?l.Value*(flip?-1:1)*Math.PI/180:l.Kind=="normal"?Math.PI/2:0;
                        var axis=t*Math.Cos(angle)+Perp(t)*Math.Sin(angle);
                        if(l.Kind!="angle"&&axis.Dot(v)<0)axis=axis*-1;
                        Line(axis*v.Length());break;
                    }
                    case "touch":{
                        if(TypeOf(src)==1&&TypeOf(dst)==1)Translate(direction*((src["d"]+dst["d"])/2-delta.Length()));
                        else{
                            bool line=TypeOf(src)==6;
                            var normal=Perp(UnitOf(line?u:v));
                            double dist=delta.Dot(normal);
                            Translate(normal*(Math.CopySign((line?dst:src)["d"]/2,dist)-dist));
                        }
                        break;
                    }
                    case "mirror":{
                        var axis=items[l.Axis];var n=Perp(UnitOf(VectorOf(axis)));
                        P3 Reflect(P3 p)=>p-n*(2*(p-Pos(axis)).Dot(n));
                        if(TypeOf(src)==1)Set("d",src["d"]);
                        if(TypeOf(src)==4){
                            bool swap=Math.Abs(Math.Abs(n.X)-Math.Abs(n.Y))<1e-8;
                            if(!swap&&Math.Abs(n.X*n.Y)>1e-8)
                                throw new InvalidOperationException("За правоъгълник изберете хоризонтална, вертикална или диагонална ос на 45°.");
                            Set("w",src[swap?"h":"w"]);Set("h",src[swap?"w":"h"]);
                        }
                        Translate(Reflect(x)-Pos(dst));
                        if(TypeOf(src)==6)Line(Reflect(x+u)-Reflect(x));
                        break;
                    }
                }
            }
            if(conflict==null)return;
        }
        throw new InvalidOperationException($"Конфликт при „{conflict.Title}“. Проверете заключванията и другите зависимости.");
    }
    static List<Item> CopyItems(List<Item> items)=>items.Select(o=>new Item(o)).ToList();
    bool ResolveSketch(List<Item> trial,List<SketchRelation> links,IEnumerable<int> drivers,bool save){
        var ids=drivers.ToHashSet();
        try{
            bool edits=ids.Any(i=>Variables(trial[i]).Any(k=>trial[i][k]!=doc.list[i][k]));
            SolveLinks(trial,links,ids,edits?(i,k)=>ids.Contains(i)&&trial[i][k]!=doc.list[i][k]:null);
            for(int i=0;i<trial.Count;i++){
                var item=trial[i];
                if(TypeOf(item) is 4 or 5&&!Locked(item)&&new[]{"w","h","r","n"}.Any(k=>item.GetValueOrDefault(k)!=doc.list[i].GetValueOrDefault(k)))ResizeCorners(item);
            }
        }catch(InvalidOperationException ex){
            ShowConflict(ids,links);status.Text="    "+ex.Message;return false;
        }
        conflicts.Clear();
        if(save)Push();
        doc.Links=links;
        for(int i=0;i<trial.Count;i++){
            var target=doc.list[i];target.Clear();
            foreach(var pair in trial[i])target.Add(pair.Key,pair.Value);
        }
        view.Invalidate();return true;
    }
    void RemoveSketchItem(int i){
        int Shift(int j)=>j>i?j-1:j;
        doc.Links=doc.Links.Where(l=>!l.Uses(i)).Select(l=>l with{A=Shift(l.A),B=Shift(l.B),Axis=Shift(l.Axis)}).ToList();
        doc.list.RemoveAt(i);
    }
}
