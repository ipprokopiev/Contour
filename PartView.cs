using System.Numerics;

partial class Contour {
    Point partPress;
    bool orbiting;
    readonly List<PointF[]> planeCards=[];
    void PartNote(string text,int h=60)=>right.Controls.Add(new Label{
        Text=text,Width=216,Height=h,ForeColor=muted,Font=Ui(14),Padding=new Padding(3,3,0,0)});
    void PartInspector(){
        if(Parts!=null){AssemblyPanel();return;}
        if(body.MeshOnly){
            right.Controls.Add(Title("STL мрежа",218,15));
            PartNote($"{body.Faces.Count} триъгълника\n{Num(body.Extent.X)} × {Num(body.Extent.Y)} × {Num(body.Extent.Z)} мм",68);
            PartNote("Преглед в милиметри. Влачете за завъртане и използвайте колелцето за мащабиране.",98);
            right.Controls.Add(ActionButton("Изометрия","",216,FitModel));
            return;
        }
        if(choosingPlane||Part.Steps.Count==0)right.Controls.Add(Title("3D детайл",220,15));
        else if(!BrowserGroup("3D детайл"))return;
        if(choosingPlane||Part.Steps.Count==0){
            right.Controls.Add(Caption(requestedCut switch{true=>"Изрязване",false=>"Изтегляне",null=>"Нова скица"},220));
            PartNote(body.Planes.Count==0?"Изберете равнина от изгледа или от списъка.":"Щракнете върху плоско лице на детайла или изберете основна равнина.",78);
            for(int i=0;i<planeNames.Length;i++){
                int axis=i;
                var button=Btn(planeNames[i],()=>PrincipalSketch(axis),216);
                button.Name="plane"+axis;
                right.Controls.Add(button);
            }
            foreach(var s in Part.Steps.Where(s=>!s.Suppressed&&s.Form?.Datum?.Plane==true))
                right.Controls.Add(ActionButton($"D{s.Id} · {OperationName(s)}","",216,()=>SketchOnConstruction(s)));
            if(Part.Steps.Any(IsSourceSketch))right.Controls.Add(ActionButton("От стари скици","\uE7B3",216,()=>ShowSketches(),false,false));
            if(choosingPlane)right.Controls.Add(ActionButton("Отказ","\uE711",216,CancelPlaneChoice));
            else PartNote("Начертайте контур и го изтеглете на височина.",62);
            return;
        }
        var e=body.Extent;
        PartNote($"{Num(e.X)} × {Num(e.Y)} × {Num(e.Z)} мм\nОбем   {Num(body.Volume/1000)} см³",52);
        right.Controls.Add(Rule(216));
        if(activeStep>=0)OperationActions();
        else if(picked>0){
            FaceFrame(body.Planes[picked-1],out var w,out var h);
            right.Controls.Add(Caption("Избрано лице   ·   Тяло "+body.Planes[picked-1].BodyKey,220));
            PartNote($"{Num(w)} × {Num(h)} мм",30);
            right.Controls.Add(ActionButton("Нова скица","\uE70F",220,()=>StartSketch(null),true));
            right.Controls.Add(ActionButton("Отмести / наклони","\uE809",220,CustomPlane,false,false));
            right.Controls.Add(ActionButton("Избутай / издърпай","",220,()=>StartDirect("PressPull"),false,false));
        }else{
            PartNote("Изберете лице за нова скица или използвайте запазени контури.",61);
            if(Part.Steps.Any(IsSourceSketch))right.Controls.Add(ActionButton("Покажи скиците","\uE7B3",218,()=>ShowSketches(),false,false));
        }
        right.Controls.Add(Rule(216));
        if(!reviewing)BrowserFolders();
        if(!BrowserGroup("История",StepCount))return;
        for(int j=0;j<Part.Steps.Count;j++){
            int i=j;var s=Part.Steps[i];
            var row=BrowserButton($"D{s.Id}   {OperationName(s)}",()=>SelectOperation(i),()=>EditOperation(i));
            row.Symbol=s.Suppressed?"\uE769":s.Inward?"\uE74B":"\uE74A";
            BrowserMenu(row,("Преименувай",()=>RenameOperation(i)));
            row.Height=52;row.Chosen=i==activeStep;row.Name="step"+i;
            row.Detail=s.Import!=null?"Внесена основа":s.Suppressed?"Потисната":s.Form is {} f?Num(s.Depth)+(f.Kind is "Circular" or "Revolve"?"°":" мм")+(f.Kind is "Circular" or "Linear"?"   ×   "+f.Count:""):s.Treatment!=null?$"{Num(s.Depth)} мм   ·   {s.Treatment.Edges.Length} ръба":(s.Through?"Проходен":$"{Num(s.Inward?-s.Depth:s.Depth)} мм")+"   ·   "+
                (s.SketchSource!=0?$"скица D{s.SketchSource}":s.Plane.Link is {} l?$"върху D{l.Source}":s.Plane.Name);
            if(!s.Suppressed&&s.SketchOnly)row.Detail=s.Plane.Name+"   ·   Само скица";
            if(!s.Suppressed&&s.Form?.Datum is {} datum)row.Detail=datum.Hidden?"Скрито":XYZ(s.Plane.Origin)+" мм";
            if(!s.Suppressed&&s.Form?.Direct is {} edit)row.Detail="Тяло "+s.Form.Body+"   ·   "+(s.Form.Kind switch{
                "Combine"=>"Тяло "+edit.Tool,"DeleteFace"=>"Възстановяване","Scale"=>Num(s.Depth)+" ×",
                "Draft"=>Num(s.Depth)+"°",_=>Num(s.Depth)+" мм"});
            if(!s.Suppressed&&s.Form?.Kind=="Loft")row.Detail=$"{s.Form.Sections.Length} профила · {ModeName(s.Mode)}";
            row.Margin=new Padding(1,1,1,1);right.Controls.Add(row);
        }
    }
    void SketchActions(){
        right.Controls.Add(Caption((Part.Editing?$"Редакция D{Part.Steps[StepCount].Id}":"Скица")+"   ·   "+Part.Draft.Name,220));
        if(Part.Editing){
            right.Controls.Add(ApplySketchButton());
            PartNote("За друг избор на контури натиснете „Завърши скицата“. Промените важат за всички операции с тази скица.",98);
        }else PartNote(!HasProfileSteps?"За плоча с отвори натиснете „Изтегли“ и изберете областта около кръговете.":"Натиснете „Завърши скицата“, за да изберете контури за изтегляне или изрязване.",78);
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
        cubeFaces.Clear();cubeHome=Rectangle.Empty;
        if(Parts!=null&&body.Faces.Count==0){
            planeCards.Clear();view.Grid(0,0);
            view.LabelAt(Parts.Count==0?"Добавете детайл от панела вдясно":"Всички детайли са скрити",view.Width/2,view.Height/2,Color.White,navy);return;
        }
        bool construction=Parts==null&&(feature?.Step.Form.Datum!=null||!choosingPlane&&body.Resolved.Any(s=>!s.Suppressed&&s.Form?.Datum!=null));
        if(body.Faces.Count==0&&pull==null&&!SelectingRegions&&feature?.Preview==null&&!construction){view.Grid(0,0);DrawPlanes();return;}
        planeCards.Clear();
        var shown=hotBody!=null?body:pull?.Result??(pullTimer.Enabled?pull?.LastValid:null)??body;
        if(shown.Faces.Count==0&&!SelectingRegions&&pull==null&&feature?.Preview==null&&!construction){
            view.LabelAt("Проверете скицата и дълбочината",view.Width/2,view.Height/2,Color.White,warning);return;
        }
        var camera=SelectingRegions?regionView.Camera:jointMode?.Camera??pull?.Camera??shown;
        if(pull?.PickEnd==true)shown=body;
        if(rim!=null){camera=rim.Base;shown=rim.Result??rim.Base;}
        if(feature?.Preview!=null)camera=shown=feature.Preview;
        else if(feature?.DirectBase!=null)camera=shown=feature.DirectBase;
        if(axisDrag?.Preview is {} pose){shown=pose;camera=body;}
        var (r,d,depth,factor)=view.Basis(camera,yaw,elevation,modelZoom);
        if(showModelGrid)DrawFloor(camera,r,d,factor);
        int selected=inspection==null?picked:inspection.First?.Component??0;
        int hover=inspection?.Second?.Component??over;
        if(Slice is {} slice)view.Solid(slice.Mesh,yaw,elevation,modelZoom,modelPan,0,camera:camera);
        else if(shown.Faces.Count>0)view.Solid(BrowserMesh(shown),yaw,elevation,modelZoom,modelPan,selected,SelectingRegions||feature?.Preview!=null?0:hover,camera,highlightBody:hotBody,
            affected:Browsing&&activeStep>=0&&activeStep<Part.Steps.Count?body.Affected.GetValueOrDefault(Part.Steps[activeStep].Id):null);
        if(SelectionKind==PickKind.Sketches)SketchAt(default,true);
        else if(Browsing)DrawBrowserSketches(r,d,factor);
        if(SelectionKind==PickKind.Edges)DrawOrHitRims();
        if(SelectionKind==PickKind.Points)DrawOrHitRims(vertices:true);
        if(SelectingRegions&&feature?.Preview==null)DrawRegions();
        if(pull!=null)DrawPull(pull);
        if(rim!=null)DrawOrHitRims();
        if(feature!=null)DrawFeatureSize(camera);
        if(Parts==null)DrawDatums(shown,camera);
        DrawJointMarkers(r,d,factor);
        if(Parts!=null&&mount!=null&&mount.Owner==picked&&body.Mounts.Contains(mount)&&jointMode==null&&axisDrag==null)
            DrawMount(mount,r,d,factor);
        if(CanManipulate)DrawManipulator();
        DrawCube(r,d,depth);
        if(reviewing)view.LabelAt($"Преглед до D{Part.Steps[activeStep].Id}  ·  Esc за край",view.Width/2,30,blue,Color.White);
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
        if(SpecialPick)return 0;
        if(Parts==null&&body.Faces.Count>0&&body.Planes.Count==0&&!SelectingRegions)return 0;
        if(SelectingRegions)return RegionHit(pixel);
        if(body.Planes.Count==0&&Parts==null){
            for(int i=0;i<planeCards.Count;i++){
                using var path=new System.Drawing.Drawing2D.GraphicsPath();
                path.AddPolygon(planeCards[i]);if(path.IsVisible(pixel))return i+1;
            }
            return 0;
        }
        var hit=SurfaceHit(body,pixel,jointMode?.Camera);
        int id=hit==null?0:body.Faces[hit.Triangle].BendId;
        return Parts!=null&&!AcceptComponent(id)?0:id;
    }
    InspectionHit SurfaceHit(RenderMesh mesh,Point pixel,RenderMesh camera=null){
        camera??=mesh;
        var (r,d,depth,scale3)=view.Basis(camera,yaw,elevation,modelZoom);
        var origin=camera.Center+(r*(pixel.X-view.Width*.5f-modelPan.X)+d*(pixel.Y-view.Height*.5f-modelPan.Y))/scale3;
        return RayHit(mesh,origin,depth);
    }
    InspectionHit RayHit(RenderMesh mesh,Vector3 origin,Vector3 depth){
        // The nearest triangle wins, including curved surfaces which occlude
        // a planar face but cannot themselves be selected as a sketch plane.
        int best=-1;float front=float.NegativeInfinity;
        for(int i=0;i<mesh.Faces.Count;i++){
            var f=mesh.Faces[i];
            if(mesh==body&&Parts!=null&&SelectionKind is (PickKind.Free or PickKind.Fixed)&&!AcceptComponent(f.BendId))continue;
            if(mesh==body&&Browsing&&hiddenBodies.Contains(f.BodyKey))continue;
            Test(f.A,f.B,f.C,i);
            if(f.C!=f.D)Test(f.A,f.C,f.D,i);
        }
        return best<0?null:new(origin+depth*front,best,Component:mesh.Faces[best].BendId);
        void Test(Vector3 a,Vector3 b,Vector3 c,int index){
            var ab=b-a;var ac=c-a;
            var h=Vector3.Cross(depth,ac);
            float determinant=Vector3.Dot(ab,h);
            if(Math.Abs(determinant)<1e-10f)return;
            var delta=origin-a;
            float u=Vector3.Dot(delta,h)/determinant;
            if(u< -1e-5f||u>1.00001f)return;
            var q=Vector3.Cross(delta,ab);
            float v=Vector3.Dot(depth,q)/determinant;
            if(v< -1e-5f||u+v>1.00001f)return;
            float t=Vector3.Dot(ac,q)/determinant;
            if(t>front){front=t;best=index;}
        }
    }
    void PartMouseUp(MouseEventArgs e){
        if(feature!=null){
            if(feature.Step.Form.Datum!=null&&feature.Press==null&&modelDrag==MouseButtons.Left&&!orbiting&&e.Button==MouseButtons.Left){
                DatumClick(feature,e.Location);return;
            }
            if(feature.DirectBase!=null&&FaceEdit(feature.Step.Form.Kind)&&feature.Step.Form.Direct.Face==null&&
                feature.Press==null&&modelDrag==MouseButtons.Left&&!orbiting&&e.Button==MouseButtons.Left){
                DirectPick(feature,e.Location);return;
            }
            if(feature.Press is {} press){
                if(Dist2(e.Location,press)>4)FeatureMove(e.Location);
                else{feature.Amount.Focus();feature.Amount.SelectAll();}
                feature.Press=null;view.Cursor=Cursors.Hand;feature.Update();return;
            }
            if(feature.Step.Form is {Kind:"Shell",Opening:null}&&modelDrag==MouseButtons.Left&&!orbiting&&PartHit(e.Location) is int face&&face>0){
                var plane=body.Planes[face-1];
                feature.Step=feature.Step with{Form=feature.Step.Form with{Opening=plane.Plane,Body=plane.BodyKey}};
                PanelFields();
            }
            return;
        }
        if(rim!=null){RimUp(e.Location);return;}
        if(pull!=null){
            if(pull.PickEnd&&e.Button==MouseButtons.Left&&modelDrag==MouseButtons.Left&&!orbiting)PickEndFace(pull,e.Location);
            if(pull.Drag&&e.Button==MouseButtons.Left){PullMove(e.Location);EndPullDrag();}
            return;
        }
        if(modelDrag!=MouseButtons.Left||e.Button!=MouseButtons.Left||orbiting||Dist2(e.Location,partPress)>16)return;
        if(SpecialPick){view.Capture=false;FilterClick(e.Location);return;}
        int hit=PartHit(e.Location);
        view.Capture=false;
        if(jointMode!=null){PickJoint(hit);return;}
        if(Parts!=null){SelectAtHole(e.Location,hit);return;}
        if(SelectingRegions){if(hit>0)ToggleArea(hit-1);return;}
        if(body.Planes.Count==0){if(hit>0)PrincipalSketch(hit-1);return;}
        if(reviewing)return;
        picked=hit;over=0;activeStep=-1;
        if(choosingPlane){
            if(picked>0)OnFace();
            else status.Text="    Изберете плоско лице или основна равнина вдясно   ·   Esc за отказ";
            return;
        }
        PanelFields();view.Invalidate();
    }
}
