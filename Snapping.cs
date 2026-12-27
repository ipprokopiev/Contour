partial class Contour {
    (double X,double Y)? snap;
    (double X,double Y) rectStart;

    void SetSnap((double X,double Y)? next){
        if(snap==next)return;
        snap=next;view.Invalidate();
    }

    (double X,double Y)? SnapTo(Point pixel){
        double best=Math.Pow(12*view.DeviceDpi/96d,2);
        (double X,double Y)? match=null;
        void Check(double x,double y){
            double d=Dist2(pixel,ScreenPt(x,y));
            if(d<best){best=d;match=(x,y);}
        }
        void ScreenEnd(PointF p)=>Check((p.X-ox)/scale,(p.Y-oy)/scale);
        if(Part!=null){
            Check(doc.w/2,doc.h/2);
            foreach(var p in SketchDatumPoints())Check(p.x,p.y);
            foreach(var loop in reference){
                foreach(var p in loop)Check(p.x,p.y);
                Check((loop.Min(p=>p.x)+loop.Max(p=>p.x))/2,(loop.Min(p=>p.y)+loop.Max(p=>p.y))/2);
            }
        }
        for(int j=doc.list.Count-1;j>=-1;j--){
            if(dragging&&j==sel)continue;
            var o=OwnerFields(j);
            if(j<0&&FlatBox() is {} box){
                foreach(var v in box.Boundary(SheetPath()))Check(v.x,v.y);
                continue;
            }
            if(TypeOf(o) is 1 or 6)Check(o["x"],o["y"]);
            if(TypeOf(o)==6)Check(o["x2"],o["y2"]);
            if(TypeOf(o)==9){
                foreach(var pt in ControlsOf(o))Check(pt.x,pt.y);
                if(CurveOf(o)==CurveType.Ellipse){
                    foreach(int sign in new[]{-1,1}){
                        Check(o["x"]+sign*o["w"]/2,o["y"]);Check(o["x"],o["y"]+sign*o["h"]/2);
                    }
                }
            }
            for(int i=0;i<CornerCount(o);i++){
                var vertex=AtVertex(o,i);
                var (radius,cut,other)=Existing(o,i);
                if(cut>0){
                    var ends=ChamferEnds(vertex,cut,other);
                    ScreenEnd(ends.A);ScreenEnd(ends.B);
                }else if(radius>0){
                    var arc=ArcAt(o,i,radius,false);
                    ScreenEnd(arc.PointAt(-arc.HalfSweep));ScreenEnd(arc.PointAt(arc.HalfSweep));
                }else Check(vertex.X,vertex.Y);
            }
        }
        SetSnap(match);
        return match;
    }

    void DrawSnap(){
        if(inModel||snap is not {} hit)return;
        var p=ScreenPt(hit.X,hit.Y);
        float unit=view.DeviceDpi/96f;
        void Disk(float r,Color color)=>view.PathGL(9,color,Enumerable.Range(0,32).Select(i=>{
            double a=i*Math.Tau/32;
            return new PointF(p.X+unit*r*(float)Math.Cos(a),p.Y+unit*r*(float)Math.Sin(a));
        }));
        Disk(8,Color.White);Disk(6,blue);Disk(2,Color.White);
    }

    void TestSnap(){
        doc=new();Open();Fit();
        var circle=Make(1,new(310,180));circle["x"]=310.12345;circle["locked"]=1;
        var rect=Make(4,new(70,50));
        doc.list.AddRange([circle,rect]);
        var a=Point.Round(ScreenPt(rect["x"]+rect["w"],rect["y"]+rect["h"]));
        var b=Point.Round(ScreenPt(circle["x"],circle["y"]));
        a.Offset(5,-3);b.Offset(-4,5);
        foreach(var (start,stop) in new[]{(a,b),(b,a)}){
            Choose(4);PointerMove(start);view.Refresh();
            if(snap==null)throw new Exception("Rectangle hover");
            PointerDown(start);PointerMove(stop);view.Refresh();
            var r=Selected;
            if(snap==null||r["x"]!=rect["x"]+rect["w"]||r["y"]!=rect["y"]+rect["h"]||
               r["x"]+r["w"]!=circle["x"]||r["y"]+r["h"]!=circle["y"])
                throw new Exception("Rectangle anchors");
            view.Capture=false;Undo();
        }
        Choose(4);PointerMove(new(a.X+50,a.Y+10));
        if(snap!=null)throw new Exception("Snap release");
    }
}
