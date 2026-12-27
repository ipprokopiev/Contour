using System.Numerics;
using OCC.Core.BRepExtrema;
using OCC.Core.BRepGProp;
using OCC.Core.GProp;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;
using OCC.Core.GeomAbs;

record InspectionHit(Vector3 At,int Triangle=-1,EdgeRef Edge=null,int Component=0);
record InspectionValue(string Text,Vector3 A,Vector3 B,double Value,string Detail="");

sealed partial class PartBody {
    // All native queries run inside the rebuild, before the kernel releases its solids.
    void WithGeometry(InspectionHit hit,Action<TopoDS_Shape,Vector3?,double,Vector3?> use){
        if(hit.Edge is {} key){
            bool found=false;
            VisitEdges(key.Body,(id,edge,curve)=>{
                if(id!=key)return;
                found=true;
                if(curve.GetType()==GeomAbs_CurveType.GeomAbs_Circle){
                    var circle=curve.Circle();var p=circle.Location();
                    use(edge,null,circle.Radius(),new((float)p.X(),(float)p.Y(),(float)p.Z()));
                }else if(curve.GetType()==GeomAbs_CurveType.GeomAbs_Line){
                    var d=curve.Line().Direction();
                    use(edge,new((float)d.X(),(float)d.Y(),(float)d.Z()),0,null);
                }else use(edge,null,0,null);
            });
            if(found)return;
        }else{
            int wanted=FaceStarts.FindLastIndex(i=>i<=hit.Triangle),index=0;
            var anchor=JointFaces.FirstOrDefault(x=>x.Start<=hit.Triangle&&hit.Triangle<x.End).Anchor;
            foreach(var solid in solids.Values){
                using var faces=new TopExp_Explorer(solid,TopAbs_ShapeEnum.TopAbs_FACE);
                foreach(var f in faces){
                    if(index++!=wanted)continue;
                    using var face=TopoDS.Face(f);
                    use(face,anchor?.Radius==0?anchor.Normal.Float():null,anchor?.Radius??0,
                        anchor?.Radius>0?anchor.Point.Float():null);
                    return;
                }
            }
        }
        throw new InvalidOperationException("Изберете отново геометрията.");
    }
    public double SurfaceArea(){
        double sum=0;
        foreach(var solid in solids.Values){
            using var props=new GProp_GProps();
            BRepGProp.SurfaceProperties(solid,props,1e-8);sum+=props.Mass();
        }
        return sum;
    }
    public InspectionValue Inspect(InspectionHit first,InspectionHit second=null,bool centers=false){
        InspectionValue result=null;
        WithGeometry(first,(a,normal,r,center)=>{
            if(centers&&center==null)throw new InvalidOperationException("Посочете кръгов ръб или цилиндрична стена.");
            if(second==null){
                using var props=new GProp_GProps();
                if(first.Edge!=null)BRepGProp.LinearProperties(a,props);
                else BRepGProp.SurfaceProperties(a,props,1e-8);
                var value=props.Mass();
                string size=first.Edge!=null?$"Дължина   {value:0.###} мм":$"Площ   {value:0.###} мм²";
                var pt=centers?center.Value:first.At;
                result=new(r>0?$"Ø {2*r:0.###} мм   ·   R {r:0.###} мм":size,pt,pt,value,r>0?size:"");
                return;
            }
            WithGeometry(second,(b,other,r2,center2)=>{
                if(centers){
                    if(center2==null)throw new InvalidOperationException("Изберете втори кръгов ръб или цилиндър.");
                    var length=Vector3.Distance(center.Value,center2.Value);
                    result=new($"Центрове   {length:0.###} мм",center.Value,center2.Value,length);return;
                }
                using var dist=new BRepExtrema_DistShapeShape(a,b);
                if(!dist.IsDone()||dist.NbSolution()<1)throw new InvalidOperationException("Неуспешно измерване.");
                var p=dist.PointOnShape1(1);var q=dist.PointOnShape2(1);
                string angle="";
                if(normal.HasValue&&other.HasValue){
                    double degrees=Math.Acos(Math.Clamp(Math.Abs(Vector3.Dot(normal.Value,other.Value)),0,1))*180/Math.PI;
                    if((first.Edge==null)!=(second.Edge==null))degrees=90-degrees;
                    angle=$"Ъгъл   {degrees:0.###}°";
                }
                result=new($"{dist.Value():0.###} мм",new((float)p.X(),(float)p.Y(),(float)p.Z()),
                    new((float)q.X(),(float)q.Y(),(float)q.Z()),dist.Value(),angle);
            });
        });
        return result;
    }
}

sealed partial class CollisionMesh {
    public InspectionValue Clearance(CollisionMesh other){
        double best=double.PositiveInfinity;Vector3 from=default,to=default;
        void Test(Vector3 a,Vector3 b){
            double sq=Vector3.DistanceSquared(a,b);
            if(sq<best){best=sq;from=a;to=b;}
        }
        static Vector3 Closest(Vector3 p,Vector3 a,Vector3 d)=>
            a+d*Math.Clamp(Vector3.Dot(p-a,d)/Math.Max(d.LengthSquared(),1e-25f),0,1);
        void PointFace(Vector3 p,Tri t,bool reverse){
            var n=t.Normal;float norm=n.LengthSquared();if(norm<1e-22f)return;
            var q=p-n*(Vector3.Dot(p-t.A,n)/norm);
            if(Vector3.Dot(Vector3.Cross(t.B-t.A,q-t.A),n)<0||
               Vector3.Dot(Vector3.Cross(t.C-t.B,q-t.B),n)<0||
               Vector3.Dot(Vector3.Cross(t.A-t.C,q-t.C),n)<0)return;
            if(reverse)Test(q,p);else Test(p,q);
        }
        void Edges(Vector3 a,Vector3 u,Vector3 b,Vector3 v){
            Test(a,Closest(a,b,v));Test(Closest(b,a,u),b);
            var n=Vector3.Cross(u,v);float sq=n.LengthSquared();if(sq<1e-22f)return;
            float x=Vector3.Dot(Vector3.Cross(b-a,v),n)/sq,y=Vector3.Dot(Vector3.Cross(b-a,u),n)/sq;
            if(x>=0&&x<=1&&y>=0&&y<=1)Test(a+u*x,b+v*y);
        }
        static Vector3 Vertex(Tri f,int i)=>i==0?f.A:i==1?f.B:f.C;
        void Visit(Tri a,Node node){
            var gap=Vector3.Max(Vector3.Zero,Vector3.Max(node.Low-a.High,a.Low-node.High));
            if(gap.LengthSquared()>=best)return;
            if(node.Left!=null){Visit(a,node.Left);Visit(a,node.Right);return;}
            for(int k=node.Begin;k<node.End;k++){
                var b=other.faces[other.order[k]];
                for(int i=0;i<3;i++){
                    PointFace(Vertex(a,i),b,false);PointFace(Vertex(b,i),a,true);
                    for(int j=0;j<3;j++)Edges(Vertex(a,i),a.Edge(i),Vertex(b,j),b.Edge(j));
                }
            }
        }
        if(Intersects(other))return new("Контакт или пресичане",faces[0].A,faces[0].A,0);
        foreach(var f in faces)Visit(f,other.Tree);
        return new($"Хлабина ≈ {Math.Sqrt(best):0.###} мм",from,to,Math.Sqrt(best));
    }
}
