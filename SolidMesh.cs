using System.Numerics;
using Clipper2Lib;
using OCC.Core.BRep;
using OCC.Core.BRepAdaptor;
using OCC.Core.BRepMesh;
using OCC.Core.GeomAbs;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopLoc;
using OCC.Core.TopoDS;

sealed partial class PartBody {
    public readonly List<int> FaceStarts=[];
    public readonly List<string> EdgeBodies=[];
    public readonly List<(int Start,int End,JointAnchor Anchor)> JointFaces=[];
    public void Finish(){
        JointFaces.Clear();
        Bores.Clear();
        FaceStarts.Clear();
        EdgeBodies.Clear();
        Faces.Clear();Edges.Clear();Planes.Clear();
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        foreach(var (key,solid) in solids)MeshPiece(key,solid,ref min,ref max);
        if(Faces.Count==0)throw new InvalidOperationException("Не е получено тяло.");
        Center=(min+max)/2;Extent=max-min;
    }
    void MeshPiece(string bodyKey,TopoDS_Shape solid,ref Vector3 min,ref Vector3 max){
        using var mesh=new BRepMesh_IncrementalMesh(solid,.025,false,.12,false);
        var borders=new Dictionary<(Vector3,Vector3),(Vector3 a,Vector3 b,Vector3 n,bool smooth,int plane)>();
        static Vector3 Key(Vector3 v)=>new(MathF.Round(v.X,4),MathF.Round(v.Y,4),MathF.Round(v.Z,4));
        using var explorer=new TopExp_Explorer(solid,TopAbs_ShapeEnum.TopAbs_FACE);
        foreach(var shape in explorer){
            using var face=TopoDS.Face(shape);
            using var location=new TopLoc_Location();
            using var tri=BRep_Tool.Triangulation(face,location);
            if(tri==null)throw new InvalidOperationException("Неуспешна визуализация на лице.");
            var tr=location.Transformation();
            var nodes=new P3[tri.NbNodes()+1];
            for(int i=1;i<nodes.Length;i++){
                var p=tri.Node(i).Transformed(tr);
                nodes[i]=new(p.X(),p.Y(),p.Z());
                var v=nodes[i].Float();min=Vector3.Min(min,v);max=Vector3.Max(max,v);
            }
            bool reverse=face.Orientation()==TopAbs_Orientation.TopAbs_REVERSED;
            using var surface=new BRepAdaptor_Surface(face);
            SketchPlane plane=null;
            if(surface.GetType()==GeomAbs_SurfaceType.GeomAbs_Plane){
                var axis=surface.Plane().Axis().Direction();
                var n=new P3(axis.X(),axis.Y(),axis.Z())*(reverse?-1:1);
                var u=Math.Abs(n.Z)>1-1e-12?new P3(Math.Sign(n.Z),0,0):n.Cross(new(0,0,1)).Unit();
                plane=new("Лице",nodes[1],u,n.Cross(u).Unit());
            }
            int start=Faces.Count;
            FaceStarts.Add(start);
            PathsD triangles=[];
            Dictionary<(int,int),Vector3> boundary=[];
            void Side(int a,int b,Vector3 normal){
                var key=a<b?(a,b):(b,a);
                if(!boundary.Remove(key))boundary[key]=normal;
            }
            for(int i=1;i<=tri.NbTriangles();i++){
                var t=tri.Triangle(i);
                int a=t.Value(1),b=t.Value(reverse?3:2),c=t.Value(reverse?2:3);
                var x=nodes[a];var y=nodes[b];var z=nodes[c];
                var normal=(y-x).Cross(z-x);
                if(normal.Length()<1e-14)continue;
                var unit=normal.Unit().Float();
                Side(a,b,unit);Side(b,c,unit);Side(c,a,unit);
                Faces.Add(new(x.Float(),y.Float(),z.Float(),z.Float(),false,plane==null?0:Planes.Count+1,bodyKey));
                if(plane!=null)triangles.Add([plane.Local(x),plane.Local(y),plane.Local(z)]);
            }
            if(plane!=null){
                var loops=Clipper.Union(triangles,new PathsD(),FillRule.NonZero,6);
                if(loops.Count==0)throw new InvalidOperationException("Лице с нулева площ.");
                Planes.Add(new(plane,loops,bodyKey));
                if(Faces.Count>start)JointFaces.Add((start,Faces.Count,JointAnchor.Flat(Faces,start,Faces.Count,plane.N)));
            }else if(surface.GetType()==GeomAbs_SurfaceType.GeomAbs_Cylinder&&Faces.Count>start){
                var cylinder=surface.Cylinder();
                var axis=cylinder.Axis();
                var d=axis.Direction();var p=axis.Location();
                P3 n=new(d.X(),d.Y(),d.Z()),origin=new(p.X(),p.Y(),p.Z());
                double low=double.PositiveInfinity,high=double.NegativeInfinity;
                for(int k=1;k<nodes.Length;k++){
                    double t=(nodes[k]-origin).Dot(n);low=Math.Min(low,t);high=Math.Max(high,t);
                }
                JointFaces.Add((start,Faces.Count,new(origin+n*((low+high)*.5),n,cylinder.Radius())));
                var f=Faces[start];
                var normal=Vector3.Cross(f.B-f.A,f.C-f.A);
                var center=(origin+n*((low+high)*.5)).Float();
                if(Vector3.Dot(normal,f.A-center)<0&&high-low>.0001&&
                    surface.LastUParameter()-surface.FirstUParameter()>=Math.Tau-1e-6)
                    Bores.Add(new(center,n.Float(),cylinder.Radius(),high-low));
            }
            foreach(var ((i,j),normal) in boundary){
                var a=nodes[i].Float();var b=nodes[j].Float();
                var u=Key(a);var v=Key(b);
                var key=(u.X,u.Y,u.Z).CompareTo((v.X,v.Y,v.Z))<0?(u,v):(v,u);
                int planeId=plane==null?0:Planes.Count;
                bool smooth=borders.TryGetValue(key,out var prior)&&Vector3.Dot(prior.n,normal)>.98
                    &&(prior.plane==0||planeId==0||prior.plane==planeId);
                borders[key]=(a,b,normal,smooth,planeId);
            }
        }
        foreach(var edge in borders.Values)if(!edge.smooth){
            Edges.Add((edge.a,edge.b));EdgeBodies.Add(bodyKey);
        }
    }

