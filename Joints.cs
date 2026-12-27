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
enum TravelKind { Revolute, Slider, Cylindrical, Ball, Planar, Slot, Screw }
enum MotionAxis { Twist, Gap, U, V, TiltX, TiltY }
record TravelRange(double Min,double Max){
    public bool Allows(double v)=>Min<Max&&Min>=-1e8&&Max<=1e8&&v>=Min&&v<=Max;
}
record MotionDrive(int Source,int Input,int Output,double Ratio,double Origin,double Base,int TeethIn=0,int TeethOut=0){
    public double Map(double input)=>Base+(input-Origin)*Ratio;
    public bool Gear()=>TeethIn>0;
}
record JointTravel(TravelKind Kind,double Min,double Max){
    public TravelRange Second{get;init;}
    public TravelRange Third{get;init;}
    public double Pitch{get;init;}=1;
    public double Bearing{get;init;}
    public MotionDrive Drive{get;init;}
    public string Name()=>Kind switch{
        TravelKind.Revolute=>"Панта / въртяща ос",TravelKind.Slider=>"Плъзгач",
        TravelKind.Cylindrical=>"Цилиндрична",TravelKind.Ball=>"Сферична",
        TravelKind.Planar=>"По равнина",TravelKind.Slot=>"Щифт в канал",_=>"Винтова предавка"};
    public int Count()=>Kind switch{TravelKind.Ball or TravelKind.Planar=>3,TravelKind.Slot or TravelKind.Cylindrical=>2,_=>1};
    public MotionAxis Axis(int n)=>Kind switch{
        TravelKind.Slider=>MotionAxis.Gap,
        TravelKind.Cylindrical when n==1=>MotionAxis.Gap,
        TravelKind.Planar when n<2=>n==0?MotionAxis.U:MotionAxis.V,
        TravelKind.Slot when n==0=>MotionAxis.U,
        TravelKind.Ball when n>0=>n==1?MotionAxis.TiltX:MotionAxis.TiltY,
        _=>MotionAxis.Twist};
    public string Label(int n)=>Axis(n) switch{
        MotionAxis.Gap=>"По оста",MotionAxis.U=>Kind==TravelKind.Slot?"По канала":"По X",MotionAxis.V=>"По Y",
        MotionAxis.TiltX=>"Наклон X",MotionAxis.TiltY=>"Наклон Y",_=>"Завъртане"};
    public bool Rotary(int n)=>Axis(n) is MotionAxis.Twist or MotionAxis.TiltX or MotionAxis.TiltY;
    public TravelRange Range(int n)=>n switch{0=>new(Min,Max),1=>Second,_=>Third}??
        (Rotary(n)?new TravelRange(-180,180):new TravelRange(-50,50));
    public JointTravel WithRange(int n,TravelRange r)=>n switch{
        0=>this with{Min=r.Min,Max=r.Max},1=>this with{Second=r},_=>this with{Third=r}};
    public static JointTravel Create(TravelKind kind,Component c){
        var t=new JointTravel(kind,-1,1);
        for(int i=0;i<t.Count();i++){
            double v=t.Position(c,i),span=t.Rotary(i)?(kind==TravelKind.Screw?1800:180):50;
            t=t.WithRange(i,new(Math.Max(-1e8,v-span),Math.Min(1e8,v+span)));
        }
        return t;
    }
    public bool Valid(Component c)=>Enum.IsDefined(Kind)&&double.IsFinite(Bearing)&&
        (Kind!=TravelKind.Screw||double.IsFinite(Pitch)&&Pitch!=0)&&
        Enumerable.Range(0,Count()).All(i=>Range(i).Allows(Position(c,i)));
    public double Position(Component c,int n=0)=>Axis(n) switch{
        MotionAxis.Gap=>c.Gap,MotionAxis.Twist=>c.Joint.Twist,
        MotionAxis.U or MotionAxis.TiltX=>c.Joint.U,_=>c.Joint.V};
    public Component At(Component c,double value,int n=0){
        var r=Range(n);
        value=Math.Clamp(value,r.Min,r.Max);
        var j=c.Joint;
        return Axis(n) switch{
            MotionAxis.Gap=>c with{Gap=value},
            MotionAxis.U or MotionAxis.TiltX=>c with{Joint=j with{U=value}},
            MotionAxis.V or MotionAxis.TiltY=>c with{Joint=j with{V=value}},
            _=>c with{Joint=j with{Twist=value},Gap=Kind==TravelKind.Screw?c.Gap+(value-j.Twist)*Pitch/360:c.Gap}};
    }
}
record Joint(JointAnchor Moving,JointAnchor Target,double Twist=0,bool Flip=false){
    public double U{get;init;}
    public double V{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public JointTravel Travel{get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid=>Moving?.Valid()==true&&Target?.Valid()==true&&
        ((Moving.Radius>0)==(Target.Radius>0)||Travel?.Kind==TravelKind.Slot&&Moving.Radius>0)&&
        double.IsFinite(Twist)&&double.IsFinite(U)&&double.IsFinite(V);
    public Vector3 Offset(){
        if(Travel?.Kind is not (TravelKind.Planar or TravelKind.Slot))return default;
        var local=new Vector3((float)U,Travel.Kind==TravelKind.Planar?(float)V:0,0);
        return Vector3.TransformNormal(local,Matrix4x4.CreateRotationZ((float)(Travel.Bearing%360*Math.PI/180))*Frame(Target.Normal));
    }
    static Matrix4x4 Frame(P3 n){
        var z=Vector3.Normalize(n.Float());
        var y=Vector3.Normalize(Vector3.Cross(z,Math.Abs(z.X)<.99f?Vector3.UnitX:Vector3.UnitY));
        var x=Vector3.Cross(y,z);
        return new(x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1);
    }
    public P3 Angles(P3 parent){
        // Row vectors: moving frame -> local Z twist -> target frame -> world.
        bool opposite=(Target.Radius==0)!=Flip;
        var tilt=Travel?.Kind==TravelKind.Ball?Contour.Orientation(new(U,V,0)):Matrix4x4.Identity;
        var m=Matrix4x4.Transpose(Frame(Moving.Normal))*tilt*Matrix4x4.CreateRotationZ((float)((Twist%360)*Math.PI/180))*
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
