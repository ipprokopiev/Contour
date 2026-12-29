using Clipper2Lib;
using System.Numerics;
using System.Globalization;
using System.Text;

partial class Contour {
    bool CanCam=>Parts==null&&extension==null&&!reviewing&&
        (Part==null||CanStudio&&inModel&&Part.Draft==null);
    record CamStock(PathsD Material,string Source,double Depth);
    record CamTool(string Name,int Kind,double Diameter,double Feed,double Step);
    static readonly CamTool[] cutters=[
        new("Лазер · срез 0,15 мм",0,.15,1200,0),
        new("Плазма · срез 1,5 мм",1,1.5,800,0),
        new("Фреза Ø3 мм",2,3,400,1),new("Фреза Ø6 мм",2,6,600,2),
        new("Свредло Ø3 мм",3,3,120,0),new("Свредло Ø5 мм",3,5,150,0),
        new("Свредло Ø6 мм",3,6,150,0),new("Свредло Ø8 мм",3,8,180,0),
        new("Свредло Ø10 мм",3,10,180,0)];
    record CamRoute(PathD Points,bool Inner,bool Drill=false);
    record CamMove(PointD A,PointD B,double Z0,double Z1,bool Rapid,int Route,double Start,double End);
    record CamProgram(List<CamRoute> Routes,List<CamMove> Moves,double Length,int Passes){
        public double Seconds=>Moves[^1].End;
    }
    CamStock CamSource(){
        if(doc.metal!=null){
            var flat=PrepareJob();
            return new(flat.Material,"Разгъвка · без сгъвки и маркировки",flat.Thickness);
        }
        if(Part!=null)return CamProjection(BrowserMesh(body));
        var camera=(ox,oy,scale);
        try{
            ox=oy=0;scale=8;
            PathsD cuts=[];
            foreach(var item in doc.list){
                if(OpenPath(item)||item.GetValueOrDefault("guide")==1)continue;
                cuts.Add(new(Geometry(item).Select(p=>new PointD(p.X/scale,p.Y/scale))));
            }
            var material=Clipper.Difference([SheetPath()],Clipper.Union(cuts,new PathsD(),FillRule.NonZero,5),FillRule.NonZero,5);
            return new(material,"Скица · рамка с изрязани затворени фигури",1);
        }finally{(ox,oy,scale)=camera;}
    }
    static CamStock CamProjection(RenderMesh mesh){
        PathsD triangles=[];
        void Face(Vector3 a,Vector3 b,Vector3 c){
            PathD path=[new(a.X,-a.Y),new(b.X,-b.Y),new(c.X,-c.Y)];
            double area=Clipper.Area(path);
            if(area==0)return;
            if(area<0)path.Reverse();
            triangles.Add(path);
        }
        foreach(var f in mesh.Faces){
            Face(f.A,f.B,f.C);
            if(f.C!=f.D)Face(f.A,f.C,f.D);
        }
        var result=Clipper.Union(triangles,new PathsD(),FillRule.NonZero,5);
        var bounds=Clipper.GetBounds(result);
        foreach(var path in result)for(int i=0;i<path.Count;i++)path[i]=new(path[i].x-bounds.left,path[i].y-bounds.top);
        return new(result,"Проекция XY · силует и проходни отвори",mesh.Extent.Z);
    }
    static CamProgram PlanCam(CamStock stock,CamTool tool,int scope,double depth){
        void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        Require(stock.Material.Count>0,"Няма материал за обработка.");
        Require(tool.Diameter>0&&tool.Feed>0&&depth>0,"Проверете размерите и подаването.");
        bool drill=tool.Kind==3,mill=tool.Kind==2;
        double layers=mill?Math.Ceiling(depth/tool.Step):1;
        Require(layers>=1&&layers<=500,"Изберете между 1 и 500 прохода.");
        int passes=(int)layers;
        List<CamRoute> routes=[];
        foreach(var path in stock.Material.OrderBy(p=>Math.Abs(Clipper.Area(p)))){
            bool inside=Clipper.Area(path)<0;
            if(drill){
                if(!inside||path.Count<12)continue;
                var b=Clipper.GetBounds(new PathsD{path});
                PointD center=new((b.left+b.right)/2,(b.top+b.bottom)/2);
                if(path.Any(p=>Math.Abs(2*Length2D(p,center)-tool.Diameter)>.01))continue;
                if(Math.Abs(Math.Abs(Clipper.Area(path))/(Math.PI*tool.Diameter*tool.Diameter/4)-1)>.02)continue;
                routes.Add(new([center],true,true));continue;
            }
            if(scope==1&&!inside||scope==2&&inside)continue;
            var loop=new PathD(path);
            if(inside)loop.Reverse();
            var offset=Clipper.InflatePaths([loop],(inside?-1:1)*tool.Diameter/2,JoinType.Round,EndType.Polygon,2,5,.005);
            Require(offset.Count==1&&offset[0].Count>=3,"Инструментът не преминава през контура. Намалете диаметъра или изберете други контури.");
            var cut=offset[0];
            if(inside)cut.Reverse();
            routes.Add(new(cut,inside));
        }
        Require(routes.Count>0,drill?"Няма кръгъл отвор с този диаметър (±0,01 мм).":"Няма избрани контури.");
        Require(routes.Sum(r=>(long)r.Points.Count+4)*passes<=300000,"Прекалено много движения. Намалете проходите.");
        var bounds=Clipper.GetBounds(stock.Material);
        PointD current=new(bounds.left,bounds.bottom);
        List<CamMove> moves=[];
        double length=0,time=0,z=0;
        for(int i=0;i<routes.Count;i++){
            void Move(PointD end,double target,bool rapid){
                double d=Length2D(current,end)+Math.Abs(z-target);
                if(d<1e-8)return;
                double next=time+60*d/(rapid?3000:tool.Feed);
                moves.Add(new(current,end,z,target,rapid,i,time,next));
                if(!rapid)length+=d;
                current=end;z=target;time=next;
            }
            var points=routes[i].Points;
            Move(points[0],0,true);
            for(int j=1;j<=passes;j++){
                if(mill||drill)Move(current,drill?depth:Math.Min(depth,j*tool.Step),false);
                if(!drill)for(int k=1;k<=points.Count;k++)Move(points[k%points.Count],z,false);
            }
            Move(current,0,true);
        }
        Require(moves.Count>0&&length>0,"Празна траектория.");
        return new(routes,moves,length,passes);
    }

