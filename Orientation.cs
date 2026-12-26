using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;

partial class Contour {
    readonly List<(int Id,PointF[] Corners)> cubeFaces=[];
    int cubeHover;
    Rectangle cubeHome;
    static readonly (string Name,Vector3 Normal,double Yaw,double Elevation)[] directions=[
        ("ДЯСНО",Vector3.UnitX,Math.PI/2,0),("ЛЯВО",-Vector3.UnitX,-Math.PI/2,0),
        ("ОТПРЕД",Vector3.UnitY,0,0),("ОТЗАД",-Vector3.UnitY,Math.PI,0),
        ("ГОРЕ",Vector3.UnitZ,0,Math.PI/2),("ДОЛУ",-Vector3.UnitZ,0,-Math.PI/2)];
    void DrawCube(Vector3 r,Vector3 d,Vector3 depth){
        var rect=new Rectangle(view.Width-154,8,146,132);
        if(rect.X<0||rect.Bottom>view.Height)return;
        using var bitmap=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bitmap)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var edge=new Pen(Color.FromArgb(108,126,150),1.2f);
            using var font=Ui(11,true);
            using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
            PointF Project(Vector3 v)=>new(79+Vector3.Dot(r,v)*31,67+Vector3.Dot(d,v)*31);
            for(int i=0;i<directions.Length;i++){
                var (name,n,_,_)=directions[i];
                float weight=Vector3.Dot(depth,n);
                if(weight<.003f)continue;
                Vector3 v=n.Z==0?-Vector3.UnitZ:Vector3.UnitY*Math.Sign(n.Z);
                Vector3 u=Vector3.Cross(v,n);
                PointF[] corners=[Project(n-u-v),Project(n+u-v),Project(n+u+v),Project(n-u+v)];
                cubeFaces.Add((i+1,corners.Select(p=>new PointF(rect.Left+p.X,rect.Top+p.Y)).ToArray()));
                var tint=cubeHover==i+1?Color.FromArgb(162,211,255):
                    n.Z!=0?Color.White:n.X!=0?Color.FromArgb(201,215,232):Color.FromArgb(226,235,245);
                using var fill=new SolidBrush(tint);
                g.FillPolygon(fill,corners);g.DrawPolygon(edge,corners);
                if(weight<.22f)continue;
                var state=g.Save();
                using var transform=new Matrix(new RectangleF(0,0,62,62),new PointF[]{corners[0],corners[1],corners[3]});
                g.Transform=transform;
                using var ink=new SolidBrush(navy);
                g.DrawString(name,font,ink,new RectangleF(0,0,62,62),format);
                g.Restore(state);
            }
            cubeHome=new(rect.X,rect.Y,32,32);
            g.FillEllipse(cubeHover==7?Brushes.LightBlue:Brushes.White,1,1,30,30);
            SoftButton.SymbolAt(g,"\uE80F",new Rectangle(0,0,32,32),navy,16);
        }
        view.Overlay(bitmap,rect);
    }
    int CubeHit(Point pixel){
        if(cubeHome.Contains(pixel))return 7;
        foreach(var (id,points) in cubeFaces){
            using var path=new GraphicsPath();
            path.AddPolygon(points);if(path.IsVisible(pixel))return id;
        }
        return 0;
    }
    bool CubeDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return false;
        int target=CubeHit(e.Location);
        if(target==0)return false;
        view.Focus();cubeHover=over=0;
        FitModel();
        if(target!=7){
            var dir=directions[target-1];
            yaw=dir.Yaw;elevation=dir.Elevation;
        }
        view.Invalidate();return true;
    }
    void DrawFloor(RenderMesh mesh,Vector3 right,Vector3 down,float scale3){
        if(Math.Abs(Math.Sin(elevation))<.12||scale3<=0)return;
        // World-space lines stay attached to the part during orbit and pan.
        float unit=MathF.Pow(10,MathF.Floor(MathF.Log10(34/scale3)));
        if(unit*scale3<7)unit*=5;
        else if(unit*scale3<16)unit*=2;
        float z=mesh.Center.Z-mesh.Extent.Z/2;
        float cx=MathF.Round(mesh.Center.X/unit)*unit,cy=MathF.Round(mesh.Center.Y/unit)*unit;
        PointF P(float x,float y){
            var delta=(new Vector3(x,y,z)-mesh.Center)*scale3;
            return new(view.Width*.5f+modelPan.X+Vector3.Dot(delta,right),view.Height*.5f+modelPan.Y+Vector3.Dot(delta,down));
        }
        int count=Math.Clamp((int)(mesh.Extent.Length()/unit*.82f),10,55);
        for(int i=-count;i<=count;i++){
            float offset=i*unit,span=count*unit;
            float x=cx+offset,y=cy+offset;
            var major=Color.FromArgb(211,219,229);var minor=Color.FromArgb(226,232,240);
            view.PathGL(1,Math.Abs(x)<unit*.01?Color.FromArgb(151,199,186):Math.Round(x/unit)%5==0?major:minor,[P(x,cy-span),P(x,cy+span)],1);
            view.PathGL(1,Math.Abs(y)<unit*.01?Color.FromArgb(223,179,174):Math.Round(y/unit)%5==0?major:minor,[P(cx-span,y),P(cx+span,y)],1);
        }
    }
}
