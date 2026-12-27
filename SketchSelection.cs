using System.Drawing.Drawing2D;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    List<int> group=[];
    bool Multi=>group.Count>1;
    bool Marked(int index)=>index==sel||group.Contains(index);
    static bool AdditiveSelection=>(ModifierKeys&(Keys.Control|Keys.Shift))!=0;
    List<int> CurrentMarks()=>Multi?[..group]:sel>=0?[sel]:[];
    void SelectItems(IEnumerable<int> indices){
        var marks=indices.Distinct().ToList();
        Choose(0,marks.FirstOrDefault(-1),marks);
    }
    void ToggleMark(int index){
        var marks=CurrentMarks();
        if(!marks.Remove(index))marks.Add(index);
        SelectItems(marks);
    }
    int ItemAt(Point point){
        using var pen=new Pen(Color.Black,10);
        return doc.list.FindLastIndex(o=>{
            if(!AcceptItem(o))return false;
            using var path=new GraphicsPath();
            var pts=Geometry(o);
            if(OpenPath(o))path.AddLines(pts);else path.AddPolygon(pts);
            return !OpenPath(o)&&path.IsVisible(point)||path.IsOutlineVisible(point,pen);
        });
    }
    sealed class SelectionDrag(Point start,int moving,bool extend){
        public readonly Point Start=start;
        public Point End=start;
        public readonly int Moving=moving;
        public readonly bool Extend=extend;
        public Rectangle Box=>Rectangle.FromLTRB(Math.Min(Start.X,End.X),Math.Min(Start.Y,End.Y),
            Math.Max(Start.X,End.X),Math.Max(Start.Y,End.Y));
    }
    SelectionDrag selectionDrag;
    bool BeginSelection(Point p,bool extend){
        if(!extend&&!Multi&&(rx.Contains(p)||ry.Contains(p)||NearestCorner(p)!=null))return false;
        int hit=ItemAt(p);
        if(extend&&hit>=0){ToggleMark(hit);return true;}
        if(hit>=0&&(!Multi||!Marked(hit)))return false;
        selectionDrag=new(p,hit,extend);
        view.Cursor=hit<0?Cursors.Cross:Cursors.SizeAll;view.Capture=true;return true;
    }
    void StopSelection(){
        selectionDrag=null;view.Capture=false;view.Cursor=Cursors.Default;view.Invalidate();
    }
    void EndSelection(Point p){
        var drag=selectionDrag;drag.End=p;StopSelection();
        if(Dist2(p,drag.Start)<16){
            if(!drag.Extend)Choose(0,drag.Moving);
            return;
        }
        if(drag.Moving>=0){
            if(group.Any(OwnerLocked)){status.Text=LockedHint;return;}
            var a=World(drag.Start);var b=World(p);
            var items=group.Select(i=>new Item(doc.list[i])).ToArray();
            double dx=Math.Round(b.X-a.X,2),dy=Math.Round(b.Y-a.Y,2);
            LimitDrag(group,ref dx,ref dy);
            try{
                foreach(var o in items){
                    ShiftBy(o,true,dx);ShiftBy(o,false,dy);
                }
            }catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
            var trial=CopyItems(doc.list);
            for(int i=0;i<group.Count;i++)trial[group[i]]=items[i];
            if(!ResolveSketch(trial,doc.Links,group,true))return;
            Choose(0,sel,group);return;
        }
        List<int> marks=drag.Extend?CurrentMarks():[];
        var box=drag.Box;
        for(int i=0;i<doc.list.Count;i++){
            if(!AcceptItem(doc.list[i]))continue;
            var pts=Geometry(doc.list[i]);
            if(pts.All(v=>v.X>=box.Left&&v.X<=box.Right&&v.Y>=box.Top&&v.Y<=box.Bottom))marks.Add(i);
        }
        SelectItems(marks);
    }
    void DrawSelection(){
        if(Multi){
            foreach(int i in group){
                var points=Geometry(doc.list[i]);
                view.PathGL(OpenPath(doc.list[i])?3:2,i==sel?sideB:blue,points,3);
            }
        }
        if(selectionDrag is not {} drag)return;
        if(drag.Moving>=0){
            if(group.Any(OwnerLocked))return;
            foreach(var i in group){
                var pts=Geometry(doc.list[i]);
                bool fold=FullFold(doc.list[i]);
                int dx=fold&&AlongX(doc.list[i])?0:drag.End.X-drag.Start.X;
                int dy=fold&&!AlongX(doc.list[i])?0:drag.End.Y-drag.Start.Y;
                view.PathGL(pts.Length==2?1:2,blue,pts.Select(p=>new PointF(p.X+dx,p.Y+dy)));
            }
        }else{
            var b=drag.Box;
            PointF[] points=[new(b.Left,b.Top),new(b.Right,b.Top),new(b.Right,b.Bottom),new(b.Left,b.Bottom)];
            view.PathGL(9,Color.FromArgb(36,blue),points);
            view.PathGL(2,blue,points,1.5f);
        }
    }
}
