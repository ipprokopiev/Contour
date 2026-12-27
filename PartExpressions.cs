using System.Globalization;
using System.Text.RegularExpressions;
using Item=System.Collections.Generic.Dictionary<string,double>;

// Small numeric grammar. No evaluation of scripts, methods or file references.
sealed class Formula(string text,Func<string,double> lookup){
    int pos,depth;
    char Current=>pos<text.Length?text[pos]:'\0';
    void Skip(){while(char.IsWhiteSpace(Current))pos++;}
    bool Eat(char c){Skip();if(Current!=c)return false;pos++;return true;}
    double Atom(){
        if(++depth>48)throw new InvalidOperationException("Прекалено дълбока формула.");
        try{
            if(Eat('-'))return -Atom();
            if(Eat('+'))return Atom();
            if(Eat('(')){
                double n=Sum();
                if(!Eat(')'))throw new InvalidOperationException("Липсва затваряща скоба.");
                return n;
            }
            int start=pos;
            if(char.IsLetter(Current)||Current=='_'){
                while(char.IsLetterOrDigit(Current)||Current=='_')pos++;
                return lookup(text[start..pos]);
            }
            while(char.IsDigit(Current)||Current is '.' or ',')pos++;
            if(!double.TryParse(text[start..pos].Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double v))
                throw new InvalidOperationException("Очаква се число или параметър.");
            return v;
        }finally{depth--;}
    }
    double Product(){
        double v=Atom();
        while(true){
            if(Eat('*'))v*=Atom();
            else if(Eat('/')){
                var b=Atom();if(b==0)throw new InvalidOperationException("Деление на нула.");v/=b;
            }else return v;
        }
    }
    double Sum(){
        double v=Product();
        while(true){if(Eat('+'))v+=Product();else if(Eat('-'))v-=Product();else return v;}
    }
    public double Read(){
        if(text==null||text.Length>512)throw new InvalidOperationException("Невалидна формула.");
        Eat('=');
        double value=Sum();Skip();
        if(pos!=text.Length||!double.IsFinite(value)||Math.Abs(value)>1e8)
            throw new InvalidOperationException($"Невалиден израз „{text}“.");
        return value;
    }
}

partial class Contour {
    static Dictionary<string,double> DimensionValues(Dictionary<string,string> parameters){
        var known=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        var rules=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var stack=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (name,expr) in parameters){
            if(!Regex.IsMatch(name,@"^[\p{L}_][\p{L}\d_]*$")||Regex.IsMatch(name,@"^[dDwWhH]\d*$")||!rules.TryAdd(name,expr))
                throw new InvalidOperationException($"Невалидно или запазено име „{name}“.");
        }
        double Find(string name){
            if(known.TryGetValue(name,out double value))return value;
            if(!rules.TryGetValue(name,out string expr))throw new InvalidOperationException($"Липсва параметър „{name}“.");
            if(stack.Count>=64||!stack.Add(name))throw new InvalidOperationException($"Циклична зависимост при „{name}“.");
            known[name]=value=new Formula(expr,Find).Read();stack.Remove(name);
            return value;
        }
        foreach(var name in rules.Keys)Find(name);
        return known;
    }
    static string ItemKey(Item o,string field)=>$"i{(int)o["uid"]}.{field}";
    static PartStep EvaluateStep(PartStep s,Dictionary<string,double> values){
        var frame=new Item(s.Frame);
        var items=s.Items.Select(o=>new Item(o)).ToList();
        int uid=items.Count==0?0:(int)items.Max(o=>o.GetValueOrDefault("uid"));
        foreach(var o in items)if(!o.ContainsKey("uid"))o["uid"]=++uid;
        double Lookup(string key)=>values.TryGetValue(key,out double v)?v:
            throw new InvalidOperationException($"„{key}“ липсва или сочи към следваща операция.");
        double Eval(string key,double literal)=>s.Expressions.TryGetValue(key,out var expr)?new Formula(expr,Lookup).Read():literal;
        values.Remove("W");values.Remove("H");
        double w=frame["w"]=values["W"]=Eval("w",s.Width);
        double h=frame["h"]=values["H"]=Eval("h",s.Height);
        if(s.Plane.Link is {} link){
            double offset=Eval("offset",link.Offset),ax=Eval("angleX",link.AngleX),ay=Eval("angleY",link.AngleY);
            if(Math.Abs(ax)>180||Math.Abs(ay)>180)throw new InvalidOperationException("Ъгълът е извън границите от −180° до 180°.");
            var plane=offset==0&&ax==0&&ay==0?s.Plane:Tilt(s.Plane,w,h,offset,ax,ay);
            s=s with{Plane=plane with{Link=link with{Offset=offset,AngleX=ax,AngleY=ay}}};
        }
        double depth=Eval("depth",s.Inward?-s.Depth:s.Depth);
        foreach(var key in frame.Keys.Where(IsCornerKey).ToArray())frame[key]=Eval(key,frame[key]);
        foreach(var o in items){
            foreach(var k in o.Keys.Where(k=>k is "x" or "y" or "x2" or "y2" or "d" or "w" or "h" or "n" or "r"||IsCornerKey(k)).ToArray())
                o[k]=Eval(ItemKey(o,k),o[k]);
            if(o.TryGetValue("n",out var count)&&count%1!=0)throw new InvalidOperationException("Броят страни трябва да е цяло число.");
        }
        if(s.Links is {Count:>0}){
            var drivers=Enumerable.Range(0,items.Count).Where(i=>items[i].Keys.Any(k=>s.Expressions.ContainsKey(ItemKey(items[i],k))));
            SolveLinks(items,s.Links,drivers,(i,k)=>s.Expressions.ContainsKey(ItemKey(items[i],k)));
        }
        foreach(var shape in items.Append(frame))
            foreach(var key in shape.Keys.Where(IsCornerKey))
                if(shape[key]<0||shape[key]>FieldLimit(shape,key)+1e-7)
                    throw new InvalidOperationException("Радиусът или фаската надвишава размера на профила.");
        values["D"+s.Id]=depth;values["W"+s.Id]=w;values["H"+s.Id]=h;
        return s with{Width=w,Height=h,Depth=s.Inward?-depth:depth,Frame=frame,Items=items};
    }
}
