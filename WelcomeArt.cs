using System.Drawing.Drawing2D;

static class WelcomeArt {
    static Color C(int r,int g,int b)=>Color.FromArgb(r,g,b);
    static readonly Color ink=C(25,33,49),blue=C(0,100,219),muted=C(84,98,118);
    public static void Brand(Graphics g,int x,int y){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Rectangle r=new(x,y,34,34);
        using var fill=new LinearGradientBrush(r,C(58,163,255),C(0,77,205),60);
        g.FillRoundedRectangle(fill,r,new Size(10,10));
        var state=g.Save();g.TranslateTransform(x,y);
        using var pen=new Pen(Color.White,2.1f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.DrawLines(pen,new Point[]{new(26,11),new(17,6),new(8,11),new(8,23),new(17,28),new(26,23),new(26,17),new(17,12),new(13,14),new(13,20),new(17,22),new(21,20)});
        g.Restore(state);
        Text(g,"Contour",x+44,y+2,130,30,21,ink,true);
    }
    static void Text(Graphics g,string value,int x,int y,int w,int h,float size,Color color,bool bold=false){
        using var font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,value,font,new Rectangle(x,y,w,h),color,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
    public static void DrawCard(Graphics g,Rectangle bounds,int kind,string title,bool hot,bool down){
        var curve=new Size(21,21);
        using var border=new Pen(hot?C(95,164,246):C(218,225,235),hot?1.6f:1f);
        if(kind>0){
            bool metal=kind is 1 or 2;
            using var card=new SolidBrush(metal?(hot?C(221,238,255):C(236,245,255)):Color.White);
            using var active=new Pen(C(116,176,242),1.4f);
            g.FillRoundedRectangle(card,bounds,curve);
            g.DrawRoundedRectangle(metal?active:border,bounds,curve);
            int y=bounds.Height/2;
            Text(g,title,88,y-24,bounds.Width-95,30,18,ink,true);
            Text(g,kind==2?"Нов детайл  →":metal?"Нов лист  →":"Предстои",88,y+5,bounds.Width-95,22,14,metal?blue:muted,metal);
            var state=g.Save();
            g.TranslateTransform(16,y-30);g.ScaleTransform(.6f,.6f);
            using var outline=new Pen(C(90,110,141),2.6f){LineJoin=LineJoin.Round};
            using var light=new SolidBrush(C(236,243,252));
            using var medium=new SolidBrush(C(207,221,242));
            using var dark=new SolidBrush(C(173,194,225));
            void Face(Brush b,params Point[] pts){g.FillPolygon(b,pts);g.DrawPolygon(outline,pts);}
            if(kind==1){
                outline.Color=blue;medium.Color=C(144,198,255);dark.Color=C(92,161,242);
                Face(dark,new(11,55),new(52,32),new(52,10),new(11,33));
                Face(light,new(11,55),new(52,32),new(89,52),new(48,76));
                Face(medium,new(48,76),new(89,52),new(89,28),new(48,51));
            }else if(kind==2){
                outline.Color=blue;medium.Color=C(144,198,255);dark.Color=C(92,161,242);
                Face(medium,new(10,30),new(50,53),new(50,93),new(10,70));
                Face(dark,new(50,53),new(90,30),new(90,70),new(50,93));
                Face(light,new(10,30),new(50,7),new(90,30),new(50,53));
                g.FillEllipse(dark,36,22,28,16);g.DrawEllipse(outline,36,22,28,16);
            }else{
                for(int y0=56;y0>=20;y0-=36){
                    Face(dark,new(9,y0),new(50,y0+23),new(91,y0),new(91,y0+11),new(50,y0+34),new(9,y0+11));
                    Face(light,new(9,y0),new(50,y0-20),new(91,y0),new(50,y0+23));
                    g.DrawEllipse(outline,39,y0-5,22,12);
                }
            }
            g.Restore(state);return;
        }
        using var bg=new LinearGradientBrush(bounds,Color.White,C(219,237,255),0f);
        g.FillRoundedRectangle(bg,bounds,curve);
        int middle=bounds.Top+bounds.Height/2;
        var state2=g.Save();
        g.TranslateTransform(bounds.Right-bounds.Width*.27f,middle);
        float k=Math.Min(bounds.Height/296f,bounds.Width/940f);g.ScaleTransform(k,k);
        for(int i=-19;i<=13;i++){
            using var dot=new SolidBrush(Color.FromArgb((i+20)*2,21,100,194));
            for(int j=-7;j<=7;j++)g.FillEllipse(dot,i*18,j*18,2,2);
        }
        g.RotateTransform(-10);
        using var path=new GraphicsPath();
        path.AddArc(-154,-81,48,48,180,90);
        path.AddLine(119,-81,154,-46);path.AddLine(154,-46,154,57);
        path.AddArc(106,33,48,48,0,90);path.AddLine(-119,81,-154,46);path.CloseFigure();
        foreach(int x in new[]{-112,112})foreach(int y in new[]{-43,43})path.AddEllipse(x-13,y-13,26,26);
        path.AddRoundedRectangle(new Rectangle(-65,-22,130,44),new Size(22,22));
        using var plate=new LinearGradientBrush(new Rectangle(-155,-85,310,170),C(225,243,255),C(147,201,255),60);
        using var line=new Pen(C(16,100,202),2.4f);
        g.FillPath(plate,path);g.DrawPath(line,path);
        line.Width=1.2f;
        foreach(int x in new[]{-112,112})foreach(int y in new[]{-43,43}){
            g.DrawLine(line,x-19,y,x+19,y);g.DrawLine(line,x,y-19,x,y+19);
        }
        line.DashPattern=[8,5,2,5];g.DrawLine(line,-174,0,174,0);g.DrawLine(line,0,-94,0,94);
        line.DashStyle=DashStyle.Solid;
        g.DrawLine(line,-154,-58,-154,-115);g.DrawLine(line,154,-55,154,-115);
        g.DrawLine(line,-154,-106,154,-106);
        g.DrawLine(line,126,-81,191,-81);g.DrawLine(line,135,81,191,81);g.DrawLine(line,182,-81,182,81);
        using var tip=new SolidBrush(blue);
        foreach(int sign in new[]{-1,1}){
            g.FillPolygon(tip,new Point[]{new(154*sign,-106),new(142*sign,-110),new(142*sign,-102)});
            g.FillPolygon(tip,new Point[]{new(182,81*sign),new(178,69*sign),new(186,69*sign)});
        }
        g.Restore(state2);
        int left=bounds.Left+38;
        Text(g,title,left,middle-94,355,52,36,ink,true);
        Text(g,"Задайте размер на листа и започнете",left,middle-33,375,25,17,muted);
        Text(g,"да чертаете в милиметри.",left,middle-9,370,25,17,muted);
        var button=new Rectangle(left,middle+43,188,46);
        using var brush=new SolidBrush(down?C(0,68,158):hot?C(0,116,238):blue);
        g.FillRoundedRectangle(brush,button,new Size(15,15));
        Text(g,"Нова скица",left+23,button.Top,125,button.Height,17,Color.White,true);
        SoftButton.SymbolAt(g,"\uE72A",new Rectangle(button.Right-48,button.Y,36,button.Height),Color.White,18);
        g.DrawRoundedRectangle(border,bounds,curve);
    }
}
