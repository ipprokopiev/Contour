using System.Numerics;

partial class Contour {
    readonly Panel viewBar=new(){BackColor=Color.White,Height=48,Width=346};
    SoftButton orbitButton,panButton,navMode;
    bool showModelGrid=true;
    Point? navLast;

    void BuildViewBar(){
        int x=5;
        SoftButton Add(string icon,string title,Action click,int tool=-1){
            var b=new SoftButton{Symbol=icon,IconId=tool,AccessibleName=title,Quiet=true,ForeColor=navy,
                Bounds=new Rectangle(x,4,40,40),Cursor=Cursors.Hand};
            help.SetToolTip(b,title);
            b.Click+=(_,_)=>{view.Focus();click();};
            viewBar.Controls.Add(b);x+=40;
            return b;
        }
        void Gap(){
            viewBar.Controls.Add(new Panel{BackColor=Color.FromArgb(218,225,235),Bounds=new(x+3,13,1,22)});
            x+=8;
        }
        Add("\uE80F","Изометрия (Home)",()=>{SetNavigation(null);FitModel();});
        Gap();
        orbitButton=Add("","Завърти · влачете върху изгледа",()=>SetNavigation(orbitButton),11);
        panButton=Add("","Премести · влачете върху изгледа",()=>SetNavigation(panButton),12);
        Add("\uE738","Отдалечи",()=>ZoomModel(new(view.Width/2,view.Height/2),-120));
        Add("\uE710","Приближи",()=>ZoomModel(new(view.Width/2,view.Height/2),120));
        Add("","Покажи целия модел със същия ъгъл",FrameModel,13);
        Gap();
        SoftButton grid=null;
        grid=Add("","Покажи или скрий мрежата",()=>{
            grid.Chosen=showModelGrid=!showModelGrid;grid.Invalidate();view.Invalidate();
        },14);
        grid.Chosen=true;
        Add("\uE790","Визуализация и външен вид",()=>StudioDialog());
        viewBar.Paint+=(_,e)=>e.Graphics.DrawRectangle(Pens.LightSteelBlue,0,0,viewBar.Width-1,viewBar.Height-1);
        view.Controls.Add(viewBar);
        view.Resize+=(_,_)=>PlaceViewBar();
        PlaceViewBar();
    }
    void PlaceViewBar(){
        int bottom=Part==null?50:14;
        viewBar.Location=new((view.Width-viewBar.Width)/2,view.Height-bottom-viewBar.Height);
        bool show=inModel&&feature==null&&pull==null&&rim==null&&extension==null&&!SelectingRegions&&
            view.Width>=viewBar.Width+20&&view.Height>=bottom+150;
        if(!show&&navMode!=null)SetNavigation(null);
        viewBar.Visible=show;
    }
    void SetNavigation(SoftButton next){
        navMode=navMode==next?null:next;
        if(navLast!=null){navLast=null;view.Capture=false;}
        foreach(var b in new[]{orbitButton,panButton}){b.Chosen=b==navMode;b.Invalidate();}
        view.Cursor=navMode==null?Cursors.Default:Cursors.SizeAll;
    }
    bool Navigate(Point p){
        if(navMode==null)return false;
        view.Cursor=Cursors.SizeAll;
        if(navLast is not {} last)return modelDrag==MouseButtons.None;
        int dx=p.X-last.X,dy=p.Y-last.Y;
        if(navMode==orbitButton){yaw-=dx*.009;elevation+=dy*.009;}
        else{modelPan.X+=dx;modelPan.Y+=dy;}
        navLast=p;view.Invalidate();return true;
    }
    void FrameModel(){
        SetNavigation(null);
        var mesh=InspectMesh;
        if(mesh?.Faces.Count is null or 0)return;
        if(jointMode!=null)jointMode.Camera=null;
        var (r,d,_,factor)=view.Basis(mesh,yaw,elevation,1);
        Vector2 min=new(float.MaxValue),max=new(float.MinValue);
        void Include(Vector3 point){
            var v=(point-mesh.Center)*factor;
            var p=new Vector2(Vector3.Dot(r,v),Vector3.Dot(d,v));
            min=Vector2.Min(min,p);max=Vector2.Max(max,p);
        }
        foreach(var f in mesh.Faces){Include(f.A);Include(f.B);Include(f.C);Include(f.D);}
        var size=Vector2.Max(max-min,new(.001f));
        modelZoom=Math.Clamp(Math.Min((view.Width-70)/size.X,(viewBar.Top-60)/size.Y),.08,60);
        var center=(min+max)*(.5f*(float)modelZoom);
        modelPan=new(-center.X,(viewBar.Top-view.Height)*.5f-center.Y);
        zoomValue.Text=Num(modelZoom*100)+" %";view.Invalidate();
    }
}
