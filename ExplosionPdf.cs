using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Numerics;

partial class Contour {
    static byte[] ExplosionPdf(ExplosionScene scene,Bill bill,ExplosionOptions settings,float fraction){
        using var pdf=new PdfDocument();
        pdf.Info.Title=bill.Title+" - Монтажен чертеж";pdf.Info.Creator="Contour";
        var ca=Math.Cos(settings.Yaw);var sa=Math.Sin(settings.Yaw);
        var se=Math.Sin(settings.Elevation);var ce=Math.Cos(settings.Elevation);
        var r=new P3(ca,-sa,0);var d=new P3(sa*se,ca*se,-ce);
        var shape=scene.Frame;
        var projection=new DrawingProjection(shape,r,d);
        double x0=projection.Center.X-projection.Width/2,x1=x0+projection.Width;
        double y0=projection.Center.Y-projection.Height/2,y1=y0+projection.Height;
        if(settings.Lines)foreach(var origin in scene.Centers){
            var delta=origin-shape.Center;
            double x=Vector3.Dot(delta,r.Float()),y=Vector3.Dot(delta,d.Float());
            x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
        }
        double k=Math.Min(440/(x1-x0),424/(y1-y0));
        XPoint OnPaper(P3 p)=>new(304+(p.X-(x0+x1)/2)*k,307+(p.Y-(y0+y1)/2)*k);
        PointF Point(Vector3 v){
            var q=v-shape.Center;
            var a=OnPaper(new(Vector3.Dot(q,r.Float()),Vector3.Dot(q,d.Float()),0));
            return new((float)a.X,(float)a.Y);
        }
        const int rows=16;
        int pages=(bill.Rows.Count+rows-1)/rows;
        for(int p=0;p<pages;p++){
            var page=pdf.AddPage();page.Width=XUnit.FromMillimeter(297);page.Height=XUnit.FromMillimeter(210);
            using var g=XGraphics.FromPdfPage(page);
            ShopText(g,"CONTOUR    /    МОНТАЖЕН ЧЕРТЕЖ",28,16,600,10,ShopBlue,true);
            ShopText(g,bill.Title,28,33,630,18,ShopInk,true);
            ShopText(g,$"Лист {p+1} / {pages}",722,30,90,10,ShopInk,true);
            g.DrawLine(new XPen(ShopBlue,.8),28,68,814,68);
            var dash=new XPen(ShopBlue,.7){DashPattern=[6,4]};
            var lead=new XPen(ShopBlue,.55);
            if(settings.Lines)for(int i=0;i<scene.Centers.Length;i++){
                var a=Point(scene.Centers[i]);var b=Point(scene.Centers[i]+scene.Offsets[i]*fraction);
                g.DrawLine(dash,a.X,a.Y,b.X,b.Y);
            }
            var path=new XGraphicsPath();
            foreach(var stroke in projection.Lines.Where(s=>!s.Hidden)){
                path.StartFigure();path.AddLine(OnPaper(stroke.A),OnPaper(stroke.B));
            }
            g.DrawPath(new XPen(ShopInk,.85){LineCap=XLineCap.Round},path);
            if(settings.Numbers){
                var order=scene.ByHeight(Point,fraction);
                foreach(bool left in new[]{true,false}){
                    var ids=order.Where(i=>(Point(scene.Centers[i]+scene.Offsets[i]*fraction).X<304)==left).ToArray();
                    for(int j=0;j<ids.Length;j++){
                        int i=ids[j];
                        var a=Point(scene.Centers[i]+scene.Offsets[i]*fraction);
                        double x=left?44:560,y=87+436*(j+.5)/ids.Length;
                        double radius=Math.Min(11,206d/ids.Length);
                        g.DrawLine(lead,a.X,a.Y,x,y);
                        g.DrawEllipse(new XSolidBrush(ShopBlue),a.X-1.6,a.Y-1.6,3.2,3.2);
                        g.DrawEllipse(new XPen(ShopBlue,1),XBrushes.White,x-radius,y-radius,2*radius,2*radius);
                        string number=scene.Numbers[i].ToString();
                        g.DrawString(number,ShopFont(Math.Min(radius,2.7*radius/number.Length),true),new XSolidBrush(ShopBlue),
                            new XRect(x-radius,y-radius,2*radius,2*radius),XStringFormats.Center);
                    }
                }
            }
            g.DrawRectangle(new XSolidBrush(ShopInk),584,83,230,25);
            ShopText(g,"№",591,89,21,9,XColors.White,true);
            ShopText(g,"Детайл",615,89,147,9,XColors.White,true);
            ShopText(g,"Брой",774,89,37,9,XColors.White,true);
            for(int j=0;j<rows&&p*rows+j<bill.Rows.Count;j++){
                int n=p*rows+j,y=108+j*26;var item=bill.Rows[n];
                if(j%2==0)g.DrawRectangle(new XSolidBrush(ShopPale),584,y,230,26);
                ShopText(g,(n+1).ToString(),591,y+6,21,9,ShopBlue,true);
                ShopText(g,item.Name,615,y+6,153,9,ShopInk);
                ShopText(g,item.Count.ToString(),772,y+6,33,9,ShopInk,true,true);
            }
            g.DrawLine(new XPen(ShopBlue,.6),28,542,814,542);
            ShopText(g,"Раздалечаване   "+Num(fraction*100)+" %      /      Без мащаб",28,551,510,9,ShopInk);
            ShopText(g,$"{bill.Rows.Count} позиции     /     {bill.Count} бр.",584,551,225,10,ShopBlue,true);
        }
        using var stream=new MemoryStream();pdf.Save(stream,false);return stream.ToArray();
    }
}
