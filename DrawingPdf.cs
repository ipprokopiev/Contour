using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Globalization;

record DrawingInfo(string Title,string Number,string Owner="",string Author="",string Approved="",
    string Material="",string Revision="01",string Format="A3",bool Hidden=true,double? Thickness=null);

sealed partial class DrawingPdf {
    readonly RenderMesh source;
    readonly DrawingProjection front,left,top,iso;
    readonly P3 size;
    public DrawingPdf(RenderMesh model){
        if(model==null||model.Faces.Count==0)throw new InvalidOperationException("Първо създайте 3D модел.");
        source=model;
        size=model is PartBody part&&part.DrawingSize.X>0?part.DrawingSize:new(model.Extent.X,model.Extent.Y,model.Extent.Z);
        if(!(size.X>0&&size.Y>0&&size.Z>0))throw new InvalidOperationException("Невалидни габарити на детайла.");
        front=DrawingProjection.Front(model);left=DrawingProjection.Left(model);
        top=DrawingProjection.Top(model);iso=DrawingProjection.Iso(model);
    }
    public record Layout(int W,int H,int Columns,int Rows,double Scale,double IsoScale,double X1,double X2,double Y1,double Y2,double IsoX,double IsoY);
    static double Preferred(double limit){
        if(!(limit>0&&double.IsFinite(limit)))throw new InvalidOperationException("Изберете по-голям формат.");
        double ten=Math.Pow(10,Math.Floor(Math.Log10(limit)));
        return limit>=5*ten?5*ten:limit>=2*ten?2*ten:ten;
    }
    public static string Ratio(double scale)=>scale>=1?$"{scale:0.######}:1":$"1:{1/scale:0.######}";
    public Layout Arrange(string format){
        var (w,h,cols,rows)=format switch{
            "A4"=>(210,297,4,6),"A3"=>(420,297,8,6),"A2"=>(594,420,12,8),
            _=>throw new ArgumentException("Непознат формат на листа.")};
        // Reserve space for dimensions, centring marks, captions and the title block.
        double width=w-30-31-14-20,height=h-20-42-25-16-26;
        bool portrait=w<h;
        double scale=Preferred(Math.Min(width/(front.Width+left.Width),(portrait?height-60:height)/(front.Height+top.Height)));
        if(!portrait)scale=Preferred(Math.Min(scale,Math.Min((width-54)/front.Width,(height-38)/front.Height)));
        double x=front.Width*scale,z=front.Height*scale;
        if(portrait){
            double y=top.Height*scale;
            double isoScale=Preferred(Math.Min((w-60)/iso.Width,(height-z-y-21)/iso.Height));
            double extra=(height-z-y-21-isoScale*iso.Height)/6;
            double gap=(width-x-left.Width*scale)/4;
            return new(w,h,cols,rows,scale,isoScale,51+gap+x/2,71+x+gap*3+left.Width*scale/2,
                35+extra+z/2,61+extra*3+z+y/2,w/2+5,82+extra*5+z+y+isoScale*iso.Height/2);
        }
        double axon=Preferred(Math.Min((width-x)/iso.Width,(height-z)/iso.Height));
        double gapX=(width-x-Math.Max(left.Width*scale,axon*iso.Width))/4;
        double gapY=(height-z-Math.Max(top.Height*scale,axon*iso.Height))/4;
        double x2=71+x+gapX+(width-x)/2,y2=61+z+gapY+(height-z)/2;
        return new(w,h,cols,rows,scale,axon,51+gapX+x/2,x2,35+gapY+z/2,y2,x2,y2);
    }
    public byte[] Generate(DrawingInfo info){
        var layout=Arrange(info.Format);
        using var pdf=new PdfDocument();
        pdf.Info.Title=info.Title;pdf.Info.Author=info.Author;pdf.Info.Creator="Contour";
        pdf.Info.Subject="Габаритен чертеж";
        var page=pdf.AddPage();
        page.Width=XUnit.FromMillimeter(layout.W);page.Height=XUnit.FromMillimeter(layout.H);
        using(var g=XGraphics.FromPdfPage(page)){
            g.ScaleTransform(72/25.4);
            var sheet=new SheetGraphics(g);
            sheet.Frame(layout);
            sheet.TitleBlock(layout,info);
            var (_,_,_,_,scale,axon,x1,x2,y1,y2,ix,iy)=layout;
            sheet.View(front,x1,y1,scale,info.Hidden,"ОТПРЕД");
            sheet.View(left,x2,y1,scale,info.Hidden,"ОТЛЯВО");
            sheet.View(top,x1,y2,scale,info.Hidden,"ОТГОРЕ");
            sheet.View(iso,ix,iy,axon,false,"ИЗОМЕТРИЯ   "+Ratio(axon));
            double x0=x1-front.Width*scale/2,y0=y1-front.Height*scale/2;
            sheet.Dimension(front,x0,y0,scale,size.X,false);
            sheet.Dimension(front,x0,y1+front.Height*scale/2,scale,size.Z,true);
            sheet.Dimension(top,x0,y2+top.Height*scale/2,scale,size.Y,true);
        }
        using var stream=new MemoryStream();
        pdf.Save(stream,false);
        return stream.ToArray();
    }
    sealed partial class SheetGraphics(XGraphics g){
        static readonly XPen Thin=new(XColors.Black,.25),Outline=new(XColors.Black,.5){LineCap=XLineCap.Round};
        static readonly XPen Dash=new(XColors.Black,.25){DashPattern=[12,3]};
        static readonly XPen Border=new(XColors.Black,.7),Grid=new(XColors.Black,.35);
        readonly Dictionary<(double,bool),XFont> fonts=[];
        XFont Font(double height,bool bold=false){
            var key=(height,bold);
            if(!fonts.TryGetValue(key,out var f))fonts[key]=f=new XFont("Arial",height/.716,
                bold?XFontStyleEx.Bold:XFontStyleEx.Regular,new XPdfFontOptions(PdfFontEncoding.Unicode));
            return f;
        }
        void Text(string text,double x,double baseline,double height,bool center=false,bool strong=false,double max=double.PositiveInfinity){
            if(string.IsNullOrWhiteSpace(text))return;
            var font=Font(height,strong);
            double width=g.MeasureString(text,font).Width;
            var state=g.Save();
            g.TranslateTransform(x,baseline);
            if(width>max)g.ScaleTransform(max/width,1);
            g.DrawString(text,font,XBrushes.Black,center?-width/2:0,0);
            g.Restore(state);
        }
        public void Frame(Layout p){
            double w=p.W,h=p.H;
            bool small=w==210;
            g.DrawRectangle(Border,20,10,w-30,h-20);
            for(int i=0;i<p.Columns;i++){
                double a=i==0?20:w/2+(i-p.Columns/2)*50,b=i==p.Columns-1?w-10:w/2+(i+1-p.Columns/2)*50;
                Text((i+1).ToString(),(a+b)/2,9,3.5,true);
                if(!small)Text((i+1).ToString(),(a+b)/2,h-5.7,3.5,true);
                if(i==0)continue;
                bool mid=i==p.Columns/2;
                g.DrawLine(mid?Border:Grid,a,5,a,mid?20:10);
                if(mid||!small)g.DrawLine(mid?Border:Grid,a,h-5,a,mid&&!small?h-20:h-10);
            }
            for(int i=0;i<p.Rows;i++){
                double a=i==0?10:h/2+(i-p.Rows/2)*50,b=i==p.Rows-1?h-10:h/2+(i+1-p.Rows/2)*50;
                string name=((char)('A'+i)).ToString();
                if(!small)Text(name,17.4,(a+b)/2+1.75,3.5,true);
                Text(name,w-7.4,(a+b)/2+1.75,3.5,true);
                if(i==0)continue;
                bool mid=i==p.Rows/2;
                g.DrawLine(mid?Border:Grid,w-5,a,w-(mid?20:10),a);
                if(mid||!small)g.DrawLine(mid?Border:Grid,15,a,mid?30:20,a);
            }
            foreach(double x in new[]{0,w-10})foreach(double y in new[]{0,h-10}){
                g.DrawRectangle(XBrushes.Black,x,y==0?0:h-5,10,5);
                g.DrawRectangle(XBrushes.Black,x==0?0:w-5,y,5,10);
            }
        }
        public void TitleBlock(Layout p,DrawingInfo info,string page=null){
            var state=g.Save();g.TranslateTransform(p.W-190,p.H-50);
            g.DrawRectangle(Outline,0,0,180,40);
            for(int i=1;i<4;i++)g.DrawLine(Thin,0,i*10,180,i*10);
            void Field(double x,double y,double w,string label,string value,bool bold=false){
                if(x>0)g.DrawLine(Thin,x,y,x,y+10);
                Text(label,x+1.6,y+3,1.8,max:w-3);
                Text(value,x+1.6,y+8.4,bold?3.5:2.8,strong:bold,max:w-3);
            }
            Field(0,0,83,"Наименование",info.Title,true);
            Field(83,0,67,"Номер на чертежа",info.Number,true);
            Field(150,0,30,"Ревизия",info.Revision);
            Field(0,10,70,"Собственик",info.Owner);
            Field(70,10,40,"Изработил",info.Author);
            Field(110,10,40,"Одобрил",info.Approved);
            Field(150,10,30,"Дата",DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            Field(0,20,70,"Материал",info.Material);
            Field(70,20,40,"Вид документ",page==null?"Габаритен чертеж":"Технически чертеж");
            Field(110,20,40,"Размери",info.Thickness is {} t?"mm    t = "+Number(t)+" mm":"mm");
            Field(150,20,30,"Формат",info.Format);
            Field(0,30,70,"Метод на проектиране","Първи ъгъл");
            Field(70,30,40,"Мащаб",Ratio(p.Scale),true);
            Field(110,30,40,"Статус","За преглед");
            Field(150,30,30,"Лист",page??"1 / 1");
            // First angle: the small end is viewed from the left and drawn on the right.
            g.DrawPolygon(Grid,[new XPoint(43,33.25),new(50,31.5),new(50,38.5),new(43,36.75)]);
            g.DrawEllipse(Grid,54,31.5,7,7);g.DrawEllipse(Grid,55.75,33.25,3.5,3.5);
            g.DrawLine(Thin,41,35,63,35);g.DrawLine(Thin,57.5,30.5,57.5,39.5);
            g.Restore(state);
        }
        public void View(DrawingProjection view,double x,double y,double scale,bool hidden,string caption){
            XPoint Map(P3 p)=>new(x+(p.X-view.Center.X)*scale,y+(p.Y-view.Center.Y)*scale);
            var path=new XGraphicsPath();
            var arcs=new Dictionary<XPoint,HashSet<XPoint>>();
            static XPoint Key(XPoint p)=>new(Math.Round(p.X,4),Math.Round(p.Y,4));
            void Link(XPoint a,XPoint b){
                if(!arcs.TryGetValue(a,out var points))arcs[a]=points=[];
                points.Add(b);
            }
            foreach(var line in view.Lines){
                if(line.Hidden&&!hidden)continue;
                var a=Key(Map(line.A));var b=Key(Map(line.B));
                if(a==b)continue;
                if(line.Hidden){Link(a,b);Link(b,a);}
                else{path.StartFigure();path.AddLine(a,b);}
            }
            if(arcs.Count>0){
                // Continue the dash pattern through tessellated arcs instead of
                // restarting a solid dash on every short chord.
                var dashed=new XGraphicsPath();
                foreach(var start in arcs.Keys.OrderBy(p=>arcs[p].Count==2)){
                    while(arcs[start].Count>0){
                        var current=start;
                        dashed.StartFigure();
                        do{
                            var next=arcs[current].First();
                            arcs[current].Remove(next);arcs[next].Remove(current);
                            dashed.AddLine(current,next);current=next;
                        }while(arcs[current].Count==1);
                    }
                }
                g.DrawPath(Dash,dashed);
            }
            g.DrawPath(Outline,path);
            Text(caption,x,y+view.Height*scale/2+9,2.6,true,true);
        }
        static string Number(double value)=>value.ToString(value<.01?"0.######":"0.##",CultureInfo.InvariantCulture).Replace('.',',');
        public void Dimension(DrawingProjection view,double x,double y,double scale,double value,bool vertical){
            double length=(vertical?view.Height:view.Width)*scale;
            var state=g.Save();
            g.TranslateTransform(x,y);
            if(vertical)g.RotateTransform(-90);
            string text=Number(value);
            double width=g.MeasureString(text,Font(3.5)).Width;
            bool outside=length<width+9;
            bool external=length<width+1;
            bool below=vertical&&external&&y-length<width+17;
            foreach(double at in new[]{0d,length}){
                g.DrawLine(Thin,at,view.Witness(vertical,at!=0)*scale-1,at,-12);
                double back=at+(at==0?1:-1)*(outside?-3.5:3.5);
                g.DrawPolygon(XBrushes.Black,[new XPoint(at,-10),new(back,-10.48),new(back,-9.52)],XFillMode.Winding);
            }
            g.DrawLine(Thin,below?-width-6:outside?-5:0,-10,length+(external&&!below?width+6:outside?5:0),-10);
            Text(text,!external?length/2:below?-4-width/2:length+4+width/2,-11.2,3.5,true);
            g.Restore(state);
        }
    }
}
