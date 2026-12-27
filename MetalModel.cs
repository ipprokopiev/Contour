using System.Numerics;
using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

class MetalSettings {
    public const double InitialBendRadius=2;
    public double Thickness{get;set;}=1.5;
    [System.Text.Json.Serialization.JsonPropertyName("Radius")]
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? LegacyRadius{get;set;}
    public double K{get;set;}=.4;
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PressRule Rule{get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Density{get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Seam[] Seams{get;set;}
    public Seam Corner(int index)=>Seams is {Length:4}?Seams[index]:null;
    // A long extension can move the midpoint of the blank beyond a floor bend.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? FloorX{get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? FloorY{get;set;}
    [System.Text.Json.Serialization.JsonIgnore] public bool Valid=>Thickness>0&&K>=0&&K<=1;
}

class RenderMesh {
    public readonly List<Bore> Bores=[];
    public HashSet<int> Contacts;
    public record struct Face(Vector3 A,Vector3 B,Vector3 C,Vector3 D,bool Wall,int BendId=0,string BodyKey=null);
    public List<Face> Faces=new();
    public List<(Vector3 A,Vector3 B)> Edges=new();
    public Vector3 Center,Extent;
}

sealed class MetalModel:RenderMesh {
    public readonly record struct FreeEdge(int Side,Vector3 A,Vector3 B,Vector3 C,Vector3 D,Vector3 Direction){
        public Vector3 Mid=>(A+B+C+D)/4;
    }
    public readonly List<FreeEdge> FreeEdges=[];
    public double FloorX,FloorY;
    public record struct Bend(double Offset,double Angle,double Radius,int Index){
        public bool Hem=>Math.Abs(Angle)==Math.PI;
        public bool Valid=>Hem?Radius>=0:Math.Abs(Angle)<Math.PI&&Radius>0;
        public double Width(MetalSettings m)=>BendData.For(m,Angle,Radius).BA;
    }
    public double FlatArea;
    public double Allowance;
    readonly record struct Section(double Start,double End,double X,double Z,double Heading,double Turn,double Radius,int BendId){
        public (double X,double Z,double Angle) At(double s){
            if(Turn==0)return (X+(s-Start)*Math.Cos(Heading),Z+(s-Start)*Math.Sin(Heading),Heading);
            double angle=Heading+Turn*(s-Start)/(End-Start);
            double r=Math.Sign(Turn)*Radius;
            return (X+r*(Math.Sin(angle)-Math.Sin(Heading)),Z+r*(Math.Cos(Heading)-Math.Cos(angle)),angle);
        }
    }
    readonly List<Section> sections=[];
    readonly bool alongX;
    readonly double halfThickness;
    readonly Vector3 shift;
    public MetalModel(PathsD contours,List<Bend> bends,MetalSettings metal,bool acrossX,double length,BoxLayout box=null,double span=0){
        if(contours.Count==0)throw new InvalidOperationException("Не остава материал след изрязването.");
        alongX=acrossX;halfThickness=metal.Thickness/2;
        FlatArea=Math.Abs(Clipper.Area(contours));
        bends.Sort((a,b)=>a.Offset.CompareTo(b.Offset));
        double end=0,baseAngle=0,widest=-1,heading=0,anchor=0;
        List<(double Start,double End,Bend Bend)> arcs=[];
        foreach(var b in bends){
            if(!b.Valid)
                throw new InvalidOperationException($"Сгъвка {b.Index} изисква радиус над 0 и ъгъл под 180°.");
            if(b.Angle==0)continue;
            double width=b.Width(metal);
            if(width<=0)throw new InvalidOperationException("Подгъвът изисква положителна добавка BA.");
            double start=b.Offset-width/2,stop=b.Offset+width/2;
            if(start<0||stop>length)throw new InvalidOperationException($"Сгъвка {b.Index} е твърде близо до ръба. Преместете я навътре.");
            if(start<end)throw new InvalidOperationException($"Зоната на сгъвка {b.Index} се застъпва със съседната.");
            if(start-end>widest){widest=start-end;baseAngle=heading;anchor=(start+end)/2;}
            heading+=b.Angle;end=stop;
            Allowance+=width;
            arcs.Add((start,stop,b));
        }
        // Keep the widest flat face level, then integrate the section in bend order.
        if(length-end>widest){baseAngle=heading;anchor=(length+end)/2;}
        double? reference=alongX?metal.FloorY:metal.FloorX;
        if(box!=null)reference=alongX?box.BaseY:box.BaseX;
        if(reference is double floorAt&&floorAt>0&&floorAt<length&&!arcs.Any(a=>a.Start<=floorAt&&floorAt<=a.End)){
            anchor=floorAt;
            baseAngle=arcs.Where(a=>a.End<anchor).Sum(a=>a.Bend.Angle);
        }
        FloorX=box?.BaseX??(alongX?span/2:anchor);
        FloorY=box?.BaseY??(alongX?anchor:span/2);
        for(int i=0;i<arcs.Count;i++){
            var arc=arcs[i];
            if(!arc.Bend.Hem)continue;
            bool low=arc.End<anchor;
            if(low?i!=0:i!=arcs.Count-1)
                throw new InvalidOperationException("Подгъвът трябва да е последната сгъвка към свободния ръб.");
            double tail=low?arc.Start:length-arc.End;
            double available=low?(i+1<arcs.Count?arcs[i+1].Start:length)-arc.End:
                arc.Start-(i>0?arcs[i-1].End:0);
            if(low&&arcs.Count==2&&arcs[1].Bend.Hem&&arc.Bend.Angle==arcs[1].Bend.Angle)
                available-=length-arcs[1].End;
            if(tail<.001||tail>available+.00001)
                throw new InvalidOperationException("Подгъвът излиза извън правата част. Променете дължината му.");
        }
        double x=0,z=0;
        heading=-baseAngle;end=0;
        void Add(double stop,double turn,double radius,int id=0){
            if(stop<=end)return;
            var section=new Section(end,stop,x,z,heading,turn,radius,id);
            sections.Add(section);(x,z,heading)=section.At(stop);end=stop;
        }
        foreach(var arc in arcs){
            Add(arc.Start,0,0);
            Add(arc.End,arc.Bend.Angle,arc.Bend.Radius+halfThickness,arc.Bend.Index);
        }
        Add(length,0,0);
        if(box!=null||span>0){
            // Both profiles must coincide at the floor, even for tall walls.
            Vector3 floor=alongX?new(0,(float)anchor,0):new((float)anchor,0,0);
            shift=floor-Map(anchor,0,0);
        }
        Mesh(contours,box);
        foreach(var path in contours){
            if(path.Count<24||Clipper.IsPositive(path))continue;
            var bounds=Clipper.GetBounds(new PathsD{path});
            double cx=(bounds.left+bounds.right)/2,cy=(bounds.top+bounds.bottom)/2,r=bounds.Width/2;
            if(r<.01||path.Any(p=>Math.Abs(Math.Sqrt((p.x-cx)*(p.x-cx)+(p.y-cy)*(p.y-cy))-r)>.001))continue;
            double u=alongX?cy:cx,v=alongX?cx:cy;
            if(!sections.Any(s=>s.Turn==0&&u-r>=s.Start&&u+r<=s.End))continue;
            var axis=Vector3.Normalize(Map(u,v,1)-Map(u,v,0));
            Bores.Add(new(Map(u,v,0),axis,r,metal.Thickness));
        }
        // The two transverse edges belong to the flat base only. Adjacent
        // wall ends are relief cuts, not independently bendable edges.
        if(span>0&&(box==null||alongX)){
            var panel=sections.FirstOrDefault(s=>s.Turn==0&&s.Start<=anchor&&s.End>=anchor);
            foreach(var path in contours){
                var prev=path[^1];
                foreach(var next in path){
                    double u=alongX?prev.y:prev.x,v=alongX?prev.x:prev.y;
                    double u1=alongX?next.y:next.x,v1=alongX?next.x:next.y;
                    prev=next;
                    bool high=Math.Abs(v-span)<.00011;
                    if(v!=v1||!high&&Math.Abs(v)>.00011)continue;
                    int side=(alongX?3:1)+(high?1:0);
                    if(box?.HasWall(side)==true)continue;
                    double a=Math.Max(panel.Start,Math.Min(u,u1)),b=Math.Min(panel.End,Math.Max(u,u1));
                    if(b-a<.001)continue;
                    FreeEdges.Add(new(side,Map(a,v,halfThickness),Map(b,v,halfThickness),
                        Map(b,v,-halfThickness),Map(a,v,-halfThickness),(high?1:-1)*(alongX?Vector3.UnitX:Vector3.UnitY)));
                }
            }
        }
    }
    public void Join(MetalModel other){
        var min=Vector3.Min(Center-Extent/2,other.Center-other.Extent/2);
        var max=Vector3.Max(Center+Extent/2,other.Center+other.Extent/2);
        Center=(max+min)/2;Extent=max-min;
        Faces.AddRange(other.Faces);Edges.AddRange(other.Edges);
        FreeEdges.AddRange(other.FreeEdges);
        Bores.AddRange(other.Bores);
        FlatArea+=other.FlatArea;Allowance+=other.Allowance;
    }
    public Vector3 Map(double u,double v,double depth){
        var section=sections.FirstOrDefault(b=>u<=b.End+1e-8,sections[^1]);
        var (x,z,angle)=section.At(u);
        float a=(float)(x-depth*Math.Sin(angle)),h=(float)(z+depth*Math.Cos(angle));
        return shift+(alongX?new Vector3((float)v,a,h):new Vector3(a,(float)v,h));
    }
    readonly record struct Edge(double U0,double V0,double U1,double V1){
        public double At(double u)=>V0+(V1-V0)*(u-U0)/(U1-U0);
    }
    void Mesh(PathsD contours,BoxLayout box){
        // Slice at every contour vertex and through every bend. Alternating
        // crossings form filled strips, including real openings on both faces.
        var cuts=new SortedSet<double>();
        var edges=new List<Edge>();
        foreach(var b in sections){
            int count=Math.Max(1,(int)Math.Ceiling(Math.Abs(b.Turn)*60/Math.PI));
            for(int j=0;j<=count;j++)cuts.Add(b.Start+(b.End-b.Start)*j/count);
        }
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        Vector3 P(double u,double v,int side){
            var p=Map(u,v,side*halfThickness);
            min=Vector3.Min(min,p);max=Vector3.Max(max,p);return p;
        }
        void Rim(double u,double v,double u1,double v1){
            if(box!=null&&(alongX?box.Interior(v,u,v1,u1):box.Interior(u,v,u1,v1)))return;
            var a=P(u,v,1);var b=P(u1,v1,1);var c=P(u1,v1,-1);var d=P(u,v,-1);
            Faces.Add(alongX&&u!=u1?new(a,b,c,d,true):new(d,c,b,a,true));Edges.Add((a,b));Edges.Add((c,d));
            if(Math.Abs(u-u1)>.00001||Math.Abs(v-v1)<.001)return;
            bool high=Math.Abs(u-sections[^1].End)<.00011;
            if(!high&&Math.Abs(u)>.00011)return;
            int side=(alongX?1:3)+(high?1:0);
            var flat=high?sections[^1]:sections[0];
            if(flat.Turn!=0)return;
            float sign=high?1:-1;
            float horizontal=sign*(float)Math.Cos(flat.Heading),vertical=sign*(float)Math.Sin(flat.Heading);
            Vector3 direction=alongX?new(0,horizontal,vertical):new(horizontal,0,vertical);
            FreeEdges.Add(new(side,a,b,c,d,direction));
        }
        foreach(var path in contours){
            var a=path[^1];
            foreach(var b in path){
                var edge=alongX?new Edge(a.y,a.x,b.y,b.x):new Edge(a.x,a.y,b.x,b.y);
                cuts.Add(edge.U0);
                if(edge.U0==edge.U1)Rim(edge.U0,edge.V0,edge.U1,edge.V1);
                else edges.Add(edge);
                a=b;
            }
        }
        var sorted=edges.OrderBy(e=>Math.Min(e.U0,e.U1)).ToArray();
        int next=0;
        List<Edge> active=[];
        double left=cuts.Min;
        foreach(double right in cuts){
            if(right-left<1e-8)continue;
            double mid=(left+right)/2;
            int bendId=sections.FirstOrDefault(b=>mid<=b.End).BendId;
            while(next<sorted.Length&&Math.Min(sorted[next].U0,sorted[next].U1)<=mid)active.Add(sorted[next++]);
            active.RemoveAll(e=>Math.Max(e.U0,e.U1)<=mid);
            active.Sort((a,b)=>a.At(mid).CompareTo(b.At(mid)));
            for(int i=1;i<active.Count;i+=2){
                var a=active[i-1];var b=active[i];
                double v0=a.At(left),v1=a.At(right),w0=b.At(left),w1=b.At(right);
                for(int s=-1;s<=1;s+=2){
                    var p=P(left,v0,s);var q=P(right,v1,s);var r=P(right,w1,s);var t=P(left,w0,s);
                    Faces.Add((s==1)==alongX?new(t,r,q,p,false,bendId):new(p,q,r,t,false,bendId));
                }
                Rim(left,v0,right,v1);Rim(right,w1,left,w0);
            }
            left=right;
        }
        if(Faces.Count==0)throw new InvalidOperationException("Проверете контура на листа.");
        Center=(min+max)*.5f;Extent=max-min;
    }
}

partial class Contour {
    static int BendSign(Item fold)=>fold.GetValueOrDefault("direction",1)<0?-1:1;
    MetalModel BuildMetal(){
        var m=doc.metal;
        if(m==null||!m.Valid)throw new InvalidOperationException("Проверете дебелината и K-фактора.");
        var (across,sides)=ActiveFolds();
        // Use the same outlines as the sketch at a fixed resolution in mm, independent of zoom.
        var camera=(ox,oy,scale);
        PathsD sheet=[],holes=[];
        try{
            ox=oy=0;scale=8;
            PathD PathOf(Item o)=>new(Geometry(o).Select(p=>new PointD(p.X/scale,p.Y/scale)));
            sheet.Add(SheetPath());
            foreach(var o in doc.list)if(o.GetValueOrDefault("guide")!=1&&!OpenPath(o))holes.Add(PathOf(o));
        }finally{(ox,oy,scale)=camera;}
        var contours=Clipper.Difference(sheet,holes,FillRule.NonZero,4);
        if(across.Count==0)return new MetalModel(contours,sides,m,false,doc.w,span:doc.h);
        if(sides.Count==0)return new MetalModel(contours,across,m,true,doc.h,span:doc.w);
        var box=new BoxLayout(doc,across,sides);
        var body=new MetalModel(box.Clip(contours,true),across,m,true,doc.h,box,doc.w);
        body.Join(new MetalModel(box.Clip(contours,false),sides,m,false,doc.w,box));
        return body;
    }
}
