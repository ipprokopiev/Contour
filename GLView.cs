using System.Runtime.InteropServices;
using System.Drawing.Imaging;

partial class GLView:Control {
    Font axisFont;
    public Font AxisFont=>axisFont??=new Font("Segoe UI",18f*DeviceDpi/96f,FontStyle.Bold,GraphicsUnit.Pixel);
    protected override void OnDpiChangedAfterParent(EventArgs e){
        axisFont?.Dispose();axisFont=null;
        base.OnDpiChangedAfterParent(e);Invalidate();
    }
    protected override void Dispose(bool disposing){
        if(disposing)axisFont?.Dispose();
        base.Dispose(disposing);
    }
    const string GL="opengl32.dll";
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h,IntPtr d);
    [DllImport("gdi32")] static extern int ChoosePixelFormat(IntPtr d,byte[] p);
    [DllImport("gdi32")] static extern bool SetPixelFormat(IntPtr d,int i,byte[] p);
    [DllImport("gdi32")] static extern bool SwapBuffers(IntPtr d);
    [DllImport(GL)] static extern IntPtr wglCreateContext(IntPtr d);
    [DllImport(GL)] static extern bool wglMakeCurrent(IntPtr d,IntPtr c);
    [DllImport(GL)] static extern bool wglDeleteContext(IntPtr c);
    [DllImport(GL)] static extern void glViewport(int x,int y,int w,int h);
    [DllImport(GL)] static extern void glLoadIdentity();
    [DllImport(GL)] static extern void glOrtho(double l,double r,double b,double t,double n,double f);
    [DllImport(GL)] static extern void glClearColor(float r,float g,float b,float a);
    [DllImport(GL)] static extern void glClear(int flags);
    [DllImport(GL)] static extern void glColor3ub(byte r,byte g,byte b);
    [DllImport(GL)] static extern void glColor4ub(byte r,byte g,byte b,byte a);
    [DllImport(GL)] static extern void glBegin(int mode);
    [DllImport(GL)] static extern void glVertex2d(double x,double y);
    [DllImport(GL)] static extern void glEnd();
    [DllImport(GL)] static extern void glLineWidth(float w);
    [DllImport(GL)] static extern void glEnable(int feature);
    [DllImport(GL)] static extern void glBlendFunc(int source,int destination);
    [DllImport(GL)] static extern void glRasterPos2i(int x,int y);
    [DllImport(GL)] static extern void glDrawPixels(int w,int h,int format,int type,IntPtr data);
    [DllImport(GL)] static extern int glGetError();
    IntPtr dc,rc;
    public Action Render;
    public bool Ready;
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ClassStyle|=32;return p;}}
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        dc=GetDC(Handle);
        byte[] p=new byte[40];p[0]=40;p[2]=1;p[4]=37;p[9]=24;p[23]=24;
        if(!SetPixelFormat(dc,ChoosePixelFormat(dc,p),p)||(rc=wglCreateContext(dc))==0)
            throw new Exception("OpenGL не е достъпен.");
    }
    protected override void OnHandleDestroyed(EventArgs e){
        wglMakeCurrent(0,0);wglDeleteContext(rc);ReleaseDC(Handle,dc);
        base.OnHandleDestroyed(e);
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnResize(EventArgs e){base.OnResize(e);Invalidate();}
    // Windows may skip WM_PAINT for the fully transparent desktop test window.
    // Its hit tests require the frame for the current model, not the last paint.
    public bool SynchronousTestFrames;
    public override void Refresh(){
        if(SynchronousTestFrames&&IsHandleCreated){DrawFrame();return;}
        base.Refresh();
    }
    protected override void OnPaint(PaintEventArgs e)=>DrawFrame();
    void DrawFrame(){
        Ready=false;
        if(Width<1||Height<1||!wglMakeCurrent(dc,rc))return;
        glViewport(0,0,Width,Height);glLoadIdentity();glOrtho(0,Width,Height,0,-1,1);
        glClearColor(.94f,.952f,.97f,1);glClear(16384);
        glEnable(0x0BE2);glEnable(0x0B20); // Blend antialiased edges and labels.
        glBlendFunc(0x0302,0x0303);
        Render?.Invoke();
        Ready=glGetError()==0&&SwapBuffers(dc);
    }
    public void Grid(double ox,double oy){
        glColor3ub(201,212,223);glBegin(0);
        for(double x=ox%18;x<Width;x+=18)
            for(double y=oy%18;y<Height;y+=18)glVertex2d(x,y);
        glEnd();
    }
    public void PathGL(int mode,Color c,IEnumerable<PointF> pts,float width=2){
        glLineWidth(width);glColor4ub(c.R,c.G,c.B,c.A);glBegin(mode);
        foreach(var p in pts)glVertex2d(p.X,p.Y);
        glEnd();
    }
    public void Line(Color c,PointF a,PointF b)=>PathGL(1,c,[a,b]);
    public Size LabelSize(string text,Font font){
        var size=TextRenderer.MeasureText(text,font);
        return new(size.Width+14,size.Height+10);
    }
    public Rectangle LabelAt(string text,float x,float y,Color bg,Color fg,Font font=null){
        font??=Font;
        var size=LabelSize(text,font);
        var r=new Rectangle(Math.Clamp((int)x-size.Width/2,0,Math.Max(0,Width-size.Width)),Math.Clamp((int)y-size.Height/2,0,Math.Max(0,Height-size.Height)),size.Width,size.Height);
        DrawLabel(text,r,bg,fg,font);
        return r;
    }
    public void DrawLabel(string text,Rectangle r,Color bg,Color fg,Font font){
        int w=r.Width,h=r.Height;
        using var bmp=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bmp)){
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var back=new SolidBrush(bg);
            using var ink=new SolidBrush(fg);
            using var align=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
            g.FillRoundedRectangle(back,new Rectangle(0,0,w-1,h-1),new Size(7,7));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString(text,font,ink,new RectangleF(0,0,w-1,h-1),align);
        }
        Overlay(bmp,r);
    }
    public void Overlay(Bitmap bmp,Rectangle r){
        int w=r.Width,h=r.Height;
        bmp.RotateFlip(RotateFlipType.RotateNoneFlipY);
        var data=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        glBlendFunc(1,0x0303);
        glRasterPos2i(r.X,r.Bottom);glDrawPixels(w,h,0x80e1,0x1401,data.Scan0);bmp.UnlockBits(data);
        glBlendFunc(0x0302,0x0303);
    }
}
