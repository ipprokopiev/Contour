using System.Numerics;
using System.Text.Json;
using FreeEdge=MetalModel.FreeEdge;

partial class Contour {
    int hotSide;
    WallEdit extension;
    sealed class WallEdit(FreeEdge edge){
        public FreeEdge Edge=edge;
        public HashSet<int> Sides;
        public Dictionary<int,SoftButton> SideButtons=[];
        public InputFrame Angle,Radius;
        public bool Hem;
        public int Sign=1;
        public BendPlacement Placement;
        public Sheet Next;
        public MetalModel Preview;
        public RenderMesh Camera;
        public TextBox Field;
        public InputFrame Frame;
        public Label Note;
        public SoftButton Apply;
        public double Amount,Start;
        public bool Dragging,NewDrag;
        public Action<int> SetSign;
        public Point Press;
        public Vector2 Arrow,Axis;
        public Rectangle Label;
    }

    // Grow the blank outside the last bend. When its origin moves, translate
    // all existing features so they stay fixed relative to the box floor.
    (Sheet Sheet,MetalModel Mesh,Vector3 Shift) ExtendWall(int side,double amount){
        if(doc.locked)throw new InvalidOperationException("Първо отключете листа.");
        if(!double.IsFinite(amount)||amount<=0||amount>1e8)
            throw new InvalidOperationException("Въведете удължение над 0 мм.");
        bool y=side<=2,low=side is 1 or 3;
        var box=FlatBox();
        if(box==null||!box.HasWall(side))throw new InvalidOperationException("Изберете свободен ръб на стена.");
        double delta=low?amount:0;
        var original=doc;
        try{
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(original));
            if(y)doc.h+=amount;else doc.w+=amount;
            foreach(var o in doc.list){
                if(FullFold(o)){
                    bool parallel=AlongX(o)==y;
                    if(parallel&&Locked(o)&&FromEnd(o)!=low)
                        throw new InvalidOperationException("Отключете сгъвката, измерена от този ръб.");
                    PlaceFold(o,AlongX(o),o[PositionKey(o)]+(parallel?delta:0));
                }else if(low){
                    if(Locked(o))throw new InvalidOperationException("Отключете елементите, чиито координати се променят.");
                    ShiftBy(o,!y,delta);
                }
            }
            // Only persist an anchor when the new blank centre crosses a fold.
            double floor=(y?box.BaseY:box.BaseX)+delta,mid=(y?doc.h:doc.w)/2;
            bool crosses=doc.list.Any(o=>FullFold(o)&&AlongX(o)==y&&o["a"]!=0&&
                (o[PositionKey(o)]<=floor)!=(o[PositionKey(o)]<=mid));
            if(y)doc.metal.FloorY=crosses?floor:null;else doc.metal.FloorX=crosses?floor:null;
            var mesh=BuildMetal();
            if(!mesh.FreeEdges.Any(edge=>edge.Side==side))
                throw new InvalidOperationException("След промяната няма свободен ръб.");
            return (doc,mesh,y?new(0,(float)delta,0):new((float)delta,0,0));
        }finally{doc=original;}
    }

    // Compare the depth of the nearest point on a rim to both triangles of
    // every face. A concealed back wall should not steal clicks from the front.
    static bool HiddenByFace(RenderMesh mesh,Vector3 point,Vector3 ray){
        bool InFront(Vector3 a,Vector3 b,Vector3 c){
            var ab=b-a;var ac=c-a;
            var h=Vector3.Cross(ray,ac);
            float det=Vector3.Dot(ab,h);
            if(Math.Abs(det)<1e-10f)return false;
            var delta=point-a;
            float u=Vector3.Dot(delta,h)/det;
            if(u<0||u>1)return false;
            var q=Vector3.Cross(delta,ab);
            float v=Vector3.Dot(ray,q)/det;
            return v>=0&&u+v<=1&&Vector3.Dot(ac,q)/det>.001f;
        }
        foreach(var f in mesh.Faces)
            if(InFront(f.A,f.B,f.C)||InFront(f.C,f.D,f.A))return true;
        return false;
    }
    FreeEdge? RimAt(Point pixel){
        var mesh=extension?.Preview??model;
        if(mesh==null||mesh.FreeEdges.Count==0)return null;
        var camera=extension?.Camera??model;
        var (r,d,depth,factor)=view.Basis(camera,yaw,elevation,modelZoom);
        var center=new Vector2(view.Width/2f+modelPan.X,view.Height/2f+modelPan.Y);
        Vector2 Screen(Vector3 v)=>center+new Vector2(Vector3.Dot(v-camera.Center,r),Vector3.Dot(v-camera.Center,d))*factor;
        Vector2 mouse=new(pixel.X,pixel.Y);
        float best=9f*view.DeviceDpi/96;
        FreeEdge? hit=null;
        foreach(var edge in mesh.FreeEdges){
            void Check(Vector3 a,Vector3 b){
                var start=Screen(a);var span=Screen(b)-start;
                if(span.LengthSquared()<1e-5f)return;
                float t=Math.Clamp(Vector2.Dot(mouse-start,span)/span.LengthSquared(),0,1);
                float distance=Vector2.Distance(start+t*span,mouse);
                if(distance>=best||HiddenByFace(mesh,Vector3.Lerp(a,b,t),depth))return;
                best=distance;hit=edge;
            }
            Check(edge.A,edge.B);Check(edge.C,edge.D);
            // At high zoom the cursor may be on the cut face, between its two outlines.
            var along=Screen(edge.B)-Screen(edge.A);
            var across=Screen(edge.D)-Screen(edge.A);
            var normal=new Vector2(-along.Y,along.X);
            float width=Vector2.Dot(normal,across);
            if(Math.Abs(width)>1e-5f){
                float fraction=Vector2.Dot(normal,mouse-Screen(edge.A))/width;
                if(fraction>0&&fraction<1)
                    Check(Vector3.Lerp(edge.A,edge.D,fraction),Vector3.Lerp(edge.B,edge.C,fraction));
            }
        }
        return hit;
    }
    Vector2 EdgeAxis(FreeEdge edge){
        var (r,d,_,factor)=view.Basis(model,yaw,elevation,modelZoom);
        return new Vector2(Vector3.Dot(edge.Direction,r),Vector3.Dot(edge.Direction,d))*factor;
    }
    FreeEdge MovingRim(WallEdit s)=>s.Preview?.FreeEdges.FirstOrDefault(e=>e.Side==s.Edge.Side)??s.Edge;
    bool CanExtend(FreeEdge edge)=>FlatBox()?.HasWall(edge.Side)==true;
    bool EdgeDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||model==null)return false;
        if(extension is {} edit&&edit.Label.Contains(e.Location)){
            edit.Field.Focus();edit.Field.SelectAll();return true;
        }
        bool handle=extension!=null&&Vector2.Distance(extension.Arrow,new(e.X,e.Y))<16;
        var edge=handle?extension.Edge:RimAt(e.Location);
        if(edge==null)return false;
        if(doc.locked){status.Text=LockedHint;return true;}
        if(extension?.Sides!=null&&!handle){
            if(ModifierKeys.HasFlag(Keys.Control)||!extension.Sides.Contains(edge.Value.Side)){
                ToggleFlange(edge.Value.Side);return true;
            }
            extension.Edge=model.FreeEdges.First(x=>x.Side==edge.Value.Side);
        }
        if(extension!=null&&edge.Value.Side!=extension.Edge.Side){
            if(extension.Amount!=0){status.Text="    Приложете промяната или натиснете Esc за отказ.";return true;}
            EndExtension(false);
        }
        bool fresh=extension==null;
        if(fresh){
            if(CanExtend(edge.Value)&&!ModifierKeys.HasFlag(Keys.Control))BeginWallExtension(edge.Value);
            else BeginFlange(edge.Value);
        }
        var state=extension;
        state.Press=e.Location;state.Start=state.Amount;state.Axis=EdgeAxis(MovingRim(state));
        state.NewDrag=fresh&&state.Sides!=null;
        var factor=view.Basis(model,yaw,elevation,modelZoom).Factor;
        if(state.Axis.Length()<=factor*.03f)state.Axis=new Vector2(0,-factor);
        state.Dragging=true;view.Focus();view.Capture=true;view.Cursor=Cursors.SizeAll;
        return true;
    }
    void BeginWallExtension(FreeEdge edge){
        extension=new WallEdit(edge);
        Choose(0);
        status.Text="    Влачете ръба или задайте удължение в мм   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void EdgeMove(Point p){
        if(extension is {Dragging:true} s){
            var shift=new Vector2(p.X-s.Press.X,p.Y-s.Press.Y);
            if(shift.LengthSquared()<9&&s.Amount==s.Start||s.Axis.LengthSquared()<1e-8f)return;
            double change=Vector2.Dot(shift,s.Axis)/s.Axis.LengthSquared();
            if(s.NewDrag){
                s.NewDrag=false;s.Start=0;
                if(change<0){s.Axis=-s.Axis;change=-change;s.SetSign(-1);}
            }
            s.Field.Text=Num(Math.Max(0,s.Start+change));return;
        }
        int side=RimAt(p)?.Side??0;
        if(side!=hotSide){hotSide=side;view.Invalidate();}
        view.Cursor=side>0?(doc.locked?Cursors.No:Cursors.Hand):Cursors.Default;
    }
    void EdgeUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||extension is not {Dragging:true} s)return;
        EdgeMove(e.Location);s.Dragging=false;view.Capture=false;view.Cursor=Cursors.Hand;
        s.Field.Focus();s.Field.SelectAll();
    }
    void ExtensionInspector(){
        var s=extension;
        if(s.Sides!=null){FlangeInspector(s);return;}
        string side=s.Edge.Side switch{1=>"Горен",2=>"Долен",3=>"Ляв",_=>"Десен"};
        right.Controls.Add(Title("Удължи страна",220,15));
        right.Controls.Add(Caption(side+" ръб на разгъвката",220));
        right.Controls.Add(ActionButton("Нова сгъвка","\uE710",218,()=>BeginFlange(s.Edge)));
        right.Controls.Add(ActionButton("Подгъв на 180°","\uE710",218,()=>BeginFlange(s.Edge,true)));
        PartNote("Влачете синия ръб или въведете колко да добавите по посоката на стрелката.",78);
        right.Controls.Add(Caption("Удължение (мм)",218));
        s.Field=new TextBox{Text="0"};
        s.Frame=new InputFrame(s.Field,"Удължение (мм)",215);
        right.Controls.Add(s.Frame);
        s.Note=Caption("",217,78);s.Note.Font=Ui(14);right.Controls.Add(s.Note);
        s.Apply=ActionButton("Приложи","\uE73E",218,()=>EndExtension(true),true);
        right.Controls.Add(s.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",218,()=>EndExtension(false)));
        s.Field.TextChanged+=(_,_)=>PreviewExtension();
        PreviewExtension();
    }
    void PreviewExtension(){
        var s=extension;
        s.Next=null;s.Preview=null;s.Camera=null;s.Amount=0;
        bool error=false,advisory=false;
        try{
            if(!Parse(s.Field.Text,out double amount)||amount<0)
                throw new InvalidOperationException("Въведете положително число в мм.");
            if(amount>0||s.Sides!=null){
                (Sheet Sheet,MetalModel Mesh,Vector3 Shift) result;
                if(s.Sides!=null){
                    double angle=180;
                    bool angleOk=s.Hem||Parse(s.Angle.Field.Text,out angle)&&angle>0&&angle<180;
                    bool radiusOk=Parse(s.Radius.Field.Text,out double radius)&&(radius>0||s.Hem&&!s.Radius.Enabled&&radius==0);
                    if(s.Hem)radius/=2;
                    s.Angle?.ShowError(!angleOk);s.Radius.ShowError(!radiusOk);
                    if(!angleOk)throw new InvalidOperationException("Ъгълът трябва да е между 0° и 180°.");
                    if(!radiusOk)throw new InvalidOperationException(s.Hem?"Въведете отвор над 0 мм.":"Вътрешният радиус трябва да е над 0 мм.");
                    result=AddFlanges(model,s.Sides,amount,angle,radius,s.Sign,s.Placement);
                }else result=ExtendWall(s.Edge.Side,amount);
                s.Amount=amount;s.Next=result.Sheet;s.Preview=result.Mesh;
                s.Camera=new(){Center=model.Center+result.Shift,Extent=model.Extent};
            }
            var sheet=s.Next??doc;
            s.Note.Text=$"Разгъвка   {Num(sheet.w)} × {Num(sheet.h)} мм\nДебелина   {Num(sheet.metal.Thickness)} мм";
            if(sheet.metal.Rule!=null){
                var issues=PressWarnings(sheet);
                if(issues.Count>0){
                    s.Note.Height=96;
                    s.Note.Text=$"Разгъвка   {Num(sheet.w)} × {Num(sheet.h)} мм\nПроверки ({issues.Count}) · {issues[0]}";
                    advisory=true;
                }
            }
        }catch(InvalidOperationException ex){error=true;s.Note.Text=ex.Message;}
        s.Frame.ShowError(error&&(s.Angle?.Error!=true&&s.Radius?.Error!=true));s.Note.ForeColor=error||advisory?warning:muted;
        s.Apply.Enabled=s.Next!=null;
        view.Invalidate();
    }
    void EndExtension(bool apply){
        var s=extension;
        if(apply&&s.Next==null)return;
        extension=null;hotSide=0;view.Capture=false;
        if(apply){Push();doc=s.Next;}
        Choose(0);
    }
    void DrawExtension(){
        var s=extension;
        var (r,d,_,factor)=view.Basis(model,yaw,elevation,modelZoom);
        var rim=MovingRim(s);
        var delta=rim.Mid-(s.Camera??model).Center-rim.Direction*(float)s.Amount;
        var start=new Vector2(view.Width/2f+modelPan.X,view.Height/2f+modelPan.Y)
            +new Vector2(Vector3.Dot(r,delta),Vector3.Dot(d,delta))*factor;
        var axis=EdgeAxis(rim);
        var dir=axis.Length()>factor*.03f?Vector2.Normalize(axis):new Vector2(0,-1);
        var side=new Vector2(-dir.Y,dir.X);
        var tip=s.Arrow=start+axis*(float)s.Amount+dir*40;
        PointF At(Vector2 v)=>new(v.X,v.Y);
        view.PathGL(1,Color.White,[At(start),At(tip)],6);
        view.PathGL(1,blue,[At(start),At(tip)],3);
        view.PathGL(4,blue,[At(tip+dir*3),At(tip-dir*14+side*8),At(tip-dir*14-side*8)]);
        var mark=tip-dir*10+side*67;
        s.Label=view.LabelAt("+"+Num(s.Amount)+" мм",mark.X,mark.Y,blue,Color.White);
    }
}
