using Clipper2Lib;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

partial class Contour {
    static readonly XColor ShopInk=XColor.FromArgb(25,47,74),ShopBlue=XColor.FromArgb(0,89,188),
        ShopOrange=XColor.FromArgb(183,64,5),ShopGreen=XColor.FromArgb(0,116,94),ShopPale=XColor.FromArgb(239,245,251);
    static XFont ShopFont(double size,bool bold=false)=>new("Arial",size,bold?XFontStyleEx.Bold:XFontStyleEx.Regular,
        new XPdfFontOptions(PdfFontEncoding.Unicode));
    static void ShopText(XGraphics g,string text,double x,double y,double width,double size,XColor color,bool bold=false,bool center=false){
        var font=ShopFont(size,bold);
        if(g.MeasureString(text,font).Width>width){
            while(text.Length>1&&g.MeasureString(text+"…",font).Width>width)text=text[..^1];
            text+="…";
        }
        g.DrawString(text,font,new XSolidBrush(color),new XRect(x,y,width,size*1.5),center?XStringFormats.Center:XStringFormats.CenterLeft);
    }
    static void FlatDiagram(XGraphics g,FlatJob job,XRect frame,int selected=0,int first=1,int last=int.MaxValue,double zoom=1,double dx=0,double dy=0){
        var bounds=job.Bounds;
        double scale=zoom*Math.Min((frame.Width-68)/bounds.Width,(frame.Height-68)/bounds.Height);
        double x=frame.X+(frame.Width-bounds.Width*scale)/2+dx,y=frame.Y+(frame.Height-bounds.Height*scale)/2+dy;
        XPoint P(PointD p)=>new(x+(p.x-bounds.left)*scale,y+(p.y-bounds.top)*scale);
        var path=new XGraphicsPath{FillMode=XFillMode.Alternate};
        foreach(var loop in job.Material)path.AddPolygon(loop.Select(P).ToArray());
        var state=g.Save();
        g.IntersectClip(frame);
        g.DrawPath(new XPen(ShopInk,1.1),new XSolidBrush(XColor.FromArgb(222,234,248)),path);
        foreach(var line in job.Marks)g.DrawLines(new XPen(ShopGreen,1.25),line.Select(P).ToArray());
        var labels=new List<XPoint>();
        foreach(var b in job.Bends){
            bool active=b.Number==selected;
            var color=b.Up?ShopBlue:ShopOrange;
            bool show=b.Number>=first&&b.Number<=last;
            if(!show||selected>0&&!active)color=XColor.FromArgb(144,162,183);
            var pen=new XPen(color,active?2.3:1.15){DashPattern=b.Up?[6,3]:[2,2]};
            foreach(var line in b.Lines)g.DrawLines(pen,line.Select(P).ToArray());
            if(!show)continue;
            var longest=b.Lines.MaxBy(SegmentLength);
            var a=P(longest[0]);var z=P(longest[^1]);
            bool horizontal=Math.Abs(z.X-a.X)>Math.Abs(z.Y-a.Y);
            if(horizontal?a.X>z.X:a.Y>z.Y)(a,z)=(z,a);
            bool right=horizontal?a.Y>y+bounds.Height*scale/2:a.X>x+bounds.Width*scale/2;
            var start=right?z:a;
            var pos=horizontal?new XPoint(right?x+bounds.Width*scale+16:x-16,start.Y):
                new XPoint(start.X,right?y+bounds.Height*scale+16:y-16);
            for(int i=1;i<40&&labels.Any(v=>Math.Abs(v.X-pos.X)<21&&Math.Abs(v.Y-pos.Y)<19);i++){
                double q=(i%2==1?-1:1)*((i+1)/2)*20;
                if(horizontal)pos.Y=Math.Clamp(start.Y+q,frame.Y+10,frame.Bottom-10);
                else pos.X=Math.Clamp(start.X+q,frame.X+11,frame.Right-11);
            }
            labels.Add(pos);
            g.DrawLine(new XPen(color,.9),start,pos);
            g.DrawEllipse(new XSolidBrush(color),pos.X-9,pos.Y-9,18,18);
            ShopText(g,b.Number.ToString(),pos.X-9,pos.Y-6.75,18,b.Number<100?9:7,XColors.White,true,true);
        }
        g.Restore(state);
    }
    static string MassLabel(FlatJob job,double density)=>density>0?
        job.Mass(density).ToString("0.0#####",System.Globalization.CultureInfo.InvariantCulture).Replace('.',',')+" кг":"Въведете плътност";
    static byte[] OperatorPdf(FlatJob job,double density){
        if(!double.IsFinite(density)||density<=0)throw new InvalidOperationException("Въведете плътност в кг/м³.");
        using var pdf=new PdfDocument();
        pdf.Info.Title=job.Title+" · Производствена разгъвка";pdf.Info.Creator="Contour";
        const int rows=12,notes=18;
        int tables=Math.Max(1,(job.Bends.Count+rows-1)/rows),pages=tables+(job.Warnings.Count+notes-1)/notes;
        for(int p=0;p<pages;p++){
            var page=pdf.AddPage();
            page.Width=XUnit.FromMillimeter(297);page.Height=XUnit.FromMillimeter(210);
            using var g=XGraphics.FromPdfPage(page);
            void T(string t,double x,double y,double w,double size=10,bool bold=false,XColor? color=null)=>
                ShopText(g,t,x,y,w,size,color??ShopInk,bold);
            void Box(double x,double y,double w,double h,XColor color)=>g.DrawRectangle(new XSolidBrush(color),x,y,w,h);
            Box(28,25,5,39,ShopOrange);
            T("CONTOUR    /    "+(p<tables?"ПРОИЗВОДСТВЕНА РАЗГЪВКА":"ПРОВЕРКИ НА ЛИСТА"),43,21,510,9,true,ShopBlue);
            T(job.Title,42,36,607,18,true);
            T($"ЛИСТ   {p+1} / {pages}",722,33,96,10,true);
            Box(28,78,786,48,ShopPale);
            void Metric(int x,int w,string caption,string value){
                T(caption,x,83,w,8,true,ShopBlue);T(value,x,98,w,11,true);
            }
            Metric(39,180,"ГАБАРИТИ И ДЕБЕЛИНА",job.Size);
            Metric(227,139,"МАТЕРИАЛ",job.Stock);
            Metric(374,131,"НЕТНА ПЛОЩ",Num(job.Area)+" мм²");
            Metric(513,132,"ПЛЪТНОСТ",Num(density)+" кг/м³");
            Metric(654,146,"ИЗЧИСЛЕНА МАСА",MassLabel(job,density));
            if(p<tables){
                T("ИЗГЛЕД ОТГОРЕ",28,140,196,10,true);
                T($"СГЪВКИ   /   {job.Bends.Count}",485,140,322,10,true);
                FlatDiagram(g,job,new XRect(28,161,441,275),0,p*rows+1,(p+1)*rows);
                void Key(string name,int x,XColor color,double[] dash=null){
                    var pen=new XPen(color,1.3);
                    if(dash!=null)pen.DashPattern=dash;
                    g.DrawLine(pen,x,444,x+26,444);
                    T(name,x+32,437,74,9,true,color);
                }
                Key("Нагоре",32,ShopBlue,[6,3]);
                Key("Надолу",131,ShopOrange,[2,2]);
                Key("Маркиране",238,ShopGreen);
                Key("Рязане",365,ShopInk);
                int[] cols=[493,525,593,653,722,810];
                void Row(int y,string[] values,bool header,bool up=true){
                    for(int i=0;i<5;i++)T(values[i],cols[i],y,cols[i+1]-3,header?8.5:9.5,header||i<2,
                        header?XColors.White:i==1?up?ShopBlue:ShopOrange:ShopInk);
                }
                Box(485,163,329,22,ShopInk);
                Row(168,["№","Посока","Ъгъл","R (мм)","Дълж. (мм)"],true);
                int y=185;
                foreach(var b in job.Bends.Skip(p*rows).Take(rows)){
                    if(b.Number%2==1)Box(485,y,329,22,ShopPale);
                    Row(y+4,[b.Number.ToString(),b.Direction,Num(b.Angle)+"°",Num(b.Radius),Num(b.Length)],false,b.Up);
                    y+=22;
                }
                if(job.Bends.Count==0)T("Няма активни сгъвки.",493,194,292);
                T("ПРЕДИ ОГЪВАНЕ",29,472,171,9,true,ShopBlue);
                T("Абкант и инструмент   ·   "+job.Machine+"     /     K = "+Num(job.K),228,472,583,9,true);
                T("Сверете материала и дебелината. Гледайте листа откъм показаната страна. Нагоре е към вас, надолу е от вас.",29,491,780);
                T("Номерата означават сгъвките, без да задават ред на работа. Дължината изключва изрезите по линията на огъване.",29,508,780);
                if(job.Warnings.Count>0)T($"Проверки ({job.Warnings.Count}) на стр. {tables+1}   ·   Прегледайте ги преди работа.",29,526,780,10,true,ShopOrange);
            }else{
                T("Предупреждения и бележки",29,144,771,14,true);
                int y=179;
                foreach(var note in job.Warnings.Skip((p-tables)*notes).Take(notes)){
                    T("•  "+note,32,y,776,10,false,ShopOrange);y+=20;
                }
            }
            Box(28,551,786,1,ShopPale);
            T("Схема без мащаб   /   За рязане използвайте само слоя CUT от DXF 1:1.",28,558,613,9,true);
            T("CONTOUR",758,558,68,9,true,ShopBlue);
        }
        using var stream=new MemoryStream();pdf.Save(stream,false);return stream.ToArray();
    }
}
