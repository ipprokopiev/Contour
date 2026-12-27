using System.Numerics;
partial class Contour {
    sealed class RimEdit {
        public PartBody Base,Result;
        public bool Bevel,Moving,WasSelected;
        public int Index;
        public List<EdgeRef> Selected=[];
        public EdgeRef Hot,Pressed;
        public Point Press;
        public double Initial;
        public Vector2 Handle;
        public Rectangle Label;
        public TextBox Field;
        public Label Note;
        public SoftButton Apply;
    }
    RimEdit rim;
    SoftButton filletTool,bevelTool;
    readonly System.Windows.Forms.Timer rimTimer=new(){Interval=65};
    void StartRims(bool bevel,int index=-1,EdgeRef initial=null){
        if(rim!=null||pull!=null||reviewing)return;
        var old=index<0?null:Part.Steps[index];
        try{
            var basis=index<0?body:BuildPart(Part.Steps.Take(index));
            rim=new(){Bevel=bevel,Index=index,Base=basis,
                Selected=old?.Treatment.Edges.ToList()??(initial==null||pickedEdges.Contains(initial)?[..pickedEdges]:[initial]),
                Field=new(){Text=DepthText(old?.Depth??2)}};
        }catch(InvalidOperationException ex){status.Text=ex.Message;return;}
        picked=over=0;choosingPlane=false;requestedCut=null;
        Choose(0);UpdateRims();
        status.Text="    Щракнете за избор на ръбове   ·   Влачете нагоре или надолу   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void RimInspector(){
        var e=rim;
        right.Controls.Add(Title(e.Bevel?"Фаска":"Закръгляне",216,15));
        PartNote("Изберете един или повече ръбове. Щракнете отново за премахване. Влачете ръб или синята дръжка.",104);
        string name=e.Bevel?"Ширина по двете лица (мм)":"Радиус (мм)";
        right.Controls.Add(Caption(name,218));
        right.Controls.Add(new InputFrame(e.Field,name,214));
        e.Field.TextChanged+=(_,_)=>{
            e.Result=null;e.Apply.Enabled=false;
            if(!rimTimer.Enabled)rimTimer.Start();
            view.Invalidate();
        };
        e.Note=Caption("",217,88);right.Controls.Add(e.Note);
        right.Controls.Add(ActionButton("Изчисти избора","\uE711",216,()=>{e.Selected.Clear();UpdateRims();}));
        e.Apply=ActionButton("Приложи","\uE73E",216,()=>EndRims(true),true);
        right.Controls.Add(e.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",216,()=>EndRims(false)));
    }
    void UpdateRims(){
        rimTimer.Stop();
        if(rim is not {} e)return;
        e.Result=null;
        try{
            if(e.Selected.Count==0)throw new InvalidOperationException("Изберете ръб от модела.");
            if(!Parse(e.Field.Text,out var size)||size<.001)throw new InvalidOperationException("Въведете положителен размер.");
            var steps=Part.Steps.ToList();
            var step=new PartStep(SketchPlane.Principal(0,1,1),1,1,[],size,false,new()){
                Id=e.Index<0?Part.NextId:steps[e.Index].Id,Treatment=new(e.Bevel,e.Selected.ToArray())};
            if(e.Index<0)steps.Add(step);else steps[e.Index]=step;
            e.Result=BuildPart(steps);
            e.Note.Text=$"Избрани ръбове   ·   {e.Selected.Count}\nОбем   {Num(e.Result.Volume/1000)} см³";
            e.Note.ForeColor=muted;
        }catch(InvalidOperationException ex){
            e.Note.Text=ex.Message;e.Note.ForeColor=e.Selected.Count==0?muted:warning;
        }
        e.Apply.Enabled=e.Result!=null;view.Invalidate();
    }
    void EndRims(bool apply){
        var e=rim;
        if(apply&&e.Result==null){UpdateRims();if(e.Result==null)return;}
        rimTimer.Stop();rim=null;view.Capture=false;
        if(apply){Push();FinishSketch(e.Result);}else Choose(0);
    }
    EdgeRef DrawOrHitRims(Point? point=null,bool vertices=false){
        var e=rim??new RimEdit{Base=feature?.DirectBase??body,Selected=pickedEdges,Hot=hoverEdge};
        var (r,d,z,k)=view.Basis(e.Base,yaw,elevation,modelZoom);
        Vector2 Project(Vector3 w){
            var v=(w-e.Base.Center)*k;
            return new(view.Width/2f+modelPan.X+Vector3.Dot(v,r),view.Height/2f+modelPan.Y+Vector3.Dot(v,d));
        }
        PointF P(Vector2 v)=>new(v.X,v.Y);
        if(vertices&&point==null){
            void Mark(Vector3 vertex,Color color){
                var c=Project(vertex);
                view.PathGL(9,color,Enumerable.Range(0,20).Select(i=>P(c+new Vector2(MathF.Cos(i*MathF.PI/10),MathF.Sin(i*MathF.PI/10))*6)));
            }
            if(hoverVertex is {} h)Mark(h,sideB);
            if(chosenVertex is {} v){
                Mark(v,blue);var c=Project(v);
                view.LabelAt($"X {Num(v.X)}   Y {Num(v.Y)}   Z {Num(v.Z)} мм",c.X,c.Y<45?c.Y+27:c.Y-27,blue,Color.White,view.AxisFont);
            }
            return null;
        }
        if(vertices)hoverVertex=null;
        bool Hidden(Vector2 p,float depth){
            static float Cross(Vector2 u,Vector2 v)=>u.X*v.Y-u.Y*v.X;
            foreach(var face in e.Base.Faces){
                if(Browsing&&hiddenBodies.Contains(face.BodyKey))continue;
                var a=Project(face.A);var u=Project(face.B)-a;var v=Project(face.C)-a;
                float det=Cross(u,v);
                if(Math.Abs(det)<.0001f)continue;
                float x=Cross(p-a,v)/det,y=Cross(u,p-a)/det;
                if(x<0||y<0||x+y>1)continue;
                var hit=face.A+x*(face.B-face.A)+y*(face.C-face.A);
                if(Vector3.Dot(hit,z)>depth+.06f)return true;
            }
            return false;
        }
        EdgeRef nearest=null;
        float best=100,front=float.NegativeInfinity;
        Vector2 anchor=default;
        foreach(var (id,pts) in e.Base.Rims){
            if(Browsing&&hiddenBodies.Contains(id.Body))continue;
            if(point is {} mouse){
                var cursor=new Vector2(mouse.X,mouse.Y);
                if(vertices){
                    void Check(Vector3 v){
                        var screen=Project(v);float distance=Vector2.DistanceSquared(cursor,screen),z0=Vector3.Dot(z,v);
                        if((distance<best-1||distance<=best&&z0>front)&&!Hidden(screen,z0)){
                            hoverVertex=v;best=distance;front=z0;
                        }
                    }
                    Check(pts[0]);Check(pts[^1]);continue;
                }
                for(int i=1;i<pts.Length;i++){
                    var a=Project(pts[i-1]);var delta=Project(pts[i])-a;
                    float t=Math.Clamp(Vector2.Dot(cursor-a,delta)/Math.Max(.0001f,delta.LengthSquared()),0,1);
                    float dist=Vector2.DistanceSquared(cursor,a+t*delta);
                    float depth=Vector3.Dot(z,Vector3.Lerp(pts[i-1],pts[i],t));
                    if((dist<best-1||dist<=best&&depth>front)&&!Hidden(a+t*delta,depth)){
                        nearest=id;best=dist;front=depth;
                    }
                }
            }else if(e.Selected.Contains(id)||e.Hot==id){
                view.PathGL(3,e.Hot==id?sideB:blue,pts.Select(v=>P(Project(v))),4);
                if(e.Selected.LastOrDefault()==id)anchor=Project(pts.Length==2?(pts[0]+pts[1])/2:pts[pts.Length/2]);
            }
        }
        if(rim!=null&&point==null&&e.Selected.Count>0){
            Parse(e.Field.Text,out var size);
            e.Handle=new(anchor.X,Math.Clamp(anchor.Y-34-(float)size*k,20,Math.Max(20,view.Height-20)));
            view.PathGL(1,blue,[P(anchor),P(e.Handle)],3);
            view.PathGL(9,blue,Enumerable.Range(0,24).Select(i=>P(e.Handle+new Vector2(MathF.Cos(i*MathF.PI/12),MathF.Sin(i*MathF.PI/12))*9)));
            e.Label=view.LabelAt((e.Bevel?"C ":"R ")+Num(size)+" мм",e.Handle.X+(e.Handle.X>view.Width-160?-82:82),e.Handle.Y,blue,Color.White,view.AxisFont);
        }
        return nearest;
    }
    bool RimDown(MouseEventArgs m){
        if(rim is not {} e||m.Button!=MouseButtons.Left)return false;
        if(e.Selected.Count>0&&e.Label.Contains(m.Location)){e.Field.Focus();e.Field.SelectAll();return true;}
        bool handle=e.Selected.Count>0&&Vector2.Distance(e.Handle,new(m.X,m.Y))<14;
        var id=handle?e.Selected[^1]:DrawOrHitRims(m.Location);
        if(id==null)return false;
        e.Pressed=id;e.Moving=handle;e.Press=m.Location;e.WasSelected=e.Selected.Contains(id);
        if(!e.WasSelected)e.Selected.Add(id);
        Parse(e.Field.Text,out e.Initial);view.Focus();view.Capture=true;view.Invalidate();return true;
    }
    void RimMove(Point pt){
        var e=rim;
        if(e.Pressed==null){
            var hit=DrawOrHitRims(pt);
            if(hit!=e.Hot){e.Hot=hit;view.Invalidate();}
            return;
        }
        int dy=e.Press.Y-pt.Y;
        if(!e.Moving&&Math.Abs(dy)<3)return;
        e.Moving=true;
        var scale=view.Basis(e.Base,yaw,elevation,modelZoom).Factor;
        e.Field.Text=DepthText(Math.Max(.01,Math.Round(e.Initial+dy/Math.Max(.001,scale),2)));
    }
    void RimUp(Point pt){
        var e=rim;
        if(e.Pressed==null)return;
        RimMove(pt);
        if(!e.Moving&&e.WasSelected)e.Selected.Remove(e.Pressed);
        e.Pressed=null;e.Moving=false;UpdateRims();
    }
}
