using OCC.Core.BRepAlgoAPI;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.BRepFeat;
using OCC.Core.BRepOffsetAPI;
using OCC.Core.BRepPrimAPI;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;
using OCC.Core.TopTools;
using OCC.Core.gp;

record DirectFace(P3 Center,P3 Normal,P3 Size);
record DirectEdit(DirectFace Face=null,string Tool=null,bool Keep=false);
sealed partial class PartBody {
    public DirectFace FaceReference(int triangle){
        int i=FaceStarts.FindLastIndex(t=>t<=triangle);
        int start=FaceStarts[i],end=i+1<FaceStarts.Count?FaceStarts[i+1]:Faces.Count;
        var lo=Faces[start].A;var hi=lo;
        for(int j=start;j<end;j++){
            var t=Faces[j];
            lo=System.Numerics.Vector3.Min(lo,System.Numerics.Vector3.Min(t.A,System.Numerics.Vector3.Min(t.B,t.C)));
            hi=System.Numerics.Vector3.Max(hi,System.Numerics.Vector3.Max(t.A,System.Numerics.Vector3.Max(t.B,t.C)));
        }
        var c=(lo+hi)/2;
        int plane=Faces[start].BendId;
        var size=hi-lo;
        return new(new(c.X,c.Y,c.Z),plane==0?default:Planes[plane-1].Plane.N,new(size.X,size.Y,size.Z));
    }
    TopoDS_Face ResolveDirectFace(FormFeature f){
        var wanted=f.Direct.Face??throw InvalidProfile("Изберете лице.");
        int n=0,match=-1;
        double tol=Math.Max(.0001,wanted.Size.Length()*1e-6);
        foreach(int start in FaceStarts){
            if(Faces[start].BodyKey!=f.Body)continue;
            var actual=FaceReference(start);
            var distance=(wanted.Center-actual.Center).Length();
            if((wanted.Normal-actual.Normal).Length()<1e-5&&distance<tol&&(wanted.Size-actual.Size).Length()<tol){
                if(match>=0)throw InvalidProfile("Две лица имат еднакви габарити и център. Изберете друг профил.");
                match=n;
            }
            n++;
        }
        if(match<0)throw InvalidProfile("Лицето е променено. Изберете го отново.");
        using var it=new TopExp_Explorer(solids[f.Body],TopAbs_ShapeEnum.TopAbs_FACE);
        foreach(var face in it)if(match--==0)return TopoDS.Face(face);
        throw InvalidProfile("Липсва избраното лице.");
    }
    static gp_Pln PlaneAt(P3 direction,double offset)=>new(direction.X,direction.Y,direction.Z,-offset);
    static TopoDS_Shape SplitDirect(TopoDS_Shape original,TopoDS_Face face,gp_Pln plane){
        if(face==null){
            using var tool=new BRepBuilderAPI_MakeFace(in plane);
            using var cutting=tool.Face();
            using var args=new TopTools_ListOfShape();args.Append(original);
            using var tools=new TopTools_ListOfShape();tools.Append(cutting);
            using var split=new BRepAlgoAPI_Splitter();
            split.SetArguments(args);split.SetTools(tools);split.SetNonDestructive(true);split.Build();
            if(!split.IsDone())throw InvalidProfile("Проверете равнината на разделяне.");
            return split.Shape();
        }
        using var section=new BRepAlgoAPI_Section(face,in plane,false);
        section.ComputePCurveOn1(true);section.Build();
        if(!section.IsDone())throw InvalidProfile("Неуспешно сечение.");
        using var line=section.Shape();
        using var edges=new TopExp_Explorer(line,TopAbs_ShapeEnum.TopAbs_EDGE);
        using var divide=new BRepFeat_SplitShape(original);
        int count=0;
        foreach(var item in edges){
            using var edge=TopoDS.Edge(item);divide.Add(edge,face);count++;
        }
        if(count==0)throw InvalidProfile("Равнината не пресича лицето.");
        divide.Build();
        if(!divide.IsDone())throw InvalidProfile("Лицето не може да бъде разделено.");
        return divide.Shape();
    }
    TopoDS_Shape DirectShape(PartStep s,TopoDS_Shape original){
        var f=s.Form;var d=f.Direct;double amount=s.Depth;
        P3 axis=f.Axis switch{0=>new(1,0,0),1=>new(0,1,0),_=>new(0,0,1)};
        if(f.Kind=="Scale"){
            if(amount<=.00001||Math.Abs(amount-1)<1e-9)throw InvalidProfile("Въведете положителен коефициент, различен от 1.");
            var bounds=new OCC.Core.Bnd.Bnd_Box();IncludeBounds(ref bounds,[f.Body]);
            var a=bounds.CornerMin();var b=bounds.CornerMax();
            var center=new gp_Pnt((a.X()+b.X())/2,(a.Y()+b.Y())/2,(a.Z()+b.Z())/2);
            var tr=new gp_Trsf();tr.SetScale(in center,amount);
            using var scaled=new BRepBuilderAPI_Transform(original,in tr,true);return scaled.Shape();
        }
        if(f.Kind=="Combine"){
            if(d.Tool==null||d.Tool==f.Body||!solids.TryGetValue(d.Tool,out var tool))throw InvalidProfile("Изберете две различни тела.");
            return f.Axis==2?Intersect(original,tool):Boolean(original,tool,f.Axis==1);
        }
        if(f.Kind=="SplitBody")return SplitDirect(original,null,PlaneAt(axis,amount));
        using var face=ResolveDirectFace(f);
        if(f.Kind=="SplitFace")return SplitDirect(original,face,PlaneAt(axis,amount));
        if(f.Kind=="DeleteFace"){
            using var remove=new BRepAlgoAPI_Defeaturing();
            using var list=new TopTools_ListOfShape();list.Append(face);
            remove.SetShape(original);remove.AddFacesToRemove(list);remove.Build();
            if(!remove.IsDone())throw InvalidProfile("Съседните повърхности не могат да затворят отвора.");
            return remove.Shape();
        }
        var n=d.Face.Normal;
        if(n.Length()<.99)throw InvalidProfile("Изберете плоско лице.");
        if(f.Kind=="Draft"||f.Kind=="MoveFace"&&Math.Abs(f.Second)>.00001){
            double angle=f.Kind=="Draft"?amount:f.Second;
            if(Math.Abs(angle)>=89||Math.Abs(angle)<.00001)throw InvalidProfile("Задайте ненулев ъгъл под 89°.");
            if(Math.Abs(n.Dot(axis))>.00001)throw InvalidProfile("Изберете ос, успоредна на лицето.");
            double radians=angle*Math.PI/180;
            double offset=f.Kind=="Draft"?f.Offset:axis.Dot(d.Face.Center)+amount/Math.Tan(radians);
            var neutral=PlaneAt(axis,offset);
            var direction=new gp_Dir(axis.X,axis.Y,axis.Z);
            using var draft=new BRepOffsetAPI_DraftAngle(original);
            draft.Add(face,in direction,radians,in neutral);
            if(!draft.AddDone())throw InvalidProfile("Наклонът е неприложим за това лице.");
            draft.Build();
            if(!draft.IsDone())throw InvalidProfile("Намалете ъгъла или сменете равнината.");
            return draft.Shape();
        }
        if(Math.Abs(amount)<.00001)throw InvalidProfile("Задайте ненулево отместване.");
        var v=new gp_Vec(n.X*amount,n.Y*amount,n.Z*amount);
        using var prism=new BRepPrimAPI_MakePrism(face,in v,true);
        using var swept=prism.Shape();
        return Boolean(original,swept,amount<0);
    }
    static int FaceCount(TopoDS_Shape shape){
        using var it=new TopExp_Explorer(shape,TopAbs_ShapeEnum.TopAbs_FACE);
        int count=0;foreach(var face in it)count++;return count;
    }
    void ApplyDirect(PartStep s,TopoDS_Shape original){
        var f=s.Form;var d=f.Direct;
        using var next=DirectShape(s,original);
        if(f.Kind=="SplitFace"&&FaceCount(next)<=FaceCount(original))throw InvalidProfile("Равнината не разделя лицето.");
        if(f.Kind=="DeleteFace"&&FaceCount(next)>=FaceCount(original))throw InvalidProfile("Лицето не може да се премахне с възстановяване.");
        if(f.Kind=="Combine"&&f.Axis==1&&Math.Abs(Mass(next)-Bodies[f.Body])<MinVolume)throw InvalidProfile("Телата не се пресичат.");
        var origins=new HashSet<int>(Origins[f.Body]){s.Id};
        if(f.Kind=="Combine"){
            origins.UnionWith(Origins[d.Tool]);
            if(!d.Keep)Remove(d.Tool);
        }
        Remove(f.Body);
        int count=0;
        Affected[s.Id]=[];
        foreach(var piece in Pieces(next)){
            string id=count++==0?f.Body:count==2?s.Id.ToString():$"{s.Id}.{count-1}";
            for(int suffix=2;solids.ContainsKey(id);suffix++)id=$"{s.Id}.{suffix}";
            Store(id,piece,new(origins));Affected[s.Id].Add(id);
        }
        if(count==0)throw InvalidProfile("Не остава материал. Проверете избраните тела.");
        if(f.Kind=="SplitBody"&&count<2)throw InvalidProfile("Равнината не разделя тялото.");
        if(f.Kind=="Combine"&&f.Axis==0&&count!=1)throw InvalidProfile("Телата трябва да се допират по лице или да се пресичат.");
        Volume=Bodies.Values.Sum();
    }
}