    // Neutral XY centre lines only. No travel, Z moves or controller instructions.
    static void CamDxf(Stream stream,CamProgram program,CamStock stock){
        using var writer=new StreamWriter(stream,Encoding.ASCII,4096,true){NewLine="\r\n"};
        void Pair(int id,object value){
            writer.WriteLine(id);writer.WriteLine(value is double v?v.ToString("0.#####",CultureInfo.InvariantCulture):value);
        }
        var bounds=Clipper.GetBounds(stock.Material);
        Pair(0,"SECTION");Pair(2,"HEADER");Pair(9,"$ACADVER");Pair(1,"AC1015");
        Pair(9,"$INSUNITS");Pair(70,4);Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"ENTITIES");
        int handle=256;
        foreach(var route in program.Routes){
            Pair(0,route.Drill?"POINT":"LWPOLYLINE");Pair(5,(handle++).ToString("X"));Pair(100,"AcDbEntity");
            Pair(8,route.Drill?"DRILL_CENTER":route.Inner?"CAM_INNER":"CAM_OUTER");
            Pair(100,route.Drill?"AcDbPoint":"AcDbPolyline");
            if(!route.Drill){Pair(90,route.Points.Count);Pair(70,1);}
            foreach(var p in route.Points){Pair(10,p.x-bounds.left);Pair(20,bounds.bottom-p.y);}
            if(route.Drill)Pair(30,0);
        }
        Pair(0,"ENDSEC");Pair(0,"EOF");
    }
}
