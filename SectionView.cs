using System.Numerics;

partial class Contour {
    sealed class SectionState {
        public SectionMesh Mesh;
        public Vector3 Normal;
        public string Plane;
        public float Offset,Min,Max;
        public bool Reverse,Hatch=true;
        public (Point Press,float Offset,Vector2 Axis)? Drag;
        public Vector2 Handle,Axis;
        public Rectangle Label;
        public TrackBar Slider;
        public SoftButton Number;
        public Label Note;
    }
    SectionState Slice=>inspection?.Slice;
    void BeginSection(){
        inspection.Slice=new();
        status.Text="    Разрез   ·   Влачете синята точка или натиснете размера   ·   Esc за край";
        SetSectionPlane("XY",Vector3.UnitZ);
    }
    void SetSectionPlane(string plane,Vector3 n){
        var s=Slice;
        s.Normal=n;s.Plane=plane;
        s.Min=float.MaxValue;s.Max=float.MinValue;
        void Include(Vector3 p){
            float d=Vector3.Dot(p-InspectMesh.Center,n);
            s.Min=Math.Min(s.Min,d);s.Max=Math.Max(s.Max,d);
        }
        foreach(var f in InspectMesh.Faces){Include(f.A);Include(f.B);Include(f.C);Include(f.D);}
        s.Reverse=Vector3.Dot(view.Basis(InspectMesh,yaw,elevation,modelZoom).Depth,n)<0;
        PanelFields();UpdateSection(0);
    }
    void UpdateSection(float offset){
        var s=Slice;
        s.Offset=Math.Clamp(offset,s.Min,s.Max);
        s.Mesh=new(InspectMesh,s.Normal,s.Offset,s.Reverse,s.Hatch,Parts!=null);
        s.Number.Text=Num(s.Offset)+" мм";s.Number.Invalidate();
        s.Slider.Value=s.Max>s.Min?(int)(10000*((s.Offset-s.Min)/(s.Max-s.Min))):0;
        s.Note.Text=s.Mesh.OpenContour?"Отворен контур. Запълването може да е непълно.":
            s.Mesh.CapStart==s.Mesh.Faces.Count?"Равнината не пресича материал.":"От центъра на модела · мм";
        view.Invalidate();
    }
    void SectionNumber(){
        var s=Slice;
        var v=Ask("Положение на разреза",["Отместване (мм)"],[s.Offset],
            a=>a[0]>=s.Min&&a[0]<=s.Max,$"От {Num(s.Min)} до {Num(s.Max)} мм спрямо центъра.");
        if(v!=null&&Slice==s)UpdateSection((float)v[0]);
    }
    void SectionPanel(){
        var s=Slice;
        right.Controls.Add(Title("Разрез",218,16));
        PartNote("Влачете синята точка или натиснете размера за точно отместване.",66);
        var row=new Panel{Width=218,Height=42};
        void Plane(string title,Vector3 n,int x){
            var b=ActionButton(title,"",68,()=>SetSectionPlane(title,n));
            b.Left=x;b.Chosen=s.Plane==title;row.Controls.Add(b);
        }
        Plane("XY",Vector3.UnitZ,0);Plane("XZ",Vector3.UnitY,74);Plane("YZ",Vector3.UnitX,148);
        right.Controls.Add(row);
        if(NativePart&&picked>0&&picked<=body.Planes.Count){
            var n=Vector3.Normalize(body.Planes[picked-1].Plane.N.Float());
            var face=ActionButton("Успоредно на лицето","",216,()=>SetSectionPlane("Лице",n));
            face.Chosen=s.Plane=="Лице";right.Controls.Add(face);
        }
        right.Controls.Add(s.Note=new Label{Width=216,Height=46,Font=Ui(14),ForeColor=navy});
        right.Controls.Add(s.Number=ActionButton("","",216,SectionNumber));
        s.Slider=new TrackBar{Width=216,Maximum=10000,TickStyle=TickStyle.None,LargeChange=500,SmallChange=10};
        s.Slider.Scroll+=(_,_)=>UpdateSection(s.Min+(s.Max-s.Min)*s.Slider.Value/10000);
        right.Controls.Add(s.Slider);
        right.Controls.Add(ActionButton("През центъра","",216,()=>UpdateSection(0)));
        right.Controls.Add(ActionButton("Обърни посоката","",216,()=>{s.Reverse=!s.Reverse;UpdateSection(s.Offset);}));
        var hatch=new CheckBox{Text="Щриховка",Checked=s.Hatch,Width=216,Height=36,Font=Ui(15),ForeColor=navy};
        hatch.CheckedChanged+=(_,_)=>{s.Hatch=hatch.Checked;UpdateSection(s.Offset);};
        right.Controls.Add(hatch);
        right.Controls.Add(ActionButton("Готово","",216,EndInspection));
    }
    bool SectionGrip(Point p)=>Vector2.DistanceSquared(new(p.X,p.Y),Slice.Handle)<=256;
    bool SectionDown(MouseEventArgs e){
        if(Slice is not {} s||e.Button!=MouseButtons.Left)return false;
        if(s.Label.Contains(e.Location)){SectionNumber();return true;}
        if(!SectionGrip(e.Location)||s.Axis.LengthSquared()<1e-10)return false;
        s.Drag=(e.Location,s.Offset,s.Axis);view.Focus();view.Capture=true;view.Cursor=Cursors.SizeAll;return true;
    }
    bool SectionMove(Point p){
        if(Slice is not {} s)return false;
        if(s.Drag is {} d){
            var delta=new Vector2(p.X-d.Press.X,p.Y-d.Press.Y);
            UpdateSection(MathF.Round(d.Offset+Vector2.Dot(delta,d.Axis)/d.Axis.LengthSquared(),2));return true;
        }
        if(modelDrag!=MouseButtons.None)return false;
        view.Cursor=SectionGrip(p)||s.Label.Contains(p)?Cursors.Hand:Cursors.Default;
        return Part==null;
    }
    void DrawSectionHandle(){
        var s=Slice;
        var (r,d,_,k)=view.Basis(InspectMesh,yaw,elevation,modelZoom);
        if(k<=0)return;
        var axis=new Vector2(Vector3.Dot(s.Normal,r),Vector3.Dot(s.Normal,d))*k;
        var center=new Vector2(view.Width*.5f+modelPan.X,view.Height*.5f+modelPan.Y)+axis*s.Offset;
        s.Axis=axis.Length()<.12f*k?new(0,-k):axis;
        var dir=Vector2.Normalize(s.Axis);
        s.Handle=center+dir*46;
        PointF P(Vector2 v)=>new(v.X,v.Y);
        view.PathGL(1,sideA,[P(center),P(s.Handle)],4);
        foreach(int radius in new[]{11,8})view.PathGL(9,radius==11?Color.White:sideA,
            Enumerable.Range(0,32).Select(i=>P(s.Handle+radius*new Vector2(MathF.Cos(i*MathF.PI/16),MathF.Sin(i*MathF.PI/16)))));
        s.Label=view.LabelAt($"{s.Plane}   {Num(s.Offset)} мм",center.X,center.Y+(dir.Y>0?-26:26),sideA,Color.White,view.AxisFont);
    }
}
