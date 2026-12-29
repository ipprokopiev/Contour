using System.Numerics;
using System.Runtime.CompilerServices;

record Component(string Name,Sheet Source,P3 Center=default,P3 Rotation=default,
    bool Fixed=false,bool Hidden=false,int Parent=0,int Direction=0,double Gap=0){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Joint Joint{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BomData Specification{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FinishStyle Appearance{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public P3? ExplodedOffset{get;init;}
}

partial class Contour {
    List<Component> Parts=>Part?.Components;
    readonly ConditionalWeakTable<Sheet,RenderMesh> componentMeshes=new();
    RenderMesh ComponentMesh(Sheet source)=>componentMeshes.GetValue(source,s=>{
        var previous=doc;
        try{
            doc=s;
            if(s.part is {Components:null,Draft:null,Editing:false} p&&s.metal==null)
                return BuildPart(p.Steps,p.Parameters);
            if(s.metal!=null&&s.part==null&&s.w>0&&s.h>0&&s.list.All(Valid))return BuildMetal();
            throw new InvalidOperationException("Изберете завършен 3D детайл или ламарина.");
        }finally{doc=previous;}
    });
    internal static Matrix4x4 Orientation(P3 a){
        const double k=Math.PI/180;
        return Matrix4x4.CreateRotationX((float)(a.X*k))*Matrix4x4.CreateRotationY((float)(a.Y*k))*
            Matrix4x4.CreateRotationZ((float)(a.Z*k));
    }
    static P3 Dimensions(RenderMesh m,Matrix4x4 rotation)=>Dimensions(m,rotation,out _);
    static P3 Dimensions(RenderMesh m,Matrix4x4 rotation,out Vector3 midpoint){
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        void Include(Vector3 p){
            var v=Vector3.Transform(p-m.Center,rotation);
            min=Vector3.Min(min,v);max=Vector3.Max(max,v);
        }
        foreach(var f in m.Faces){Include(f.A);Include(f.B);Include(f.C);Include(f.D);}
        var size=max-min;
        if(!float.IsFinite(size.Length()))throw new InvalidOperationException("Липсва валидна геометрия.");
        midpoint=(min+max)*.5f;
        return new(size.X,size.Y,size.Z);
    }
    static Component Follow(List<Component> items,int index,Component c){
        if(c.Joint?.Travel is not {Drive:{} drive} t)return c;
        if(drive.Source<1||drive.Source>index||items[drive.Source-1].Joint?.Travel is not {} input||
            drive.Input<0||drive.Input>=input.Count()||drive.Output<0||drive.Output>=t.Count()||
            !double.IsFinite(drive.Ratio)||drive.Ratio==0||drive.TeethIn<0||drive.TeethOut<0||
            (drive.TeethIn==0)!=(drive.TeethOut==0)||drive.Gear()&&
            (input.Axis(drive.Input)!=MotionAxis.Twist||t.Axis(drive.Output)!=MotionAxis.Twist||
             Math.Abs(Math.Abs(drive.Ratio)-(double)drive.TeethIn/drive.TeethOut)>1e-8))
            throw new InvalidDataException("Проверете водещата връзка и предавателното отношение.");
        var source=items[drive.Source-1];
        double value=drive.Map(input.Position(source,drive.Input));
        var bounds=t.Range(drive.Output);
        if(!double.IsFinite(value)||value<bounds.Min-1e-7||value>bounds.Max+1e-7)
            throw new InvalidDataException($"Достигната е границата на задвижвания детайл №{index+1}.");
        return t.At(c,value,drive.Output);
    }
    PartBody Assemble(PartState state,bool includeHidden=false){
        if(state.BomCurrency is not (null or "EUR" or "BGN" or "USD" or "GBP"))
            throw new InvalidDataException("Невалидна валута в спецификацията.");
        if(state.Draft!=null||state.Editing||state.Steps.Count!=0)throw new InvalidDataException("Невалидна сглобка.");
        var items=state.Components;
        var result=new PartBody{MeshOnly=true};
        List<P3> sizes=[];
        List<Vector3> midpoints=[];
        Vector3 lo=new(float.PositiveInfinity),hi=new(float.NegativeInfinity);
        for(int i=0;i<items.Count;i++){
            var c=Follow(items,i,items[i]);
            if(c.ExplodedOffset is {} deltaView&&!(deltaView.Length()<=1e9))
                throw new InvalidDataException("Невалидно отместване в разглобения изглед.");
            if(c.Specification is {} spec&&(spec.Material==null||spec.Density is <=0 or >1e8||
                spec.Weight is <=0 or >1e8||spec.Price is <0 or >1e12m))
                throw new InvalidDataException("Невалидни данни в спецификацията.");
            if(c.Parent<0||c.Parent>i||c.Direction is < -3 or >3||c.Fixed&&c.Parent!=0||
                !double.IsFinite(c.Gap)||!double.IsFinite(c.Rotation.Length()))
                throw new InvalidDataException("Невалидна връзка между детайли.");
            var mesh=ComponentMesh(c.Source);
            if(c.Joint is {} joint){
                if(c.Parent==0||!joint.Valid)throw new InvalidDataException("Невалидна интелигентна връзка.");
                if(joint.Travel is {} travel&&!travel.Valid(c))
                    throw new InvalidDataException("Проверете границите и положението на подвижната връзка.");
                c=c with{Rotation=joint.Angles(items[c.Parent-1].Rotation)};
            }
            var rotation=Orientation(c.Rotation);
            var size=Dimensions(mesh,rotation,out var midpoint);sizes.Add(size);
            midpoints.Add(midpoint);
            if(c.Joint is {} link){
                int j=c.Parent-1;
                var parent=items[j];
                var target=Vector3.Transform(link.Target.Point.Float()-ComponentMesh(parent.Source).Center,Orientation(parent.Rotation))-midpoints[j];
                var delta=Vector3.Transform(link.Moving.Point.Float()-mesh.Center,rotation)-midpoint;
                var normal=Vector3.TransformNormal(link.Target.Normal.Float(),Orientation(parent.Rotation));
                var centerPoint=target-delta+normal*(float)c.Gap+Vector3.TransformNormal(link.Offset(),Orientation(parent.Rotation));
                items[i]=c=c with{Center=parent.Center+new P3(centerPoint.X,centerPoint.Y,centerPoint.Z)};
            }else if(c.Parent>0){
                int j=c.Parent-1;
                var distance=(size+sizes[j])*.5+new P3(c.Gap,c.Gap,c.Gap);
                P3 offset=Math.Abs(c.Direction) switch{
                    1=>new(distance.X,0,0),2=>new(0,distance.Y,0),3=>new(0,0,distance.Z),_=>default};
                items[i]=c=c with{Center=items[j].Center+offset*Math.Sign(c.Direction)};
            }
            if(!float.IsFinite(c.Center.Float().Length()))throw new InvalidDataException("Невалидно положение.");
            if(c.Hidden&&!includeHidden)continue;
            var center=c.Center.Float();
            // The rotated bounding box of an asymmetric part may have shifted.
            var shift=center-midpoint;
            lo=Vector3.Min(lo,center-size.Float()*.5f);hi=Vector3.Max(hi,center+size.Float()*.5f);
            Vector3 At(Vector3 p)=>Vector3.Transform(p-mesh.Center,rotation)+shift;
            foreach(var bore in mesh.Bores)
                result.Mounts.Add(new(i+1,bore,At(bore.Center),Vector3.TransformNormal(bore.Axis,rotation)));
            foreach(var f in mesh.Faces){
                var a=At(f.A);var b=At(f.B);var v=At(f.C);var d=At(f.D);
                result.Faces.Add(new(a,b,v,v,f.Wall,i+1));
                if(v!=d)result.Faces.Add(new(v,d,a,a,f.Wall,i+1));
            }
            foreach(var edge in mesh.Edges)result.Edges.Add((At(edge.A),At(edge.B)));
        }
        if(result.Faces.Count>0){result.Center=(lo+hi)*.5f;result.Extent=hi-lo;}
        return result;
    }
}
