using System.Numerics;

partial class Contour {
    sealed class JointSession(PartBody original,int id){
        public PartBody Original=original;
        public Dictionary<int,Matrix4x4> Poses=[];
        public int Id=id,First,Axis;
        public List<(int Owner,JointAnchor Anchor)> Faces=[default];
        public Component Candidate;
        public bool StopAtContact=true;
        public RenderMesh Camera;
        public Action<double> Move;
        public (int X,double Value)? Drag;
    }
    JointSession jointMode;
    // Pick whole connected flat patches on folded sheets, without treating
    // separate coplanar tabs as a single reference.
    static void SheetAnchors(List<RenderMesh.Face> faces,int first,int end,Action<int,JointAnchor> assign){
        var neighbors=new Dictionary<Vector3,List<int>>();
        for(int i=first;i<end;i++){
            var f=faces[i];
            foreach(var p in new[]{f.A,f.B,f.C}){
                if(!neighbors.TryGetValue(p,out var group))neighbors[p]=group=[];
                group.Add(i);
            }
        }
        HashSet<int> done=[];
        for(int i=first;i<end;i++){
            if(!done.Add(i))continue;
            var f=faces[i];
            var n=Vector3.Normalize(Vector3.Cross(f.B-f.A,f.C-f.A));
            if(!float.IsFinite(n.X))continue;
            List<int> patch=[i];
            for(int j=0;j<patch.Count;j++){
                var a=faces[patch[j]];
                foreach(var p in new[]{a.A,a.B,a.C})foreach(int k in neighbors[p]){
                    if(done.Contains(k))continue;
                    var t=faces[k];
                    bool On(Vector3 v)=>Math.Abs(Vector3.Dot(v-f.A,n))<.0001f;
                    if(On(t.A)&&On(t.B)&&On(t.C)){done.Add(k);patch.Add(k);}
                }
            }
            var anchor=JointAnchor.Flat(patch.Select(k=>faces[k]).ToList(),0,patch.Count,new(n.X,n.Y,n.Z));
            if(anchor.Valid())foreach(int k in patch)assign(k,anchor);
        }
    }
    void BeginJoint(Component edit){
        body.Contacts=null;
        var session=new JointSession(body,picked){Candidate=edit};
        if(edit==null){
            var select=new PartBody{MeshOnly=true,Center=body.Center,Extent=body.Extent,Edges=body.Edges};
            select.Faces=body.Faces.Select(f=>f with{BendId=0}).ToList();
            int start=0;
            for(int id=1;id<=picked;id++){
                int end=start;
                while(end<body.Faces.Count&&body.Faces[end].BendId==id)end++;
                if(end==start)continue;
                var mesh=ComponentMesh(Parts[id-1].Source);
                var part=Parts[id-1];
                var rotation=Orientation(part.Rotation);
                Dimensions(mesh,rotation,out var mid);
                session.Poses[id]=Matrix4x4.CreateTranslation(-mesh.Center)*rotation*Matrix4x4.CreateTranslation(part.Center.Float()-mid);
                if(mesh is PartBody solid){
                    foreach(var (a,b,anchor) in solid.JointFaces){
                        if(!anchor.Valid())continue;
                        int key=session.Faces.Count;session.Faces.Add((id,anchor));
                        for(int k=start+a;k<start+b;k++)select.Faces[k]=select.Faces[k] with{BendId=key};
                    }
                }else{
                    var local=new List<RenderMesh.Face>();
                    foreach(var t in mesh.Faces){
                        local.Add(t with{D=t.C});
                        if(t.C!=t.D)local.Add(new(t.C,t.D,t.A,t.A,t.Wall));
                    }
                    var keys=new Dictionary<JointAnchor,int>();
                    SheetAnchors(local,0,local.Count,(k,anchor)=>{
                        if(!keys.TryGetValue(anchor,out int key)){
                            keys[anchor]=key=session.Faces.Count;session.Faces.Add((id,anchor));
                        }
                        select.Faces[start+k]=select.Faces[start+k] with{BendId=key};
                    });
                }
                start=end;
            }
            if(!session.Faces.Any(f=>f.Owner==picked)||!session.Faces.Any(f=>f.Owner>0&&f.Owner<picked)){
                MessageBox.Show(this,"Нужни са два видими детайла с подходящи лица. За STL използвайте връзка по габарити.","Връзка");return;
            }
            body=select;
        }
        jointMode=session;picked=over=0;PanelFields();view.Invalidate();
    }
    void DrawJointMarkers(Vector3 rightAxis,Vector3 down,float factor){
        if(jointMode is not {Candidate:null} s)return;
        void Marker(int id,Color color){
            var (owner,anchor)=s.Faces[id];
            var pose=s.Poses[owner];
            var p=Vector3.Transform(anchor.Point.Float(),pose)-body.Center;
            var n=Vector3.TransformNormal(anchor.Normal.Float(),pose);
            float x=view.Width*.5f+modelPan.X+Vector3.Dot(p,rightAxis)*factor;
            float y=view.Height*.5f+modelPan.Y+Vector3.Dot(p,down)*factor;
            float dx=Vector3.Dot(n,rightAxis),dy=Vector3.Dot(n,down);
            PointF Along(float length)=>new(x+dx*length,y+dy*length);
            view.PathGL(1,color,[Along(anchor.Radius>0?-46:0),Along(46)],3);
            if(dx*dx+dy*dy>.05f)view.PathGL(3,color,[new(x+dx*36-dy*5,y+dy*36+dx*5),Along(46),new(x+dx*36+dy*5,y+dy*36-dx*5)],3);
            void Dot(float r,Color fill)=>view.PathGL(9,fill,Enumerable.Range(0,24).Select(i=>
                new PointF(x+r*MathF.Cos(i*MathF.PI/12),y+r*MathF.Sin(i*MathF.PI/12))));
            Dot(7,Color.White);Dot(5,color);
            if(anchor.Radius>0)view.LabelAt($"Ø {Num(2*anchor.Radius)} мм",x,y-24,Color.White,color,view.AxisFont);
        }
        if(s.First>0)Marker(s.First,blue);
        if(over>0&&over!=s.First){
            var f=s.Faces[over];
            if(s.First==0?f.Owner==s.Id:f.Owner<s.Id&&(f.Anchor.Radius==0||s.Faces[s.First].Anchor.Radius>0))
                Marker(over,sideB);
        }
    }
    void PickJoint(int hit){
        var s=jointMode;
        if(s.Candidate!=null)return;
        var (owner,anchor)=s.Faces[hit];
        if(s.First==0){
            if(owner!=s.Id){status.Text="    Изберете плоско или цилиндрично лице на детайл №"+s.Id;return;}
            s.First=picked=hit;over=0;PanelFields();view.Invalidate();return;
        }
        var from=s.Faces[s.First].Anchor;
        if(owner==0||owner>=s.Id||from.Radius==0&&anchor.Radius>0){
            status.Text="    Изберете същия тип повърхност върху по-ранен детайл.";return;
        }
        var link=new Joint(from,anchor);
        if(from.Radius>0&&anchor.Radius==0)link=link with{Travel=new(TravelKind.Slot,-50,50)};
        PreviewJoint(Parts[s.Id-1] with{Parent=owner,Direction=0,Gap=0,Joint=link});
    }
    void PreviewJoint(Component c,bool live=false){
        var s=jointMode;
        ContactPair? collision;
        PartBody preview;
        try{
            if(DrivesAnother(s.Id)&&Parts[s.Id-1].Joint.Travel.Kind!=c.Joint.Travel?.Kind)
                throw new InvalidOperationException("Първо откачете задвижваните връзки.");
            collision=LimitMotion(s,ref c);
            var next=Parts.ToList();next[s.Id-1]=c;
            preview=Assemble(new(){Components=next});c=next[s.Id-1];
        }catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException){
            if(!live)PanelFields();
            status.Text="    "+ex.Message;return;
        }
        if(live)s.Camera??=body;
        else{s.Camera=null;s.Move=null;}
        body=preview;s.Candidate=c;
        picked=s.Id;over=0;
        if(!live)PanelFields();
        if(collision is {} hit){
            body.Contacts=[hit.A,hit.B];
            status.Text="    Спряно при контакт   ·   "+PairName(hit);
        }else if(live)status.Text="    Shift + влачене за движение   ·   Enter за прилагане   ·   Esc за отказ";
        view.Invalidate();
    }
    void EndJoint(bool apply){
        var s=jointMode;
        if(apply&&s.Candidate==null)return;
        if(s.Drag!=null)view.Capture=false;
        jointMode=null;body=s.Original;
        if(apply){
            var next=Parts.ToList();next[s.Id-1]=s.Candidate;
            CommitAssembly(next,s.Id);
        }else SelectComponent(s.Id);
        status.Text="    Изберете детайл   ·   Влачете за въртене   ·   Среден бутон за преместване";
    }
    void JointPanel(){
        var s=jointMode;
        void Button(string caption,Action run,bool primary=false)=>right.Controls.Add(ActionButton(caption,"",216,run,primary,false));
        right.Controls.Add(Title("Лица и оси",216,15));
        PartNote($"№{s.Id}   {Parts[s.Id-1].Name}",40);
        if(s.Candidate is {} c){
            var j=c.Joint;
            PartNote($"Към №{c.Parent}   {Parts[c.Parent-1].Name}",42);
            PartNote(j.Target.Radius>0?$"Съосност   ·   Ø{Num(j.Moving.Radius*2)} / Ø{Num(j.Target.Radius*2)} мм":
                j.Moving.Radius>0?"Ос на щифта към центъра на опорното лице":"Опори в центровете на плоските лица",54);
            JointMotionControls(c);
            if(j.Travel==null||j.Travel is {Kind:TravelKind.Slider or TravelKind.Revolute,Drive:null})Button("Отстояние и ъгъл…",()=>{
                var current=s.Candidate;
                var t=j.Travel;
                var v=Ask("Връзка по геометрия",["Отстояние (мм)","Завъртане (°)"],[current.Gap,current.Joint.Twist],
                    a=>t==null||t.Range(0).Allows(a[t.Kind==TravelKind.Slider?0:1]),t==null?"Отстоянието се измерва по нормалата или оста на второто лице.":
                    $"Допустим диапазон за {(t.Kind==TravelKind.Slider?"отстоянието":"ъгъла")} от {Num(t.Min)} до {Num(t.Max)}.");
                if(v!=null)PreviewJoint(current with{Gap=v[0],Joint=current.Joint with{Twist=v[1]}});
            });
            Button("Обърни посоката",()=>PreviewJoint(s.Candidate with{Joint=s.Candidate.Joint with{Flip=!j.Flip}}));
            Button("Приложи",()=>EndJoint(true),true);
            status.Text=(j.Travel==null?"    Преглед":j.Travel.Drive is {} d&&d.Output==s.Axis?
                $"    Управлявайте от детайл №{d.Source}":"    Shift + влачене наляво / надясно за движение")+"   ·   Enter за прилагане   ·   Esc за отказ";
        }else{
            string hint=s.First==0?"Изберете плоско лице или цилиндрична стена на избрания детайл.":s.Faces[s.First].Anchor.Radius>0?
                "Изберете цилиндър за съосност или плоско лице за щифт в канал на по-ранен детайл.":"Изберете плоско лице на по-ранен детайл.";
            right.Controls.Add(Caption(s.First==0?"1 от 2   ·   Подвижен детайл":"2 от 2   ·   Опорен детайл",216));
            PartNote(hint,100);status.Text="    "+hint;
        }
        if(s.First!=0||s.Candidate!=null)Button("Избери отначало",()=>{EndJoint(false);BeginJoint(null);});
        Button("Отказ",()=>EndJoint(false));
    }
}
