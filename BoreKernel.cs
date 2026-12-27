using OCC.Core.gp;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.BRepOffsetAPI;
using OCC.Core.BRepPrimAPI;
using OCC.Core.TopoDS;
using OCC.Core.Geom;
using OCC.Core.Geom2d;

sealed partial class PartBody {
    public readonly List<System.Numerics.Vector3[]> ThreadLines=[];
    public void AddThreadSymbols(){
        foreach(var s in Resolved.Where(s=>!s.Suppressed&&s.Spec is {Kind:"Tap" or "Stud",Model:false})){
            double radius=s.Spec.A/2-(s.Spec.Kind=="Tap"?.541266*s.Spec.B:0);
            int count=(int)Math.Clamp(Math.Ceiling(32*Math.Abs(s.Depth)/s.Spec.B),32,8192);
            foreach(var center in HoleCenters(s)){
                var points=new System.Numerics.Vector3[count+1];
                for(int i=0;i<=count;i++){
                    double z=s.Depth*i/count,angle=Math.Tau*z/s.Spec.B;
                    points[i]=(center+s.Plane.N*z+s.Plane.U*(radius*Math.Cos(angle))+s.Plane.V*(radius*Math.Sin(angle))).Float();
                }
                ThreadLines.Add(points);
            }
        }
    }
    public static IEnumerable<P3> HoleCenters(PartStep s){
        var circles=s.Items.Where(o=>o["t"]==1&&o.GetValueOrDefault("guide")==0&&
            (s.Regions==null||s.Regions.Contains("1."+o["uid"]))).ToArray();
        if(circles.Length==0||circles.Length!=(s.Regions?.Length??s.Items.Count(o=>o.GetValueOrDefault("guide")==0)))
            throw InvalidProfile("Изберете само кръгове за позициите на отворите или резбите.");
        return circles.Select(o=>s.Plane.World(o["x"],o["y"]));
    }
    static TopoDS_Shape Bore(PartStep s,List<List<Segment>> paths){
        var spec=s.Spec;
        bool external=spec.Kind=="Stud",thread=external||spec.Kind=="Tap";
        if(s.Cut==external||s.Mode==BodyMode.Intersect)throw InvalidProfile(external?"Изберете изтегляне.":"Изберете изрязване.");
        double r=spec.A/2,pitch=spec.B,length=Math.Abs(s.Depth);
        if(r<=0||thread&&(pitch<=0||pitch>=r))throw InvalidProfile("Проверете диаметъра и стъпката.");
        var normal=s.Plane.N*Math.Sign(s.Depth);
        var dir=new gp_Dir(normal.X,normal.Y,normal.Z);
        var u=s.Plane.U;var along=new gp_Dir(u.X,u.Y,u.Z);
        TopoDS_Shape total=null;
        try{
            foreach(var center in HoleCenters(s)){
                var start=Point(center);var axis=new gp_Ax2(in start,in dir,in along);
                using var baseOp=new BRepPrimAPI_MakeCylinder(in axis,thread&&!external?r-.541266*pitch:r,length);
                using var shaft=baseOp.Shape();
                TopoDS_Shape tool;
                if(spec.Kind is "Counter" or "Sink"){
                    double head=spec.B/2;
                    if(head<=r||spec.C<=0||spec.Kind=="Sink"&&spec.C>=180)throw InvalidProfile("Проверете диаметъра, дълбочината и ъгъла на главата.");
                    double height=spec.Kind=="Counter"?spec.C:(head-r)/Math.Tan(spec.C*Math.PI/360);
                    if(height>=length)throw InvalidProfile("Главата е по-дълбока от отвора.");
                    if(spec.Kind=="Counter"){
                        using var cap=new BRepPrimAPI_MakeCylinder(in axis,head,height);
                        using var shape=cap.Shape();tool=Boolean(shaft,shape,false);
                    }else{
                        using var cap=new BRepPrimAPI_MakeCone(in axis,head,r,height);
                        using var shape=cap.Shape();tool=Boolean(shaft,shape,false);
                    }
                }else if(thread&&spec.Model){
                    if(length/pitch>80||length<pitch)throw InvalidProfile("За моделирана резба задайте от 1 до 80 навивки.");
                    using var groove=HelicalTool(axis,center,normal,u,r,pitch,length,external);
                    tool=Boolean(shaft,groove,external);
                }else tool=baseOp.Shape();
                if(total==null)total=tool;
                else{
                    using(tool){var merged=Boolean(total,tool,false);total.Dispose();total=merged;}
                }
            }
            return total;
        }catch{total?.Dispose();throw;}
    }
    static TopoDS_Shape HelicalTool(gp_Ax2 axis,P3 origin,P3 n,P3 u,double r,double pitch,double length,bool external){
        // A straight line in cylindrical UV space gives a constant-pitch helix.
        var axes=new gp_Ax3(in axis);
        using var surface=new Geom_CylindricalSurface(in axes,r);
        var uv=new gp_Pnt2d(0,0);var dir=new gp_Dir2d(Math.Tau,pitch);
        using var line=new Geom2d_Line(in uv,in dir);
        double slope=Math.Sqrt(Math.Tau*Math.Tau+pitch*pitch)/pitch;
        using var edgeOp=new BRepBuilderAPI_MakeEdge(line,surface,0,length*slope);
        using var edge=edgeOp.Edge();
        if(!OCC.Core.BRepLib.BRepLib.BuildCurves3d(edge))throw InvalidProfile("Невалидна винтова линия.");
        using var pathOp=new BRepBuilderAPI_MakeWire(edge);
        using var path=pathOp.Wire();
        var axisDir=new gp_Dir(n.X,n.Y,n.Z);
        double root=external?r-.61343*pitch:r;
        double outside=external?r+.02*pitch:r-.561266*pitch;
        double flat=pitch*(external?.08333:.0625);
        double wide=flat+Math.Abs(outside-root)/Math.Sqrt(3);
        gp_Pnt At(double radius,double z)=>Point(origin+u*radius+n*z);
        var a=At(root,-flat);var b=At(root,flat);var c=At(outside,wide);var d=At(outside,-wide);
        using var section=new BRepBuilderAPI_MakePolygon(in a,in b,in c,in d,true);
        using var profile=section.Wire();
        using var pipe=new BRepOffsetAPI_MakePipeShell(path);
        pipe.SetMode(in axisDir);pipe.Add(profile);pipe.Build();
        if(!pipe.IsDone()||!pipe.MakeSolid())throw InvalidProfile("Неуспешна резба. Проверете дължината и стъпката.");
        using var swept=pipe.Shape();
        using var trimOp=new BRepPrimAPI_MakeCylinder(in axis,r+pitch,length);
        using var trim=trimOp.Shape();
        return Intersect(swept,trim);
    }
}