    // Intersect display triangles for the sketch underlay only. This never
    // feeds coordinates back into the solid model.
    public PathsD Section(SketchPlane plane,int side){
        PathsD result=[];
        foreach(var f in Planes){
            if(f.Plane.N.Dot(plane.N)*side>-.99999999||Math.Abs(plane.Distance(f.Plane.Origin))>.00001)continue;
            foreach(var loop in f.Loops)result.Add(new(loop.Select(p=>plane.Local(f.Plane.World(p)))));
        }
        if(result.Count>0)return result;
        List<(PointD a,PointD b)> cuts=[];
        P3 V(Vector3 p)=>new(p.X,p.Y,p.Z);
        foreach(var face in Faces){
            var pts=new[]{V(face.A),V(face.B),V(face.C)};
            PointD? start=null;
            for(int i=0;i<3;i++){
                var a=pts[i];var b=pts[(i+1)%3];
                double da=plane.Distance(a)-side*1e-5,db=plane.Distance(b)-side*1e-5;
                if((da<0)==(db<0))continue;
                var p=plane.Local(a+(b-a)*(da/(da-db)));
                if(start is {} q)cuts.Add((q,p));else start=p;
            }
        }
        bool Near(PointD a,PointD b)=>Math.Abs(a.x-b.x)+Math.Abs(a.y-b.y)<.0001;
        while(cuts.Count>0){
            var (a,b)=cuts[^1];cuts.RemoveAt(cuts.Count-1);
            PathD path=[a,b];
            while(!Near(path[0],path[^1])){
                int i=cuts.FindIndex(e=>Near(e.a,path[^1])||Near(e.b,path[^1]));
                if(i<0)break;
                path.Add(Near(cuts[i].a,path[^1])?cuts[i].b:cuts[i].a);cuts.RemoveAt(i);
            }
            if(path.Count>3&&Near(path[0],path[^1]))result.Add(path);
        }
        return result;
    }
}
