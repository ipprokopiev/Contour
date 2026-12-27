using Item=System.Collections.Generic.Dictionary<string,double>;
using Clipper2Lib;

partial class Contour {
    enum StockKind { Bolt, Nut, Washer, Bearing, Stud, Section, Hinge, Rivet }
    static readonly string[] StockGroups=["Болтове","Гайки","Шайби","Лагери","Шпилки","Метални профили","Панти","Нитове"];
    record Stock(StockKind Kind,string Series,string Size,double D,double A,double B,double T=0){
        public bool Variable=>Kind is StockKind.Bolt or StockKind.Stud or StockKind.Section or StockKind.Rivet;
        public string Title=>Series+"   "+Size;
        public override string ToString()=>Title;
        public string Name(double length)=>Title+(Variable?" × "+Num(length)+" мм":"");
        public string Detail=>Kind switch{
            StockKind.Bolt=>$"Ключ {Num(A)} мм   ·   Глава {Num(B)} мм",
            StockKind.Nut=>$"Ключ {Num(A)} мм   ·   Височина {Num(B)} мм",
            StockKind.Washer=>$"Отвор Ø{Num(D)}   ·   Ø{Num(A)} × {Num(B)} мм",
            StockKind.Bearing=>$"Вътрешен Ø{Num(D)}   ·   Външен Ø{Num(A)}   ·   B {Num(B)} мм",
            StockKind.Hinge=>$"Дебелина {Num(T)} мм   ·   Оста е по Z",
            StockKind.Section=>"Напречно сечение в мм   ·   Дължина по Z",
            StockKind.Rivet=>$"Глава Ø{Num(A)} × {Num(B)} мм",
            _=>$"Номинален диаметър {Num(D)} мм"};
        public bool Fits(double hole){
            double nominal=Kind==StockKind.Washer?T:D;
            return Kind switch{
                StockKind.Bolt or StockKind.Nut or StockKind.Stud or StockKind.Washer=>
                    hole>=nominal+.09&&hole<=nominal+(nominal switch{3=>.61,4=>.81,5=>1.01,6=>1.01,8=>2.01,10=>2.01,12=>3.01,_=>2.01}),
                StockKind.Rivet=>hole>=D+.05&&hole<=D+.31,
                StockKind.Bearing=>Math.Abs(hole-A)<.01,
                _=>false};
        }
    }
    static IEnumerable<Stock> Catalog(){
        // Nominal thread, ISO / DIN width across flats, head and nut height, washer dimensions.
        foreach(var (d,s,din,k,h,bore,od,t) in new (int,double,double,double,double,double,double,double)[]{
            (3,5.5,5.5,2,2.4,3.2,7,.5),(4,7,7,2.8,3.2,4.3,9,.8),(5,8,8,3.5,4.7,5.3,10,1),
            (6,10,10,4,5.2,6.4,12,1.6),(8,13,13,5.3,6.8,8.4,16,1.6),(10,16,17,6.4,8.4,10.5,20,2),
            (12,18,19,7.5,10.8,13,24,2.5),(16,24,24,10,14.8,17,30,3),(20,30,30,12.5,18,21,37,3)}){
            yield return new(StockKind.Bolt,"ISO 4017","M"+d,d,s,k);
            yield return new(StockKind.Bolt,"DIN 933","M"+d,d,din,k);
            yield return new(StockKind.Nut,"ISO 4032","M"+d,d,s,h);
            yield return new(StockKind.Washer,"ISO 7089","M"+d,bore,od,t,d);
            yield return new(StockKind.Stud,"DIN 975","M"+d,d,0,0);
        }
        foreach(var (code,d,od,b) in new[]{(6000,10,26,8),(6001,12,28,8),(6002,15,32,9),(6003,17,35,10),
            (6004,20,42,12),(6005,25,47,12),(6200,10,30,9),(6201,12,32,10),(6202,15,35,11),(6203,17,40,12),(6204,20,47,14),(6205,25,52,15)})
            yield return new(StockKind.Bearing,"Радиален",code.ToString(),d,od,b);
        foreach(var (d,head,h) in new (int,double,double)[]{(3,5.2,1.8),(4,7,2.4),(5,8.8,3),(6,10.5,3.6),(8,14,4.8)})
            yield return new(StockKind.Rivet,"DIN 660","Ø"+d,d,head,h);
        foreach(var (w,h,t) in new[]{(20,20,2),(30,30,2),(40,20,2),(40,40,3),(50,30,3),(60,40,3),(80,40,4),(100,50,5)}){
            foreach(string shape in new[]{"Тръба","L","U"})
                yield return new(StockKind.Section,shape,$"{w} × {h} × {t}",0,w,h,t);
        }
        foreach(var (w,h,t) in new[]{(40,40,2),(60,60,2),(80,60,3),(100,80,3)})
            yield return new(StockKind.Hinge,"Плоска",$"{w} × {h}",0,w,h,t);
    }

