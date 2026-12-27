using System.Drawing.Drawing2D;

class SoftButton:Button {
    public int Card=-1,IconId=-1;
    public bool Chosen,Quiet;
    public string Symbol="";
    public string Detail;
    public bool Hovered,Pressed;
    static readonly Color Ink=Color.FromArgb(29,36,49),Accent=Color.FromArgb(0,100,219);
    public SoftButton(){
        DoubleBuffered=true;
        UseVisualStyleBackColor=false;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Hovered=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hovered=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Pressed=e.Button==MouseButtons.Left;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Pressed=false;Invalidate();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);Pressed=false;Invalidate();}
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Space){Pressed=true;Invalidate();}}
    protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);Pressed=false;Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Pressed=false;Invalidate();}
    public static void SymbolAt(Graphics g,string code,Rectangle rect,Color color,int size=13){
        using var font=new Font("Segoe MDL2 Assets",size,FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,code,font,rect,color,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
    }
    protected static void DrawTool(Graphics g,int id,Color color,int x,int y,int size){
        var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);
        using var p=new Pen(color,1.8f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        switch(id){
            case 15:case 16:
                if(id==16){g.TranslateTransform(24,0);g.ScaleTransform(-1,1);}
                g.DrawLine(p,4,4,4,20);
                using(var arrow=new SolidBrush(color))g.FillPolygon(arrow,new Point[]{new(7,12),new(19,4),new(19,20)});
                break;
            case 11:
                g.DrawEllipse(p,7,7,10,10);
                g.DrawArc(p,1,7,22,10,175,310);
                g.DrawLines(p,new Point[]{new(17,13),new(21,17),new(23,12)});
                break;
            case 12:
                for(int i=0;i<4;i++){
                    g.DrawLine(p,12,12,12,2);
                    g.DrawLines(p,new Point[]{new(8,6),new(12,2),new(16,6)});
                    g.TranslateTransform(12,12);g.RotateTransform(90);g.TranslateTransform(-12,-12);
                }
                break;
            case 13:
                g.DrawRectangle(p,7,8,10,8);
                for(int i=0;i<4;i++){
                    g.DrawLines(p,new Point[]{new(2,7),new(2,2),new(7,2)});
                    g.TranslateTransform(12,12);g.RotateTransform(90);g.TranslateTransform(-12,-12);
                }
                break;
            case 14:
                for(int i=3;i<=21;i+=6){g.DrawLine(p,i,3,i,21);g.DrawLine(p,3,i,21,i);}
                break;
            case 0:g.DrawPolygon(p,new Point[]{new(4,3),new(21,12),new(13,14),new(10,21)});break;
            case 1:g.DrawEllipse(p,3,3,18,18);g.DrawLine(p,9,12,15,12);g.DrawLine(p,12,9,12,15);break;
            case 2:g.DrawRectangle(p,2,5,20,14);p.DashPattern=[1,2];g.DrawLine(p,12,5,12,19);break;
            case 3:g.DrawRoundedRectangle(p,new Rectangle(2,7,20,10),new Size(5,5));break;
            case 4:g.DrawRectangle(p,2,5,20,14);break;
            case 5:g.DrawPolygon(p,new Point[]{new(2,12),new(7,3),new(17,3),new(22,12),new(17,21),new(7,21)});break;
            case 6:g.DrawLine(p,6,18,18,6);g.DrawRectangle(p,2,18,4,4);g.DrawRectangle(p,18,2,4,4);break;
            case 7:g.DrawLine(p,4,20,4,14);g.DrawArc(p,4,4,20,20,180,90);g.DrawLine(p,14,4,20,4);break;
            case 8:g.DrawLines(p,new Point[]{new(4,20),new(4,12),new(12,4),new(20,4)});break;
            case 9:case 10:
                p.Color=color==Color.FromArgb(145,151,162)?color:id==9?Accent:Color.FromArgb(190,71,29);
                using(var fill=new SolidBrush(Color.FromArgb(36,p.Color))){
                    Point[] face=[new(2,10),new(12,6),new(22,10),new(12,15)];
                    g.FillPolygon(fill,face);g.DrawPolygon(p,face);
                    g.DrawLines(p,new Point[]{new(2,10),new(2,17),new(12,22),new(22,17),new(22,10)});
                    g.DrawLine(p,12,15,12,22);
                    g.DrawLine(p,12,1,12,11);
                    int tip=id==9?1:11;
                    g.DrawLines(p,new Point[]{new(8,6),new(12,tip),new(16,6)});
                }
                break;
        }
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent?.BackColor??Color.White);
        bool hot=Enabled&&Hovered,down=Pressed&&(Hovered||Focused);
        int inset=down?3:2;
        var bounds=new Rectangle(inset,inset,Width-2*inset-1,Height-2*inset-1);
        if(Card>=0)WelcomeArt.DrawCard(g,bounds,Card,Text,hot,down);
        else{
            bool main=ForeColor==Color.White;
            var fg=Chosen?Accent:Enabled?ForeColor:Color.FromArgb(145,151,162);
            var bg=main?(!Enabled?Color.FromArgb(237,241,247):down?Color.FromArgb(0,73,170):hot?Color.FromArgb(4,116,232):BackColor):
                down?Color.FromArgb(202,223,248):Chosen?Color.FromArgb(218,234,255):hot?Color.FromArgb(229,234,241):
                Quiet?Parent.BackColor:BackColor;
            using var brush=new SolidBrush(bg);
            g.FillRoundedRectangle(brush,bounds,new Size(10,10));
            if(!Quiet&&!main&&!Chosen){
                using var edge=new Pen(Color.FromArgb(220,225,233));
                g.DrawRoundedRectangle(edge,bounds,new Size(10,10));
            }
            var textRect=ClientRectangle;
            if(Detail!=null){
                SymbolAt(g,Symbol,new Rectangle(5,0,30,Height),Accent,20);
                var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
                textRect=new Rectangle(39,Height/2-22,Width-45,22);
                using var small=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
                TextRenderer.DrawText(g,Detail,small,new Rectangle(39,Height/2,Width-45,20),Color.FromArgb(86,99,117),flags);
            }else if(IconId>=0){
                int icon=Height>36?20:17;
                DrawTool(g,IconId,fg,Text.Length==0?(Width-icon)/2:13,(Height-icon)/2,icon);
                textRect.X+=43;textRect.Width-=51;
            }else if(Symbol.Length>0){
                int start=Text.Length==0?0:Math.Max(5,(Width-23-TextRenderer.MeasureText(Text,Font).Width)/2);
                SymbolAt(g,Symbol,new Rectangle(start,0,Text.Length==0?Width:22,Height),fg,16);
                textRect.X+=start+25;textRect.Width-=start+28;
            }
            if(down)textRect.Offset(0,1);
            TextRenderer.DrawText(g,Text,Font,textRect,fg,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
                (IconId>=0||Symbol!=""||TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
        }
        if(Focused&&ShowFocusCues){
            using var ring=new Pen(Accent,2);
            g.DrawRoundedRectangle(ring,new Rectangle(1,1,Width-3,Height-3),new Size(Card<0?10:20,Card<0?10:20));
        }
    }
}
