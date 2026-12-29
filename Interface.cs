using System.Drawing.Drawing2D;

class Surface:Panel {
    public Surface(){DoubleBuffered=true;}
}
class SidePanel:FlowLayoutPanel {
    public SidePanel(){DoubleBuffered=true;}
}
partial class Contour {
    static readonly Color muted=Color.FromArgb(86,99,117),divider=Color.FromArgb(222,227,234),
        secondary=Color.FromArgb(247,248,251),warning=Color.FromArgb(184,40,44);
    static Font Ui(float size,bool strong=false)=>new(strong?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Dictionary<int,SoftButton> tools=new();
    readonly ToolTip help=new(){InitialDelay=450,ReshowDelay=150};
    SoftButton undoButton,fitButton,saveButton,modesButton,pdfButton,commands,draftButton;
    Label zoomValue,position,documentTitle;
    string documentName="Нова скица";
    static SoftButton ActionButton(string text,string symbol,int width,Action run,bool primary=false,bool quiet=true){
        var b=Btn(text,run,width);
        b.Symbol=symbol;b.Font=Ui(14,true);b.Quiet=quiet&&!primary;
        if(primary){b.BackColor=blue;b.ForeColor=Color.White;}
        return b;
    }
    static Label Caption(string text,int w,int h=28)=>new(){Text=text,Width=w,Height=h,ForeColor=muted,Font=Ui(13,true),TextAlign=ContentAlignment.MiddleLeft};
    static Panel Rule(int width)=>new(){Width=width,Height=1,BackColor=divider,Margin=new Padding(5,9,5,9)};
    Panel Header(){
        var bar=new Surface{Dock=DockStyle.Top,Height=62,BackColor=Color.White};
        bar.Paint+=(_,e)=>{
            WelcomeArt.Brand(e.Graphics,Icon,20,13);
            using var p=new Pen(divider);e.Graphics.DrawLine(p,0,bar.Height-1,bar.Width,bar.Height-1);
        };
        return bar;
    }
    void ShowHome(){
        editor.Hide();home.SuspendLayout();Clear(home);home.BackColor=Color.FromArgb(244,247,251);
        var menu=new Surface{Height=515,BackColor=home.BackColor};
        var bar=Header();
        var recent=RecentPanel();
        var load=ActionButton("Отвори файл","\uE8E5",158,LoadFile,false,false);
        help.SetToolTip(load,"Отвори скица  ·  Ctrl+O");
        bar.Controls.Add(load);
        void PlaceOpen()=>load.Location=new Point(bar.Width-load.Width-18,11);
        bar.Resize+=(_,_)=>PlaceOpen();
        AddUpdateControls(bar,load);
        var heading=Title("Изберете режим",500,24);heading.Font=Ui(32,true);heading.Bounds=new Rectangle(4,0,440,53);
        var resume=ActionButton("Продължи скицата","\uE72A",207,Open,true);
        resume.Visible=started;
        menu.Controls.AddRange([heading,resume]);
        string[] modes=["2D скица","Ламарина","3D детайл","Сглобка"];
        var cards=new SoftButton[4];
        for(int i=0;i<4;i++){
            var card=Btn(modes[i],i==3?NewAssembly:i==2?NewPart:i==1?NewMetal:New);card.Card=i;
            card.AccessibleName=i==2?"Нов 3D детайл":"Нова "+modes[i];
            cards[i]=card;menu.Controls.Add(card);
        }
        void LayoutMenu(){
            int panelWidth=Math.Clamp(home.ClientSize.Width/4,240,312);
            recent.Bounds=new Rectangle(home.ClientSize.Width-panelWidth,bar.Height,panelWidth,Math.Max(1,home.ClientSize.Height-bar.Height));
            int available=home.ClientSize.Width-panelWidth;
            int width=Math.Clamp(available-46,640,988);
            int hero=Math.Clamp(home.ClientSize.Height-335,232,308);
            int height=hero+194;
            menu.Bounds=new Rectangle((available-width)/2,Math.Max(68,62+(home.Height-62-height)*2/5),width,height);
            resume.Location=new Point(width-resume.Width-2,7);
            cards[0].Bounds=new Rectangle(0,68,width,hero);
            int cw=(width-24)/3;
            for(int i=1;i<4;i++)cards[i].Bounds=new Rectangle((i-1)*(cw+12),hero+80,cw,110);
        }
        void ResizeHome(object sender,EventArgs args)=>LayoutMenu();
        home.Resize+=ResizeHome;menu.Disposed+=(_,_)=>home.Resize-=ResizeHome;
        home.Controls.AddRange([menu,bar,recent]);home.Show();home.ResumeLayout(true);
        LayoutMenu();PlaceOpen();
        if(started)resume.Focus();else cards[0].Focus();
    }
    void BuildEditor(){
        view.Appearance=StyleFor;
        var bar=Header();
        var modes=modesButton=ActionButton("Режими","\uE80F",110,ShowHome);
        modes.Location=new Point(169,11);
        documentTitle=Title(documentName,240);documentTitle.Font=Ui(15,true);documentTitle.AutoEllipsis=true;
        documentTitle.TextAlign=ContentAlignment.MiddleCenter;
        undoButton=ActionButton("Отмени","\uE7A7",107,Undo);
        var fit=fitButton=ActionButton("Цял лист","\uE9A6",112,Fit);
        var save=saveButton=ActionButton("Запази","\uE74E",119,Save,true);
        pdfButton=ActionButton("PDF","\uE8A5",85,ExportDrawing);
        help.SetToolTip(pdfButton,"Технически чертеж в PDF  ·  Ctrl+P");
        help.SetToolTip(fit,"Побери целия лист  ·  Home");help.SetToolTip(save,"Запази файл  ·  Ctrl+S");
        help.SetToolTip(undoButton,"Отмени последното действие  ·  Ctrl+Z");
        draftButton=ActionButton("Чертеж","",90,()=>DraftEditor(),false,false);
        help.SetToolTip(draftButton,"Технически чертежи и размери");
        bar.Controls.AddRange([modes,documentTitle,undoButton,fit,save,pdfButton,draftButton]);
        exchangeButton=ActionButton("Обмен ▾","",95,ExchangeMenu,false,false);
        help.SetToolTip(exchangeButton,"Импорт и експорт на STEP, STL и DXF");
        bar.Controls.Add(exchangeButton);
        flatButton=ActionButton("Разгъвка","",105,()=>SwitchMetalView(false));
        modelButton=ActionButton("3D изглед","",105,()=>SwitchMetalView(true));
        bar.Controls.AddRange([flatButton,modelButton]);
        flatButton.Visible=modelButton.Visible=false;
        bar.Paint+=(_,e)=>{using var p=new Pen(divider);e.Graphics.DrawLine(p,159,18,159,43);};
        void LayoutBar(){
            bool compact=bar.Width<1155&&pdfButton.Visible;
            save.Width=compact?43:119;save.Text=compact?"":"Запази";
            undoButton.Width=compact?43:107;undoButton.Text=compact?"":"Отмени";
            pdfButton.Width=compact?43:85;pdfButton.Text=compact?"":"PDF";
            save.Location=new Point(bar.Width-18-save.Width,11);fit.Location=new Point(save.Left-118,11);undoButton.Location=new Point(fit.Left-undoButton.Width-1,11);
            pdfButton.Location=new Point(undoButton.Left-pdfButton.Width-1,11);
            draftButton.Location=new(pdfButton.Left-91,11);
            int limit=pdfButton.Visible?draftButton.Left:undoButton.Left;
            exchangeButton.Location=new(limit-97,11);limit-=97;
            int space=Math.Max(0,limit-modes.Right-12);
            int w=Math.Min(space,320);
            documentTitle.Bounds=new Rectangle(Math.Max(modes.Right+6,Math.Min(limit-w-6,(bar.Width-w)/2)),9,w,42);
            flatButton.Location=new Point(documentTitle.Left+w/2-106,11);
            modelButton.Location=new Point(flatButton.Right+2,11);
        }
        pdfButton.VisibleChanged+=(_,_)=>LayoutBar();
        bar.Resize+=(_,_)=>LayoutBar();
        var foot=new Surface{Dock=DockStyle.Bottom,Height=40,BackColor=Color.White};
        status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.ForeColor=muted;status.Font=Ui(13);
        position=Caption("",180,40);position.Dock=DockStyle.Right;position.TextAlign=ContentAlignment.MiddleCenter;
        zoomValue=Caption("100 %",65,40);zoomValue.Dock=DockStyle.Right;zoomValue.TextAlign=ContentAlignment.MiddleCenter;zoomValue.ForeColor=navy;
        SoftButton ZoomButton(int sign){
            var b=ActionButton("",sign>0?"\uE710":"\uE738",42,()=>ZoomAt(new(view.Width/2,view.Height/2),sign*120));
            b.Dock=DockStyle.Right;b.AccessibleName=sign>0?"Приближи":"Отдалечи";help.SetToolTip(b,b.AccessibleName);return b;
        }
        commands=ActionButton("S  ·  Команди","",116,ShowCommands);
        commands.Dock=DockStyle.Right;help.SetToolTip(commands,"Бързи команди за текущия режим   ·   S");
        inspectButton=ActionButton("Проверка ▾","",116,InspectionMenu);
        inspectButton.Dock=DockStyle.Right;help.SetToolTip(inspectButton,"Измерване   ·   I");
        modelFilter=ActionButton("Всичко ▾","\uE71C",171,FilterMenu);
        modelFilter.Dock=DockStyle.Left;modelFilter.Visible=false;
        InitFreedom();
        InitFavorites();
        foot.Controls.AddRange([status,modelFilter,freedomButton,position,inspectButton,commands,starButton,ZoomButton(-1),zoomValue,ZoomButton(1)]);
        editor.Controls.AddRange([view,timeline,left,right,partTools,favoriteBar,foot,bar]);Controls.AddRange([editor,home]);LayoutBar();
        BuildTimeline();
        BuildPartTools();
        left.BackColor=secondary;
        left.Controls.Add(Caption("  Инструменти",165,32));
        void AddTool(int i,string hint){
            var b=Btn(names[i],()=>{if(inModel)SwitchMetalView(false);Choose(i);},169);tools.Add(i,b);
            b.IconId=i;b.Quiet=true;b.Height=40;b.Margin=new Padding(1,1,1,1);
            b.MouseMove+=(_,e)=>{if(i>0&&e.Button==MouseButtons.Left&&!b.ClientRectangle.Contains(e.Location))b.DoDragDrop(i,DragDropEffects.Copy);};
            var shortcut=SketchKey(i);
            help.SetToolTip(b,shortcut==Keys.None?hint:hint+"   ·   "+shortcut);left.Controls.Add(b);
        }
        AddTool(0,"Изберете или преместете елемент.");
        sketchFilter=ActionButton("Всичко ▾","\uE71C",169,FilterMenu);
        sketchFilter.Margin=new Padding(1,0,1,1);left.Controls.Add(sketchFilter);
        left.Controls.Add(Rule(154));
        AddTool(1,"Щракнете за кръг или влачете от центъра, за да зададете диаметъра.");
        AddTool(2,"Влачете от ръба навътре. Първото движение фиксира оста и ръба за измерване.");
        // Type 3 remains reserved for slots in existing documents.
        AddTool(4,"Влачете между два ъгъла. Синята точка прихваща връх или център на кръг.");
        AddTool(5,"Влачете от центъра. Броят страни се променя вдясно.");
        AddTool(6,"Влачете между началната и крайната точка.");
        extraButton=ActionButton("Още инструменти ▾","",168,ExtraMenu,false,false);
        extraButton.Margin=new Padding(1,2,1,1);left.Controls.Add(extraButton);
        left.Controls.Add(Rule(154));
        AddTool(7,"Изберете един или няколко ъгъла за закръгляне.");
        AddTool(8,"Изберете един или няколко ъгъла за фаска.");
        view.MouseMove+=(_,e)=>{
            if(inModel||scale<=0)return;
            var p=World(e.Location);
            position.Text=$"X {Num(p.X)}    Y {Num(p.Y)} мм";
        };
        view.MouseLeave+=(_,_)=>position.Text="";
        FormClosed+=(_,_)=>help.Dispose();
    }
    void RefreshHeader(){
        commands.Enabled=pull==null&&rim==null&&feature==null&&extension==null&&jointMode==null;
        inspectButton.Enabled=commands.Enabled&&!SelectingRegions&&!choosingPlane&&!reviewing&&(!inModel||Part==null||body?.Faces.Count>0);
        inspectButton.Chosen=inspection!=null;inspectButton.Invalidate();
        commands.Enabled&=inspection==null;
        starButton.Enabled=favoriteBar.Enabled=commands.Enabled;
        if(doc.metal==null&&Part==null)inModel=false;
        freedomButton.Visible=!inModel;
        RefreshFilter();
        RefreshTimeline();
        PlaceViewBar();
        partTools.Visible=Part!=null&&body?.MeshOnly!=true;left.Visible=Part==null||!inModel;
        exchangeButton.Enabled=pull==null&&rim==null&&feature==null&&extension==null&&!reviewing&&!SelectingRegions;
        RefreshPartTools();
        tools[2].Visible=Part==null;
        fitButton.Text=Parts!=null?"Сглобка":Part==null?"Цял лист":inModel?"Детайл":"Рамка";
        flatButton.Visible=modelButton.Visible=doc.metal!=null;
        pdfButton.Visible=doc.metal!=null||Part!=null&&inModel&&(Parts!=null||body?.MeshOnly!=true);
        pdfButton.Enabled=CanExportDrawing;
        documentTitle.Visible=doc.metal==null;
        flatButton.Chosen=!inModel;modelButton.Chosen=inModel;
        flatButton.Invalidate();modelButton.Invalidate();
        left.Enabled=flatButton.Enabled=modelButton.Enabled=extension==null;
        modesButton.Enabled=saveButton.Enabled=pull==null&&extension==null;
        undoButton.Enabled=pull==null&&extension==null&&history.Count>0;
        if(inspection!=null){
            left.Enabled=partTools.Enabled=undoButton.Enabled=exchangeButton.Enabled=false;
        }
        if(jointMode!=null)exchangeButton.Enabled=modesButton.Enabled=saveButton.Enabled=undoButton.Enabled=false;
        if(rim!=null||feature!=null)pdfButton.Enabled=modesButton.Enabled=saveButton.Enabled=undoButton.Enabled=false;
        draftButton.Visible=pdfButton.Visible;
        draftButton.Enabled=pdfButton.Enabled&&jointMode==null;
        documentTitle.Text=Part==null||Parts!=null?documentName:inModel?"3D детайл":"Скица  ·  "+Part.Draft.Name;
        zoomValue.Text=Num((inModel?modelZoom:zoom)*100)+" %";
    }
    void ElementList(){
        right.Controls.Add(Rule(216));
        var heading=Caption($" Елементи   ·   {doc.list.Count}",180,36);
        right.Controls.Add(LockRow(heading,null));
        if(doc.list.Count==0){
            right.Controls.Add(new Label{Text="Изберете инструмент отляво и го поставете върху листа.",Font=Ui(14),ForeColor=muted,Width=218,Height=62,Padding=new Padding(4,4,0,0)});
        }
        for(int j=0;j<doc.list.Count;j++){
            int i=j,t=(int)doc.list[i]["t"];
            var row=Btn(ShapeName(doc.list[i])+" "+(i+1),()=>{
                if(!inModel&&AdditiveSelection)ToggleMark(i);else Choose(0,i);
            },180);
            help.SetToolTip(row,"Ctrl или Shift + щракване за групов избор.");
            row.Chosen=Marked(i);row.Quiet=true;row.IconId=t;row.Height=36;row.Margin=new Padding(2,0,2,0);
            if(t==9){row.IconId=-1;row.Symbol="\uE70F";}
            if(doc.list[i].GetValueOrDefault("guide")==1)row.ForeColor=muted;
            row.Enabled=AcceptItem(doc.list[i]);
            right.Controls.Add(LockRow(row,i));
        }
    }
}
