using Item=System.Collections.Generic.Dictionary<string,double>;
using System.Text.Json;

partial class Contour {
    void DrawDistances(Item target,PointF p,Color horizontal,Color vertical){
        var font=view.AxisFont;
        string Value(string key)=>target[key].ToString("F2").Replace('.',',')+" мм";
        string x="X  "+Value("x"),y="Y  "+Value("y");
        var sx=view.LabelSize(x,font);var sy=view.LabelSize(y,font);
        int gap=Math.Max(10,sx.Height/3);
        int px=(int)Math.Round(p.X),py=(int)Math.Round(p.Y);
        int midX=(int)((p.X+ox)/2),midY=(int)((p.Y+oy)/2);
        int radius=TypeOf(target)==1?(int)Math.Min(Math.Max(view.Width,view.Height),Math.Ceiling(target["d"]*scale/2)):0;
        Rectangle Place(int left,int top,Size size)=>new(
            Math.Clamp(left,4,Math.Max(4,view.Width-size.Width-4)),
            Math.Clamp(top,4,Math.Max(4,view.Height-size.Height-4)),size.Width,size.Height);
        // Keep the labels beside their own arrow even when only a short part is visible.
        int dx=Math.Abs(px-midX)<sx.Width/2+radius+gap?radius+gap:gap;
        int dy=Math.Abs(py-midY)<sy.Height/2+radius+gap?radius+gap:gap;
        Rectangle[] alongX=[
            Place(midX-sx.Width/2,py+dx,sx),Place(midX-sx.Width/2,py-dx-sx.Height,sx),
            Place(midX-sx.Width/2,py+gap,sx),Place(midX-sx.Width/2,py-gap-sx.Height,sx)];
        Rectangle[] alongY=[
            Place(px+dy,midY-sy.Height/2,sy),Place(px-dy-sy.Width,midY-sy.Height/2,sy),
            Place(px+gap,midY-sy.Height/2,sy),Place(px-gap-sy.Width,midY-sy.Height/2,sy)];
        int best=int.MaxValue;
        for(int i=0;i<alongX.Length;i++)for(int j=0;j<alongY.Length;j++){
            var a=alongX[i];var b=alongY[j];
            if(Rectangle.Inflate(a,5,5).IntersectsWith(b))continue;
            int score=i+j;
            if(a.Top<=py&&a.Bottom>=py)score+=20;
            if(b.Left<=px&&b.Right>=px)score+=20;
            if(a.IntersectsWith(sheetHeightLabel)||b.IntersectsWith(sheetWidthLabel))score+=10;
            if(score<best){best=score;rx=a;ry=b;}
        }
        if(best==int.MaxValue){
            rx=alongX[0];
            ry=Place(alongY[0].Left,rx.Top>view.Height/2?rx.Top-sy.Height-gap:rx.Bottom+gap,sy);
        }
        view.DrawLabel(x,rx,horizontal,Color.White,font);
        view.DrawLabel(y,ry,vertical,Color.White,font);
    }
    // All lengths in an Arc are screen pixels. The angle is measured about its midpoint.
    readonly record struct Arc(double X,double Y,double Radius,double Direction,double HalfSweep){
        public PointF PointAt(double angle)=>new(
            (float)(X+Radius*Math.Cos(Direction+angle)),(float)(Y+Radius*Math.Sin(Direction+angle)));
        public IEnumerable<PointF> Points(){
            int steps=Math.Clamp((int)Math.Ceiling(HalfSweep*Math.Sqrt(Math.Min(1e8,Radius)*2)),4,160);
            for(int i=0;i<=steps;i++)yield return PointAt(HalfSweep*(2d*i/steps-1));
        }
        public PointF Closest(Point p){
            double delta=Math.IEEERemainder(Math.Atan2(p.Y-Y,p.X-X)-Direction,Math.Tau);
            return PointAt(Math.Clamp(delta,-HalfSweep,HalfSweep));
        }
    }
    double? customSweep;
    Arc ArcAt(Item o,int index,double radius,bool selected){
        var (x,y,dir,q)=AtVertex(o,index);
        double degrees=selected?customSweep??0:o.GetValueOrDefault("s"+index);
        double half=degrees>0?Math.Min(q,degrees*Math.PI/360):q;
        // Move the centre along the bisector to keep both ends on the original edges.
        double distance=radius*Math.Cos(q-half)/Math.Cos(q);
        var center=ScreenPt(x-distance*Math.Cos(dir),y-distance*Math.Sin(dir));
        return new(center.X,center.Y,radius*scale,dir,half);
    }
    static double Dist2(PointF a,PointF b){
        double x=a.X-b.X,y=a.Y-b.Y;
        return x*x+y*y;
    }
    double DistanceToCorner(Item o,int index,Point p){
        var (r,a,b)=Existing(o,index);
        if(r>0)return Dist2(p,ArcAt(o,index,r,false).Closest(p));
        if(a<=0)return Dist2(p,Marker(o,index));
        var (start,end)=ChamferEnds(AtVertex(o,index),a,b);
        float dx=end.X-start.X,dy=end.Y-start.Y;
        double t=Math.Clamp(((p.X-start.X)*dx+(p.Y-start.Y)*dy)/Math.Max(1e-10,Dist2(start,end)),0,1);
        return Dist2(p,new((float)(start.X+t*dx),(float)(start.Y+t*dy)));
    }

