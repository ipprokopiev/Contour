using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Numerics;

record DrawingBook(DrawingInfo Info,List<DraftPage> Pages);
record DraftPage {
    public bool Auto{get;set;}=true;
    public bool Centers{get;set;}=true;
    public List<DraftMark> Marks{get;set;}=[];
    public double? A{get;set;}
    public double? B{get;set;}
    public DraftPoint Detail{get;set;}
    public int Factor{get;set;}=2;
}
record DraftPoint(int View,double U,double V,int Circle=-1,int Count=0,bool Vertex=false);
record DraftMark(string Kind,DraftPoint Start,DraftPoint End,double X,double Y,string Text);
record DraftCircle(double X,double Y,double R);
sealed partial class DrawingPdf {
    public record Panel(int Id,DrawingProjection View,double X,double Y,double S,string Name){
        public double W=>View.Width*S;
        public double H=>View.Height*S;
        public DraftPoint Pin(double x,double y)=>new(Id,(x-X)/W,(y-Y)/H);
        public XPoint Map(P3 p)=>new(X+(p.X-View.Center.X)*S,Y+(p.Y-View.Center.Y)*S);
        public XPoint At(DraftPoint p)=>new(X+p.U*W,Y+p.V*H);
    }
    public Panel[] Panels(Layout l,DraftPage page){
        Panel[] views=[new(0,front,l.X1,l.Y1,l.Scale,"ОТПРЕД"),new(1,left,l.X2,l.Y1,l.Scale,"ОТЛЯВО"),
            new(2,top,l.X1,l.Y2,l.Scale,"ОТГОРЕ"),new(3,iso,l.IsoX,l.IsoY,l.IsoScale,"ИЗОМЕТРИЯ   "+Ratio(l.IsoScale))];
        if(page.Detail is not {} p)return views;
        var v=views[p.View];
        double s=l.Scale*page.Factor;
        return [v with{X=l.W/2d+5-p.U*v.W*page.Factor,Y=l.H/2d-20-p.V*v.H*page.Factor,S=s}];
    }
    public List<DraftCircle> Circles(Panel v){
        if(v.Id==3)return [];
        var normal=v.Id switch{0=>Vector3.UnitY,1=>Vector3.UnitX,_=>Vector3.UnitZ};
        var rounds=source.Bores.AsEnumerable();
        if(source is PartBody part){
            rounds=part.Mounts.Select(m=>new Bore(m.Center,m.Axis,m.Local.Radius,0))
                .Concat(part.JointFaces.Where(f=>f.Anchor.Radius>0).Select(f=>new Bore(f.Anchor.Point.Float(),f.Anchor.Normal.Float(),f.Anchor.Radius,0)));
        }
        return rounds.Where(c=>Math.Abs(Vector3.Dot(c.Axis,normal))>.999999).Select(c=>{
            var d=c.Center-source.Center;
            var pt=v.Map(new(v.Id==1?d.Y:d.X,v.Id==2?d.Y:-d.Z,0));
            return new DraftCircle(pt.X,pt.Y,c.Radius*v.S);
        }).DistinctBy(c=>(Math.Round(c.X,4),Math.Round(c.Y,4),Math.Round(c.R,4))).ToList();
    }
    public DraftPoint Snap(Panel v,double x,double y,double range,bool radial,bool centers=false){
        var circles=Circles(v);
        DraftPoint best=null;
        for(int i=0;i<circles.Count;i++){
            var c=circles[i];
            double d=Math.Sqrt(Math.Pow(x-c.X,2)+Math.Pow(y-c.Y,2));
            if(radial)d=Math.Min(d,Math.Abs(d-c.R));
            if(d<=range){range=d;best=v.Pin(c.X,c.Y) with{Circle=i,Count=circles.Count};}
        }
        if(radial||centers||best!=null)return best;
        foreach(var line in v.View.Lines)foreach(var p in new[]{line.A,line.B}){
            var t=v.Map(p);
            double distance=Math.Sqrt(Math.Pow(t.X-x,2)+Math.Pow(t.Y-y,2));
            if(distance<=range){range=distance;best=v.Pin(t.X,t.Y) with{Vertex=true};}
        }
        return best;
    }
    public XPoint Resolve(Panel v,DraftPoint p,out double radius){
        radius=0;
        if(p.Vertex){
            var target=v.At(p);
            double limit=Math.Max(v.W,v.H)*.025;
            XPoint? nearest=null;
            foreach(var line in v.View.Lines)foreach(var a in new[]{line.A,line.B}){
                var pt=v.Map(a);
                double gap=Math.Sqrt(Math.Pow(target.X-pt.X,2)+Math.Pow(target.Y-pt.Y,2));
                if(gap<=limit){limit=gap;nearest=pt;}
            }
            return nearest??throw new InvalidOperationException("Променен контур. Задайте отново размера.");
        }
        if(p.Circle<0)return v.At(p);
        var circles=Circles(v);
        if(circles.Count!=p.Count||p.Circle>=circles.Count)throw new InvalidOperationException("Променени кръгове. Изтрийте и задайте отново означението.");
        var c=circles[p.Circle];radius=c.R;
        return new(c.X,c.Y);
    }
    readonly Dictionary<(int,double),(SectionMesh mesh,DrawingProjection view)> sections=[];
    (SectionMesh mesh,DrawingProjection view) Section(int id,double fraction){
        if(sections.TryGetValue((id,fraction),out var cached))return cached;
        var cut=new SectionMesh(source,id==0?Vector3.UnitY:Vector3.UnitX,
            (float)(fraction*(id==0?source.Extent.Y:source.Extent.X)),id==1,true,source is PartBody {MeshOnly:true});
        if(cut.Faces.Count==0||cut.OpenContour||cut.Hatch.Count==0)throw new InvalidOperationException("Няма затворено сечение. Изберете друга позиция на разреза.");
        if(sections.Count>6)sections.Clear();
        return sections[(id,fraction)]=(cut,id==0?DrawingProjection.Front(cut):DrawingProjection.Left(cut));
    }
    public void Render(XGraphics g,DrawingBook book,int index){
        var info=book.Info;
        var page=book.Pages[index];
        var l=Arrange(info.Format);
        var sheet=new SheetGraphics(g);
        var panels=Panels(l,page);
        bool detail=page.Detail!=null;
        g.DrawRectangle(XBrushes.White,0,0,l.W,l.H);
        sheet.Frame(l);
        sheet.TitleBlock(detail?l with{Scale=panels[0].S}:l,info,$"{index+1} / {book.Pages.Count}");
        var state=g.Save();
        if(detail){
            sheet.Label($"ДЕТАЙЛ  {index+1}   ·   {panels[0].Name}   ×{page.Factor}",l.W/2d+5,23);
            g.IntersectClip(new XRect(25,28,l.W-40,l.H-84));
        }
        foreach(var v in panels){
            double? offset=v.Id switch{0=>page.A,1=>page.B,_=>null};
            if(offset is double f){
                var (mesh,view)=Section(v.Id,f);
                var center=v.Map(view.Center);
                sheet.View(view,center.X,center.Y,v.S,info.Hidden,"");
                sheet.Label(v.Id==0?"РАЗРЕЗ  A–A":"РАЗРЕЗ  B–B",v.X,v.Y+v.H/2+9);
                XPoint Map(Vector3 pt){
                    var d=pt-source.Center;
                    return v.Map(new(v.Id==0?d.X:d.Y,-d.Z,0));
                }
                foreach(var (a,b) in mesh.Hatch)g.DrawLine(new XPen(XColors.Black,.18),Map(a),Map(b));
                sheet.Cutting(panels[2],f,v.Id==0);
            }else sheet.View(v.View,v.X,v.Y,v.S,info.Hidden&&v.Id!=3,detail?"":v.Name);
            if(page.Centers&&offset==null)foreach(var circle in Circles(v))sheet.Cross(circle);
        }
        if(page.Auto&&!detail){
            var a=panels[0];var b=panels[2];
            sheet.Dimension(front,a.X-a.W/2,a.Y-a.H/2,a.S,size.X,false);
            sheet.Dimension(front,a.X-a.W/2,a.Y+a.H/2,a.S,size.Z,true);
            sheet.Dimension(top,b.X-b.W/2,b.Y+b.H/2,b.S,size.Y,true);
        }
        g.Restore(state);
        foreach(var m in page.Marks){
            var v=panels.First(q=>q.Id==m.Start.View);
            var a=Resolve(v,m.Start,out var r);
            var b=m.End==null?a:Resolve(v,m.End,out _);
            sheet.Mark(m,a,b,r,v.S,l);
        }
    }
    public byte[] Generate(DrawingBook book){
        using var pdf=new PdfDocument();
        pdf.Info.Title=book.Info.Title;pdf.Info.Creator="Contour";pdf.Info.Author=book.Info.Author;
        var l=Arrange(book.Info.Format);
        for(int i=0;i<book.Pages.Count;i++){
            var p=pdf.AddPage();p.Width=XUnit.FromMillimeter(l.W);p.Height=XUnit.FromMillimeter(l.H);
            using var g=XGraphics.FromPdfPage(p);g.ScaleTransform(72/25.4);Render(g,book,i);
        }
        using var output=new MemoryStream();pdf.Save(output,false);return output.ToArray();
    }
    sealed partial class SheetGraphics {
        public void Label(string text,double x,double y)=>Text(text,x,y,2.7,true,true);
        static readonly XPen Chain=new(XColors.Black,.2){DashPattern=[30,5,4,5]};
        public void Cross(DraftCircle c){
            double r=c.R+2;
            g.DrawLine(Chain,c.X-r,c.Y,c.X+r,c.Y);g.DrawLine(Chain,c.X,c.Y-r,c.X,c.Y+r);
        }
        public void Cutting(Panel t,double f,bool horizontal){
            var p=horizontal?new XPoint(t.X-t.W/2-3,t.Y+f*t.H):new XPoint(t.X+f*t.W,t.Y-t.H/2-3);
            var q=horizontal?new XPoint(p.X+t.W+6,p.Y):new XPoint(p.X,p.Y+t.H+6);
            g.DrawLine(Chain,p,q);
            foreach(var at in new[]{p,q}){
                var tail=new XPoint(at.X-(horizontal?0:6),at.Y+(horizontal?6:0));
                g.DrawLine(Outline,at,tail);Arrow(at,tail);
                Label(horizontal?"A":"B",tail.X-(horizontal?0:2),tail.Y+(horizontal?4:1));
            }
        }
        void Arrow(XPoint a,XPoint b){
            double dx=b.X-a.X,dy=b.Y-a.Y,len=Math.Sqrt(dx*dx+dy*dy);
            if(len<.001)return;
            dx/=len;dy/=len;
            XPoint Side(double k)=>new(a.X+3*dx+k*dy,a.Y+3*dy-k*dx);
            g.DrawPolygon(XBrushes.Black,[a,Side(.48),Side(-.48)],XFillMode.Winding);
        }
        public void Mark(DraftMark m,XPoint a,XPoint b,double radius,double scale,Layout l){
            double x=m.X*l.W,y=m.Y*l.H;
            string suffix=string.IsNullOrWhiteSpace(m.Text)?"":"  "+m.Text;
            if(m.End!=null){
                var c=m.Kind=="X"?new XPoint(a.X,y):m.Kind=="Y"?new XPoint(x,a.Y):a;
                var d=m.Kind=="X"?new XPoint(b.X,y):m.Kind=="Y"?new XPoint(x,b.Y):b;
                double dx=d.X-c.X,dy=d.Y-c.Y,len=Math.Sqrt(dx*dx+dy*dy);
                if(len<.001)throw new InvalidOperationException("Нулев размер. Изберете други точки.");
                if(m.Kind=="D"){
                    double k=((x-c.X)*dy-(y-c.Y)*dx)/(len*len);
                    c=new(c.X+k*dy,c.Y-k*dx);d=new(d.X+k*dy,d.Y-k*dx);
                }
                g.DrawLine(Thin,a,c);g.DrawLine(Thin,b,d);g.DrawLine(Thin,c,d);Arrow(c,d);Arrow(d,c);
                var state=g.Save();g.TranslateTransform((c.X+d.X)/2,(c.Y+d.Y)/2);
                g.RotateTransform(Math.Atan2(dy,dx)*180/Math.PI+(dx<0?180:0));
                Text(Number(len/scale)+suffix,0,-1.2,3,true);g.Restore(state);return;
            }
            if(radius>0&&m.Kind is "Ø" or "R"){
                double angle=Math.Atan2(y-a.Y,x-a.X);
                a=new(a.X+radius*Math.Cos(angle),a.Y+radius*Math.Sin(angle));
                suffix=m.Kind+Number(radius/scale*(m.Kind=="Ø"?2:1))+suffix;
            }
            var end=new XPoint(x,y);
            g.DrawLine(Thin,a,end);Arrow(a,end);
            double sign=x>l.W-74?-1:1;
            double width=Math.Min(65,Math.Max(15,g.MeasureString(suffix,Font(3)).Width+12));
            g.DrawLine(Thin,x,y,x+sign*width,y);
            if(m.Kind=="Ra"){
                g.DrawLines(Thin,[new XPoint(x+sign,y-3),new(x+3*sign,y),new(x+7*sign,y-7)]);
            }else if(m.Kind=="W"){
                g.DrawPolygon(Thin,[new XPoint(x+2*sign,y),new(x+2*sign,y+4),new(x+6*sign,y)]);
            }
            Text((m.Kind=="Ra"?"Ra ":"")+suffix.Trim(),x+sign*(width+7)/2,y-1.3,3,true,max:width-8);
        }
    }
}
