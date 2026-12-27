using System.Numerics;

record Bore(Vector3 Center,Vector3 Axis,double Radius,double Depth);
record Mount(int Owner,Bore Local,Vector3 Center,Vector3 Axis);

sealed partial class PartBody {
    public readonly List<Mount> Mounts=[];
}

partial class Contour {
    Mount mount;
    int entrySign=1;
    void SelectAtHole(Point pixel,int hit){
        if(Slice!=null||body.Mounts.Count==0){SelectComponent(hit);return;}
        var (r,d,depth,k)=view.Basis(body,yaw,elevation,modelZoom);
        var origin=body.Center+(r*(pixel.X-view.Width*.5f-modelPan.X)+d*(pixel.Y-view.Height*.5f-modelPan.Y))/k;
        var surface=SurfaceHit(body,pixel);
        float front=surface==null?float.NegativeInfinity:Vector3.Dot(surface.At-origin,depth);
        Mount candidate=null;
        float best=float.NegativeInfinity;
        foreach(var seat in body.Mounts){
            if(!AcceptComponent(seat.Owner))continue;
            float dot=Vector3.Dot(depth,seat.Axis);
            if(Math.Abs(dot)<.005)continue;
            int sign=Math.Sign(dot);
            var end=seat.Center+seat.Axis*(float)(sign*seat.Local.Depth/2);
            float at=Vector3.Dot(end-origin,seat.Axis)/dot;
            if(at<front-.002||at<=best)continue;
            if(Vector3.Distance(origin+depth*at,end)>seat.Local.Radius+.001)continue;
            best=at;entrySign=sign;candidate=seat;
        }
        SelectComponent(candidate?.Owner??hit,candidate);
    }
    void DrawMount(Mount seat,Vector3 r,Vector3 d,float k){
        var axis=seat.Axis;
        var u=Vector3.Normalize(Vector3.Cross(axis,Math.Abs(axis.Z)>.9?Vector3.UnitX:Vector3.UnitZ));
        var v=Vector3.Cross(axis,u);
        var center=seat.Center+axis*(float)(entrySign*seat.Local.Depth/2)-body.Center;
        PointF Point(double angle){
            var p=center+(u*(float)Math.Cos(angle)+v*(float)Math.Sin(angle))*(float)seat.Local.Radius;
            return new(view.Width/2f+modelPan.X+k*Vector3.Dot(p,r),view.Height/2f+modelPan.Y+k*Vector3.Dot(p,d));
        }
        view.PathGL(3,sideB,Enumerable.Range(0,65).Select(i=>Point(i*Math.Tau/64)),3);
    }
    Component StockComponent(Stock item,Sheet source,double length,Mount seat,int sign){
        var mesh=ComponentMesh(source);
        string name=item.Name(length);
        if(seat==null){
            double x=Parts.Count==0?0:body.Center.X+body.Extent.X/2+10+mesh.Extent.X/2;
            return new(name,source,new(x,0,0),Fixed:Parts.Count==0);
        }
        if(!body.Mounts.Contains(seat)||!item.Fits(2*seat.Local.Radius))
            throw new InvalidOperationException("Проверете избрания отвор и размера на детайла.");
        var bore=seat.Local;
        var normal=sign*bore.Axis;
        var location=bore.Center+normal*(item.Kind==StockKind.Stud?0:(float)bore.Depth/2);
        var from=new JointAnchor(default,new(0,0,1),item.D/2);
        var target=new JointAnchor(new(location.X,location.Y,location.Z),new(normal.X,normal.Y,normal.Z),bore.Radius);
        return new(name,source,Parent:seat.Owner){Joint=new(from,target)};
    }
}
