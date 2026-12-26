partial class Contour {
    sealed record RadiusGesture(Corner Target,Point Start,bool WasSelected,string PreviousText,
        double Initial,double Limit,double Direction,double PixelsPerMm,TextBox Input,string Hint){
        public bool Moved;
    }
    RadiusGesture radiusDrag;

    PointF CornerHandle(Corner c){
        var o=OwnerFields(c.Owner);
        return tool==7&&corners.Contains(c)&&previewSize is double r
            ?ArcAt(o,c.Index,r,true).PointAt(0):Marker(o,c.Index);
    }
    Cursor RadiusCursor(Corner c){
        double dir=AtVertex(OwnerFields(c.Owner),c.Index).Direction;
        int sector=((int)Math.Round(dir*4/Math.PI)%4+4)%4;
        return sector switch{0=>Cursors.SizeWE,1=>Cursors.SizeNWSE,2=>Cursors.SizeNS,_=>Cursors.SizeNESW};
    }
    void StartRadiusDrag(Corner c,Point point){
        bool selected=corners.Contains(c),first=corners.Count==0;
        string previous=cornerText;
        var o=OwnerFields(c.Owner);
        if(!selected)PickCorner(point,7);
        var input=(TextBox)right.Controls.Find("radius",true).Single();
        double limit=corners.Min(item=>CornerLimit(OwnerFields(item.Owner),false));
        double initial=first?Existing(o,c.Index).Radius:previewSize??limit;
        var vertex=AtVertex(o,c.Index);
        // Project the pointer onto the inward bisector. An arc midpoint moves
        // (centre offset - radius) from the sharp corner. Bound sensitivity on flat turns.
        double q=vertex.HalfTurn;
        double half=customSweep is >0?Math.Min(q,customSweep.Value*Math.PI/360):q;
        double pixelsPerMm=scale*Math.Max(.25,Math.Cos(q-half)/Math.Cos(q)-1);
        radiusDrag=new(c,point,selected,previous,initial,limit,vertex.Direction,pixelsPerMm,input,status.Text);
        hovered=c;view.Cursor=RadiusCursor(c);view.Capture=true;view.Invalidate();
    }
    void MoveRadiusDrag(Point point){
        var gesture=radiusDrag;
        double dx=point.X-gesture.Start.X,dy=point.Y-gesture.Start.Y;
        double distance=-dx*Math.Cos(gesture.Direction)-dy*Math.Sin(gesture.Direction);
        if(!gesture.Moved&&Math.Abs(distance)<3*view.DeviceDpi/96d)return;
        gesture.Moved=true;
        double size=Math.Clamp(Math.Round(gesture.Initial+distance/gesture.PixelsPerMm,2),0,Math.Floor(gesture.Limit*100)/100);
        string text=Num(size);
        if(gesture.Input.Text!=text)gesture.Input.Text=text;
        status.Text=$"    Радиус  {text} мм    ·    Пуснете за прилагане    ·    Esc за отказ";
    }
    void EndRadiusDrag(Point point){
        MoveRadiusDrag(point);
        var gesture=radiusDrag;
        radiusDrag=null;view.Capture=false;status.Text=gesture.Hint;
        if(gesture.Moved)CommitCorners(true);
        else if(gesture.WasSelected){
            corners.Remove(gesture.Target);PanelFields();
        }
        Motion(point);view.Invalidate();
    }
    void CancelRadiusDrag(){
        var gesture=radiusDrag;
        radiusDrag=null;view.Capture=false;
        if(!gesture.WasSelected)corners.Remove(gesture.Target);
        cornerText=gesture.PreviousText;hovered=null;status.Text=gesture.Hint;
        view.Cursor=Cursors.Cross;PanelFields();view.Invalidate();
    }

    void TestRadiusDrag(){
        doc=new();history.Clear();Choose(7);Fit();view.Refresh();
        var tl=new Corner(-1,0);var br=new Corner(-1,2);
        Point At(Corner c)=>Point.Round(CornerHandle(c));
        void Click(Corner c){var p=At(c);PointerDown(p);EndRadiusDrag(p);view.Refresh();}
        Click(tl);Click(br);
        if(corners.Count!=2)throw new Exception("Fillet multiselect");
        var start=At(tl);
        var finish=new Point(start.X+14,start.Y+14);
        PointerDown(start);PointerMove(finish);view.Refresh();
        if(previewSize<=5||Dist2(At(tl),finish)>3||doc.extra.Count!=0||history.Count!=0)
            throw new Exception("Radius preview");
        EndRadiusDrag(finish);view.Refresh();
        double radius=doc.Fields()["r0"];
        if(radius!=doc.Fields()["r2"]||history.Count!=1)throw new Exception("Shared radius");
        Click(br);
        if(corners.Count!=1||!corners.Contains(tl))throw new Exception("Fillet deselect");
        start=At(tl);PointerDown(start);PointerMove(new(start.X+500,start.Y+500));
        if(previewSize!=150)throw new Exception("Fillet limit");
        CancelRadiusDrag();view.Refresh();
        if(previewSize!=radius||history.Count!=1)throw new Exception("Fillet cancel");
        PointerDown(start);EndRadiusDrag(new(start.X-6,start.Y-6));
        if(doc.Fields()["r0"]>=radius||doc.Fields()["r2"]!=radius)throw new Exception("Fillet decrease");
        Undo();
        if(doc.Fields()["r0"]!=radius)throw new Exception("Fillet drag undo");
        doc=new();doc.list.Add(Make(4,new(70,50)));doc.list.Add(Make(5,new(230,150)));
        foreach(int id in new[]{0,1}){
            Choose(7);Fit();view.Refresh();
            var corner=new Corner(id,0);
            start=At(corner);PointerDown(start);
            EndRadiusDrag(id==0?new(start.X+5,start.Y+5):new(start.X-7,start.Y));
            if(doc.list[id]["r0"]<=0||doc.list[id]["x"]!=(id==0?70:230))throw new Exception("Drag on shape");
        }
    }
}
