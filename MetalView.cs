using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

partial class GLView {
    public Func<int,FinishStyle> Appearance;
    [DllImport(GL)] static extern void glVertex3f(float x,float y,float z);
    [DllImport(GL)] static extern void glDisable(int capability);
    [DllImport(GL)] static extern void glPolygonOffset(float factor,float units);
    public (Vector3 Right,Vector3 Down,Vector3 Depth,float Factor) Basis(RenderMesh model,double yaw,double elevation,double zoom){
        float factor=(float)(zoom*Math.Min(Width-48,Height-48)/Math.Max(.001,model.Extent.Length())*1.1);
        float cs=(float)Math.Cos(yaw),sn=(float)Math.Sin(yaw),ce=(float)Math.Cos(elevation),se=(float)Math.Sin(elevation);
        var right=new Vector3(cs,-sn,0);
        var down=new Vector3(sn*se,cs*se,-ce);
        var depth=new Vector3(sn*ce,cs*ce,se);
        return (right,down,depth,factor);
    }
    public void Solid(RenderMesh model,double yaw,double elevation,double zoom,PointF pan,int selected,int hover=0,RenderMesh camera=null,int highlightSide=0,string highlightBody=null,HashSet<string> affected=null,HashSet<int> markedSides=null){
        camera??=model;
        var (right,down,depth,factor)=Basis(camera,yaw,elevation,zoom);
        void Vertex(Vector3 point){
            var v=(point-camera.Center)*factor;
            glVertex3f(Width/2f+pan.X+Vector3.Dot(v,right),Height/2f+pan.Y+Vector3.Dot(v,down),Vector3.Dot(v,depth));
        }
        var light=Vector3.Normalize(depth*.5f+down*-.75f-right*.35f);
        float range=Math.Max(1000,model.Extent.Length()*factor*2+Vector3.Distance(camera.Center,model.Center)*factor);
        glLoadIdentity();glOrtho(0,Width,Height,0,-range,range);
        glEnable(0x0B71);glClear(0x100); // depth
        glEnable(0x8037);glPolygonOffset(1,2);
        glBegin(4);
        var slice=model as SectionMesh;
        for(int i=0;i<model.Faces.Count;i++){
            var f=model.Faces[i];
            var n=Vector3.Cross(f.C-f.A,f.D-f.B);
            if(n.LengthSquared()<1e-22f)continue;
            n=Vector3.Normalize(n);
            if(Vector3.Dot(n,depth)<0)n=-n;
            float diffuse=Math.Max(0,Vector3.Dot(n,light));
            float spec=MathF.Pow(MathF.Max(0,Vector3.Dot(n,Vector3.Normalize(depth+light))),20);
            int value=(int)((f.Wall?72:120)+80*diffuse+25*spec);
            if(slice!=null&&i>=slice.CapStart)glColor3ub(255,185,101);
            else if(model.Contacts?.Contains(f.BendId)==true)glColor3ub((byte)(185+diffuse*65),65,40);
            else if(highlightBody!=null?f.BodyKey==highlightBody:affected?.Contains(f.BodyKey)==true)glColor3ub(44,(byte)(118+diffuse*55),245);
            else if(selected>0&&f.BendId==selected)glColor3ub((byte)(value/4),(byte)(value-26),(byte)(value/2+142));
            else if(hover>0&&f.BendId==hover)glColor3ub(101,188,253);
            else if(Appearance?.Invoke(f.BendId) is {Kind:>0} style){
                var tint=style.Tint*(.55f+diffuse*.56f)+new Vector3(spec*(style.Kind==2?.45f:.12f));
                tint=Vector3.Clamp(tint,Vector3.Zero,Vector3.One)*255;
                glColor3ub((byte)tint.X,(byte)tint.Y,(byte)tint.Z);
            }
            else if(model is PartBody||slice?.PartShading==true){
                int shade=(int)(146+73*diffuse+23*spec+10*n.Z);
                glColor3ub((byte)(shade-9),(byte)(shade-2),(byte)Math.Min(255,shade+7));
            }else glColor3ub((byte)(value-15),(byte)(value+6),(byte)(value+27));
            Vertex(f.A);Vertex(f.B);Vertex(f.C);
            Vertex(f.C);Vertex(f.D);Vertex(f.A);
        }
        glEnd();glDisable(0x8037);
        if(slice!=null){
            glLineWidth(1);glColor3ub(172,84,21);glBegin(1);
            foreach(var (a,b) in slice.Hatch){Vertex(a);Vertex(b);}
            glEnd();
        }
        if(highlightSide>0&&model is MetalModel metal){
            glLineWidth(4);glColor3ub(0,112,245);glBegin(1);
            foreach(var edge in metal.FreeEdges.Where(e=>e.Side==highlightSide||markedSides?.Contains(e.Side)==true)){
                Vertex(edge.A);Vertex(edge.B);Vertex(edge.C);Vertex(edge.D);
            }
            glEnd();
        }
        glLineWidth(1.2f);glColor3ub(44,68,96);glBegin(1);
        foreach(var (a,b) in model.Edges){Vertex(a);Vertex(b);}
        glEnd();
        if(model is PartBody part){
            glColor3ub(43,99,160);
            foreach(var line in part.ThreadLines){
                glBegin(3);foreach(var p in line)Vertex(p);glEnd();
            }
        }
        glDisable(0x0B71);
        glLoadIdentity();glOrtho(0,Width,Height,0,-1,1);
    }
}

