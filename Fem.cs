using System.Numerics;

// Small-strain isotropic elasticity. Lengths in mm, forces in N, stress in MPa.
sealed class Fem {
    public record Input(int Support,int Load,int Direction,double Value,double E,double Nu,double Yield);
    public record Result(double[] Stress,double[] Motion,double PeakMotion,double Area,double Force);
    public record Skin(int Cell,int Side,int[] Nodes);
    public readonly List<Vector3> Points=[];
    public readonly List<Skin> Surface=[];
    readonly List<int[]> cells=[];
    readonly Vector3 h;
    public readonly Vector3 Size;
    public int Count=>cells.Count;
    public readonly int[] N=new int[3];
    public static int Sign(int bit)=>2*(bit&1)-1;
    public Fem(RenderMesh model,int resolution){
        if(model.Faces.Count==0)throw new Exception("Няма видима геометрия.");
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        foreach(var f in model.Faces){
            min=Vector3.Min(min,Vector3.Min(Vector3.Min(f.A,f.B),Vector3.Min(f.C,f.D)));
            max=Vector3.Max(max,Vector3.Max(Vector3.Max(f.A,f.B),Vector3.Max(f.C,f.D)));
        }
        Size=max-min;
        float longest=Math.Max(Size.X,Math.Max(Size.Y,Size.Z));
        for(int i=0;i<3;i++){
            if(!float.IsFinite(Size[i])||Size[i]<=longest*1e-6)throw new Exception("Необходим е обемен детайл.");
            N[i]=Math.Max(3,(int)Math.Round(Size[i]*resolution/longest));
        }
        h=Size/new Vector3(N[0],N[1],N[2]);
        // Odd-even intersections at cell centres. Offset rays away from shared edges.
        var rays=Enumerable.Range(0,N[0]*N[1]).Select(_=>new List<double>()).ToArray();
        void Triangle(Vector3 a,Vector3 b,Vector3 c){
            var u=b-a;var v=c-a;
            double det=(double)u.X*v.Y-(double)u.Y*v.X;
            if(det==0)return;
            int x0=Math.Max(0,(int)Math.Min(a.X,Math.Min(b.X,c.X)));
            int y0=Math.Max(0,(int)Math.Min(a.Y,Math.Min(b.Y,c.Y)));
            for(int y=y0;y<N[1]&&y<=Math.Max(a.Y,Math.Max(b.Y,c.Y));y++)
            for(int x=x0;x<N[0]&&x<=Math.Max(a.X,Math.Max(b.X,c.X));x++){
                double dx=x+.500013-a.X,dy=y+.499973-a.Y;
                double s=(dx*v.Y-dy*v.X)/det,t=(dy*u.X-dx*u.Y)/det;
                if(s>=0&&t>=0&&s+t<=1)rays[x+y*N[0]].Add(a.Z+s*u.Z+t*v.Z);
            }
        }
        foreach(var f in model.Faces){
            var a=(f.A-min)/h;var c=(f.C-min)/h;
            Triangle(a,(f.B-min)/h,c);
            if(f.C!=f.D)Triangle(a,c,(f.D-min)/h);
        }
        var filled=new HashSet<Vector3>();
        for(int y=0;y<N[1];y++)for(int x=0;x<N[0];x++){
            var hit=rays[x+y*N[0]];hit.Sort();
            if(hit.Count%2!=0)throw new Exception("Незатворена повърхност или нееднозначна мрежа. Сменете гъстотата.");
            for(int k=0;k<hit.Count;k+=2)for(int z=0;z<N[2];z++)
                if(z+.5>=hit[k]&&z+.5<hit[k+1])filled.Add(new(x,y,z));
        }
        if(filled.Count==0)throw new Exception("Мрежата не обхваща детайла.");
        if(filled.Count==N[0]*N[1]*N[2]){
            bool Outer(Vector3 p){
                for(int i=0;i<3;i++)
                    if(Math.Min(max[i]-p[i],p[i]-min[i])<h[i]*.0001)return true;
                return false;
            }
            if(model.Faces.Any(f=>!Outer((f.A+f.B+f.C)/3)||!Outer((f.A+f.C+f.D)/3)))
                throw new Exception("Мрежата пропуска геометрия и дава плътен блок. Изберете по-фина мрежа.");
        }
        var ids=new Dictionary<Vector3,int>();
        var seen=new HashSet<Vector3>();
        var queue=new Queue<Vector3>();
        queue.Enqueue(filled.First());seen.Add(filled.First());
        while(queue.TryDequeue(out var p)){
            int[] node=new int[8];
            for(int i=0;i<8;i++){
                var q=p+new Vector3(i&1,(i>>1)&1,i>>2);
                if(!ids.TryGetValue(q,out int id)){
                    ids[q]=id=Points.Count;Points.Add(q*h-Size/2);
                }
                node[i]=id;
            }
            for(int side=0;side<6;side++){
                int axis=side/2,bit=1<<axis;
                var next=p;next[axis]+=Sign(side);
                if(filled.Contains(next)){
                    if(seen.Add(next))queue.Enqueue(next);
                }else{
                    int a=(side&1)*bit,b=1<<((axis+1)%3),c=1<<((axis+2)%3);
                    Surface.Add(new(Count,side,[node[a],node[a+b],node[a+b+c],node[a+c]]));
                }
            }
            cells.Add(node);
        }
        if(Count!=filled.Count)throw new Exception("Мрежата съдържа отделени части. Изберете един детайл или по-фина мрежа.");
    }
    public bool End(Skin f,int side)=>f.Side==side&&Math.Abs(Points[f.Nodes[0]][side/2]-Sign(side)*Size[side/2]/2)<h[side/2]*.01;
    public Result Solve(Input input,CancellationToken cancel=default){
        if(input.Support==input.Load)throw new Exception("Изберете различни страни за опора и товар.");
        if(input.Value<=0||input.E<=0||input.Yield<=0||input.Nu<0||input.Nu>=.5)throw new Exception("Невалидни данни за материал или товар.");
        var fixedNodes=Surface.Where(f=>End(f,input.Support)).SelectMany(f=>f.Nodes).ToHashSet();
        var faces=Surface.Where(f=>End(f,input.Load)).ToArray();
        if(fixedNodes.Count==0||faces.Length==0)throw new Exception("Липсва опора или товар върху крайната равнина на мрежата.");
        int n=Points.Count*3;
        var r=new double[n];
        double volume=(double)h.X*h.Y*h.Z,area=faces.Length*volume/h[input.Load/2];
        int dir=input.Direction<0?input.Load^1:input.Direction;
        double force=input.Value*(input.Direction<0?area:1);
        foreach(var face in faces)foreach(int id in face.Nodes)r[3*id+dir/2]+=Sign(dir)*force/(4*faces.Length);
        // Trilinear Hex8, 2x2x2 Gauss integration. Engineering shear strains.
        double mu=input.E/(2*(1+input.Nu)),lambda=2*mu*input.Nu/(1-2*input.Nu);
        var stiffness=new double[24*24];
        var recovery=new List<double[,]>();
        for(int g=0;g<8;g++){
            var B=new double[6,24];var DB=new double[6,24];
            for(int i=0;i<8;i++){
                double Grad(int a){
                    double d=Sign(i>>a)/(4*h[a]);
                    for(int j=0;j<3;j++)if(j!=a)d*=1+Sign((i^g)>>j)/Math.Sqrt(3);
                    return d;
                }
                int k=i*3;
                B[0,k]=B[3,k+1]=B[5,k+2]=Grad(0);
                B[1,k+1]=B[3,k]=B[4,k+2]=Grad(1);
                B[2,k+2]=B[4,k+1]=B[5,k]=Grad(2);
            }
            for(int j=0;j<24;j++)for(int s=0;s<6;s++)
                DB[s,j]=s<3?2*mu*B[s,j]+lambda*(B[0,j]+B[1,j]+B[2,j]):mu*B[s,j];
            recovery.Add(DB);
            for(int i=0;i<24;i++)for(int j=0;j<24;j++)for(int s=0;s<6;s++)
                stiffness[i*24+j]+=B[s,i]*DB[s,j]*volume/8;
        }
        var maps=cells.Select(cell=>Enumerable.Range(0,24).Select(i=>3*cell[i/3]+i%3).ToArray()).ToArray();
        var diag=new double[n];
        foreach(var map in maps)for(int i=0;i<24;i++)diag[map[i]]+=stiffness[i*25];
        foreach(int id in fixedNodes)Array.Clear(r,3*id,3);
        var u=new double[n];var p=new double[n];var ap=new double[n];
        double norm=0,rho=0;
        for(int i=0;i<n;i++){p[i]=r[i]/diag[i];rho+=p[i]*r[i];norm+=r[i]*r[i];}
        var local=new double[24];
        for(int iter=0;;iter++){
            cancel.ThrowIfCancellationRequested();
            Array.Clear(ap);
            foreach(var map in maps){
                for(int j=0;j<24;j++)local[j]=p[map[j]];
                for(int i=0;i<24;i++){
                    var sum=Vector<double>.Zero;
                    for(int j=0;j<24;j+=Vector<double>.Count)
                        sum+=new Vector<double>(local,j)*new Vector<double>(stiffness,i*24+j);
                    ap[map[i]]+=Vector.Sum(sum);
                }
            }
            foreach(int id in fixedNodes)Array.Clear(ap,3*id,3);
            double pap=0;
            for(int i=0;i<n;i++)pap+=p[i]*ap[i];
            if(!(pap>0)||iter>=3000)throw new Exception("Няма сходимост. Проверете мрежата, опората и материала.");
            double alpha=rho/pap,next=0,residual=0;
            for(int i=0;i<n;i++){
                u[i]+=alpha*p[i];r[i]-=alpha*ap[i];
                residual+=r[i]*r[i];next+=r[i]*r[i]/diag[i];
            }
            if(residual<norm*1e-14)break;
            for(int i=0;i<n;i++)p[i]=r[i]/diag[i]+next/rho*p[i];
            rho=next;
        }
        var stress=new double[Count];var motion=new double[Count];
        var sigma=new double[6];
        static double Sq(double x)=>x*x;
        for(int c=0;c<Count;c++){
            foreach(int id in cells[c])motion[c]=Math.Max(motion[c],Math.Sqrt(Sq(u[id*3])+Sq(u[id*3+1])+Sq(u[id*3+2])));
            foreach(var db in recovery){
                Array.Clear(sigma);
                for(int i=0;i<6;i++)for(int j=0;j<24;j++)sigma[i]+=db[i,j]*u[maps[c][j]];
                double vm=Math.Sqrt(.5*(Sq(sigma[0]-sigma[1])+Sq(sigma[1]-sigma[2])+Sq(sigma[2]-sigma[0]))+
                    3*(Sq(sigma[3])+Sq(sigma[4])+Sq(sigma[5])));
                stress[c]=Math.Max(stress[c],vm);
            }
        }
        return new(stress,motion,motion.Max(),area,force);
    }
}
