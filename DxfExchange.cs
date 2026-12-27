using System.Globalization;
using System.Text;
using Clipper2Lib;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static Item CircleAt(double x,double y,double d)=>new(){{"t",1},{"x",x},{"y",y},{"d",d}};
    static Item SegmentAt(double x,double y,double x2,double y2)=>new(){{"t",6},{"x",x},{"y",y},{"x2",x2},{"y2",y2}};
    void WriteDxf(Stream output,bool blank){
        if(!blank&&!doc.list.Any())throw new InvalidOperationException("Скицата е празна. Изберете експорт с рамка.");
        using var writer=new StreamWriter(output,Encoding.ASCII,4096,true){NewLine="\r\n"};
        void Pair(int code,object value){
            writer.WriteLine(code);writer.WriteLine(value is double d?d.ToString("0.############",CultureInfo.InvariantCulture):value);
        }
        void Entity(string kind,string layer){Pair(0,kind);Pair(8,layer);}
        void Start(double x,double y){Pair(10,x);Pair(20,doc.h-y);}
        void Line(PointD a,PointD b,string layer="CUT"){
            if(Math.Abs(a.x-b.x)+Math.Abs(a.y-b.y)<1e-9)return;
            Entity("LINE",layer);Start(a.x,a.y);Pair(11,b.x);Pair(21,doc.h-b.y);
        }
        void Edge(Segment edge){
            var a=edge.A;var b=edge.B;
            if(edge.Arc is not {} m){Line(a,b);return;}
            double x=m.x-a.x,y=m.y-a.y,u=b.x-a.x,v=b.y-a.y;
            double det=2*(x*v-y*u);
            if(Math.Abs(det)<1e-14){Line(a,b);return;}
            double cx=a.x+((x*x+y*y)*v-(u*u+v*v)*y)/det;
            double cy=a.y+((u*u+v*v)*x-(x*x+y*y)*u)/det;
            double Angle(PointD p)=>(360+Math.Atan2(cy-p.y,p.x-cx)*180/Math.PI)%360;
            Entity("ARC","CUT");Start(cx,cy);Pair(40,Math.Sqrt(Math.Pow(cx-a.x,2)+Math.Pow(cy-a.y,2)));
            Pair(50,Angle(det<0?a:b));Pair(51,Angle(det<0?b:a));
        }
        Pair(0,"SECTION");Pair(2,"HEADER");Pair(9,"$ACADVER");Pair(1,"AC1009");
        Pair(9,"$INSUNITS");Pair(70,4);Pair(9,"$MEASUREMENT");Pair(70,1);
        Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"TABLES");Pair(0,"TABLE");Pair(2,"LAYER");Pair(70,5);
        foreach(var (layer,color) in new[]{("0",7),("CUT",7),("BEND_UP",5),("BEND_DOWN",1),("MARK",3)}){
            Pair(0,"LAYER");Pair(2,layer);Pair(70,0);Pair(62,color);Pair(6,"CONTINUOUS");
        }
        Pair(0,"ENDTAB");Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"ENTITIES");
        var frame=new PartStep(SketchPlane.Principal(0,doc.w,doc.h),doc.w,doc.h,[],1,false,doc.Fields());
        var camera=(ox,oy,scale);
        try{
            ox=oy=0;scale=8;
            if(doc.metal!=null)BuildMetal();
            var box=FlatBox();
            if(blank){
                if(box==null)foreach(var edge in Profiles(frame).Single())Edge(edge);
                else{
                    var path=box.Boundary(SheetPath());
                    for(int i=0;i<path.Count;i++)Line(path[i],path[(i+1)%path.Count]);
                }
            }
            for(int i=0;i<doc.list.Count;i++){
                var o=doc.list[i];int t=TypeOf(o);
                if(o.GetValueOrDefault("guide")==1)continue;
                if(t==9){foreach(var edge in CurveEdges(o,"curve"))Edge(edge);continue;}
                if(t==1){Entity("CIRCLE","CUT");Start(o["x"],o["y"]);Pair(40,o["d"]/2);}
                else if(t==2){
                    var ends=Geometry(o);
                    Line(new(ends[0].X/scale,ends[0].Y/scale),new(ends[1].X/scale,ends[1].Y/scale),BendSign(o)*o["a"]>=0?"BEND_UP":"BEND_DOWN");
                }else if(t==6){
                    if(!IsGuide(doc.list,doc.Links,i))Line(new(o["x"],o["y"]),new(o["x2"],o["y2"]),doc.metal==null?"CUT":"MARK");
                }else foreach(var edge in Profiles(frame with{Items=[o]}).Single())Edge(edge);
            }
        }finally{(ox,oy,scale)=camera;}
        Pair(0,"ENDSEC");Pair(0,"EOF");
    }
    static Sheet ReadDxf(Stream input,out string notice){
        using var reader=new StreamReader(input,Encoding.UTF8,true,4096,true);
        List<Item> items=[];HashSet<string> skipped=[];
        bool entities=false,units=false,approx=false;
        double scale=1;
        string type="";
        List<(int Code,string Value)> data=[];
        double Number(string s)=>double.Parse(s,NumberStyles.Float,CultureInfo.InvariantCulture);
        double Get(int code,double fallback=0)=>data.FirstOrDefault(x=>x.Code==code).Value is {} value?Number(value):fallback;
        PointD P(int code=10)=>new(Get(code),Get(code+10));
        PointD? first=null,last=null;double bulge=0;bool closed=false;
        void Line(PointD a,PointD b,string layer=""){
            if(items.Count>=3000)throw new InvalidDataException("Скицата надхвърля 3000 елемента. Разделете DXF файла на части.");
            if(a.x==b.x&&a.y==b.y)return;
            var o=SegmentAt(a.x,a.y,b.x,b.y);
            if(layer is "BEND_UP" or "BEND_DOWN"){
                o["t"]=2;o["a"]=90;o["direction"]=layer=="BEND_UP"?1:-1;o["bendRadius"]=2;
            }
            items.Add(o);
        }
        void Arc(PointD a,PointD end,double cx,double cy,double angle){
            approx=true;
            int n=Math.Clamp((int)Math.Ceiling(Math.Abs(angle)*36/Math.PI),2,144);
            var prior=a;
            for(int i=1;i<=n;i++){
                double t=i*angle/n,c=Math.Cos(t),s=Math.Sin(t);
                var pt=i==n?end:new PointD(cx+c*(a.x-cx)-s*(a.y-cy),cy+s*(a.x-cx)+c*(a.y-cy));
                Line(prior,pt);prior=pt;
            }
        }
        void Vertex(PointD b,double next){
            if(last is {} a){
                if(Math.Abs(bulge)<1e-10)Line(a,b);
                else{
                    double d=(1-bulge*bulge)/(4*bulge);
                    Arc(a,b,(a.x+b.x)/2-(b.y-a.y)*d,(a.y+b.y)/2+(b.x-a.x)*d,4*Math.Atan(bulge));
                }
            }
            first??=b;last=b;bulge=next;
        }
        void Close(){if(closed&&first is {} start)Vertex(start,0);first=last=null;bulge=0;}
        void Flush(){
            if(type=="SECTION"){entities=data.Any(x=>x.Code==2&&x.Value=="ENTITIES");return;}
            if(!entities)return;
            var layer=data.FirstOrDefault(x=>x.Code==8).Value;
            switch(type){
                case "ENDSEC":entities=false;break;
                case "LINE":Line(P(),P(11),layer);break;
                case "CIRCLE":items.Add(CircleAt(Get(10),Get(20),Get(40)*2));break;
                case "ARC":{
                    double cx=Get(10),cy=Get(20),r=Get(40);
                    double a=Get(50)*Math.PI/180,b=Get(51)*Math.PI/180;
                    PointD At(double t)=>new(cx+r*Math.Cos(t),cy+r*Math.Sin(t));
                    Arc(At(a),At(b),cx,cy,(b-a+Math.Tau)%Math.Tau);break;
                }
                case "POLYLINE":closed=((int)Get(70)&1)!=0;break;
                case "VERTEX":Vertex(P(),Get(42));break;
                case "SEQEND":Close();break;
                case "LWPOLYLINE":{
                    closed=((int)Get(70)&1)!=0;
                    double? x=null;double y=0,d=0;
                    foreach(var (k,v) in data){
                        if(k==10){if(x.HasValue)Vertex(new(x.Value,y),d);x=Number(v);y=d=0;}
                        if(k==20)y=Number(v);
                        if(k==42)d=Number(v);
                    }
                    if(x.HasValue)Vertex(new(x.Value,y),d);Close();break;
                }
                default:skipped.Add(type);break;
            }
        }
        while(reader.ReadLine() is {} code){
            if(!int.TryParse(code,out int k)||reader.ReadLine() is not {} raw)throw new InvalidDataException("Необходим е текстов DXF.");
            string v=raw.Trim();
            if(k==0){Flush();data.Clear();type=v.ToUpperInvariant();continue;}
            if(k==9)units=v=="$INSUNITS";
            if(units&&k==70){
                scale=v switch{"0" or "4"=>1,"1"=>25.4,"2"=>304.8,"5"=>10,"6"=>1000,"14"=>100,
                    _=>throw new InvalidDataException("Неподдържана мерна единица в DXF.")};units=false;
            }
            if(entities||type=="SECTION"&&k==2)data.Add((k,v));
        }
        Flush();
        if(items.Count==0)throw new InvalidDataException("Няма поддържани 2D контури в DXF.");
        double Min(bool x)=>items.Min(i=>SketchSpan(i,x).Start);
        double Max(bool x)=>items.Max(i=>SketchSpan(i,x).End);
        double left=Min(true),top=Max(false);
        var sheet=new Sheet{w=Math.Max(1,(Max(true)-left)*scale),h=Math.Max(1,(top-Min(false))*scale),list=items};
        foreach(var o in items){
            foreach(var k in o.Keys.ToArray()){
                if(k is "x" or "x2")o[k]=(o[k]-left)*scale;
                if(k is "y" or "y2")o[k]=(top-o[k])*scale;
                if(k=="d")o[k]*=scale;
                if(!double.IsFinite(o[k])||Math.Abs(o[k])>1e8)throw new InvalidDataException("Невалидна координата.");
            }
        }
        notice=(approx?"Дъгите са разделени на отсечки. ":"")+(skipped.Count>0?"Пропуснати обекти: "+string.Join(", ",skipped):"");
        if(items.Any(o=>TypeOf(o)==2))notice+=" Сгъвките са приети за 90° с радиус 2 мм.";
        return sheet;
    }
}
