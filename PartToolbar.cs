partial class Contour {
    readonly FlowLayoutPanel partTools=new SidePanel{
        Dock=DockStyle.Top,Height=56,Padding=new Padding(12,5,0,0),BackColor=Color.White,WrapContents=false};
    readonly List<SoftButton> planeButtons=[];
    SoftButton faceTool,addTool,cutTool,parameterTool,isoTool;
    bool? requestedCut;

    void BuildPartTools(){
        partTools.Visible=false;
        partTools.Paint+=(_,e)=>{using var p=new Pen(divider);e.Graphics.DrawLine(p,0,55,partTools.Width,55);};
        void Separator()=>partTools.Controls.Add(new Panel{Width=1,Height=28,BackColor=divider,Margin=new Padding(8,9,8,0)});
        SoftButton Add(string title,int width,Action run,string tip,string glyph=""){
            var button=ActionButton(title,glyph,width,run);
            button.Height=42;button.Margin=new Padding(1,1,1,0);
            help.SetToolTip(button,tip);partTools.Controls.Add(button);
            return button;
        }
        partTools.Controls.Add(Caption("Скица",58,39));
        for(int i=0;i<3;i++){
            int axis=i;
            var button=Add(planeNames[i][..2],48,()=>PrincipalSketch(axis),"Нова скица   ·   "+planeNames[i]);
            button.Quiet=false;planeButtons.Add(button);
        }
        faceTool=Add("Върху лице",123,OnFace,"Изберете плоско лице за нова скица.","\uE70F");
        Separator();
        addTool=Add("Изтегли",122,()=>StartFeature(false),"Добавете материал от скица.");
        addTool.IconId=9;
        cutTool=Add("Изрежи",115,()=>StartFeature(true),"Отнемете материал от съществуващ детайл.");
        cutTool.IconId=10;
        Separator();
        parameterTool=Add("Параметри",130,()=>ParameterDialog(-1),"Параметри и формули","\uE9D9");
        isoTool=Add("Изометрия",127,FitModel,"Върнете началния изглед.","\uE80F");
        Add("",40,KernelInfo,"Геометрично ядро   ·   Open CASCADE","\uE946").AccessibleName="Геометрично ядро";
        FormClosed+=(_,_)=>pullTimer.Dispose();
        pullTimer.Tick+=(_,_)=>UpdatePull();
    }
    void RefreshPartTools(){
        if(Part==null)return;
        bool model=inModel&&!reviewing&&pull==null;
        foreach(var b in planeButtons)b.Enabled=model;
        parameterTool.Enabled=model;
        faceTool.Enabled=model&&picked>0;
        isoTool.Enabled=inModel;
        addTool.Enabled=!reviewing&&pull==null;
        cutTool.Enabled=addTool.Enabled&&StepCount>0;
        addTool.Chosen=requestedCut==false;cutTool.Chosen=requestedCut==true;
        addTool.Invalidate();cutTool.Invalidate();
    }
    void StartFeature(bool cut){
        if(pull!=null||reviewing||cut&&StepCount==0)return;
        view.Focus();
        requestedCut=cut;
        if(!inModel){Extrude(cut);return;}
        if(picked>0){OnFace();return;}
        activeStep=-1;
        Choose(0);
        status.Text="    Изберете равнина или плоско лице за скица   ·   Esc за отказ";
    }
}
