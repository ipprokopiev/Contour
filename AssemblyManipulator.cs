using System.Numerics;

partial class Contour {
    static readonly Vector3[] worldAxes=[Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ];
    static readonly Color[] axisColors=[Color.FromArgb(206,53,51),Color.FromArgb(0,136,82),Color.FromArgb(16,103,224)];
    bool stopFreeMotion=true;
    int hotAxis;
    AxisMove axisDrag;
    bool CanManipulate=>inModel&&Parts!=null&&picked>0&&picked<=Parts.Count&&
        Parts[picked-1] is {Fixed:false,Hidden:false,Parent:0}&&jointMode==null&&inspection==null&&navMode==null;
    sealed record AxisHandle(int Key,Vector2 Center,Vector2[] Points,Vector2 Scale,Vector2 U,Vector2 V){
        public int Axis=>Math.Abs(Key)-1;
        public bool Turn=>Key<0;
        public string Name=>"XYZ"[Axis].ToString();
        public Vector2 Grip=>Turn?Points[Points.Length/2]:Points[^1];
        public Vector2 Label=>Grip+Vector2.Normalize(Scale)*21;
        public double Direction(Vector2 point){
            var v=point-Center;
            // Undo the orthographic projection of the two rotation plane axes.
            return Math.Atan2(U.X*v.Y-U.Y*v.X,v.X*V.Y-v.Y*V.X);
        }
        public bool EdgeOn=>Math.Abs(U.X*V.Y-U.Y*V.X)<.12f;
    }
    sealed class AxisMove(AxisHandle handle,Point press,Component start){
        public readonly AxisHandle Handle=handle;
        public readonly Point Press=press;
        public readonly Component Start=start;
        public Point Last=press;
        public double Amount,Requested;
        public bool Moved;
        public PartBody Preview;
        public List<Component> Items;
        public ContactPair? Contact;
    }
    IEnumerable<AxisHandle> Handles(){
        var (r,d,_,factor)=view.Basis(body,yaw,elevation,modelZoom);
        if(factor<=0)yield break;
        Vector2 Project(Vector3 p)=>new(Vector3.Dot(r,p),Vector3.Dot(d,p));
        var origin=new Vector2(view.Width*.5f+modelPan.X,view.Height*.5f+modelPan.Y);
        var center=origin+Project((axisDrag?.Items??Parts)[picked-1].Center.Float()-body.Center)*factor;
        var basis=worldAxes.Select(Project).ToArray();
        float size=view.DeviceDpi/96f;
        for(int i=0;i<3;i++){
            var a=basis[i];
            bool endOn=a.Length()<.15f;
            var direction=endOn?new Vector2(0,-1):Vector2.Normalize(a);
            var tip=center+direction*(endOn?0:88*size);
            yield return new(i+1,center,[center+direction*10*size,tip],(endOn?direction:a)*factor,default,default);
            var u=basis[(i+1)%3];var v=basis[(i+2)%3];
            // Use an offset grip when the rotation plane projects to a line.
            if(Math.Abs(u.X*v.Y-u.Y*v.X)<.12f){
                var tangent=new Vector2(-direction.Y,direction.X);
                var mid=center-direction*53*size;
                yield return new(-i-1,center,Enumerable.Range(-15,31).Select(j=>
                    mid+tangent*(j*1.7f*size)+direction*(j*j*.035f*size)).ToArray(),tangent,u,v);
            }else{
                var arc=Enumerable.Range(0,41).Select(j=>{
                    float angle=(15+1.5f*j)*MathF.PI/180;
                    return center+(u*MathF.Cos(angle)+v*MathF.Sin(angle))*72*size;
                }).ToArray();
                yield return new(-i-1,center,arc,default,u,v);
            }
        }
    }
    AxisHandle HandleAt(Point pixel){
        var p=new Vector2(pixel.X,pixel.Y);
        AxisHandle best=null;
        float limit=10*view.DeviceDpi/96f;
        foreach(var handle in Handles()){
            float score=Vector2.Distance(p,handle.Grip);
            if(!handle.Turn&&Vector2.Distance(p,handle.Label)<13)return handle;
            if(score<limit){best=handle;limit=score;}
            for(int j=1;j<handle.Points.Length;j++){
                var a=handle.Points[j-1];var delta=handle.Points[j]-a;
                float t=Math.Clamp(Vector2.Dot(p-a,delta)/Math.Max(.0001f,delta.LengthSquared()),0,1);
                score=Vector2.Distance(p,a+t*delta)+2;
                if(score<limit){best=handle;limit=score;}
            }
        }
        return best;
    }
    void DrawManipulator(){
        static PointF P(Vector2 p)=>new(p.X,p.Y);
        void Disk(Vector2 point,float radius,Color color)=>view.PathGL(9,color,Enumerable.Range(0,24).Select(j=>
            P(point+new Vector2(MathF.Cos(j*MathF.PI/12),MathF.Sin(j*MathF.PI/12))*radius)));
        foreach(var h in Handles()){
            bool on=h.Key==(axisDrag?.Handle.Key??hotAxis);
            var color=axisColors[h.Axis];
            view.PathGL(3,Color.White,h.Points.Select(P),on?8:6);
            view.PathGL(3,color,h.Points.Select(P),on?5:3);
            var tip=h.Grip;
            if(h.Turn||tip==h.Center){
                Disk(tip,on?9:7,Color.White);Disk(tip,on?7:5,color);
            }else{
                var dir=Vector2.Normalize(h.Scale);var side=new Vector2(-dir.Y,dir.X);
                view.PathGL(4,color,[P(tip+dir*4),P(tip-dir*12+side*7),P(tip-dir*12-side*7)]);
            }
            if(!h.Turn){
                var label=h.Label;
                view.LabelAt(h.Name,label.X,label.Y,color,Color.White);
            }
        }
        if(axisDrag is {} drag){
            var h=drag.Handle;
            view.LabelAt($"{h.Name}   {Num(drag.Amount)}"+(h.Turn?"°":" мм"),
                Math.Clamp(drag.Last.X,80,Math.Max(80,view.Width-80)),drag.Last.Y<54?drag.Last.Y+35:drag.Last.Y-35,
                drag.Contact==null?axisColors[h.Axis]:warning,Color.White,view.AxisFont);
        }
    }
    bool HoverAxis(Point p,bool cube){
        int next=cube?0:HandleAt(p)?.Key??0;
        if(hotAxis!=next){hotAxis=next;view.Cursor=next==0?Cursors.Default:Cursors.Hand;view.Invalidate();}
        if(next==0)return false;
        over=0;return true;
    }
    bool BeginAxis(Point p){
        if(!CanManipulate||HandleAt(p) is not {} handle)return false;
        axisDrag=new(handle,p,Parts[picked-1]);over=0;
        view.Focus();view.Capture=true;view.Cursor=Cursors.SizeAll;view.Invalidate();
        status.Text="    "+(handle.Turn?"Завъртане около ":"Преместване по ")+handle.Name+"   ·   Esc за отказ";
        return true;
    }
    static Component AxisPose(Component start,int key,double amount){
        if(amount==0)return start;
        var axis=worldAxes[Math.Abs(key)-1];
        if(key>0)return start with{Center=start.Center+new P3(axis.X,axis.Y,axis.Z)*amount};
        var turn=Matrix4x4.CreateFromAxisAngle(axis,(float)((amount%360)*Math.PI/180));
        return start with{Rotation=Joint.EulerAngles(Orientation(start.Rotation)*turn)};
    }
    void PreviewAxis(AxisMove drag,double requested){
        var h=drag.Handle;
        double from=drag.Amount,delta=requested-from;
        if(Math.Abs(delta)<1e-9){view.Invalidate();return;}
        Component At(double t)=>AxisPose(drag.Start,h.Key,from+t*delta);
        double fraction=1;
        var contact=stopFreeMotion?SweepAssembly(picked,body,h.Turn?delta:0,h.Turn?0:delta,At,out fraction):null;
        var items=Parts.ToList();items[picked-1]=At(fraction);
        var preview=Assemble(new(){Components=items});
        drag.Items=items;drag.Preview=preview;drag.Amount=from+delta*fraction;drag.Contact=contact;
        if(contact is {} pair){
            preview.Contacts=[pair.A,pair.B];status.Text="    Контакт · "+PairName(pair);
        }else status.Text="    "+h.Name+"   "+Num(drag.Amount)+(h.Turn?"°":" мм")+"    ·    Esc за отказ";
        view.Invalidate();
    }
    void MoveAxisHandle(Point p){
        var drag=axisDrag;var h=drag.Handle;
        if((!drag.Moved&&Dist2(p,drag.Press)<16)||p==drag.Last)return;
        drag.Moved=true;
        var point=new Vector2(p.X,p.Y);
        var delta=point-new Vector2(drag.Press.X,drag.Press.Y);
        if(!h.Turn)drag.Requested=Vector2.Dot(delta,h.Scale)/h.Scale.LengthSquared();
        else if(h.EdgeOn)drag.Requested=Vector2.Dot(delta,h.Scale);
        else if(Vector2.Distance(point,h.Center)>5){
            double angle=h.Direction(point)-h.Direction(new(drag.Last.X,drag.Last.Y));
            drag.Requested+=Math.IEEERemainder(angle,Math.Tau)*180/Math.PI;
        }
        drag.Last=p;
        try{PreviewAxis(drag,Math.Round(drag.Requested,2));}
        catch(InvalidOperationException ex){CancelAxis();status.Text="    "+ex.Message;}
    }
    void CancelAxis(){
        axisDrag=null;hotAxis=0;view.Capture=false;view.Cursor=Cursors.Hand;view.Invalidate();
        status.Text="    Промяната е отменена.";
    }
    void ReleaseAxis(Point p){
        MoveAxisHandle(p);
        if(axisDrag is not {} drag)return;
        axisDrag=null;hotAxis=0;view.Capture=false;view.Cursor=Cursors.Hand;view.Invalidate();
        var h=drag.Handle;
        if(!drag.Moved){
            status.Text="";
            var v=Ask((h.Turn?"Завъртане около ":"Преместване по ")+h.Name,
                [h.Turn?"Ъгъл (°)":"Отместване (мм)"],[0],a=>Math.Abs(a[0])<=1e7,
                "Стойността е спрямо текущото положение. Отрицателните стойности обръщат посоката.");
            if(v==null||v[0]==0)return;
            try{PreviewAxis(drag,v[0]);}
            catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
        }
        if(drag.Items==null||Math.Abs(drag.Amount)<1e-9)return;
        // Rebase the camera so the assembly bounds changing won't move the view.
        var (r,d,_,k)=view.Basis(body,yaw,elevation,modelZoom);
        var offset=(drag.Preview.Center-body.Center)*k;
        modelZoom=Math.Clamp(modelZoom*drag.Preview.Extent.Length()/Math.Max(.001f,body.Extent.Length()),.08,60);
        modelPan.X+=Vector3.Dot(r,offset);modelPan.Y+=Vector3.Dot(d,offset);
        Push();Part.Components=drag.Items;body=drag.Preview;SelectComponent(picked);
        status.Text=drag.Contact is {} pair?"    Спря при контакт · "+PairName(pair):
            "    "+h.Name+"   "+Num(drag.Amount)+(h.Turn?"°":" мм")+"    ·    Ctrl+Z за отмяна";
    }
}
