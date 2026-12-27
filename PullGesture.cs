using System.Numerics;
using System.Drawing.Drawing2D;
using Clipper2Lib;

partial class Contour {
    // All profiles share a distance, but each sketch has its own normal and
    // through cuts can end at different depths.
    double PullDepth(PullPreview p,SketchArea area){
        if((p.Through||p.Driven)&&p.Result!=null){
            if(area.Source==null)return p.Result.Resolved[StepCount].Depth;
            return p.Result.Resolved.Skip(StepCount).First(s=>s.SketchSource==area.Source.Id).Depth;
        }
        return p.SenseFor(area)*p.Value;
    }
    Vector2 PullAxis(PullPreview p){
        var (r,d,front,scale)=view.Basis(p.Camera,yaw,elevation,modelZoom);
        var normal=(p.Handle.Source?.Plane??Part.Draft).N.Float();
        var axis=new Vector2(Vector3.Dot(r,normal),Vector3.Dot(d,normal));
        // Face-on, depth has no visible projection. Use vertical mouse travel.
        if(axis.Length()<.12f)axis=new(0,Vector3.Dot(normal,front)>0?-1:1);
        return axis*Math.Max(.001f,scale);
    }
    void DrawPull(PullPreview p){
        if(p.PickEnd)return;
        var (r,d,_,factor)=view.Basis(p.Camera,yaw,elevation,modelZoom);
        var center=new Vector2(view.Width*.5f+modelPan.X,view.Height*.5f+modelPan.Y);
        Vector2 Project(Vector3 v)=>new(Vector3.Dot(r,v)*factor,Vector3.Dot(d,v)*factor);
        PointF At(Vector2 v)=>new(v.X,v.Y);
        var color=p.Mode switch{BodyMode.Cut=>Color.FromArgb(202,67,16),
            BodyMode.Intersect=>Color.FromArgb(112,65,191),BodyMode.Join=>sideB,_=>blue};
        p.Targets.Clear();
        foreach(var area in p.Areas){
            var plane=area.Source?.Plane??Part.Draft;
            if(p.Spec?.Kind=="Offset")plane=plane with{Origin=plane.Origin+plane.N*p.Spec.A};
            if(p.Spec!=null&&p.Result!=null&&!p.Drag){
                if(area==p.Handle)p.Start=center+Project(plane.World(area.Anchor()).Float()-p.Camera.Center);
                continue;
            }
            var offset=Project(plane.N.Float())*(float)PullDepth(p,area);
            Vector2 Base(PointD pt)=>center+Project(plane.World(pt).Float()-p.Camera.Center);
            PointF Cap(PointD pt)=>At(Base(pt)+offset);
            var bottom=area.Loops.Select(loop=>loop.Select(v=>At(Base(v))).ToArray()).ToArray();
            var cap=area.Loops.Select(loop=>loop.Select(Cap).ToArray()).ToArray();
            p.Targets.Add((area,bottom,cap));
            // Reuse the sketch tessellation while moving. No history rebuild per pixel.
            if(p.Drag||p.Result==null&&!pullTimer.Enabled){
                for(int j=0;j<bottom.Length;j++){
                    var a=bottom[j];var b=cap[j];
                    var walls=new PointF[4*a.Length];
                    for(int i=0;i<a.Length;i++){
                        int k=(i+1)%a.Length;
                        walls[4*i]=a[i];walls[4*i+1]=a[k];walls[4*i+2]=b[k];walls[4*i+3]=b[i];
                    }
                    view.PathGL(7,Color.FromArgb(p.Cut?49:66,color),walls);
                    view.PathGL(2,Color.FromArgb(160,color),a,1.5f);
                    if(a.Length<=12)for(int i=0;i<a.Length;i++)view.Line(Color.FromArgb(165,color),a[i],b[i]);
                }
            }
            // After a cut, outline the opening instead of projecting its hidden
            // bottom over the front face.
            bool opening=p.InwardMode&&p.Result!=null&&!p.Drag;
            view.PathGL(7,Color.FromArgb(p.Drag?113:55,color),
                area.Fill.SelectMany(strip=>strip).Select(v=>opening?At(Base(v)):Cap(v)));
            foreach(var loop in opening?bottom:cap)view.PathGL(2,color,loop,p.Drag?2.5f:2);
            if(area==p.Handle)p.Start=Base(area.Anchor());
        }
        p.Axis=PullAxis(p)*p.Sense;
        if(p.Driven)return;
        var dir=Vector2.Normalize(p.Axis)*(p.Value<0?-1:1);
        var side=new Vector2(-dir.Y,dir.X);
        var start=p.Start;
        var end=start+p.Axis*(float)p.Value;
        var tip=end+dir*54;
        if(!p.Drag&&view.Width>60&&view.Height>60){
            float length=Vector2.Distance(start,tip);
            if(dir.X!=0)length=Math.Min(length,((dir.X>0?view.Width-22:22)-start.X)/dir.X);
            if(dir.Y!=0)length=Math.Min(length,((dir.Y>0?view.Height-22:22)-start.Y)/dir.Y);
            if(length>0)tip=start+dir*length;
        }
        p.Arrow=tip;
        view.PathGL(1,Color.White,[At(start),At(tip-dir*12)],8);
        view.PathGL(1,color,[At(start),At(tip-dir*12)],4);
        void Head(Color c,float size)=>view.PathGL(4,c,[At(tip+dir*(size-10)),At(tip-dir*20+side*size),At(tip-dir*20-side*size)]);
        Head(Color.White,14);Head(color,11);
        var text=DepthText(p.Value)+" мм";
        var size=view.LabelSize(text,view.AxisFont);
        if(side.X<0)side=-side;
        float gap=Math.Abs(side.X)*size.Width/2+Math.Abs(side.Y)*size.Height/2+27;
        var mark=tip-dir*13+side*gap;
        var alternate=tip-dir*13-side*gap;
        int Overlap(Vector2 pos){
            var box=new RectangleF(pos.X-size.Width/2-5,pos.Y-size.Height/2-5,size.Width+10,size.Height+10);
            if(!view.ClientRectangle.Contains(Rectangle.Ceiling(box)))return int.MaxValue;
            return p.Targets.Count(t=>t.Area!=p.Handle&&
                (t.Base.Any(a=>a.Any(box.Contains))||t.Cap.Any(a=>a.Any(box.Contains))));
        }
        if(Overlap(mark)>0){
            float ahead=Math.Abs(dir.X)*size.Width/2+Math.Abs(dir.Y)*size.Height/2+15;
            var beyond=tip+dir*ahead;
            mark=new[]{mark,alternate,beyond,beyond+side*gap,beyond-side*gap,
                beyond+dir*(size.Height+10)}.MinBy(Overlap);
        }
        p.Label=view.LabelAt(text,mark.X,mark.Y,color,Color.White,view.AxisFont);
    }