    static Sheet StockSheet(Stock item,double length){
        double d=item.D,a=item.A,b=item.B,t=item.T;
        if(item.Variable&&!(length>=.1&&length<=1e6))throw new InvalidOperationException("Проверете дължината в мм.");
        var state=new PartState();
        double w=Math.Max(20,Math.Max(a,d)*1.5),c=w/2;
        Item Round(double dia)=>CircleAt(c,c,dia);
        Item Hex()=>new(){{"t",5},{"x",c},{"y",c},{"n",6},{"r",a/Math.Sqrt(3)}};
        Item Rect(double x,double y,double width,double height)=>new(){{"t",4},{"x",x+c},{"y",y+c},{"w",width},{"h",height}};
        void Add(double z,double depth,List<Item> items,BodyMode mode=BodyMode.Auto){
            var plane=SketchPlane.Principal(0,w,w);
            state.Steps.Add(new(plane with{Origin=plane.Origin+new P3(0,0,z)},w,w,items,depth,false,new(){{"w",w},{"h",w}}){
                Id=state.NextId++,Operation=mode});
        }
        switch(item.Kind){
            case StockKind.Bolt:
                Add(-length,length,[Round(d)]);Add(0,b,[Hex()],BodyMode.Join);break;
            case StockKind.Nut:Add(0,b,[Hex(),Round(d)]);break;
            case StockKind.Stud:Add(-length/2,length,[Round(d)]);break;
            case StockKind.Washer:Add(0,b,[Round(a),Round(d)]);break;
            case StockKind.Bearing:{
                double band=(a-d)*.27;
                Add(-b,b,[Round(a),Round(a-band)]);
                Add(-b,b,[Round(d+band),Round(d)],BodyMode.New);
                Add(-b*.94,b*.88,[Round(a-band-.04),Round(d+band+.04)],BodyMode.New);
                break;
            }
            case StockKind.Section:{
                double x=c-a/2,y=c-b/2;
                if(item.Series=="Тръба")Add(0,length,[Rect(-a/2,-b/2,a,b),Rect(t-a/2,t-b/2,a-2*t,b-2*t)]);
                else{
                    PathD line=[new(x,y),new(x+a,y),new(x+a,y+t),new(x+t,y+t)];
                    if(item.Series=="U")line.AddRange([new(x+t,y+b-t),new(x+a,y+b-t),new(x+a,y+b)]);
                    else line.Add(new(x+t,y+b));
                    line.Add(new(x,y+b));Add(0,length,[CurveItem(line,true)]);
                }
                break;
            }
            case StockKind.Hinge:{
                double r=2*t,third=b/3;
                Add(-b/2,b,[Round(2*t)],BodyMode.New);
                for(int i=0;i<3;i++)Add(-b/2+i*third+.1,third-.2,[Round(2*r),Round(2*t+.2)],BodyMode.New);
                foreach(int sign in new[]{-1,1}){
                    var plane=new SketchPlane("XZ",new(-c,t,-c),new(1,0,0),new(0,0,1));
                    double x=sign<0?-a/2:r+.2;
                    state.Steps.Add(new(plane,w,w,[Rect(x,-b/2,a/2-r-.2,b),CircleAt(c+sign*a*.32,c-b*.3,2*t),
                        CircleAt(c+sign*a*.32,c+b*.3,2*t)],t,false,new(){{"w",w},{"h",w}}){Id=state.NextId++,Operation=BodyMode.New});
                }
                for(int i=0;i<3;i++)Add(-b/2+i*third+.1,third-.2,[Rect(i==1?1.5*t:-r-1,0,r+1-1.5*t,t)]);
                break;
            }
            case StockKind.Rivet:{
                Add(-length,length,[Round(d)]);
                double r=a/2,sphere=(r*r+b*b)/(2*b);
                var arc=CurveItem([new(c+r,c),new(c+r/2,c+b-sphere+Math.Sqrt(sphere*sphere-r*r/4)),new(c,c+b)],false,CurveType.Arc);
                var plane=new SketchPlane("XZ",new(-c,0,-c),new(1,0,0),new(0,0,1));
                state.Steps.Add(new(plane,w,w,[SegmentAt(c,c,c+r,c),arc,SegmentAt(c,c+b,c,c)],360,false,new(){{"w",w},{"h",w}}){
                    Id=state.NextId++,Form=new("Revolve",null,1,c,1)});
                break;
            }
        }
        return new(){w=w,h=w,part=state};
    }
}
