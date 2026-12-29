using System.Numerics;
using System.Diagnostics;

partial class Contour {
    void ExplosionDialog(Action<Form> check=null){
        if(Parts is not {Count:>1}||jointMode!=null)return;
        view.Focus();
        var bill=MakeBill();
        var scene=new ExplosionScene(this,bill);
        var settings=Part.Explosion??new(Math.PI/4,Math.Asin(1/Math.Sqrt(3)));
        double az=settings.Yaw,el=Math.Clamp(settings.Elevation,-1.55,1.55),zoom=1;
        PointF pan=default;
        using var dlg=new Form{Text="Contour · Разглобен изглед",ClientSize=new(1190,730),MinimumSize=new(947,631),
            Font=Ui(14),ForeColor=navy,BackColor=Color.White,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
        var canvas=new GLView{Dock=DockStyle.Fill,SynchronousTestFrames=check!=null,TabStop=true};
        var bar=new Panel{Dock=DockStyle.Top,Height=60};
        var side=new Panel{Dock=DockStyle.Right,Width=284};
        var bottom=new Panel{Dock=DockStyle.Bottom,Height=89};
        dlg.Controls.AddRange([canvas,side,bar,bottom]);
        void Place(Control parent,Control c,int x,int y){c.Location=new(x,y);parent.Controls.Add(c);}
        var list=new ListBox{HorizontalScrollbar=true,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,ForeColor=navy,Width=249};
        Place(side,Title("Позиции по спецификация",259,14),16,10);
        Place(side,list,16,51);
        for(int i=0;i<Parts.Count;i++)list.Items.Add($" {scene.Numbers[i]}   {Parts[i].Name}");
        var info=Caption("Отместване при 100% (мм)",251);
        var labels=new Label[3];var fields=new TextBox[3];
        for(int i=0;i<3;i++){
            labels[i]=Caption("XYZ"[i].ToString(),24);
            fields[i]=new(){Width=216,Name="delta"+i,AccessibleName=labels[i].Text};
            side.Controls.AddRange([labels[i],fields[i]]);
        }
        var lines=new CheckBox{Text="Линии на сглобяване",Checked=settings.Lines,Width=250};
        var numbers=new CheckBox{Text="Номера на позициите",Checked=settings.Numbers,Width=250};
        var progress=new TrackBar{Minimum=0,Maximum=1000,Value=1000,TickStyle=TickStyle.None,AutoSize=false,Height=35};
        var percent=Caption("100 %",74);percent.ForeColor=blue;
        var hint=Caption("Влачете детайл за преместване или празно място за въртене. Среден бутон за панорама.",898,32);
        using var timer=new System.Windows.Forms.Timer{Interval=16};
        var clock=new Stopwatch();
        int from=0,to=0;
        SoftButton pause=null;
        var play=Btn("Сглоби",()=>Play(0),100,true);
        var expand=Btn("Разглоби",()=>Play(1000),110);
        pause=Btn("Пауза",Stop,86);pause.Enabled=false;
        var hits=new Dictionary<int,Rectangle>();
        float Fraction()=>progress.Value/1000f;
        void Stop(){timer.Stop();clock.Stop();pause.Enabled=false;}
        void Play(int target){
            if(progress.Value==target)progress.Value=1000-target;
            from=progress.Value;to=target;clock.Restart();timer.Start();pause.Enabled=true;
        }
        timer.Tick+=(_,_)=>{
            double t=Math.Min(1,clock.Elapsed.TotalSeconds/(2.8*Math.Abs(to-from)/1000));
            progress.Value=(int)Math.Round(from+(to-from)*t*t*(3-2*t));
            if(t>=1)Stop();
        };
        progress.Scroll+=(_,_)=>Stop();
        progress.ValueChanged+=(_,_)=>{scene.Set(Fraction());percent.Text=Num(progress.Value/10d)+" %";canvas.Invalidate();};
        void Fit(){scene.Fit();zoom=1;pan=default;canvas.Invalidate();}
        bool pending=false;
        void Select(){
            int i=list.SelectedIndex;if(i<0)return;
            for(int j=0;j<3;j++)fields[j].Text=scene.Offsets[i][j].ToString("0.#####",System.Globalization.CultureInfo.InvariantCulture).Replace('.',',');
            pending=false;canvas.Invalidate();
        }
        void Changed(){
            Stop();progress.Value=1000;scene.Set(1);Select();canvas.Invalidate();
        }
        bool SetOffset(){
            var delta=Vector3.Zero;
            for(int j=0;j<3;j++){
                if(!Parse(fields[j].Text,out var v)){fields[j].Focus();fields[j].SelectAll();hint.Text="Въведете число за всяко отместване в мм.";return false;}
                delta[j]=(float)v;
            }
            scene.Offsets[list.SelectedIndex]=delta;Changed();Fit();
            hint.Text="Отместването важи само за разглобения изглед.";
            return true;
        }
        var set=Btn("Задай",()=>SetOffset(),118,true);
        var reset=Btn("На място",()=>{scene.Offsets[list.SelectedIndex]=default;Changed();Fit();},120);
        foreach(var f in fields){
            f.TextChanged+=(_,_)=>pending=true;
            f.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){SetOffset();e.SuppressKeyPress=true;}};
        }
        side.Controls.AddRange([info,set,reset,lines,numbers]);
        lines.CheckedChanged+=(_,_)=>canvas.Invalidate();numbers.CheckedChanged+=(_,_)=>canvas.Invalidate();
        list.SelectedIndexChanged+=(_,_)=>Select();
        list.SelectedIndex=picked>0&&picked<=Parts.Count?picked-1:scene.Anchor;
        Place(bar,Title("Разглобен изглед",202,16),17,10);
        Place(bar,Btn("Автоматично",()=>{scene.Automatic.CopyTo(scene.Offsets,0);Changed();Fit();},135),221,10);
        Place(bar,Btn("Цял изглед",Fit,119),361,10);
        ExplosionOptions Settings()=>new(az,el,lines.Checked,numbers.Checked);
        var pdf=Btn("Монтажен PDF",()=>{
            Stop();
            if(pending&&!SetOffset())return;
            ExportFile("pdf",s=>s.Write(ExplosionPdf(scene,bill,Settings(),Fraction())),dlg," - монтаж");
        },151);
        var cancel=Btn("Отказ",dlg.Close,95);dlg.CancelButton=cancel;
        var apply=ActionButton("Приложи","",116,()=>{Stop();if(!pending||SetOffset())dlg.DialogResult=DialogResult.OK;},true);
        bar.Controls.AddRange([pdf,cancel,apply]);
        Place(bottom,play,14,7);Place(bottom,expand,119,7);Place(bottom,pause,235,7);
        bottom.Controls.AddRange([progress,percent,hint]);
        void Arrange(){
            int w=dlg.ClientSize.Width,h=side.Height;
            apply.Location=new(w-132,10);cancel.Location=new(w-233,10);pdf.Location=new(w-400,10);
            list.Height=Math.Max(65,h-329);info.Location=new(16,h-270);
            for(int j=0;j<3;j++){
                labels[j].Location=new(17,h-234+36*j);fields[j].Location=new(49,h-234+36*j);
            }
            set.Location=new(16,h-123);reset.Location=new(145,h-123);
            lines.Location=new(17,h-73);numbers.Location=new(17,h-41);
            progress.SetBounds(333,16,w-425,32);percent.Location=new(w-81,12);hint.SetBounds(19,48,w-33,32);
        }
        dlg.Resize+=(_,_)=>Arrange();Arrange();
        var color=Color.FromArgb(22,112,162);
        canvas.Render=()=>{
            if(canvas.Width<80||canvas.Height<80)return;
            hits.Clear();canvas.Grid(0,0);
            var (r,d,_,k)=canvas.Basis(scene.Camera,az,el,zoom);
            PointF Map(Vector3 pt){
                var p=(pt-scene.Camera.Center)*k;
                return new(canvas.Width*.5f+pan.X+Vector3.Dot(p,r),canvas.Height*.5f+pan.Y+Vector3.Dot(p,d));
            }
            float t=Fraction();
            canvas.Solid(scene.Frame,az,el,zoom,pan,list.SelectedIndex+1,camera:scene.Camera);
            if(lines.Checked)for(int i=0;i<scene.Centers.Length;i++){
                var a=Map(scene.Centers[i]);var b=Map(scene.Centers[i]+scene.Offsets[i]*t);
                float dx=b.X-a.X,dy=b.Y-a.Y;
                float length=MathF.Sqrt(dx*dx+dy*dy);
                if(length<2)continue;
                int steps=Math.Clamp((int)(length/10),1,500);
                PointF At(float s)=>new(a.X+s*dx,a.Y+s*dy);
                canvas.PathGL(1,color,Enumerable.Range(0,steps).SelectMany(j=>new[]{At((float)j/steps),At((j+.6f)/steps)}),1.6f);
            }
            if(!numbers.Checked)return;
            var order=scene.ByHeight(Map,t);
            for(int sideId=0;sideId<2;sideId++){
                var ids=order.Where(i=>(Map(scene.Centers[i]+scene.Offsets[i]*t).X<canvas.Width/2?0:1)==sideId).ToArray();
                for(int j=0;j<ids.Length;j++){
                    int i=ids[j];var at=Map(scene.Centers[i]+scene.Offsets[i]*t);
                    float x=sideId==0?31:canvas.Width-31,y=(j+.5f)*canvas.Height/ids.Length;
                    var ink=list.SelectedIndex==i?blue:navy;
                    canvas.Line(ink,at,new(x,y));
                    hits[i]=canvas.LabelAt(scene.Numbers[i].ToString(),x,y,ink,Color.White);
                }
            }
        };
        Point? drag=null;
        int moving=-1;
        canvas.MouseDown+=(_,e)=>{
            Stop();canvas.Focus();moving=-1;
            if(e.Button==MouseButtons.Left){
                foreach(var (i,area) in hits)if(area.Contains(e.Location)){list.SelectedIndex=i;return;}
                var (r,d,depth,k)=canvas.Basis(scene.Camera,az,el,zoom);
                var origin=scene.Camera.Center+(r*(e.X-canvas.Width*.5f-pan.X)+d*(e.Y-canvas.Height*.5f-pan.Y))/k;
                if(RayHit(scene.Frame,origin,depth) is {} hit){
                    list.SelectedIndex=hit.Component-1;
                    if(progress.Value==1000)moving=list.SelectedIndex;
                    else hint.Text="За местене на детайл преместете плъзгача на 100%.";
                }
            }
            drag=e.Location;canvas.Capture=true;
        };
        canvas.MouseMove+=(_,e)=>{
            if(drag is not Point p)return;
            int dx=e.X-p.X,dy=e.Y-p.Y;drag=e.Location;
            if(e.Button==MouseButtons.Middle)pan=new(pan.X+dx,pan.Y+dy);
            else if(moving>=0){
                var (r,d,_,k)=canvas.Basis(scene.Camera,az,el,zoom);
                var value=scene.Offsets[moving]+(r*dx+d*dy)/k;
                if(value.Length()<1e8f){scene.Offsets[moving]=value;Changed();}
            }else{az+=dx*.012;el=Math.Clamp(el+dy*.012,-1.55,1.55);}
            canvas.Invalidate();
        };
        canvas.MouseCaptureChanged+=(_,_)=>drag=null;
        canvas.MouseUp+=(_,_)=>{canvas.Capture=false;drag=null;};
        canvas.MouseWheel+=(_,e)=>{
            double next=Math.Clamp(zoom*Math.Pow(1.15,e.Delta/120d),.15,30);
            pan=new(pan.X+(e.X-canvas.Width*.5f-pan.X)*(float)(1-next/zoom),pan.Y+(e.Y-canvas.Height*.5f-pan.Y)*(float)(1-next/zoom));
            zoom=next;canvas.Invalidate();
        };
        if(check!=null){dlg.Opacity=0;dlg.Shown+=(_,_)=>{try{check(dlg);}finally{dlg.Close();}};}
        if(dlg.ShowDialog(this)==DialogResult.OK)SaveExplosion(scene,Settings());
    }
}
