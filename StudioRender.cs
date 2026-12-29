using System.Numerics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

record FinishStyle(int Kind=0,int Rgb=0x005387,int Transparency=0){
    public Vector3 Tint=>Kind switch{
        1=>new(.68f,.71f,.75f),2=>new(.82f,.84f,.86f),3=>new(.71f,.76f,.79f),
        4=>new Vector3((Rgb>>16)&255,(Rgb>>8)&255,Rgb&255)/255,
        _=>new(.76f,.81f,.88f)};
}
record StudioView(double Az,double El,bool Perspective=true,bool Shadows=true,bool Reflections=true,bool Wire=false,double Zoom=1,double X=0,double Y=0);

// The presentation camera is independent of the CAD picking and measurement projection.
sealed class StudioRender {
    readonly record struct Tri(Vector3 A,Vector3 U,Vector3 V,Vector3 N,int Id){
        public Vector3 Center=>A+(U+V)/3;
    }
    sealed class Node {
        public Vector3 Min,Max;
        public Node L,R;
        public int Start,End;
    }
    readonly Tri[] triangles;
    readonly Node root;
    readonly (Vector3 A,Vector3 B)[] edges;
    readonly float floor;
    public StudioRender(RenderMesh model,bool assembly){
        float size=Math.Max(.001f,model.Extent.Length());
        Vector3 Local(Vector3 p)=>(p-model.Center)/size;
        var list=new List<Tri>();
        foreach(var f in model.Faces){
            void Add(Vector3 a,Vector3 b,Vector3 c){
                var u=(b-a)/size;var v=(c-a)/size;var n=Vector3.Cross(u,v);
                if(n.LengthSquared()>1e-24f)list.Add(new(Local(a),u,v,Vector3.Normalize(n),assembly?f.BendId:0));
            }
            Add(f.A,f.B,f.C);if(f.D!=f.C)Add(f.A,f.C,f.D);
        }
        if(list.Count==0)throw new InvalidOperationException("Няма видима геометрия.");
        edges=model.Edges.Select(e=>(Local(e.A),Local(e.B))).ToArray();
        triangles=list.ToArray();root=Build(0,list.Count);floor=root.Min.Z-.001f;
    }
    Node Build(int start,int end){
        var lo=new Vector3(float.MaxValue);var hi=-lo;
        for(int i=start;i<end;i++){
            var t=triangles[i];
            lo=Vector3.Min(lo,t.A+Vector3.Min(Vector3.Zero,Vector3.Min(t.U,t.V)));
            hi=Vector3.Max(hi,t.A+Vector3.Max(Vector3.Zero,Vector3.Max(t.U,t.V)));
        }
        var node=new Node{Start=start,End=end,Min=lo-new Vector3(1e-6f),Max=hi+new Vector3(1e-6f)};
        if(end-start<=8)return node;
        var span=hi-lo;int axis=span.X>=span.Y?0:1;if(span.Z>span[axis])axis=2;
        Array.Sort(triangles,start,end-start,Comparer<Tri>.Create((a,b)=>a.Center[axis].CompareTo(b.Center[axis])));
        int mid=(start+end)/2;node.L=Build(start,mid);node.R=Build(mid,end);
        return node;
    }
    int Hit(Vector3 origin,Vector3 dir,out float distance){
        float Inv(float x)=>Math.Abs(x)<1e-12f?1e20f:1/x;
        Vector3 inv=new(Inv(dir.X),Inv(dir.Y),Inv(dir.Z));
        int hit=-1;float near=float.MaxValue;
        void Visit(Node node){
            var a=(node.Min-origin)*inv;var b=(node.Max-origin)*inv;
            var l=Vector3.Min(a,b);var h=Vector3.Max(a,b);
            if(Math.Max(0,Math.Max(l.X,Math.Max(l.Y,l.Z)))>Math.Min(near,Math.Min(h.X,Math.Min(h.Y,h.Z))))return;
            if(node.L!=null){Visit(node.L);Visit(node.R);return;}
            for(int i=node.Start;i<node.End;i++){
                ref readonly var t=ref triangles[i];
                var p=Vector3.Cross(dir,t.V);float det=Vector3.Dot(t.U,p);
                if(Math.Abs(det)<1e-16f)continue;
                var delta=origin-t.A;float u=Vector3.Dot(delta,p)/det;
                if(u<0||u>1)continue;
                var q=Vector3.Cross(delta,t.U);float v=Vector3.Dot(dir,q)/det;
                if(v<0||u+v>1)continue;
                float z=Vector3.Dot(t.V,q)/det;
                if(z>1e-6f&&z<near){near=z;hit=i;}
            }
        }
        Visit(root);distance=near;return hit;
    }
    static float Grain(Vector3 p){
        int x=(int)MathF.Floor(p.X*200),y=(int)MathF.Floor(p.Y*200),z=(int)MathF.Floor(p.Z*200);
        uint hash=unchecked((uint)(x*73856093^y*19349663^z*83492791));
        hash^=hash>>16;hash*=0x7feb352d;hash^=hash>>15;
        return (hash&255)/255f-.5f;
    }
    public Bitmap Render(int w,int h,StudioView view,FinishStyle[] styles,CancellationToken cancel=default){
        float az=(float)view.Az,el=(float)view.El;
        var (sn,cs)=MathF.SinCos(az);var (se,ce)=MathF.SinCos(el);
        Vector3 right=new(cs,-sn,0),down=new(sn*se,cs*se,-ce),eye=new(sn*ce,cs*ce,se);
        float k=(float)(Math.Min(w,h)*view.Zoom*.95),cx=(float)(w*(.5+view.X)),cy=(float)(h*(.5+view.Y));
        const float lens=1.55f;
        PointF Map(Vector3 v){
            float s=view.Perspective?k*lens/(lens-Vector3.Dot(v,eye)):k;
            return new(cx+s*Vector3.Dot(v,right),cy+s*Vector3.Dot(v,down));
        }
        if(view.Wire){
            var wire=new Bitmap(w,h);
            using var g=Graphics.FromImage(wire);g.Clear(Color.FromArgb(242,246,251));
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen=new Pen(Color.FromArgb(32,58,87),Math.Max(1f,h/1100f));
            foreach(var e in edges){
                if(cancel.IsCancellationRequested){wire.Dispose();cancel.ThrowIfCancellationRequested();}
                g.DrawLine(pen,Map(e.A),Map(e.B));
            }
            return wire;
        }
        var pixels=new int[w*h];
        var light=Vector3.Normalize(Vector3.UnitZ-right*.58f+eye*.22f);
        var lamps=Enumerable.Range(0,w<500?1:9).Select(i=>{
            float radius=.17f*MathF.Sqrt(i/9f),angle=i*2.4f;
            return Vector3.Normalize(light+new Vector3(MathF.Cos(angle)*radius,MathF.Sin(angle)*radius,0));
        }).ToArray();
        Vector3 Trace(Vector3 o,Vector3 ray,Vector3 bg,int bounce){
            int id=Hit(o,ray,out float dist);
            if(id<0){
                if(bounce==0&&view.Shadows&&ray.Z<-.02f&&o.Z>floor){
                    var ground=o+ray*((floor-o.Z)/ray.Z);
                    if(Math.Abs(ground.X)<1.9f&&Math.Abs(ground.Y)<1.9f){
                        float shade=0;
                        foreach(var lamp in lamps){
                            int caster=Hit(ground,lamp,out var t);
                            if(caster>=0)shade+=(.29f-.19f*Math.Min(1,t))*(1-styles[triangles[caster].Id].Transparency/100f);
                        }
                        bg*=1-shade/lamps.Length;
                    }
                }
                return bg;
            }
            ref readonly var tri=ref triangles[id];var style=styles[tri.Id];
            var pt=o+ray*dist;
            var n=Vector3.Dot(tri.N,ray)>0?-tri.N:tri.N;
            var start=pt+n*3e-6f;
            float diffuse=Math.Max(0,Vector3.Dot(n,light));
            if(diffuse>0&&view.Shadows){
                int caster=Hit(start,light,out _);
                if(caster>=0)diffuse*=.25f+.75f*styles[triangles[caster].Id].Transparency/100f;
            }
            float grain=style.Kind==3?Grain(pt)*.22f+Grain(pt*3)*.10f:0;
            var baseColor=style.Tint*(.51f+.57f*diffuse+grain+.06f*n.Z);
            if(view.Reflections){
                var reflected=Vector3.Reflect(ray,n);
                float y=reflected.Z+pt.X*.32f-pt.Y*.28f;
                float band=MathF.Exp(-MathF.Pow((y-.55f)*6,2))+.7f*MathF.Exp(-MathF.Pow((y+.34f)*10,2));
                var env=new Vector3(.88f,.93f,1)*(.46f+.2f*y+.61f*band+grain);
                if(bounce==0&&style.Kind==2)env=Trace(start,reflected,env,1);
                float shine=style.Kind switch{2=>.78f,1=>.16f,3=>.23f,4=>.055f,_=>.12f};
                baseColor=Vector3.Lerp(baseColor,env,shine+.16f*MathF.Pow(1-Math.Abs(Vector3.Dot(n,ray)),4));
                baseColor+=new Vector3(.32f*MathF.Pow(Math.Max(0,Vector3.Dot(light,reflected)),style.Kind==2?100:24));
            }
            if(style.Transparency>0&&bounce<5)
                baseColor=Vector3.Lerp(baseColor,Trace(pt+ray*5e-6f,ray,bg,bounce+1),MathF.Sqrt(style.Transparency/100f));
            return baseColor;
        }
        Parallel.For(0,h,new ParallelOptions{CancellationToken=cancel,MaxDegreeOfParallelism=Math.Max(1,Environment.ProcessorCount-1)},y=>{
            var bg=new Vector3(.82f,.86f,.91f)+new Vector3(.13f*y/h);
            for(int x=0;x<w;x++){
                var offset=(right*(x+.5f-cx)+down*(y+.5f-cy))/k;
                var rgb=view.Perspective?Trace(eye*lens,Vector3.Normalize(offset-eye*lens),bg,0):Trace(eye*lens+offset,-eye,bg,0);
                rgb=Vector3.Clamp(rgb,Vector3.Zero,Vector3.One)*255;
                pixels[y*w+x]=unchecked((int)0xff000000)|((int)rgb.X<<16)|((int)rgb.Y<<8)|(int)rgb.Z;
            }
        });
        var bmp=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        var data=bmp.LockBits(new(0,0,w,h),ImageLockMode.WriteOnly,bmp.PixelFormat);
        try{Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}finally{bmp.UnlockBits(data);}
        return bmp;
    }
}
