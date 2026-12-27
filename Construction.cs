using System.Text.Json.Serialization;
using OCC.Core.BRepAdaptor;
using OCC.Core.GCPnts;

record DatumPick(P3 Point,P3 Direction=default,double Radius=0,string Body=null,
    EdgeRef Edge=null,int Source=0,FaceLink Link=null);

record Construction(string Kind,DatumPick[] Inputs,double Value=0,bool Hidden=false){
    [JsonIgnore] public bool Axis=>Kind is "TwoPoints" or "Holes" or "Cylinder";
    [JsonIgnore] public bool Plane=>Kind is "ThreePoints" or "Midplane" or "Tangent" or "Path";
    [JsonIgnore] public bool Points=>Kind is "ThreePoints" or "TwoPoints" or "Point";
    [JsonIgnore] public int Required=>Kind switch{"ThreePoints"=>3,"TwoPoints" or "Holes" or "Midplane"=>2,_=>1};
    [JsonIgnore] public string Title=>Kind switch{
        "ThreePoints"=>"Равнина по три точки","Midplane"=>"Средна равнина",
        "Tangent"=>"Допирателна равнина","Path"=>"Напречно на траектория",
        "TwoPoints"=>"Ос през две точки","Holes"=>"Ос през два отвора",
        "Cylinder"=>"Ос на цилиндър","Point"=>"Конструктивна точка",
        _=>throw new InvalidOperationException("Непозната конструкция.")};
    public static P3 Unit(P3 v){
        double length=v.Length();
        if(!double.IsFinite(length)||length<1e-8)throw new InvalidOperationException("Изберете различни точки извън една права.");
        return v*(1/length);
    }
    public static P3 Side(P3 n)=>Unit(Math.Abs(n.Z)<.95?n.Cross(new(0,0,1)):new P3(0,1,0).Cross(n));
    public SketchPlane Frame(DatumPick[] picks){
        if(picks.Length!=Required||!double.IsFinite(Value))throw new InvalidOperationException("Проверете избраните опори.");
        var a=picks[0];var origin=a.Point;
        P3 n=new(0,0,1),u=new(1,0,0);
        switch(Kind){
            case "ThreePoints":
                u=Unit(picks[1].Point-origin);n=Unit(u.Cross(picks[2].Point-origin));break;
            case "Midplane":
                n=Unit(a.Direction);u=Side(n);
                if(Math.Abs(n.Dot(Unit(picks[1].Direction)))<.99999999)throw new InvalidOperationException("Изберете две успоредни лица.");
                if(Math.Abs(n.Dot(picks[1].Point-origin))<1e-6)throw new InvalidOperationException("Лицата са в една и съща равнина.");
                origin=(origin+picks[1].Point)*.5;break;
            case "Tangent":{
                if(a.Radius<=0)throw new InvalidOperationException("Изберете цилиндрична стена.");
                var axis=Unit(a.Direction);double t=Value*Math.PI/180;
                var radial=Side(axis);n=radial*Math.Cos(t)+axis.Cross(radial)*Math.Sin(t);
                origin+=n*a.Radius;u=axis.Cross(n);break;
            }
            case "Path":case "Cylinder":n=Unit(a.Direction);u=Side(n);break;
            case "TwoPoints":case "Holes":
                n=Unit(picks[1].Point-origin);u=Side(n);origin=(origin+picks[1].Point)*.5;break;
            case "Point":break;
            default:throw new InvalidOperationException("Невалидна конструкция.");
        }
        if(!double.IsFinite(origin.Length()))throw new InvalidOperationException("Невалидни координати.");
        return new(Title,origin,u,n.Cross(u));
    }
}

