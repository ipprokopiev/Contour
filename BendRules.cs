using Clipper2Lib;
using System.Text.Json;
using System.Text.Json.Serialization;

record PressRow(double Thickness,double Angle,double InnerRadius,string Method,double Value){
    public double Allowance()=>Method=="BA"?Value:BendData.Setbacks(Angle*Math.PI/180,InnerRadius,Thickness)-Value;
    internal static (double,double,double) Key(double t,double a,double r)=>(Math.Round(t,7),Math.Round(a,7),Math.Round(r,7));
    public bool Matches(double t,double a,double r)=>Key(t,a,r)==Key(Thickness,Angle,InnerRadius);
}
record PressRule(string Material,string Machine,double Factor,double MinRadius,double MinStraight,double Clearance,PressRow[] Rows){
    [JsonIgnore] public string Name=>Material+"  ·  "+Machine;
    public void Validate(){
        if(string.IsNullOrWhiteSpace(Material)||string.IsNullOrWhiteSpace(Machine)||!(Factor>=0&&Factor<=1)||
            !(MinRadius>=0&&MinStraight>=0&&Clearance>=0)||Rows==null)
            throw new InvalidOperationException("Проверете материала, машината, K-фактора и ограниченията.");
        HashSet<(double,double,double)> keys=[];
        for(int i=0;i<Rows.Length;i++){
            var row=Rows[i];
            if(row==null||!(row.Thickness>0&&row.Angle>0&&
                (row.Angle<180&&row.InnerRadius>0||row.Angle==180&&row.InnerRadius>=0&&row.Method=="BA"))||
                row.Method is not ("BA" or "BD")||!(row.Allowance()>0&&row.Allowance()<=1e8))
                throw new InvalidOperationException($"Ред {i+1} изисква валиден ъгъл, дебелина, радиус и положителна добавка.");
            if(!keys.Add(PressRow.Key(row.Thickness,row.Angle,row.InnerRadius)))
                throw new InvalidOperationException($"Ред {i+1} повтаря дебелина, ъгъл и радиус.");
        }
    }
}
readonly record struct BendData(double BA,double BD,string Method){
    public string Deduction=>double.IsNaN(BD)?"—":BD.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture).Replace('.',',')+" мм";
    // Dimensions for deduction are taken to the virtual outside intersection.
    public static double Setbacks(double radians,double r,double t)=>2*(r+t)*Math.Tan(radians/2);
    public static BendData For(MetalSettings m,double radians,double r){
        double a=Math.Abs(radians);
        var row=m.Rule?.Rows?.FirstOrDefault(x=>x!=null&&x.Matches(m.Thickness,a*180/Math.PI,r));
        double ba=row?.Allowance()??a*(r+m.K*m.Thickness);
        return new(ba,a==Math.PI?double.NaN:Setbacks(a,r,m.Thickness)-ba,row?.Method??"K");
    }
}

