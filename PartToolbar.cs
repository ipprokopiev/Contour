partial class Contour {
    readonly FlowLayoutPanel partTools=new SidePanel{
        Dock=DockStyle.Top,Height=56,Padding=new Padding(12,5,0,0),BackColor=Color.White,WrapContents=false};
    SoftButton sketchTool,finishTool,addTool,cutTool,parameterTool,isoTool,sketchesTool;
    bool choosingPlane;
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
        sketchTool=Add("Нова скица",145,()=>StartSketch(null),"Започнете върху избраното лице или изберете равнина.","\uE70F");
        sketchTool.Quiet=false;
        sketchesTool=Add("Скици",105,()=>{if(Reusing)HideSketches();else ShowSketches();},
            "Покажете запазени скици и изберете контури за нова операция.","\uE7B3");
        finishTool=Add("Завърши скицата",185,CompleteSketch,"Изберете затворени области за 3D операция.","\uE73E");
        finishTool.ForeColor=Color.White;finishTool.BackColor=blue;
        Separator();
        addTool=Add("Изтегли",122,()=>StartFeature(false),"Добавете материал от скица.   ·   E");
        addTool.IconId=9;
        cutTool=Add("Изрежи",115,()=>StartFeature(true),"Отнемете материал от съществуващ детайл.");
        cutTool.IconId=10;
        filletTool=Add("Закръгляне",127,()=>StartRims(false),"Закръгляне на 3D ръбове   ·   F");
        bevelTool=Add("Фаска",92,()=>StartRims(true),"Симетрична фаска");
        formsTool=Add("Операции ▾",116,FeatureMenu,"Преход (Loft), завъртане, кухо тяло, огледално копие и масиви");
        featureTimer.Tick+=(_,_)=>feature?.Update();
        FormClosed+=(_,_)=>featureTimer.Dispose();
        rimTimer.Tick+=(_,_)=>UpdateRims();
        FormClosed+=(_,_)=>rimTimer.Dispose();
        Separator();
        parameterTool=Add("Параметри",130,()=>ParameterDialog(-1),"Параметри и формули","\uE9D9");
        isoTool=Add("Изометрия",127,FitModel,"Върнете началния изглед.","\uE80F");
        Add("",40,KernelInfo,"Геометрично ядро   ·   Open CASCADE","\uE946").AccessibleName="Геометрично ядро";
        FormClosed+=(_,_)=>pullTimer.Dispose();
        pullTimer.Tick+=(_,_)=>UpdatePull();
    }
    void RefreshPartTools(){
        if(Part==null)return;
        partTools.Enabled=feature==null;
        formsTool.Visible=inModel&&pull==null&&rim==null;
        formsTool.Enabled=!reviewing&&(SelectingRegions?SelectedKeys.Length>0:body?.Bodies.Count>0||Part.Steps.Any(IsSourceSketch));
        bool model=inModel&&!reviewing&&pull==null&&!SelectingRegions&&rim==null;
        filletTool.Visible=bevelTool.Visible=inModel&&body?.Bodies.Count>0&&!SelectingRegions&&pull==null;
        filletTool.Enabled=bevelTool.Enabled=model;
        filletTool.Chosen=rim?.Bevel==false;bevelTool.Chosen=rim?.Bevel==true;
        finishTool.Visible=!inModel;
        sketchTool.Visible=inModel;
        sketchesTool.Visible=inModel&&Part.Draft==null&&Part.Steps.Any(s=>s.Import==null);
        sketchesTool.Enabled=model||Reusing&&pull==null;
        sketchesTool.Chosen=Reusing;sketchesTool.Invalidate();
        parameterTool.Enabled=model;
        sketchTool.Enabled=model;
        sketchTool.Chosen=choosingPlane&&requestedCut==null;
        sketchTool.Invalidate();
        isoTool.Enabled=inModel;
        addTool.Enabled=rim==null&&!reviewing&&pull==null&&(!SelectingRegions||SelectedKeys.Length>0);
        cutTool.Enabled=addTool.Enabled&&body?.Bodies.Count>0;
        addTool.Chosen=requestedCut==false&&(addTool.Enabled||pull!=null);
        cutTool.Chosen=requestedCut==true&&(cutTool.Enabled||pull!=null);
        addTool.Invalidate();cutTool.Invalidate();
    }
    void StartFeature(bool cut){
        if(pull!=null||reviewing||cut&&StepCount==0)return;
        if(inModel&&!SelectingRegions){StartSketch(cut);return;}
        if(SelectingRegions&&SelectedKeys.Length==0)return;
        if(!inModel&&(doc.list.Count>1||StepCount==0&&doc.list.Count>0||Part.Editing&&Part.Steps[StepCount].Regions!=null)){
            requestedCut=cut;CompleteSketch();return;
        }
        view.Focus();requestedCut=cut;Extrude(cut);
    }
    void StartSketch(bool? feature){
        if(!inModel||Part==null||reviewing||pull!=null||SelectingRegions)return;
        view.Focus();
        requestedCut=feature;
        if(picked>0){OnFace();return;}
        choosingPlane=true;
        activeStep=-1;
        Choose(0);
        status.Text=body.Planes.Count==0?"    Изберете равнина за скица   ·   Esc за отказ":
            "    Щракнете върху плоско лице или изберете равнина вдясно   ·   Esc за отказ";
    }
    void CancelPlaneChoice(){
        choosingPlane=false;requestedCut=null;Choose(0);
    }
}
