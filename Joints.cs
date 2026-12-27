using System.Numerics;

record JointAnchor(P3 Point,P3 Normal,double Radius=0){
    public bool Valid()=>double.IsFinite(Point.Length())&&Math.Abs(Normal.Length()-1)<1e-5&&Radius>=0&&double.IsFinite(Radius);
    public static JointAnchor Flat(List<RenderMesh.Face> faces,int start,int end,P3 normal){
        P3 sum=default;double area=0;
        for(int i=start;i<end;i++){
            var f=faces[i];
            var w=Vector3.Cross(f.B-f.A,f.C-f.A).Length();
            var center=(f.A+f.B+f.C)/3;
            sum+=new P3(center.X,center.Y,center.Z)*w;area+=w;
        }
        return new(sum*(1/area),normal);
    }
}
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<TravelKind>))]
enum TravelKind { Revolute, Slider }
record JointTravel(TravelKind Kind,double Min,double Max){
    public bool Allows(double value)=>Enum.IsDefined(Kind)&&double.IsFinite(Min)&&double.IsFinite(Max)&&
        Min<Max&&Min>=-1e8&&Max<=1e8&&value>=Min&&value<=Max;
    public double Position(Component c)=>Kind==TravelKind.Revolute?c.Joint.Twist:c.Gap;
    public Component At(Component c,double value){
        value=Math.Clamp(value,Min,Max);
        return Kind==TravelKind.Revolute?c with{Joint=c.Joint with{Twist=value}}:c with{Gap=value};
    }
}
record Joint(JointAnchor Moving,JointAnchor Target,double Twist=0,bool Flip=false){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public JointTravel Travel{get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid=>Moving?.Valid()==true&&Target?.Valid()==true&&(Moving.Radius>0)==(Target.Radius>0)&&double.IsFinite(Twist);
    static Matrix4x4 Frame(P3 n){
        var z=Vector3.Normalize(n.Float());
        var y=Vector3.Normalize(Vector3.Cross(z,Math.Abs(z.X)<.99f?Vector3.UnitX:Vector3.UnitY));
        var x=Vector3.Cross(y,z);
        return new(x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1);
    }
    public P3 Angles(P3 parent){
        // Row vectors: moving frame -> local Z twist -> target frame -> world.
        bool opposite=(Target.Radius==0)!=Flip;
        var m=Matrix4x4.Transpose(Frame(Moving.Normal))*Matrix4x4.CreateRotationZ((float)((Twist%360)*Math.PI/180))*
            Frame(Target.Normal*(opposite?-1:1))*Contour.Orientation(parent);
        return EulerAngles(m);
    }
    internal static P3 EulerAngles(Matrix4x4 m){
        double cy=Math.Sqrt(m.M11*m.M11+m.M12*m.M12);
        double x=cy>1e-6?Math.Atan2(m.M23,m.M33):Math.Atan2(-m.M32,m.M22);
        double z=cy>1e-6?Math.Atan2(m.M12,m.M11):0;
        return new P3(x,Math.Atan2(-m.M13,cy),z)*(180/Math.PI);
    }
}
