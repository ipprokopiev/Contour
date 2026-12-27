using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    // Owner -1 denotes the sheet. Vertex numbers stay local to the original outline.
    readonly record struct Corner(int Owner,int Index);
    readonly record struct Vertex(double X,double Y,double Direction,double HalfTurn);
    readonly HashSet<Corner> corners=[];
    Corner? hovered;
    (Corner Target,Point Pixel)? pendingCorner;
    void PointerDown(Point pixel){
        view.Focus();
        if(extra!=Extra.None){ExtraClick(pixel);return;}
        if(SelectionKind==PickKind.Points){chosenPoint=SnapTo(pixel);view.Invalidate();return;}
        if(BeginHandle(pixel))return;
        if(tool==0&&BeginSelection(pixel,AdditiveSelection))return;
        if(tool==7&&DimensionAt(pixel)==null&&NearestCorner(pixel) is Corner target){
            StartRadiusDrag(target,pixel);return;
        }
        if(tool==0&&!rx.Contains(pixel)&&!ry.Contains(pixel)&&NearestCorner(pixel) is Corner c){
            // A click edits the corner, but a drag still moves its parent shape.
            pendingCorner=(c,pixel);view.Capture=true;return;
        }
        Begin(pixel,tool,false);
    }
    void PointerMove(Point pixel){
        if(curveDrag!=null){MoveHandle(pixel);return;}
        if(extra!=Extra.None){MoveExtra(pixel);return;}
        if(SelectionKind==PickKind.Points){view.Cursor=SnapTo(pixel)==null?Cursors.Cross:Cursors.Hand;return;}
        if(selectionDrag!=null){selectionDrag.End=pixel;view.Invalidate();return;}
        if(radiusDrag!=null){MoveRadiusDrag(pixel);return;}
        if(pendingCorner is { } press){
            if(Math.Abs(pixel.X-press.Pixel.X)<4&&Math.Abs(pixel.Y-press.Pixel.Y)<4)return;
            pendingCorner=null;
            if(press.Target.Owner<0){view.Capture=false;return;}
            down=World(press.Pixel);
            Choose(0,press.Target.Owner);
            original=new(Selected);drawTool=0;moved=false;dragging=true;view.Capture=true;
        }
        Motion(pixel);
    }
    string cornerText;
    double? previewSize;
    bool CornerMode=>tool is 7 or 8;
    bool Chamfer=>tool==8;
    Item OwnerFields(int owner)=>owner<0?doc.Fields():doc.list[owner];
    static int CornerCount(Item o)=>TypeOf(o) switch{0 or 4=>4,5=>(int)o["n"],_=>0};
    static bool IsCornerKey(string key)=>key.Length>1&&key[0] is 'r' or 'c' or 'b'&&int.TryParse(key.AsSpan(1),out int n)&&n>=0;
    string FieldName(Item o,string key){
        if(!IsCornerKey(key))return labels[key];
        string prefix=key[0] switch{'c'=>"Ф A",'b'=>"Ф B",_=>"R"};
        int i=int.Parse(key.AsSpan(1));
        string[] positions=["горе ляво","горе дясно","долу дясно","долу ляво"];
        return TypeOf(o)==5||i>=4?$"{prefix} връх {i+1}":$"{prefix} {positions[i]}";
    }
    static double CornerLimit(Item o,bool chamfer){
        // Each end may occupy half an edge, so adjacent treatments never overlap.
        if(TypeOf(o)!=5)return Math.Min(o["w"],o["h"])/2;
        double q=Math.PI/o["n"];
        return o["r"]*(chamfer?Math.Sin(q):Math.Cos(q));
    }
    void ResizeCorners(Item o){
        if(TypeOf(o)==5){
            foreach(var key in o.Keys.Where(k=>k.StartsWith('s')&&int.TryParse(k.AsSpan(1),out _)).ToArray())
                if(int.Parse(key.AsSpan(1))>=CornerCount(o)||o[key]>=360/o["n"])o.Remove(key);
        }
        foreach(var k in o.Keys.Where(IsCornerKey).ToArray()){
            if(int.Parse(k.AsSpan(1))>=CornerCount(o)){o.Remove(k);continue;}
            o[k]=Math.Min(o[k],FieldLimit(o,k));
            if(TypeOf(o)==0)doc.extra[k]=JsonSerializer.SerializeToElement(o[k]);
        }
    }
    static Vertex AtVertex(Item o,int i){
        double x=o.GetValueOrDefault("x"),y=o.GetValueOrDefault("y");
        if(TypeOf(o)==5){
            double a=i*Math.Tau/o["n"];
            return new(x+o["r"]*Math.Cos(a),y+o["r"]*Math.Sin(a),a,Math.PI/o["n"]);
        }
        return new(x+(i is 1 or 2?o["w"]:0),y+(i>=2?o["h"]:0),i*Math.PI/2-3*Math.PI/4,Math.PI/4);
    }
    static (double Radius,double Cut,double Other) Existing(Item o,int i){
        double cut=Math.Clamp(o.GetValueOrDefault("c"+i),0,SideLimit(o,i,false));
        // Old sketches contain just cN, representing a symmetric chamfer.
        double other=Math.Clamp(o.GetValueOrDefault("b"+i,cut),0,SideLimit(o,i,true));
        if(other==0)cut=0;
        double r=cut>0?0:Math.Clamp(o.GetValueOrDefault("r"+i),0,CornerLimit(o,false));
        return (r,cut,other);
    }
    PointF[] Outline(Item o,int owner){
        List<PointF> path=[];
        int count=CornerCount(o);
        for(int i=0;i<count;i++){
            var vertex=AtVertex(o,i);
            var (r,cut,other)=Existing(o,i);
            bool selected=CornerMode&&previewSize.HasValue&&corners.Contains(new(owner,i));
            if(selected){
                r=Chamfer?0:previewSize.Value;cut=Chamfer?previewSize.Value:0;other=cut*chamferRatio;
            }
            if(r==0&&cut==0){path.Add(ScreenPt(vertex.X,vertex.Y));continue;}
            if(cut>0){
                var ends=ChamferEnds(vertex,cut,other);
                path.Add(ends.A);path.Add(ends.B);
            }else{
                var arc=ArcAt(o,i,r,selected);
                path.AddRange(arc.Points());
            }
        }
        return path.ToArray();
    }
    PointF Marker(Item o,int i){
        var vertex=AtVertex(o,i);
        var (r,cut,other)=Existing(o,i);
        if(cut>0){
            var (p1,p2)=ChamferEnds(vertex,cut,other);
            return new((p1.X+p2.X)/2,(p1.Y+p2.Y)/2);
        }
        return r>0?ArcAt(o,i,r,false).PointAt(0):ScreenPt(vertex.X,vertex.Y);
    }
    Corner? NearestCorner(Point pos){
        if(SelectionKind!=PickKind.All)return null;
        Corner? match=null;
        double best=Math.Pow((CornerMode?17:11)*view.DeviceDpi/96d,2);
        for(int j=doc.list.Count-1;j>=-1;j--){
            if(OwnerLocked(j))continue;
            var o=OwnerFields(j);
            for(int i=0;i<CornerCount(o);i++){
                double d=tool==7&&previewSize is double radius&&corners.Contains(new(j,i))
                    ?Dist2(pos,ArcAt(o,i,radius,true).Closest(pos)):DistanceToCorner(o,i,pos);
                if(d<best){best=d;match=new(j,i);}
            }
        }
        return match;
    }
    void SetHover(Corner? c){
        if(hovered==c)return;
        hovered=c;view.Invalidate();
    }
    void DrawMarkers(){
        void Dot(Corner c,bool hot){
            var p=CornerHandle(c);
            float size=(hot?7:6)*view.DeviceDpi/96f;
            void Disk(float radius,Color color){
                view.PathGL(9,color,Enumerable.Range(0,32).Select(i=>{
                    double a=Math.Tau*i/32;
                    return new PointF(p.X+radius*(float)Math.Cos(a),p.Y+radius*(float)Math.Sin(a));
                }));
            }
            Disk(size+2,Color.White);
            Disk(size,corners.Contains(c)?blue:Color.FromArgb(224,101,17));
            if(hot)Disk(2,Color.White);
        }
        dimensions.Clear();
        if(CornerMode&&corners.Count>0&&previewSize is >0)DrawDimensions();
        foreach(var c in corners)if(c!=hovered)Dot(c,false);
        if(hovered is Corner hot)Dot(hot,true);
    }
    bool PickCorner(Point pos,int t){
        if(NearestCorner(pos) is not Corner c)return t!=0;
        var o=OwnerFields(c.Owner);
        var (r,cut,other)=Existing(o,c.Index);
        int mode=t==0?(cut>0?8:7):t;
        if(!CornerMode||mode!=tool)Choose(mode);
        if(!corners.Remove(c)){
            if(corners.Count==0){
                double old=Chamfer?cut:r;
                chamferRatio=cut>0?other/cut:1;
                customSweep=r>0&&o.TryGetValue("s"+c.Index,out double sweep)?sweep:null;
                cornerText=old>0?ExactSize(old):Num(Math.Min(5,Math.Floor(CornerLimit(o,Chamfer)*100)/100));
            }
            corners.Add(c);
        }
        hovered=c;
        PanelFields();view.Invalidate();return true;
    }
    void CornerPanel(){
        dimensions.Clear();
        previewSize=null;
        var heading=Title(Chamfer?"Фаска":"Закръгляне",220,14);heading.Height=34;right.Controls.Add(heading);
        if(corners.Count==0){
            right.Controls.Add(new Label{Width=220,Height=92,Text="Посочете ъгъл и щракнете върху точката. Можете да изберете няколко ъгъла от различни елементи."});
            right.Controls.Add(Btn("Отказ",()=>Choose(0)));
            return;
        }
        var count=Caption($"Избрани ъгли  ·  {corners.Count}",220,20);count.ForeColor=blue;
        right.Controls.Add(count);
        var apply=Btn("Приложи",ApplyCorners,220,true);
        apply.BackColor=blue;apply.ForeColor=Color.White;
        if(Chamfer)ChamferPanel(apply);else RadiusPanel(apply);
        var all=Btn("Всички ъгли",()=>{
            foreach(int id in corners.Select(c=>c.Owner).Distinct().ToArray()){
                int n=CornerCount(OwnerFields(id));
                for(int i=0;i<n;i++)corners.Add(new(id,i));
            }
            PanelFields();view.Invalidate();
        },131);
        help.SetToolTip(all,"Изберете всички ъгли на маркираните елементи");
        var cancel=Btn("Отказ",()=>Choose(0),85);
        all.Location=new Point(0,0);cancel.Location=new Point(135,0);
        var actions=new Surface{Width=220,Height=40};actions.Controls.AddRange([all,cancel]);
        right.Controls.AddRange([apply,actions]);
    }
    void RadiusPanel(Button apply){
        right.Controls.Add(Title("Радиус (мм)",220,10));
        var input=new TextBox{Name="radius",Text=cornerText};
        var frame=new InputFrame(input,"Радиус (мм)",218);
        var range=new Label{Width=220,Height=42,Font=Ui(13)};
        double max=corners.Min(c=>CornerLimit(OwnerFields(c.Owner),false));
        void UpdatePreview(){
            cornerText=input.Text;
            bool valid=Parse(input.Text,out double size)&&size>=0&&size<=max;
            previewSize=valid?size:null;
            apply.Enabled=valid;apply.BackColor=valid?blue:Color.SlateGray;
            frame.ShowError(!valid);
            range.ForeColor=valid?muted:warning;
            range.Text=$"От 0 до {Num(Math.Floor(max*100)/100)} мм\n0 премахва обработката";
            view.Invalidate();
        }
        input.TextChanged+=(_,_)=>UpdatePreview();
        UpdatePreview();
        right.Controls.AddRange([frame,range]);
        var c=corners.First();
        double turn=360d/CornerCount(OwnerFields(c.Owner));
        right.Controls.Add(Btn($"Дъга  ·  {Num(Math.Min(customSweep??turn,turn))}°   ✎",()=>{
            if(previewSize is >0)EditDimension(SweepDimension(turn));
        },220,true));
        if(customSweep.HasValue)right.Controls.Add(Btn("Плавно закръгляне",()=>{
            customSweep=null;PanelFields();view.Invalidate();
        }));
    }
    void ApplyCorners()=>CommitCorners(false);
    void CommitCorners(bool keepSelection){
        if(!CornerMode||corners.Count==0||corners.Any(c=>OwnerLocked(c.Owner))||previewSize is not double size)return;
        string before=JsonSerializer.Serialize(doc);
        int owner=corners.First().Owner;
        foreach(var c in corners){
            string key=(Chamfer?"c":"r")+c.Index;
            bool saveSweep=!Chamfer&&size>0&&customSweep is >0&&customSweep<360d/CornerCount(OwnerFields(c.Owner));
            if(c.Owner==-1){
                doc.extra.Remove("s"+c.Index);
                if(saveSweep)doc.extra["s"+c.Index]=JsonSerializer.SerializeToElement(customSweep.Value);
                doc.extra.Remove("r"+c.Index);doc.extra.Remove("c"+c.Index);doc.extra.Remove("b"+c.Index);
                if(size>0)doc.extra[key]=JsonSerializer.SerializeToElement(size);
                if(Chamfer&&size>0)doc.extra["b"+c.Index]=JsonSerializer.SerializeToElement(size*chamferRatio);
            }else{
                var o=doc.list[c.Owner];
                o.Remove("s"+c.Index);
                if(saveSweep)o["s"+c.Index]=customSweep.Value;
                o.Remove("r"+c.Index);o.Remove("c"+c.Index);o.Remove("b"+c.Index);
                if(size>0)o[key]=size;
                if(Chamfer&&size>0)o["b"+c.Index]=size*chamferRatio;
            }
        }
        if(JsonSerializer.Serialize(doc)!=before){redo.Clear();history.Push(before);}
        if(keepSelection&&size>0){
            hovered=null;PanelFields();view.Invalidate();
        }else Choose(0,owner);
    }
    void TestCorners(){
        doc=new();history.Clear();Choose(0);Fit();
        doc.list.Add(Make(4,new(70,50)));doc.list.Add(Make(5,new(230,150)));
        Point At(int owner,int i)=>Point.Round(Marker(OwnerFields(owner),i));
        Motion(At(-1,0));
        if(hovered!=new Corner(-1,0))throw new Exception("Corner hover");
        Begin(At(-1,0),0,false);Begin(At(0,2),tool,false);Begin(At(1,0),tool,false);
        Begin(At(0,2),tool,false);Begin(At(0,2),tool,false);
        if(corners.Count!=3||tool!=7)throw new Exception("Corner selection");
        right.Controls.Find("radius",true).Single().Text="2,5";
        ApplyCorners();
        if(doc.Fields()["r0"]!=2.5||doc.list[0]["r2"]!=2.5||doc.list[1]["r0"]!=2.5)throw new Exception("Fillet");
        Choose(8);Begin(At(-1,0),tool,false);Begin(At(1,0),tool,false);
        var field=ChamferField("offsetA");
        field.Text="800";ApplyCorners();
        if(!CornerMode||previewSize!=null)throw new Exception("Oversized chamfer");
        field.Text="4";ApplyCorners();view.Refresh();
        var outline=Geometry(doc.Fields());
        if(!view.Ready||outline.Length!=5||Math.Abs(outline[0].Y-oy-4*scale)>.001||Math.Abs(outline[1].X-ox-4*scale)>.001)throw new Exception("Chamfer geometry");
        var copy=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(copy.Fields()["c0"]!=4||copy.list[1]["c0"]!=4||copy.list[1].ContainsKey("r0"))throw new Exception("Corner persistence");
        Undo();
        if(doc.Fields()["r0"]!=2.5||doc.list[1]["r0"]!=2.5)throw new Exception("Corner undo");
        TestAsymmetricChamfer();
        view.Refresh();
        Point start=At(0,0);
        PointerDown(start);PointerMove(new(start.X+23,start.Y+14));
        if(!dragging||CornerMode||Selected["x"]<=70)throw new Exception("Corner drag");
        view.Capture=false;
    }
}