partial class Contour {
    static string PressLibrary=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Contour","press-rules.json");
    static List<PressRule> ReadRules(string path){
        if(!File.Exists(path))return [];
        var rules=JsonSerializer.Deserialize<List<PressRule>>(File.ReadAllText(path))??throw new JsonException();
        foreach(var rule in rules){
            if(rule==null)throw new JsonException();
            rule.Validate();
        }
        return rules;
    }
    static void WriteRule(string path,PressRule rule){
        rule.Validate();
        var library=ReadRules(path);
        library.RemoveAll(r=>string.Equals(r.Name,rule.Name,StringComparison.OrdinalIgnoreCase));
        library.Add(rule);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid()+".tmp";
        try{
            File.WriteAllText(tmp,JsonSerializer.Serialize(library));
            File.Move(tmp,path,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }

    List<string> PressWarnings(Sheet sheet,Dictionary<int,int> numbers=null){
        var m=sheet.metal;
        if(m?.Rule is not {} rule)return [];
        var original=doc;var camera=(ox,oy,scale);
        try{
            doc=sheet;ox=oy=0;scale=8;
            var (h,v)=ActiveFolds();
            var box=h.Count>0&&v.Count>0?new BoxLayout(doc,h,v):null;
            var messages=new List<string>();
            var holes=new Dictionary<int,PathsD>();
            if(rule.Clearance>0){
                var outline=SheetPath();
                var blank=new PathsD{box?.Boundary(outline)??outline};
                for(int i=0;i<doc.list.Count;i++){
                    var o=doc.list[i];
                    if(OpenPath(o)||o.GetValueOrDefault("guide")==1)continue;
                    var cut=new PathD(Geometry(o).Select(p=>new PointD(p.X/scale,p.Y/scale)));
                    holes[i+1]=Clipper.Intersect(new PathsD{cut},blank,FillRule.NonZero,5);
                }
            }
            void Check(List<MetalModel.Bend> bends,bool y,double limit){
                double last=0,max=bends.Count>0?bends.Max(t=>t.Offset):0;
                foreach(var b in bends.OrderBy(b=>b.Offset)){
                    string name=$"Сгъвка {numbers?.GetValueOrDefault(b.Index,b.Index)??b.Index}";
                    var data=BendData.For(m,b.Angle,b.Radius);
                    double start=b.Offset-data.BA/2,end=b.Offset+data.BA/2;
                    if(start<last||end>limit)messages.Add($"{name} · зоната се застъпва със съседната или излиза от листа.");
                    if(rule.Rows.Length>0&&data.Method=="K")messages.Add($"{name} · няма точен ред, използва се K = {Num(m.K)}.");
                    if(b.Radius<rule.MinRadius)messages.Add($"{name} · радиус {Num(b.Radius)} мм под минимума {Num(rule.MinRadius)} мм.");
                    void Straight(double mm){
                        if(rule.MinStraight>0&&mm+1e-7<rule.MinStraight)
                            messages.Add($"{name} · права част {Num(mm)} мм под минимума {Num(rule.MinStraight)} мм.");
                    }
                    Straight(start-last);last=end;
                    if(b.Offset==max)Straight(limit-end);
                    if(holes.Count==0)continue;
                    PathD zone=box?.Zone(b.Index)??(y?
                        [new(0,start),new(doc.w,start),new(doc.w,end),new(0,end)]:
                        [new(start,0),new(end,0),new(end,doc.h),new(start,doc.h)]);
                    var guard=Clipper.InflatePaths(new PathsD{zone},rule.Clearance,JoinType.Round,EndType.Polygon,2,5);
                    foreach(var (id,cut) in holes)
                        if(Clipper.Intersect(guard,cut,FillRule.NonZero,5).Count>0)
                            messages.Add($"{name} · изрез {id} е на по-малко от {Num(rule.Clearance)} мм от зоната.");
                }
            }
            Check(h,true,doc.h);Check(v,false,doc.w);
            return messages;
        }catch(InvalidOperationException e){return [e.Message];}
        finally{doc=original;(ox,oy,scale)=camera;}
    }

    Label pressSummary;
    void UpdatePressSummary(){
        if(pressSummary==null||pressSummary.IsDisposed||doc.metal?.Rule is not {} rule)return;
        var warnings=PressWarnings(doc);
        pressSummary.ForeColor=warnings.Count>0?warning:muted;
        pressSummary.Text=rule.Name+"\n"+(warnings.Count>0?$"Проверки ({warnings.Count}) · "+warnings[0]:
            rule.MinRadius+rule.MinStraight+rule.Clearance==0?"Няма зададени производствени минимуми.":"Няма отклонения по зададените проверки.");
    }
    void PressPanel(){
        if(doc.metal.Rule!=null){
            pressSummary=Caption("",218,86);pressSummary.AutoEllipsis=true;
            right.Controls.Add(pressSummary);UpdatePressSummary();
        }
        right.Controls.Add(ActionButton("Правила и проверки","\uE713",220,PressDialog));
    }
}
