using OCC.Core.BRepAdaptor;
using OCC.Core.BRepFilletAPI;
using OCC.Core.BRep;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;
using System.Numerics;

record EdgeRef(string Body,P3 A,P3 M,P3 B);
record EdgeTreatment(bool Bevel,EdgeRef[] Edges);

sealed partial class PartBody {
    public readonly Dictionary<EdgeRef,Vector3[]> Rims=[];
    public readonly Dictionary<EdgeRef,DatumPick> CircleRims=[];
    // Use body-local bounds so moving or resizing a block preserves its edges.
    void VisitEdges(string id,Action<EdgeRef,TopoDS_Edge,BRepAdaptor_Curve> visit){
        var box=new OCC.Core.Bnd.Bnd_Box();
        IncludeBounds(ref box,[id]);
        var a=box.CornerMin();var b=box.CornerMax();
        using var it=new TopExp_Explorer(solids[id],TopAbs_ShapeEnum.TopAbs_EDGE);
        HashSet<EdgeRef> seen=[];
        foreach(var shape in it){
            using var edge=TopoDS.Edge(shape);
            if(BRep_Tool.Degenerated(edge))continue;
            using var c=new BRepAdaptor_Curve(edge);
            P3 At(double t){
                var p=c.Value(c.FirstParameter()+(c.LastParameter()-c.FirstParameter())*t);
                return new((p.X()-a.X())/(b.X()-a.X()),(p.Y()-a.Y())/(b.Y()-a.Y()),(p.Z()-a.Z())/(b.Z()-a.Z()));
            }
            var key=new EdgeRef(id,At(0),At(.5),At(1));
            if(seen.Add(key))visit(key,edge,c);
        }
    }
    public void ReadRims(){
        foreach(var id in Bodies.Keys)VisitEdges(id,(key,edge,c)=>{
            int n=c.GetType()==OCC.Core.GeomAbs.GeomAbs_CurveType.GeomAbs_Line?1:96;
            var pts=new Vector3[n+1];
            for(int i=0;i<=n;i++){
                var p=c.Value(c.FirstParameter()+(c.LastParameter()-c.FirstParameter())*i/n);
                pts[i]=new((float)p.X(),(float)p.Y(),(float)p.Z());
            }
            Rims[key]=pts;
            if(c.GetType()==OCC.Core.GeomAbs.GeomAbs_CurveType.GeomAbs_Circle){
                var circle=c.Circle();var p=circle.Location();var d=circle.Axis().Direction();
                CircleRims[key]=new(new(p.X(),p.Y(),p.Z()),new(d.X(),d.Y(),d.Z()),circle.Radius());
            }
        });
    }
    public void Treat(PartStep s){
        var feature=s.Treatment;
        if(feature.Edges.Length==0||!double.IsFinite(s.Depth)||s.Depth<.001)throw new InvalidOperationException("Изберете ръб и положителен размер.");
        foreach(var group in feature.Edges.GroupBy(e=>e.Body)){
            string id=group.Key;
            if(!solids.ContainsKey(id))throw new InvalidOperationException("Липсва тяло.");
            using var round=feature.Bevel?null:new BRepFilletAPI_MakeFillet(solids[id]);
            using var bevel=feature.Bevel?new BRepFilletAPI_MakeChamfer(solids[id]):null;
            var pending=group.ToList();
            VisitEdges(id,(key,edge,c)=>{
                bool Near(P3 x,P3 y)=>(x-y).Length()<1e-5;
                int index=pending.FindIndex(k=>Near(k.M,key.M)&&
                    (Near(k.A,key.A)&&Near(k.B,key.B)||Near(k.A,key.B)&&Near(k.B,key.A)));
                if(index<0)return;
                pending.RemoveAt(index);
                if(feature.Bevel)bevel.Add(s.Depth,edge);else round.Add(s.Depth,edge);
            });
            if(pending.Count>0)throw new InvalidOperationException("Ръбът е променен. Изберете го отново.");
            if(feature.Bevel)bevel.Build();else round.Build();
            if(!(feature.Bevel?bevel.IsDone():round.IsDone()))throw new InvalidOperationException("Намалете размера или сменете ръбовете.");
            var next=feature.Bevel?bevel.Shape():round.Shape();
            var origins=Origins[id];Remove(id);Store(id,next,origins);
        }
        Volume=Bodies.Values.Sum();
    }
}
