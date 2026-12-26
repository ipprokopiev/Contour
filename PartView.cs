using System.Numerics;

partial class Contour {
    readonly FlowLayoutPanel partTools=Column(DockStyle.Left,195);
    Point partPress;
    bool orbiting;
    readonly List<PointF[]> planeCards=[];
    void BuildPartTools(){
        partTools.Visible=false;partTools.BackColor=secondary;
        partTools.Controls.Add(Caption("  Нова скица",165,34));
        for(int i=0;i<3;i++){
            int axis=i;
            var button=Btn(planeNames[i],()=>PrincipalSketch(axis),169);
            button.Height=41;
            partTools.Controls.Add(button);
        }
        partTools.Controls.Add(Rule(154));
        partTools.Controls.Add(Caption("  Изглед",165,34));
        foreach(var (title,az,el) in new[]{("Изометрия",.55,.63),("Отгоре",0d,Math.PI/2),("Отпред",0d,0d),("Отстрани",Math.PI/2,0d)}){
            var b=Btn(title,()=>{yaw=az;elevation=el;over=0;view.Invalidate();},169);
            b.Quiet=true;b.Height=36;partTools.Controls.Add(b);
        }
    }
    void PartNote(string text,int h=60)=>right.Controls.Add(new Label{
        Text=text,Width=216,Height=h,ForeColor=muted,Font=Ui(14),Padding=new Padding(3,3,0,0)});
    void PartInspector(){
        right.Controls.Add(Title("3D детайл",220,15));
        if(body.Planes.Count==0){
            PartNote("Изберете равнина от чертежа или от менюто вляво.",62);
            right.Controls.Add(Rule(215));
            PartNote("Начертайте контур и го изтеглете на височина. После изберете лице за следващата скица.",106);
            return;
        }
        var e=body.Extent;
        PartNote($"{Num(e.X)} × {Num(e.Y)} × {Num(e.Z)} мм\nОбем   {Num(body.Volume/1000)} см³",52);
        right.Controls.Add(Rule(216));
        if(picked>0){
            FaceFrame(body.Planes[picked-1],out var w,out var h);
            right.Controls.Add(Caption("Избрано лице",220));
            PartNote($"{Num(w)} × {Num(h)} мм",30);
            right.Controls.Add(ActionButton("Скица върху лице","\uE70F",220,OnFace,true));
            right.Controls.Add(ActionButton("Отмести / наклони","\uE809",220,CustomPlane,false,false));
        }else PartNote("Изберете плоско лице за нова скица. Влачете с левия бутон за завъртане.",75);
        right.Controls.Add(Rule(216));
        right.Controls.Add(Caption($"Операции   ·   {StepCount}",220,32));
        var last=Part.Steps[^1];
        right.Controls.Add(ActionButton("Редактирай последната","\uE70F",220,()=>BeginSketch(last.Plane,last.Width,last.Height,last),false,false));
        for(int i=Part.Steps.Count-1;i>=0;i--){
            var s=Part.Steps[i];
            var line=Caption($"{i+1}.  {(s.Cut?"Изрез":"Изтегляне")}   ·   {Num(Math.Abs(s.Depth))} мм",220,34);
            line.ForeColor=navy;right.Controls.Add(line);
        }
    }
    void SketchActions(){
        right.Controls.Add(Caption("Скица   ·   "+Part.Draft.Name,220));
        right.Controls.Add(ActionButton("Изтегли","\uE74A",220,()=>Extrude(false),true));
        if(StepCount>0)right.Controls.Add(ActionButton("Изрежи","\uE74B",220,()=>Extrude(true),false,false));
        right.Controls.Add(ActionButton("Откажи скицата","\uE711",220,CancelSketch));
        right.Controls.Add(Rule(216));
    }
    void DrawPlanes(){
        planeCards.Clear();
        float s=Math.Min(view.Width,view.Height)*.31f;
        var c=new PointF(view.Width/2f,view.Height/2f+s*.17f);
        var x=new PointF(.92f*s,.48f*s);var y=new PointF(-.92f*s,.48f*s);var z=new PointF(0,-s);
        void Panel(PointF a,PointF b,string name,Color line,Color tint){
            int id=planeCards.Count+1;
            PointF[] pts=[c,new(c.X+a.X,c.Y+a.Y),new(c.X+a.X+b.X,c.Y+a.Y+b.Y),new(c.X+b.X,c.Y+b.Y)];
            planeCards.Add(pts);
            view.PathGL(9,over==id?Color.FromArgb(189,220,255):tint,pts);
            view.PathGL(2,over==id?blue:line,pts,over==id?3:2);
            view.LabelAt(name,c.X+(a.X+b.X)*.5f,c.Y+(a.Y+b.Y)*.5f,line,Color.White,view.AxisFont);
        }
        Panel(x,y,"XY",blue,Color.FromArgb(220,237,255));
        Panel(x,z,"XZ",Color.FromArgb(181,84,29),Color.FromArgb(255,235,216));
        Panel(y,z,"YZ",sideB,Color.FromArgb(216,244,235));
        view.LabelAt("Изберете равнина за скица",view.Width/2,38,Color.White,navy);
    }
    void DrawPart(){
        view.Grid(0,0);
        if(body.Planes.Count==0){DrawPlanes();return;}
        view.Solid(body,yaw,elevation,modelZoom,modelPan,picked,over);
        var (r,d,_,_)=view.Basis(body,yaw,elevation,modelZoom);
        var o=new PointF(57,view.Height-53);
        void Axis(Vector3 axis,string name,Color color){
            float dx=Vector3.Dot(axis,r),dy=Vector3.Dot(axis,d);
            if(dx*dx+dy*dy<.03)return;
            view.Line(color,o,new(o.X+dx*31,o.Y+dy*31));
            view.LabelAt(name,o.X+dx*42,o.Y+dy*42,paper,color);
        }
        Axis(Vector3.UnitX,"X",Color.Firebrick);Axis(Vector3.UnitY,"Y",sideB);Axis(Vector3.UnitZ,"Z",blue);
    }
    int PartHit(Point pixel){
        if(body.Planes.Count==0){
            for(int i=0;i<planeCards.Count;i++){
                using var path=new System.Drawing.Drawing2D.GraphicsPath();
                path.AddPolygon(planeCards[i]);if(path.IsVisible(pixel))return i+1;
            }
            return 0;
        }
        var (r,d,depth,scale3)=view.Basis(body,yaw,elevation,modelZoom);
        var origin=body.Center+(r*(pixel.X-view.Width*.5f-modelPan.X)+d*(pixel.Y-view.Height*.5f-modelPan.Y))/scale3;
        P3 p=new(origin.X,origin.Y,origin.Z),dir=new(depth.X,depth.Y,depth.Z);
        int best=0;double front=double.NegativeInfinity;
        for(int i=0;i<body.Planes.Count;i++){
            var (plane,paths)=body.Planes[i];
            double denom=plane.N.Dot(dir);
            if(denom<=1e-7)continue;
            double t=-plane.Distance(p)/denom;
            if(t<=front)continue;
            var hit=plane.Local(p+dir*t);
            bool inside=false;
            foreach(var path in paths){
                var a=path[^1];
                foreach(var b in path){
                    if((a.y>hit.y)!=(b.y>hit.y)&&hit.x<(b.x-a.x)*(hit.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
                    a=b;
                }
            }
            if(inside){front=t;best=i+1;}
        }
        return best;
    }
    void PartMouseUp(MouseEventArgs e){
        if(modelDrag!=MouseButtons.Left||e.Button!=MouseButtons.Left||orbiting||Dist2(e.Location,partPress)>16)return;
        int hit=PartHit(e.Location);
        view.Capture=false;
        if(body.Planes.Count==0){if(hit>0)PrincipalSketch(hit-1);return;}
        picked=hit;over=0;
        PanelFields();view.Invalidate();
    }
}