    SketchArea PullHit(PullPreview p,Point pt){
        var v=new Vector2(pt.X,pt.Y);
        var shaft=p.Arrow-p.Start;
        var t=Math.Clamp(Vector2.Dot(v-p.Start,shaft)/Math.Max(1,shaft.LengthSquared()),0,1);
        if(Vector2.Distance(v,p.Arrow)<=20||Vector2.Distance(v,p.Start+shaft*t)<=10)return p.Handle;
        static bool Inside(PointF[][] loops,Point pt){
            using var path=new GraphicsPath(FillMode.Alternate);
            foreach(var loop in loops)path.AddPolygon(loop);
            return path.IsVisible(pt);
        }
        foreach(var target in p.Targets)if(Inside(target.Cap,pt)||Inside(target.Base,pt))return target.Area;
        return null;
    }
    bool StartRegionDrag(Point pt){
        if(!SelectingRegions||modelDrag!=MouseButtons.Left)return false;
        int hit=RegionHit(partPress);
        if(hit==0)return false;
        var area=regionView.Areas[hit-1];
        if(SelectedKeys.Length==0)SetAreas([area.Key]);
        else if(!SelectedKeys.Contains(area.Key))return false;
        Extrude(requestedCut??false,area);
        PullMove(pt);
        return true;
    }
    bool PullDown(MouseEventArgs e){
        if(pull is not {} p||e.Button!=MouseButtons.Left)return false;
        if(p.PickEnd||p.Driven)return false;
        if(p.Label.Contains(e.Location)){p.Field.Focus();p.Field.SelectAll();return true;}
        if(PullHit(p,e.Location) is not {} area)return false;
        p.Handle=area;
        BeginPullDrag(p,e.Location);
        return true;
    }
    void BeginPullDrag(PullPreview p,Point pt){
        pullTimer.Stop();modelDrag=MouseButtons.None;
        p.Press=pt;p.StartValue=PullDepth(p,p.Handle);p.DragAxis=PullAxis(p);p.Drag=true;
        view.Focus();view.Capture=true;view.Cursor=Cursors.SizeAll;
    }
    void PullMove(Point pt){
        var p=pull;
        if(pt==p.Press&&p.Result!=null)return;
        var delta=new Vector2(pt.X-p.Press.X,pt.Y-p.Press.Y);
        double depth=Math.Round(p.StartValue+Vector2.Dot(delta,p.DragAxis)/p.DragAxis.LengthSquared(),2);
        if(p.Automatic&&depth!=0){
            bool cut=Math.Sign(depth)==p.Inward[p.Handle.Source?.Id??0];
            if(p.Cut!=cut){
                p.Mode=cut?BodyMode.Cut:BodyMode.Auto;requestedCut=cut;PanelFields();
            }
        }
        p.Value=depth==0?0:depth*p.Sense;
        if(p.Result!=null){p.Result=null;RefreshTargets(p);}
        p.Through=false;
        if(p.ThroughButton!=null)p.ThroughButton.Chosen=false;
        p.Sync=true;p.Field.Text=DepthText(p.Value);p.Sync=false;
        if(p.Frame.Error)p.Frame.ShowError(false);
        p.Apply.Enabled=false;
        p.Note.ForeColor=muted;
        p.Note.Text="Пуснете мишката за точен преглед. Потвърдете с Enter.";
        view.Invalidate();
    }
    void EndPullDrag(){
        pull.Drag=false;view.Cursor=Cursors.Hand;UpdatePull();
    }
}
