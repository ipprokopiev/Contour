using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    sealed record HandleDrag(Item Before,int Pole,Point Press);
    HandleDrag curveDrag;
    int selectedPole=-1;
    PathD Handles(Item o){
        if(CurveOf(o)==CurveType.Spline)return Net(o).Poles;
        if(CurveOf(o)==CurveType.Ellipse){
            var e=EllipseOf(o);
            return [e.At(0),e.At(Math.PI/2),e.At(Math.PI),e.At(3*Math.PI/2)];
        }
        return ControlsOf(o);
    }
    bool CanHandle=>!Multi&&tool==0&&Selected is {} o&&TypeOf(o)==9&&!Locked(o)&&
        CurveOf(o) is CurveType.Spline or CurveType.Arc or CurveType.Ellipse;
    void DrawCurveHandles(){
        if(!CanHandle)return;
        var points=Handles(Selected);
        PointF P(int j)=>ScreenPt(points[j].x,points[j].y);
        bool spline=CurveOf(Selected)==CurveType.Spline;
        if(spline)for(int j=0;j<points.Count-1;j++)if(j%3!=1)view.Line(muted,P(j),P(j+1));
        for(int j=0;j<points.Count;j++){
            var p=P(j);bool handle=spline&&j%3!=0;
            float radius=j==selectedPole?6:handle?4:5;
            var dot=Enumerable.Range(0,20).Select(i=>new PointF(p.X+radius*MathF.Cos(i*MathF.PI/10),p.Y+radius*MathF.Sin(i*MathF.PI/10))).ToArray();
            view.PathGL(9,j==selectedPole?selectionInk:handle?Color.White:blue,dot);
            view.PathGL(2,handle?blue:navy,dot,1.3f);
        }
    }
    bool BeginHandle(Point pixel){
        if(!CanHandle||AdditiveSelection)return false;
        int hit=-1;double best=81;
        var points=Handles(Selected);
        for(int i=0;i<points.Count;i++){
            var v=points[i];double distance=Dist2(pixel,ScreenPt(v.x,v.y));
            if(distance<best){best=distance;hit=i;}
        }
        if(hit<0)return false;
        selectedPole=hit;curveDrag=new(new(Selected),hit,pixel);
        view.Capture=true;view.Cursor=Cursors.SizeAll;view.Invalidate();return true;
    }
    static void SetArm(Item o,int index,PointD point,bool smooth){
        var net=Net(o);int last=net.Poles.Count-1;
        int anchor=index%3==1?index-1:index+1;
        var a=net.Poles[anchor];
        if(Length2D(a,point)<.00001)return;
        SetHandle(o,index,point,a);
        int opposite=2*anchor-index;
        if(ClosedCurve(o))opposite=(opposite+last)%last;
        if(smooth&&opposite>0&&opposite<last){
            double ratio=net.Weights[index]/net.Weights[opposite];
            SetHandle(o,opposite,Mix(a,point,-ratio),a);
        }
    }
    void MoveHandle(Point pixel){
        if(curveDrag is not {} drag||Dist2(pixel,drag.Press)<4)return;
        var world=World(pixel);PointD p=new(Math.Round(world.X,3),Math.Round(world.Y,3));
        var o=new Item(drag.Before);int i=drag.Pole;
        bool spline=CurveOf(o)==CurveType.Spline;
        if(CurveOf(o)==CurveType.Ellipse){
            var e=EllipseOf(o);double angle=e.Rotation+i*Math.PI/2;
            double size=Math.Abs((p.x-e.Center.x)*Math.Cos(angle)+(p.y-e.Center.y)*Math.Sin(angle))*2;
            if(size<.01)return;
            bool width=(i%2==0)==(o["w"]>=o["h"]);
            o[width?"w":"h"]=size;
            if(!ClosedCurve(o)&&(o["w"]>=o["h"])!=(drag.Before["w"]>=drag.Before["h"]))
                o["start"]+=o["w"]>=o["h"]?Math.PI/2:-Math.PI/2;
        }else if(spline&&i%3!=0)SetArm(o,i,p,(ModifierKeys&Keys.Alt)==0);
        else{
            var pts=ControlsOf(o);int j=spline?i/3%pts.Count:i;
            pts[j]=p;
            try{
                var next=CurveItem(pts,ClosedCurve(o),CurveOf(o));
                if(next["count"]!=pts.Count)return;
                foreach(var pair in next)o[pair.Key]=pair.Value;
            }catch(InvalidOperationException){return;}
        }
        doc.list[sel]=o;view.Invalidate();
    }
    void EndHandle(bool apply){
        if(curveDrag is not {} drag)return;
        curveDrag=null;
        var changed=Selected;doc.list[sel]=drag.Before;
        if(apply&&!changed.SequenceEqual(drag.Before)){Push();doc.list[sel]=changed;}
        view.Capture=false;view.Cursor=Cursors.Default;PanelFields();view.Invalidate();
    }
    void SplineOptions(Item o){
        var net=Net(o);
        int last=net.Poles.Count-1;
        int index=selectedPole>=0&&selectedPole<=last?selectedPole:0;
        right.Controls.Add(Caption($"Полюс {index+1}   ·   NURBS",218));
        right.Controls.Add(ActionButton($"Тегло   {Num(net.Weights[index])}   ✎","",216,()=>{
            var result=Ask("Тегло на полюса",["Тегло"],[net.Weights[index]],v=>v[0]>=.001&&v[0]<=1000,
                "1 е стандартното тегло. По-голямо тегло привлича кривата към точката.");
            if(result==null)return;
            Push();o["wt"+index]=result[0];
            if(ClosedCurve(o)&&(index==0||index==last))o["wt0"]=o["wt"+last]=result[0];
            PanelFields();view.Invalidate();
        }));
        int arm=index%3!=0?index:index==last?index-1:index+1;
        int anchor=arm%3==1?arm-1:arm+1;
        var a=net.Poles[anchor];var b=net.Poles[arm];
        right.Controls.Add(ActionButton("Допирателна…","",216,()=>{
            var result=Ask("Допирателна",["Ъгъл (°)","Дължина (мм)"],[Math.Atan2(b.y-a.y,b.x-a.x)*180/Math.PI,Length2D(a,b)],
                v=>v[1]>.0001,"Посока на избраното рамо. Положителният ъгъл е по часовника.");
            if(result==null)return;
            double r=result[0]*Math.PI/180;
            Push();SetArm(o,arm,new(a.x+result[1]*Math.Cos(r),a.y+result[1]*Math.Sin(r)),true);
            PanelFields();view.Invalidate();
        }));
        PartNote("Влачете белите точки за плавен преход. Alt променя само едното рамо.",76);
    }
}