sealed partial class PartBody {
    static DatumPick Station(BRepAdaptor_Curve c,double fraction,bool reverse){
        if(fraction<0||fraction>1)throw InvalidProfile("Позицията трябва да е от 0 до 100%.");
        if(reverse)fraction=1-fraction;
        double t=c.FirstParameter();
        if(fraction==1)t=c.LastParameter();
        else if(fraction>0){
            using var location=new GCPnts_AbscissaPoint(1e-8,c,GCPnts_AbscissaPoint.Length(c,1e-8)*fraction,t);
            if(!location.IsDone())throw InvalidProfile("Неуспешно измерване на траекторията.");
            t=location.Parameter();
        }
        var p=c.Value(t);var d=c.DN(t,1);
        return new(new(p.X(),p.Y(),p.Z()),Construction.Unit(new(d.X(),d.Y(),d.Z()))*(reverse?-1:1));
    }
    public static DatumPick SweepStation(PartStep source,List<List<Segment>> paths,double percent){
        using var wire=SweepWire(WithRail(source,paths));
        using var it=new OCC.Core.BRepTools.BRepTools_WireExplorer(wire);
        double total=0;
        for(;it.More();it.Next()){
            using var edge=it.Current();using var c=new BRepAdaptor_Curve(edge);
            total+=GCPnts_AbscissaPoint.Length(c,1e-8);
        }
        double remaining=total*percent/100;
        using var scan=new OCC.Core.BRepTools.BRepTools_WireExplorer(wire);
        for(;scan.More();scan.Next()){
            using var edge=scan.Current();using var c=new BRepAdaptor_Curve(edge);
            double len=GCPnts_AbscissaPoint.Length(c,1e-8);
            if(remaining<=len+1e-8&&len>1e-9)
                return Station(c,Math.Min(1,remaining/len),edge.Orientation()==OCC.Core.TopAbs.TopAbs_Orientation.TopAbs_REVERSED);
            remaining-=len;
        }
        throw InvalidProfile("Проверете дължината на траекторията.");
    }
    public DatumPick EdgeStation(EdgeRef edge,double percent){
        if(edge==null||!solids.ContainsKey(edge.Body)||percent<0||percent>100)
            throw InvalidProfile("Изберете ръб и позиция от 0 до 100%.");
        DatumPick result=null;
        VisitEdges(edge.Body,(key,shape,c)=>{
            if(result!=null||(key.M-edge.M).Length()>1e-5)return;
            bool same=(key.A-edge.A).Length()<1e-5&&(key.B-edge.B).Length()<1e-5;
            if(!same&&((key.B-edge.A).Length()>1e-5||(key.A-edge.B).Length()>1e-5))return;
            result=Station(c,percent/100,!same) with{Edge=edge};
        });
        return result??throw InvalidProfile("Опорният ръб е променен. Изберете го отново.");
    }
}

partial class Contour {
    static PartStep DatumSource(PartBody b,int id)=>b.Resolved.FirstOrDefault(x=>x.Id==id&&!x.Suppressed&&x.Form?.Datum!=null)
        ??throw new InvalidOperationException($"Липсва активна конструкция D{id} по-рано в историята.");
    static SketchPlane BuildDatum(Construction spec,PartBody b,List<Support> supports){
        DatumPick Resolve(DatumPick pick){
            if(spec.Kind=="Path"&&pick.Source>0){
                var sweep=b.Resolved.FirstOrDefault(x=>x.Id==pick.Source&&!x.Suppressed&&x.Spec?.Kind=="Sweep")
                    ??throw new InvalidOperationException("Липсва операцията по траектория.");
                if(spec.Value<0||spec.Value>100)throw new InvalidOperationException("Позицията трябва да е от 0 до 100%.");
                return PartBody.SweepStation(sweep,Profiles(sweep),spec.Value);
            }
            if(pick.Source>0)return new(DatumSource(b,pick.Source).Plane.Origin);
            if(pick.Edge!=null)return b.EdgeStation(pick.Edge,spec.Value);
            if(pick.Link is {} link){
                var source=supports.FirstOrDefault(s=>s.Id==link.Source&&s.Key==link.Key);
                var face=source==null?null:b.Planes.Where(f=>f.BodyKey==link.BodyKey&&Matches(source,f.Plane)&&
                    f.Plane.N.Dot(source.Normal)*link.Sign>0).MinBy(f=>(f.Plane.Origin-pick.Point).Length());
                if(face==null)throw new InvalidOperationException("Липсва опорното лице на равнината.");
                return FaceDatum(face,null);
            }
            if(pick.Body!=null&&pick.Radius>0){
                var candidates=b.JointFaces.Where(f=>f.Anchor.Radius>0&&b.Faces[f.Start].BodyKey==pick.Body&&
                    Math.Abs(f.Anchor.Normal.Dot(pick.Direction))>.999999&&
                    (f.Anchor.Point-pick.Point).Cross(pick.Direction).Length()<.0001);
                var anchor=candidates.Select(f=>f.Anchor).MinBy(a=>(a.Point-pick.Point).Length()+Math.Abs(a.Radius-pick.Radius));
                if(anchor==null)throw new InvalidOperationException("Липсва избраният цилиндър.");
                return pick with{Point=anchor.Point,Radius=anchor.Radius};
            }
            return pick;
        }
        return spec.Frame(spec.Inputs.Select(Resolve).ToArray());
    }
    static DatumPick FaceDatum(PartBody.Surface face,FaceLink link){
        var frame=FaceFrame(face,out var w,out var h);
        return new(frame.World(w/2,h/2),frame.N,Body:face.BodyKey,Link:link);
    }
    static SketchPlane OnDatum(PartStep source,double w,double h){
        var frame=source.Plane;
        if(!source.Form.Datum.Plane)throw new InvalidOperationException("Изберете конструктивна равнина.");
        return frame with{Origin=frame.World(-w/2,-h/2),DatumId=source.Id,Name=$"Равнина D{source.Id}"};
    }
}