    enum Measure { OffsetA,OffsetB,AngleA,AngleB,Radius,Sweep }
    record Dimension(Measure Kind,string Name,string Caption,double Value);
    readonly List<(Rectangle Bounds,Dimension Label)> dimensions=[];
    Rectangle sheetWidthLabel,sheetHeightLabel;
    Dimension DimensionAt(Point p)=>CornerMode?dimensions.FirstOrDefault(d=>d.Bounds.Contains(p)).Label:null;
    Dimension SweepDimension(double turn){
        double degrees=Math.Min(customSweep??turn,turn);
        return new(Measure.Sweep,"Дъга (°)",$"Дъга  {Num(degrees)}°",degrees);
    }
    void DrawDimensions(){
        var corner=radiusDrag?.Target??corners.First();
        var o=OwnerFields(corner.Owner);
        var vertex=AtVertex(o,corner.Index);
        double size=previewSize.Value;
        double turn=360d/CornerCount(o);
        var skip=new List<Rectangle>{sheetWidthLabel,sheetHeightLabel};
        foreach(var c in corners){
            var p=CornerHandle(c);
            skip.Add(new Rectangle((int)p.X-12,(int)p.Y-12,24,24));
        }
        // Place two related values beside each other vertically. Avoid the other
        // handles, the sheet dimensions and the previously placed pair.
        List<(PointF Center,Dimension Label,Color Color)> badges=[];
        void Pair(PointF origin,PointF outward,Color color,Dimension one,Dimension two){
            var first=TextRenderer.MeasureText(one.Caption,view.Font);
            var second=TextRenderer.MeasureText(two.Caption,view.Font);
            int w=Math.Max(first.Width,second.Width)+14,h=Math.Max(first.Height,second.Height)+10;
            int both=h*2+5;
            Rectangle best=default;
            double score=double.MaxValue;
            float anchorX=Math.Clamp(origin.X,0,view.Width),anchorY=Math.Clamp(origin.Y,0,view.Height);
            for(int ring=0;ring<3;ring++){
                for(int i=0;i<8;i++){
                    int dx=(int)Math.Round(Math.Cos(i*Math.PI/4)),dy=(int)Math.Round(Math.Sin(i*Math.PI/4));
                    var rect=new Rectangle(
                        Math.Clamp((int)anchorX+dx*(w/2+26+ring*(w+6))-w/2,4,Math.Max(4,view.Width-w-4)),
                        Math.Clamp((int)anchorY+dy*(both/2+26+ring*(both+6))-both/2,4,Math.Max(4,view.Height-both-4)),w,both);
                    double cost=ring*6-dx*outward.X-dy*outward.Y+0.1*(Math.Abs(dx)+Math.Abs(dy));
                    if(Rectangle.Inflate(rect,12,12).Contains((int)anchorX,(int)anchorY))cost+=500;
                    foreach(var obstacle in skip)if(rect.IntersectsWith(obstacle))cost+=1000;
                    if(cost<score){best=rect;score=cost;}
                }
            }
            skip.Add(Rectangle.Inflate(best,6,6));
            PointF top=new(best.Left+w/2,best.Top+h/2),bottom=new(top.X,top.Y+h+5);
            var closest=Dist2(origin,top)<Dist2(origin,bottom)?top:bottom;
            view.PathGL(1,color,[origin,closest],1);
            badges.Add((top,one,color));badges.Add((bottom,two,color));
        }
        if(Chamfer){
            double other=size*chamferRatio,alpha=AngleFromRatio(chamferRatio,turn);
            var (a,b)=ChamferEnds(vertex,size,other);
            var (na,nb)=ChamferEnds(vertex,1/scale,1/scale);
            var tip=ScreenPt(vertex.X,vertex.Y);
            view.PathGL(3,sideA,[tip,a],1);
            view.PathGL(3,sideB,[tip,b],1);
            view.PathGL(3,Color.FromArgb(0,135,180),[a,b],3);
            Pair(a,new(na.X-tip.X,na.Y-tip.Y),sideA,
                new(Measure.OffsetA,"Отстъп A (мм)",$"A  {Num(size)} мм",size),
                new(Measure.AngleA,"Ъгъл A (°)",$"∠ A  {Num(alpha)}°",alpha));
            Pair(b,new(nb.X-tip.X,nb.Y-tip.Y),sideB,
                new(Measure.OffsetB,"Отстъп B (мм)",$"B  {Num(other)} мм",other),
                new(Measure.AngleB,"Ъгъл B (°)",$"∠ B  {Num(turn-alpha)}°",turn-alpha));
        }else{
            var arc=ArcAt(o,corner.Index,size,true);
            var mid=arc.PointAt(0);
            view.PathGL(3,sideA,arc.Points(),3);
            view.PathGL(1,sideA,[mid,new((float)arc.X,(float)arc.Y)],1);
            Pair(mid,new((float)Math.Cos(vertex.Direction),(float)Math.Sin(vertex.Direction)),sideA,
                new(Measure.Radius,"Радиус (мм)",$"R  {Num(size)} мм",size),SweepDimension(turn));
        }
        foreach(var badge in badges){
            var bounds=view.LabelAt(badge.Label.Caption,badge.Center.X,badge.Center.Y,badge.Color,Color.White);
            dimensions.Add((bounds,badge.Label));
        }
    }
    double SweepLimit()=>corners.Min(c=>360d/CornerCount(OwnerFields(c.Owner)));
    void EditDimension(Dimension dim){
        string note=dim.Kind switch{
            Measure.Sweep=>$"Плавно закръгляне при {Num(SweepLimit())}°. По-малък ъгъл оставя чупка при срещата с ръбовете.",
            Measure.Radius=>$"Максимален радиус {Num(corners.Min(c=>CornerLimit(OwnerFields(c.Owner),false)))} мм. С 0 премахвате закръглянето.",
            Measure.OffsetA=>"Ъглите се запазват. Отстъп B се преизчислява.",
            Measure.OffsetB=>"Отстъп A се запазва. Ъглите се преизчисляват.",
            _=>"Отстъп A се запазва. Другият ъгъл и отстъп B се преизчисляват."
        };
        string caption=Chamfer?"Фаска":"Закръгляне";
        if(corners.Count>1)caption+=$" · {corners.Count} ъгъла";
        var value=Ask(caption,[dim.Name],[dim.Value],v=>TryDimension(dim.Kind,v[0],false),note);
        if(value!=null)TryDimension(dim.Kind,value[0],true);
    }
    bool TryDimension(Measure field,double value,bool commit){
        if(!CornerMode||previewSize is not double size||corners.Count==0||!double.IsFinite(value)||value<0)return false;
        double ratio=chamferRatio;
        double? sweep=customSweep;
        switch(field){
            case Measure.Radius:
                if(corners.Any(c=>value>CornerLimit(OwnerFields(c.Owner),false)))return false;
                size=value;break;
            case Measure.Sweep:
                double limit=SweepLimit();
                if(value<=0||value>limit&&Num(value)!=Num(limit))return false;
                sweep=Num(value)==Num(limit)?null:value;
                break;
            case Measure.OffsetA:size=value;break;
            case Measure.OffsetB:
                if(value<=0||size<=0)return false;
                ratio=value/size;break;
            case Measure.AngleA:case Measure.AngleB:
                double turn=360d/CornerCount(OwnerFields(corners.First().Owner));
                if(value<=0||value>=turn)return false;
                double alpha=field==Measure.AngleA?value:turn-value;
                ratio=Math.Sin(alpha*Math.PI/180)/Math.Sin((turn-alpha)*Math.PI/180);
                break;
        }
        if(Chamfer&&(size>MaxSide(false)||size*ratio>MaxSide(true)))return false;
        if(commit){
            cornerText=ExactSize(size);previewSize=size;chamferRatio=ratio;customSweep=sweep;
            CommitCorners(true);
        }
        return true;
    }
}

