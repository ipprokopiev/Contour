using OCC.Core.BRepAlgoAPI;
using OCC.Core.BRepCheck;
using OCC.Core.BRepGProp;
using OCC.Core.GProp;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;

sealed partial class PartBody {
    // Native shapes live only during a rebuild. The selectable bodies and
    // feature references survive independently of Open CASCADE face indices.
    readonly Dictionary<string,TopoDS_Shape> solids=[];
    public readonly Dictionary<string,double> Bodies=[];
    public readonly Dictionary<int,HashSet<string>> Affected=[];
    public readonly Dictionary<string,HashSet<int>> Origins=[];
    const double MinVolume=1e-7;
    public void IncludeBounds(ref OCC.Core.Bnd.Bnd_Box box,string[] targets){
        if(targets is {Length:0})throw new InvalidOperationException("Изберете поне едно тяло.");
        foreach(var id in targets??Bodies.Keys.ToArray()){
            if(!solids.TryGetValue(id,out var shape))throw new InvalidOperationException("Липсва избрано тяло.");
            OCC.Core.BRepBndLib.BRepBndLib.AddOptimal(shape,ref box,false,false);
        }
    }
    public void ReleaseSolid(){
        foreach(var shape in solids.Values)shape.Dispose();
        solids.Clear();
    }
    static double Mass(TopoDS_Shape shape){
        using var props=new GProp_GProps();
        BRepGProp.VolumeProperties(shape,props,1e-9);
        double value=props.Mass();
        if(!double.IsFinite(value))throw new InvalidOperationException("Невалиден обем.");
        return value;
    }
    static IEnumerable<TopoDS_Shape> Pieces(TopoDS_Shape shape){
        using var explorer=new TopExp_Explorer(shape,TopAbs_ShapeEnum.TopAbs_SOLID);
        foreach(var part in explorer)yield return TopoDS.Solid(part);
    }
    void Remove(string key){
        solids[key].Dispose();solids.Remove(key);Bodies.Remove(key);Origins.Remove(key);
    }
    void Store(string key,TopoDS_Shape piece,HashSet<int> origins){
        solids.Add(key,piece);
        using var check=new BRepCheck_Analyzer(piece);
        if(!check.IsValid())throw new InvalidOperationException("Невалидно тяло. Проверете за самопресичане.");
        var mass=Mass(piece);
        if(mass<=MinVolume)throw new InvalidOperationException("Тяло с нулев обем.");
        Bodies.Add(key,mass);Origins.Add(key,origins);
    }
    static TopoDS_Shape Intersect(TopoDS_Shape a,TopoDS_Shape b){
        using var op=new BRepAlgoAPI_Common(a,b);
        if(!op.IsDone())throw new InvalidOperationException("Неуспешно пресичане на тела.");
        op.SimplifyResult();return op.Shape();
    }
    public void Apply(List<(PartStep Step,List<List<Segment>> Paths)> batch){
        var s=batch[0].Step;
        var mode=s.Mode;
        var targets=s.TargetBodies??Bodies.Keys.ToArray();
        if(!Enum.IsDefined(mode)||batch.Any(b=>b.Step.Mode!=mode||
            !(b.Step.TargetBodies??targets).SequenceEqual(targets)))
            throw new InvalidOperationException("Несъвместими операции в групата.");
        if(mode!=BodyMode.New){
            if(targets.Distinct().Count()!=targets.Length||targets.Any(id=>id==null||!solids.ContainsKey(id)))
                throw new InvalidOperationException("Липсва избрано тяло. Проверете историята.");
            if(targets.Length==0&&(mode!=BodyMode.Auto||Bodies.Count>0))
                throw new InvalidOperationException("Изберете поне едно тяло.");
        }
        TopoDS_Shape tool=null;
        try{
            // Unite all profiles before taking the common volume. Sequential
            // intersections would discard disjoint profiles from other sketches.
            foreach(var (step,paths) in batch){
                if(step.Form?.Kind!="Loft"&&(paths.Count==0||Math.Abs(step.Depth)<.001))
                    throw new InvalidOperationException("Необходим е затворен контур с валидна дълбочина.");
                var next=step.Form?.Kind=="Loft"?LoftShape(step.Form):Tool(step,paths);
                if(tool==null)tool=next;
                else{
                    using(next){
                        var merged=Boolean(tool,next,false);tool.Dispose();tool=merged;
                    }
                }
            }
            var changed=new HashSet<string>();
            var sources=batch.Select(b=>b.Step.Id).ToHashSet();
            foreach(int id in sources)Affected[id]=changed;
            int index=0;
            string NewId()=>++index==1?s.Id.ToString():$"{s.Id}.{index}";
            if(s.Inward){
                foreach(string id in targets){
                    using var common=Intersect(solids[id],tool);
                    if(Mass(common)<=MinVolume)continue;
                    using var cut=mode==BodyMode.Cut?Boolean(solids[id],tool,true):null;
                    var lineage=new HashSet<int>(Origins[id]);lineage.UnionWith(sources);
                    changed.Add(id);Remove(id);
                    bool first=true;
                    foreach(var piece in Pieces(cut??common)){
                        Store(first?id:NewId(),piece,new(lineage));first=false;
                    }
                }
                if(changed.Count==0)throw new InvalidOperationException("Контурът не пресича избраните тела. Проверете посоката и дълбочината.");
                if(Bodies.Count==0)throw new InvalidOperationException("Не остава материал след операцията.");
            }else{
                foreach(var piece in Pieces(tool)){
                    TopoDS_Shape current=piece;
                    try{
                        string survivor=null;
                        var lineage=new HashSet<int>(sources);
                        if(mode!=BodyMode.New)foreach(var id in targets){
                            if(!solids.TryGetValue(id,out var target))continue;
                            using var fusion=Boolean(current,target,false);
                            // A shared face or overlapping volume gives one solid.
                            // Edge contact alone leaves independent solids.
                            using var parts=Pieces(fusion).GetEnumerator();
                            if(!parts.MoveNext())throw new InvalidOperationException("Неуспешно обединение.");
                            var merged=parts.Current;
                            if(parts.MoveNext()){merged.Dispose();parts.Current.Dispose();continue;}
                            current.Dispose();current=merged;
                            survivor??=id;lineage.UnionWith(Origins[id]);
                            changed.Add(id);Remove(id);
                        }
                        if(survivor==null&&mode==BodyMode.Join)
                            throw new InvalidOperationException("Всеки профил трябва да пресича избрано тяло или да го допира по лице.");
                        var owned=current;current=null;
                        Store(survivor??NewId(),owned,lineage);
                    }finally{current?.Dispose();}
                }
                if(Bodies.Values.Sum()<=Volume+MinVolume&&
                    (mode==BodyMode.Auto||mode==BodyMode.Join&&changed.Count==1))
                    throw new InvalidOperationException("Изтеглянето не добавя материал. Проверете посоката.");
            }
            Volume=Bodies.Values.Sum();
        }finally{tool?.Dispose();}
    }
}
