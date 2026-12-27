using OCC.Core.gp;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.BRepOffsetAPI;
using OCC.Core.BRepPrimAPI;
using OCC.Core.TopTools;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;
using OCC.Core.BRepAdaptor;

record FormFeature(string Kind,string Body,int Axis,double Offset,int Count,double Second=0,SketchPlane Opening=null){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Construction Datum{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ReferenceId{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DirectEdit Direct{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LoftSection[] Sections{get;init;}
    public bool Ruled{get;init;}
    public string Title=>Kind switch{
        "Datum"=>Datum.Title,
        "PressPull"=>"Избутай / издърпай","MoveFace"=>"Премести лице","DeleteFace"=>"Премахни лице",
        "SplitBody"=>"Раздели тяло","SplitFace"=>"Раздели лице","Draft"=>"Наклон на лице",
        "Scale"=>"Мащабирай тяло","Combine"=>"Комбинирай тела",
        "Loft"=>"Преход (Loft)","Revolve"=>"Завъртане","Shell"=>"Кухо тяло","Mirror"=>"Огледално копие","Linear"=>"Линеен масив",_=>"Кръгов масив"};
}

sealed partial class PartBody {
    static TopoDS_Shape Revolve(PartStep s,TopoDS_Shape profile){
        var f=s.Form;
        var origin=f.Axis==0?s.Plane.World(0,f.Offset):s.Plane.World(f.Offset,0);
        var dir=f.Axis==0?s.Plane.U:s.Plane.V;
        if(f.ReferenceId>0){origin=f.Opening.Origin;dir=f.Opening.N;}
        if(f.ReferenceId>0&&(Math.Abs(s.Plane.Distance(origin))>.00001||Math.Abs(s.Plane.N.Dot(dir))>.00001))
            throw new InvalidOperationException("Оста трябва да лежи в равнината на скицата.");
        var p=Point(origin);var n=new gp_Dir(dir.X,dir.Y,dir.Z);
        var axis=new gp_Ax1(in p,in n);
        if(Math.Abs(s.Depth)>360||Math.Abs(s.Depth)<.001)throw new InvalidOperationException("Ъгълът трябва да е до 360° и различен от нула.");
        using var op=new BRepPrimAPI_MakeRevol(profile,in axis,s.Depth*Math.PI/180,true);
        if(!op.IsDone())throw new InvalidOperationException("Проверете оста на въртене.");
        return op.Shape();
    }
    public void FormBody(PartStep s){
        var f=s.Form;
        if(!solids.TryGetValue(f.Body,out var original))throw new InvalidOperationException("Липсва избраното тяло.");
        if(f.Direct!=null){ApplyDirect(s,original);return;}
        if(f.Kind=="Shell"){
            if(s.Depth<=0||f.Opening==null)throw new InvalidOperationException("Изберете лице и положителна дебелина.");
            using var faces=new TopTools_ListOfShape();
            using var it=new TopExp_Explorer(original,TopAbs_ShapeEnum.TopAbs_FACE);
            double best=double.MaxValue,nearest=double.MaxValue;
            TopoDS_Face opening=null;
            foreach(var shape in it){
                using var face=TopoDS.Face(shape);
                using var surface=new BRepAdaptor_Surface(face);
                if(surface.GetType()!=OCC.Core.GeomAbs.GeomAbs_SurfaceType.GeomAbs_Plane)continue;
                var plane=surface.Plane();
                var dir=plane.Axis().Direction();
                var normal=new P3(dir.X(),dir.Y(),dir.Z())*(face.Orientation()==TopAbs_Orientation.TopAbs_REVERSED?-1:1);
                if(normal.Dot(f.Opening.N)<.999999)continue;
                var pos=plane.Location();
                double dist=Math.Abs(f.Opening.Distance(new(pos.X(),pos.Y(),pos.Z())));
                var bounds=new OCC.Core.Bnd.Bnd_Box();
                OCC.Core.BRepBndLib.BRepBndLib.AddOptimal(face,ref bounds,false,false);
                var lo=bounds.CornerMin();var hi=bounds.CornerMax();var anchor=f.Opening.Origin;
                var close=(new P3(Math.Clamp(anchor.X,lo.X(),hi.X()),Math.Clamp(anchor.Y,lo.Y(),hi.Y()),
                    Math.Clamp(anchor.Z,lo.Z(),hi.Z()))-anchor).Length();
                if(dist>best+1e-6||Math.Abs(dist-best)<1e-6&&close>=nearest)continue;
                best=dist;nearest=close;opening?.Dispose();opening=TopoDS.Face(shape);
            }
            if(opening==null)throw new InvalidOperationException("Липсва отвореното лице.");
            using(opening)faces.Append(opening);
            using var shell=new BRepOffsetAPI_MakeThickSolid();
            shell.MakeThickSolidByJoin(original,faces,-s.Depth,.0001);
            if(!shell.IsDone())throw new InvalidOperationException("Намалете дебелината.");
            var next=shell.Shape();
            if(Mass(next)>=Bodies[f.Body]){next.Dispose();throw new InvalidOperationException("Невалидна дебелина.");}
            var origins=Origins[f.Body];Remove(f.Body);Store(f.Body,next,origins);
        }else{
            if(f.Count<2||f.Count>100||f.Axis<0||f.Axis>2)throw new InvalidOperationException("Брой от 2 до 100.");
            var v=f.Axis switch{0=>new P3(1,0,0),1=>new P3(0,1,0),_=>new P3(0,0,1)};
            if(f.ReferenceId>0)v=f.Opening.N;
            var n=new gp_Dir(v.X,v.Y,v.Z);
            var center=f.Axis switch{0=>new P3(0,f.Offset,f.Second),1=>new P3(f.Offset,0,f.Second),_=>new P3(f.Offset,f.Second,0)};
            if(f.ReferenceId>0)center=f.Opening.Origin;
            for(int i=1;i<f.Count;i++){
                var tr=new gp_Trsf();
                if(f.Kind=="Mirror"){
                    var p=Point(f.ReferenceId>0?center:v*s.Depth);var plane=new gp_Ax2(in p,in n);tr.SetMirror(in plane);
                }else if(f.Kind=="Linear"){
                    if(Math.Abs(s.Depth)<.001)throw new InvalidOperationException("Задайте ненулева стъпка.");
                    var vec=new gp_Vec(v.X*i*s.Depth,v.Y*i*s.Depth,v.Z*i*s.Depth);tr.SetTranslation(in vec);
                }else if(f.Kind=="Circular"){
                    if(Math.Abs(s.Depth)<.001||Math.Abs(s.Depth)>360)throw new InvalidOperationException("Задайте ъгъл до 360°.");
                    var p=Point(center);var axis=new gp_Ax1(in p,in n);
                    tr.SetRotation(in axis,i*s.Depth*Math.PI/180/(Math.Abs(s.Depth)==360?f.Count:f.Count-1));
                }else throw new InvalidOperationException("Непозната операция.");
                using var copy=new BRepBuilderAPI_Transform(original,in tr,true);
                Store(i==1?s.Id.ToString():$"{s.Id}.{i}",copy.Shape(),[]);
            }
        }
        Volume=Bodies.Values.Sum();
    }
}
