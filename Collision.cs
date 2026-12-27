using System.Numerics;

// Each leaf keeps the original triangle index, so a moving face can be
// matched to its endpoint without depending on the order of the BVH.
sealed partial class CollisionMesh {
    public readonly record struct Tri(Vector3 A,Vector3 B,Vector3 C){
        public Vector3 Edge(int i)=>i==0?B-A:i==1?C-B:A-C;
        public Vector3 Normal=>Vector3.Cross(B-A,C-A);
        public Vector3 Low=>Vector3.Min(A,Vector3.Min(B,C));
        public Vector3 High=>Vector3.Max(A,Vector3.Max(B,C));
        public (double Min,double Max) Project(Vector3 axis,Vector3 origin){
            double Dot(Vector3 v)=>(double)v.X*axis.X+(double)v.Y*axis.Y+(double)v.Z*axis.Z;
            double a=Dot(A-origin),b=Dot(B-origin),c=Dot(C-origin);
            return (Math.Min(a,Math.Min(b,c)),Math.Max(a,Math.Max(b,c)));
        }
    }
    readonly Tri[] faces;
    readonly int[] order;
    sealed class Node(int begin,int end){
        public int Begin=begin,End=end;
        public Vector3 Low=new(float.PositiveInfinity),High=new(float.NegativeInfinity);
        public Node Left,Right;
        public bool Outside(Vector3 a,Vector3 b)=>a.X>High.X||a.Y>High.Y||a.Z>High.Z||b.X<Low.X||b.Y<Low.Y||b.Z<Low.Z;
    }
    Node root;
    Node Tree=>root??=Build(0,faces.Length);
    Node Build(int begin,int end){
        var node=new Node(begin,end);
        for(int i=begin;i<end;i++){
            var f=faces[order[i]];
            node.Low=Vector3.Min(node.Low,f.Low);node.High=Vector3.Max(node.High,f.High);
        }
        if(end-begin>8){
            var size=node.High-node.Low;
            int k=size.X>=size.Y&&size.X>=size.Z?0:size.Y>=size.Z?1:2;
            float Key(int i){var t=faces[i];return t.A[k]+t.B[k]+t.C[k];}
            Array.Sort(order,begin,end-begin,Comparer<int>.Create((x,y)=>Key(x).CompareTo(Key(y))));
            int mid=(begin+end)/2;node.Left=Build(begin,mid);node.Right=Build(mid,end);
        }
        return node;
    }
    // A small clearance on both skins lets already seated parts slide
    // tangentially and lets a stopped joint move back out of contact.
    public const float Skin=.0005f;
    public CollisionMesh(IEnumerable<RenderMesh.Face> source,bool inset){
        faces=source.Select(f=>new Tri(f.A,f.B,f.C)).ToArray();
        order=Enumerable.Range(0,faces.Length).ToArray();
        if(!inset)return;
        Dictionary<Vector3,Vector3> normals=[];
        void Add(Vector3 p,Vector3 n)=>normals[p]=normals.GetValueOrDefault(p)+n;
        foreach(var f in faces){
            var n=f.Normal;
            if(n.LengthSquared()<1e-22f)continue;
            n=Vector3.Normalize(n);
            Add(f.A,n);Add(f.B,n);Add(f.C,n);
        }
        Vector3 Offset(Vector3 p){
            var n=normals.GetValueOrDefault(p);
            return n.LengthSquared()<1e-12f?p:p-Vector3.Normalize(n)*Skin;
        }
        for(int i=0;i<faces.Length;i++){
            var f=faces[i];faces[i]=new(Offset(f.A),Offset(f.B),Offset(f.C));
        }
    }
    // A separating axis clips the time interval where two projections can
    // overlap. For pure translations this gives continuous time of impact.
    static double Sweep(Tri a,Tri end,Tri b,Tri other,double until){
        var n=a.Normal;var m=b.Normal;
        if(n.LengthSquared()<1e-22f||m.LengthSquared()<1e-22f)return double.PositiveInfinity;
        double enter=0,exit=until;
        bool Clip(double start,double finish){
            if(start<0){
                if(finish<0)return false;
                enter=Math.Max(enter,start/(start-finish));
            }else if(finish<0)exit=Math.Min(exit,start/(start-finish));
            return enter<=exit+1e-10;
        }
        bool Axis(Vector3 axis){
            if(axis.LengthSquared()<1e-22f)return true;
            var x=a.Project(axis,a.A);var y=b.Project(axis,a.A);
            var u=end.Project(axis,a.A);var v=other.Project(axis,a.A);
            return Clip(x.Max-y.Min,u.Max-v.Min)&&Clip(y.Max-x.Min,v.Max-u.Min);
        }
        if(!Axis(n)||!Axis(m))return double.PositiveInfinity;
        for(int i=0;i<3;i++){
            var e=a.Edge(i);
            for(int j=0;j<3;j++)if(!Axis(Vector3.Cross(e,b.Edge(j))))return double.PositiveInfinity;
            // In-plane axes are needed for coplanar triangles.
            if(!Axis(Vector3.Cross(n,e))||!Axis(Vector3.Cross(m,b.Edge(i))))return double.PositiveInfinity;
        }
        return enter;
    }
    public double First(CollisionMesh end,CollisionMesh other,CollisionMesh otherEnd){
        if(faces.Length!=end.faces.Length||other.faces.Length!=otherEnd.faces.Length)
            throw new InvalidOperationException("Променена мрежа по време на движение.");
        double best=double.PositiveInfinity;
        bool stationary=other==otherEnd;
        var tree=other.Tree;
        // A second moving branch uses a tree covering both endpoint meshes.
        if(!stationary){
            Node Copy(Node original){
                var node=new Node(original.Begin,original.End){Low=original.Low,High=original.High};
                if(original.Left!=null){node.Left=Copy(original.Left);node.Right=Copy(original.Right);}
                return node;
            }
            tree=Copy(tree);
            void Expand(Node node){
                if(node.Left!=null){Expand(node.Left);Expand(node.Right);}
                for(int i=node.Begin;i<node.End;i++){
                    var t=otherEnd.faces[other.order[i]];
                    node.Low=Vector3.Min(node.Low,t.Low);node.High=Vector3.Max(node.High,t.High);
                }
            }
            Expand(tree);
        }
        void Visit(Node node,Tri a,Tri z,Vector3 low,Vector3 high){
            if(best==0||node.Outside(low,high))return;
            if(node.Left!=null){Visit(node.Left,a,z,low,high);Visit(node.Right,a,z,low,high);return;}
            for(int j=node.Begin;j<node.End;j++){
                int k=other.order[j];
                var b=other.faces[k];var y=otherEnd.faces[k];
                var min=Vector3.Min(b.Low,y.Low);var max=Vector3.Max(b.High,y.High);
                if(min.X>high.X||min.Y>high.Y||min.Z>high.Z||max.X<low.X||max.Y<low.Y||max.Z<low.Z)continue;
                best=Math.Min(best,Sweep(a,z,b,y,best));
            }
        }
        for(int i=0;i<faces.Length&&best>0;i++){
            var a=faces[i];var z=end.faces[i];
            Visit(tree,a,z,Vector3.Min(a.Low,z.Low),Vector3.Max(a.High,z.High));
        }
        return best;
    }
    // A body enclosed in another can have no intersecting surface triangles.
    bool Contains(Vector3 p){
        if(Tree.Outside(p,p))return false;
        Vector3 ray=new(1,.37139f,.51377f);
        List<float> hits=[];
        foreach(var t in faces){
            var e=t.B-t.A;var f=t.C-t.A;var h=Vector3.Cross(ray,f);
            float det=Vector3.Dot(e,h);
            if(Math.Abs(det)<1e-12f)continue;
            var d=p-t.A;float u=Vector3.Dot(d,h)/det;
            if(u<0||u>1)continue;
            var q=Vector3.Cross(d,e);float v=Vector3.Dot(ray,q)/det;
            if(v<0||u+v>1)continue;
            float distance=Vector3.Dot(f,q)/det;
            if(distance>0)hits.Add(distance);
        }
        hits.Sort();int count=0;float last=-1;
        foreach(float hit in hits)if(hit-last>1e-5f){last=hit;count++;}
        return count%2==1;
    }
    IEnumerable<Vector3> Samples(){
        Dictionary<Vector3,int> ids=[];
        List<int> roots=[];
        int Root(int i){while(i!=roots[i])i=roots[i]=roots[roots[i]];return i;}
        int Id(Vector3 p){
            if(!ids.TryGetValue(p,out int id)){id=roots.Count;roots.Add(id);ids[p]=id;}
            return Root(id);
        }
        foreach(var f in faces){int a=Id(f.A);roots[Id(f.B)]=a;roots[Id(f.C)]=a;}
        foreach(var (p,id) in ids)if(roots[id]==id)yield return p;
    }
    public bool Intersects(CollisionMesh other)=>!Tree.Outside(other.Tree.Low,other.Tree.High)&&
        (First(this,other,other)==0||Samples().Any(other.Contains)||other.Samples().Any(Contains));
}