partial class Contour {
    void TestDimensions(){
        doc=new();history.Clear();Choose(0);Fit();
        doc.extra["c0"]=JsonSerializer.SerializeToElement(100);
        doc.extra["b0"]=JsonSerializer.SerializeToElement(75);
        doc.extra["r1"]=JsonSerializer.SerializeToElement(100);
        view.Refresh();
        void CheckLabels(int count){
            view.Refresh();
            if(!view.Ready||dimensions.Count!=count)throw new Exception("Dimension render");
            foreach(var (rect,label) in dimensions){
                if(!view.ClientRectangle.Contains(rect)||DimensionAt(new(rect.Left+4,rect.Top+4))!=label||
                  dimensions.Any(item=>item.Label!=label&&item.Bounds.IntersectsWith(rect)))
                    throw new Exception("Dimension layout "+label.Kind);
            }
        }
        Begin(Point.Round(ScreenPt(9,88)),0,false);
        CheckLabels(4);
        if(!Chamfer||TryDimension(Measure.AngleB,90,false)||!TryDimension(Measure.AngleB,60,true))
            throw new Exception("Chamfer angle edit");
        CheckLabels(4);
        if(Math.Abs(doc.Fields()["b0"]-100/Math.Sqrt(3))>1e-6)throw new Exception("Angle calculation");
        if(!TryDimension(Measure.AngleA,45,true)||!TryDimension(Measure.OffsetA,42,true)||!TryDimension(Measure.OffsetB,27.5,true))
            throw new Exception("Offset edit");
        if(Math.Abs(doc.Fields()["b0"]-27.5)>1e-6||doc.Fields()["c0"]!=42)throw new Exception("Offset dimensions");
        ZoomAt(Point.Round(ScreenPt(0,0)),480);CheckLabels(4);Fit();Choose(0);view.Refresh();
        var arc=ArcAt(doc.Fields(),1,100,false);
        Begin(Point.Round(arc.PointAt(-arc.HalfSweep*.87)),0,false);
        CheckLabels(2);
        if(Chamfer||!TryDimension(Measure.Radius,35.25,true)||TryDimension(Measure.Sweep,95,false)||
           !TryDimension(Measure.Sweep,55,true))throw new Exception("Round edits");
        CheckLabels(2);
        var saved=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc)).Fields();
        var changed=ArcAt(saved,1,saved["r1"],false);
        if(saved["s1"]!=55||saved["r1"]!=35.25||Math.Abs(changed.PointAt(-changed.HalfSweep).Y-oy)>.001||
           Math.Abs(changed.PointAt(changed.HalfSweep).X-ox-doc.w*scale)>.001)throw new Exception("Arc geometry");
        Undo();
        if(doc.Fields().ContainsKey("s1")||doc.Fields()["r1"]!=35.25)throw new Exception("Undo angle");
        Choose(0);CheckLabels(0);
    }
}
