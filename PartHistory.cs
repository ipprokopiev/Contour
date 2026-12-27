partial class Contour {
    // Identify a supporting plane by the feature and profile edge that produced
    // it. OCC face enumeration order can change as holes split or merge faces.
    record Support(int Id,string Key,P3 Origin,P3 Normal);
    static IEnumerable<Support> Supports(PartStep s,List<List<Segment>> paths){
        if(s.Form!=null)yield break;
        if(s.Spec?.Kind=="Sweep")yield break;
        if(s.Spec?.Kind is "Symmetric" or "Two" or "Offset" or "Both")s=s.Spec.Span(s);
        var plane=s.Plane;
        yield return new(s.Id,"end",plane.Origin+plane.N*s.Depth,plane.N);
        foreach(var edge in paths.SelectMany(p=>p)){
            if(edge.Arc!=null||edge.Exact!=null)continue;
            var a=plane.World(edge.A);var b=plane.World(edge.B);
            yield return new(s.Id,edge.Key,a,(b-a).Cross(plane.N).Unit());
        }
        if(!s.Inward)yield return new(s.Id,"start",plane.Origin,plane.N);
    }
    static bool Matches(Support support,SketchPlane f)=>Math.Abs(support.Normal.Dot(f.N))>1-1e-8&&
        Math.Abs(f.Distance(support.Origin))<.0001;
    static FaceLink Locate(IEnumerable<Support> sources,SketchPlane plane){
        var s=sources.Where(x=>Matches(x,plane)).OrderBy(x=>x.Key=="start").FirstOrDefault();
        return s==null?null:new(s.Id,s.Key,Math.Sign(s.Normal.Dot(plane.N)));
    }
    FaceLink SelectedLink(SketchPlane plane){
        var key=body.Planes[picked-1].BodyKey;
        var link=Locate(body.Resolved.Where(s=>body.Origins[key].Contains(s.Id))
            .SelectMany(s=>Supports(s,Profiles(s))),plane);
        return link==null?null:link with{BodyKey=key};
    }

    static PartStep Attach(PartStep s,PartBody result,List<Support> sources){
        var f=s.Plane;
        if(f.DatumId>0)return s with{Plane=OnDatum(DatumSource(result,f.DatumId),s.Width,s.Height)};
        var link=f.Link;
        if(link==null&&f.Name=="Лице"&&!result.Resolved.Any(x=>x.Import!=null))link=Locate(sources,f);
        if(link==null)return s;
        var support=sources.FirstOrDefault(x=>x.Id==link.Source&&x.Key==link.Key);
        if(support==null)throw new InvalidOperationException($"Липсва опорното лице от операция D{link.Source}.");
        var candidates=result.Planes.Where(p=>(link.BodyKey==null||p.BodyKey==link.BodyKey)&&
            Matches(support,p.Plane)&&p.Plane.N.Dot(support.Normal)*link.Sign>0)
            .OrderBy(p=>(FaceFrame(p,out _,out _).Origin-f.Origin).Length()).ToArray();
        if(candidates.Length==0)throw new InvalidOperationException($"Опорното лице от D{link.Source} вече не съществува.");
        var basis=FaceFrame(candidates[0],out double w,out double h);
        return s with{Plane=basis with{Link=link},Width=w,Height=h};
    }
    PartBody BuildPart(IEnumerable<PartStep> steps,Dictionary<string,string> parameters=null,bool measure=false,Stream stepOutput=null,Action<PartBody> inspect=null){
        var result=new PartBody();
        var sources=new List<Support>();
        var values=DimensionValues(parameters??Part?.Parameters??[]);
        int i=0,sourceId=0;
        try{
            var all=steps.ToArray();
            List<(PartStep Step,List<List<Segment>> Paths)> batch=[];
            for(int pos=0;pos<all.Length;pos++){
                var input=all[pos];
                i++;
                sourceId=input.SketchSource;
                var s=input.Id==0?input with{Id=i}:input;
                if(result.Resolved.Any(o=>o.Id==s.Id)||s.Id<1)throw new InvalidDataException();
                if(s.Suppressed){result.Resolved.Add(s);continue;}
                if(s.Form?.Datum is {} datum){
                    result.Resolved.Add(s with{Plane=BuildDatum(datum,result,sources)});continue;
                }
                if(s.Form is {ReferenceId:>0} form){
                    var reference=DatumSource(result,form.ReferenceId);
                    if(form.Kind=="Mirror"?!reference.Form.Datum.Plane:!reference.Form.Datum.Axis)
                        throw new InvalidOperationException("Неподходяща конструкция за операцията.");
                    s=s with{Form=form with{Opening=reference.Plane}};
                }
                if(s.Import!=null){
                    if(i!=1||s.Import.Mesh&&all.Length!=1)throw new InvalidOperationException("Невалидна основа.");
                    result.ImportGeometry(s.Import);result.Resolved.Add(s);continue;
                }
                if(s.Form?.Kind=="Loft"){
                    result.Apply([(s,[])]);result.Finish();result.Resolved.Add(s);
                    continue;
                }
                if(s.Form is {Kind:not "Revolve"}){
                    result.FormBody(s);result.Finish();result.Resolved.Add(s);values["D"+s.Id]=s.Depth;
                    continue;
                }
                if(s.Treatment!=null){
                    result.Treat(s);result.Finish();result.Resolved.Add(s);values["D"+s.Id]=s.Depth;
                    continue;
                }
                if(s.SketchSource!=0){
                    var source=result.Resolved.FirstOrDefault(x=>x.Id==s.SketchSource&&!x.Suppressed&&x.SketchSource==0)
                        ??throw new InvalidOperationException($"Липсва активна скица D{s.SketchSource} преди D{s.Id}.");
                    // Its support and tilt have already been resolved at the source.
                    // Reattaching here would move the sketch when the face was cut.
                    s=EvaluateStep(s with{Plane=source.Plane with{Link=null},Width=source.Width,Height=source.Height,
                        Frame=source.Frame,Items=source.Items,Links=source.Links},values) with{Plane=source.Plane};
                }else s=EvaluateStep(Attach(s,result,sources),values);
                if(s.Spec?.Guide!=null){
                    GuideRail(s.Spec,s.Plane,0,0,1,out double length);
                    s=s with{Depth=Math.Sign(s.Depth)*length};
                    values["D"+s.Id]=s.Inward?-s.Depth:s.Depth;
                }else if(s.Spec?.Kind is "Face" or "Next" or "Both"){
                    s=ResolveExtent(s,result,sources);
                    values["D"+s.Id]=s.Inward?-s.Depth:s.Depth;
                }else if(s.Through){
                    if(!s.Cut||s.Depth==0||result.Faces.Count==0)
                        throw new InvalidOperationException("Проходният изрез изисква основа и посока.");
                    // Bound the farthest projection of the current stock on the cut axis.
                    var n=s.Plane.N*Math.Sign(s.Depth);
                    var box=new OCC.Core.Bnd.Bnd_Box();
                    result.IncludeBounds(ref box,s.TargetBodies);
                    var lo=box.CornerMin();var hi=box.CornerMax();
                    double reach=(new P3(n.X>=0?hi.X():lo.X(),n.Y>=0?hi.Y():lo.Y(),n.Z>=0?hi.Z():lo.Z())-s.Plane.Origin).Dot(n);
                    s=s with{Depth=Math.Sign(s.Depth)*Math.Max(.01,Math.Ceiling(reach*100)/100+.01)};
                    values["D"+s.Id]=-s.Depth;
                }
                if(s.Width<=0||s.Height<=0||s.Items.Any(o=>!Valid(o)||TypeOf(o)==2)||
                   Math.Abs(s.Plane.U.Length()-1)>.000001||Math.Abs(s.Plane.V.Length()-1)>.000001||
                   Math.Abs(s.Plane.U.Dot(s.Plane.V))>.000001)throw new InvalidOperationException("Невалидни размери на скицата.");
                var paths=Profiles(s);
                if(s.SketchOnly){
                    if(paths.Count==0)throw new InvalidOperationException("Скицата няма затворен контур.");
                    result.Resolved.Add(s);continue;
                }
                batch.Add((s,paths));
                if(s.Batch==0||pos+1==all.Length||all[pos+1].Batch!=s.Batch||
                    all[pos+1].Suppressed){
                    result.Apply(batch);
                    result.Finish();
                    batch.Clear();
                }
                sources.AddRange(Supports(s,paths));
                result.Resolved.Add(s);
            }
            if(result.Faces.Count==0&&result.Resolved.Any(x=>x.Form?.Datum!=null&&!x.Suppressed))
                result.Extent=new(200,140,100);
            if(stepOutput!=null)result.WriteStep(stepOutput);
            if(inspect!=null)inspect(result);
            else if(measure)result.MeasureDrawing();
            else{result.ReadRims();result.AddThreadSymbols();}
            return result;
        }catch(Exception e){
            var problem=e is InvalidOperationException?e.Message:"Проверете дали профилът е затворен и без пресичания.";
            if(e is DllNotFoundException or TypeInitializationException)problem="Проверете инсталацията на Visual C++ Runtime x64.";
            string label=sourceId!=0?$"Скица D{sourceId}":$"Операция {i}";
            throw new InvalidOperationException($"{label}. {problem}",e);
        }finally{result.ReleaseSolid();}
    }
}
