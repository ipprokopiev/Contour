using System.Drawing.Drawing2D;

partial class Contour {
    readonly Surface timeline=new(){Dock=DockStyle.Bottom,Height=66,BackColor=Color.White,Visible=false};
    readonly Surface stages=new(){BackColor=Color.White};
    SoftButton firstStage,previousStage,nextStage,lastStage,pageBack,pageForward;
    int firstTile;
    bool timelineReady;
    int StageIndex=>activeStep>=0?activeStep:Part.Steps.Count-1;
    int PageSize=>Math.Max(1,stages.Width/54);
    bool HasTimeline=>inModel&&Part is {Draft:null,Steps.Count:>0}&&Parts==null&&body?.MeshOnly==false&&
        inspection==null&&!choosingPlane&&!SelectingRegions&&feature==null&&rim==null&&pull==null;

    sealed class StageTile(PartStep step,Action preview,Action edit):BrowserRow(preview,edit){
        public bool Future;
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.White);
            var bounds=new Rectangle(1,1,Width-3,Height-3);
            using var brush=new SolidBrush(Pressed?Color.FromArgb(201,223,251):Chosen?Color.FromArgb(222,237,255):Hovered?secondary:Color.White);
            g.FillRoundedRectangle(brush,bounds,new Size(10,10));
            if(Chosen||Focused&&ShowFocusCues){
                using var border=new Pen(blue,1.5f);
                g.DrawRoundedRectangle(border,bounds,new Size(10,10));
            }
            var ink=Future||step.Suppressed?Color.FromArgb(143,152,166):Chosen?blue:navy;
            int icon=step.Treatment is {} t?t.Bevel?8:7:step.Import!=null||step.Form!=null?-1:step.Inward?10:9;
            if(icon>=0)DrawTool(g,icon,ink,(Width-23)/2,6,23);
            else SymbolAt(g,step.Form?.Kind switch{
                "Revolve"=>"\uE7AD","Shell"=>"\uE740","Mirror"=>"\uE8AB","Linear"=>"\uE80A","Circular"=>"\uE895",_=>"\uE8B5"
            },new Rectangle(0,4,Width,27),ink,20);
            if(step.Suppressed)g.DrawLine(Pens.Gray,13,28,37,5);
            TextRenderer.DrawText(g,"D"+step.Id,Font,new Rectangle(0,30,Width,21),ink,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
    }
    void BuildTimeline(){
        SoftButton Button(int x,string symbol,string hint,Action run,int width=34){
            var b=ActionButton("",symbol,width,run);
            b.Bounds=new(x,14,width,38);b.AccessibleName=hint;
            help.SetToolTip(b,hint);timeline.Controls.Add(b);return b;
        }
        firstStage=Button(4,"","Първа операция",()=>PreviewStage(0));
        firstStage.IconId=15;
        previousStage=Button(38,"\uE76B","Предишна операция",()=>PreviewStage(StageIndex-1));
        nextStage=Button(72,"\uE76C","Следваща операция",()=>PreviewStage(StageIndex+1));
        lastStage=Button(106,"","Целият детайл (Esc)",()=>PreviewStage(-1));
        lastStage.IconId=16;
        timeline.Controls.Add(new Panel{BackColor=divider,Bounds=new(144,13,1,40)});
        pageBack=Button(148,"\uE76B","Предишна страница",()=>ShowStages(firstTile-PageSize),28);
        pageForward=Button(0,"\uE76C","Следваща страница",()=>ShowStages(firstTile+PageSize),28);
        timeline.Controls.Add(stages);
        timeline.Paint+=(_,e)=>e.Graphics.DrawLine(Pens.LightSteelBlue,0,0,timeline.Width,0);
        timeline.Resize+=(_,_)=>{if(timelineReady&&timeline.Visible&&HasTimeline)RefreshTimeline();};
        timelineReady=true;
    }
    void PreviewStage(int index){
        if(!HasTimeline||index< -1||index>=Part.Steps.Count)return;
        try{
            view.Focus();
            SelectOperation(index,index>=0&&index<Part.Steps.Count-1);
            if(reviewing)status.Text=$"    Преглед до D{Part.Steps[index].Id}   ·   Esc за целия детайл";
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
    }
    void RefreshTimeline(){
        if(!timelineReady)return;
        if(!HasTimeline){timeline.Hide();Clear(stages);firstTile=0;return;}
        timeline.Show();
        pageForward.Left=timeline.Width-31;
        stages.Bounds=new(177,5,Math.Max(54,timeline.Width-209),56);
        int current=StageIndex;
        firstStage.Enabled=previousStage.Enabled=current>0;
        nextStage.Enabled=current<Part.Steps.Count-1;
        lastStage.Enabled=activeStep>=0;
        if(current<firstTile||current>=firstTile+PageSize)firstTile=Math.Max(0,current-PageSize/2);
        ShowStages(firstTile);
    }
    void ShowStages(int start){
        int count=Part.Steps.Count;
        firstTile=Math.Clamp(start,0,Math.Max(0,count-PageSize));
        pageBack.Visible=pageForward.Visible=count>PageSize;
        pageBack.Enabled=firstTile>0;pageForward.Enabled=firstTile+PageSize<count;
        stages.SuspendLayout();Clear(stages);
        for(int n=firstTile;n<Math.Min(count,firstTile+PageSize);n++){
            int i=n;var step=Part.Steps[i];
            string title=$"D{step.Id} · {OperationName(step)}"+(step.Suppressed?" · Потисната":"");
            void Edit()=>EditOperation(i);
            var tile=new StageTile(step,()=>PreviewStage(i),Edit){
                Bounds=new((n-firstTile)*54,0,52,55),Font=Ui(12,true),Cursor=Cursors.Hand,
                Name="stage"+step.Id,Chosen=i==StageIndex,Future=reviewing&&i>activeStep,AccessibleName=title
            };
            help.SetToolTip(tile,title+"\nЩракнете за преглед · двойно щракване за редакция");
            var actions=new List<(string,Action)>{("Преглед до тук",()=>PreviewStage(i)),("Избери в историята",()=>SelectOperation(i))};
            if(!step.Suppressed&&step.Import==null){
                actions.Add(("Редактирай операцията",Edit));
                if(step.Form==null&&step.Treatment==null){
                    int source=step.SketchSource==0?step.Id:step.SketchSource;
                    actions.Add(($"Редактирай скица D{source}",()=>{SelectOperation(-1);EditSourceSketch(source);}));
                }
            }
            actions.Add(("Преименувай",()=>RenameOperation(i)));
            actions.Add(("Целият детайл",()=>PreviewStage(-1)));
            BrowserMenu(tile,actions.ToArray());stages.Controls.Add(tile);
        }
        stages.ResumeLayout();
    }
}