partial class Contour {
    string ModelHint=>FlatBox()!=null?"    Влачете ръб на стена за удължаване   ·   Десен бутон върху ръб за нова сгъвка":
        "    Изберете ръб за нова сгъвка   ·   Влачете другаде за въртене   ·   Esc за разгъвка";
    bool inModel;
    MouseButtons modelDrag;
    Point lastModelPoint;
    PointF modelPan;
    double modelZoom=1,yaw=.55,elevation=.63;
    string metalKey,metalError;
    MetalModel model;
    SoftButton flatButton,modelButton;
    void SwitchMetalView(bool show){
        if(doc.metal==null||show==inModel)return;
        view.Focus();
        if(show&&CornerMode&&corners.Count>0){
            if(previewSize==null)return;
            ApplyCorners();
        }
        inModel=show;rx=ry=Rectangle.Empty;preview=null;position.Text="";
        if(show)FitModel();
        Choose(0,sel);
    }
    void FitModel(){
        if(jointMode!=null)jointMode.Camera=null;
        modelPan=PointF.Empty;modelZoom=1;yaw=.55;elevation=.63;
        if(Part!=null){yaw=Math.PI/4;elevation=Math.Asin(1/Math.Sqrt(3));over=0;}
        zoomValue.Text="100 %";view.Invalidate();
    }
    void ZoomModel(Point p,int delta){
        if(pull?.Drag==true||extension?.Dragging==true)return;
        double next=Math.Clamp(modelZoom*Math.Pow(1.18,delta/120d),.08,60);
        float change=(float)(1-next/modelZoom);
        modelPan.X+=(p.X-view.Width/2f-modelPan.X)*change;
        modelPan.Y+=(p.Y-view.Height/2f-modelPan.Y)*change;
        modelZoom=next;zoomValue.Text=Num(modelZoom*100)+" %";view.Invalidate();
    }
    void ModelDown(MouseEventArgs e){
        if(SectionDown(e))return;
        if(e.Button==MouseButtons.Left&&ModifierKeys.HasFlag(Keys.Shift)&&jointMode is {Move:not null} s){
            view.Focus();view.Capture=true;view.Cursor=Cursors.SizeWE;
            s.Drag=(e.X,s.Candidate.Joint.Travel.Position(s.Candidate,s.Axis));return;
        }
        if(Part!=null&&(CubeDown(e)||FeatureDown(e)||RimDown(e)||PullDown(e)))return;
        if(e.Button==MouseButtons.Left&&BeginAxis(e.Location))return;
        if(Part==null&&inspection==null&&EdgeDown(e))return;
        partPress=e.Location;orbiting=false;
        view.Focus();modelDrag=e.Button;lastModelPoint=e.Location;
        view.Capture=true;view.Cursor=Cursors.SizeAll;
    }
    void ModelMove(MouseEventArgs e){
        if(axisDrag!=null){MoveAxisHandle(e.Location);return;}
        if(SectionMove(e.Location))return;
        if(jointMode?.Drag is {} drag){
            var t=jointMode.Candidate.Joint.Travel.Range(jointMode.Axis);
            jointMode.Move(drag.Value+(e.X-drag.X)*(t.Max-t.Min)/Math.Max(200,view.Width*.6));return;
        }
        if(Part==null&&modelDrag==MouseButtons.None){if(inspection==null)EdgeMove(e.Location);return;}
        if(Part!=null){
            if(feature?.Press!=null){FeatureMove(e.Location);return;}
            if(rim!=null&&(rim.Pressed!=null||modelDrag==MouseButtons.None)){RimMove(e.Location);return;}
            if(pull?.Drag==true){PullMove(e.Location);return;}
            if(modelDrag==MouseButtons.None){
                int cube=CubeHit(e.Location);
                if(cube!=cubeHover){cubeHover=cube;view.Invalidate();}
                if(feature?.Step.Form.Datum is {} datum&&datum.Inputs.Length<datum.Required&&cube==0){
                    if(datum.Points)DrawOrHitRims(e.Location,true);
                    else if(datum.Kind is "Path" or "Holes")hoverEdge=DrawOrHitRims(e.Location);
                    else over=PartHit(e.Location);
                    view.Invalidate();return;
                }
                if(CanManipulate&&HoverAxis(e.Location,cube!=0))return;
                if(cube==0&&SpecialPick){FilterHover(e.Location);return;}
                int hit=cube!=0||pull!=null?0:PartHit(e.Location);
                if(pull!=null)view.Cursor=cube!=0||pull.Label.Contains(e.Location)||PullHit(pull,e.Location)!=null?Cursors.Hand:Cursors.Default;
                else if(SelectingRegions)view.Cursor=hit!=0||cube!=0?Cursors.Hand:Cursors.Default;
                if(over!=hit){over=hit;view.Invalidate();}
                return;
            }
            if(!orbiting&&Dist2(e.Location,partPress)<16)return;
            if(feature==null&&!orbiting&&StartRegionDrag(e.Location))return;
            orbiting=true;over=0;
        }
        if(modelDrag==MouseButtons.None)return;
        int dx=e.X-lastModelPoint.X,dy=e.Y-lastModelPoint.Y;
        if(modelDrag==MouseButtons.Left){
            yaw-=dx*.009;elevation+=dy*.009;
        }else{modelPan.X+=dx;modelPan.Y+=dy;}
        lastModelPoint=e.Location;view.Invalidate();
    }
    void DrawMetal(){
        var key=JsonSerializer.Serialize(doc);
        if(metalKey!=key){
            metalKey=key;metalError=null;model=null;
            try{model=BuildMetal();}
            catch(InvalidOperationException ex){metalError=ex.Message;}
            catch(Exception){metalError="Проверете размерите и контурите на детайла.";}
        }
        if(showModelGrid)view.Grid(0,0);
        if(model==null){
            view.LabelAt("Проверете разгъвката",view.Width/2,view.Height/2-60,warning,Color.White);
            int y=view.Height/2-18;string line="";
            foreach(var word in metalError.Split(' ')){
                if(TextRenderer.MeasureText(line+" "+word,view.Font).Width>view.Width-54){
                    view.LabelAt(line,view.Width/2,y,Color.White,navy);line="";y+=32;
                }
                line+=(line.Length==0?"":" ")+word;
            }
            view.LabelAt(line,view.Width/2,y,Color.White,navy);return;
        }
        RenderMesh shown=Slice?.Mesh??(RenderMesh)extension?.Preview??model;
        view.Solid(shown,yaw,elevation,modelZoom,modelPan,Slice==null?sel+1:0,camera:extension?.Camera,highlightSide:extension?.Edge.Side??hotSide,markedSides:extension?.Sides);
        if(extension!=null)DrawExtension();
        var extent=shown.Extent;
        view.LabelAt($"Габарити   {Num(extent.X)} × {Num(extent.Y)} × {Num(extent.Z)} мм",
            view.Width/2,view.Height-24,Color.White,navy);
    }
}
