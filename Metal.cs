using Item=System.Collections.Generic.Dictionary<string,double>;
using System.Text.Json;

partial class Contour{
    const string MetalNote="Размерите са на плоския лист. Затворените фигури се изрязват. Вътрешният радиус се задава отделно за всяка сгъвка.";
    void NewMetal(){
        var values=Ask("Нов лист ламарина",["Ширина (мм)","Височина (мм)","Дебелина (мм)"],
            [500,300,1.5],v=>v.All(x=>x>0),MetalNote);
        if(values==null||!CanReplaceSketch())return;
        doc=new(){w=values[0],h=values[1],metal=new(){Thickness=values[2]}};
        revisionPath=null;savedSketch=null;documentName="Нова ламарина";history.Clear();redo.Clear();Open();Fit();
    }
    void ConvertToMetal(){
        var values=Ask("От скица към ламарина",["Дебелина (мм)"],[1.5],v=>v[0]>0,MetalNote);
        if(values==null)return;
        Push();doc.metal=new(){Thickness=values[0]};
        foreach(var o in doc.list.Where(o=>TypeOf(o)==2)){
            // Recognise full-width lines saved before the span field was introduced.
            if(!FullFold(o)){
                if(o["y"]==o["y2"]&&Math.Min(o["x"],o["x2"])==0&&Math.Max(o["x"],o["x2"])==doc.w)
                    PlaceFold(o,true,o["y"]);
                else if(o["x"]==o["x2"]&&Math.Min(o["y"],o["y2"])==0&&Math.Max(o["y"],o["y2"])==doc.h)
                    PlaceFold(o,false,o["x"]);
            }
            if(o["a"]<0){o["direction"]=-1;o["a"]=-o["a"];}
            o.TryAdd("bendRadius",MetalSettings.InitialBendRadius);
        }
        Choose(0);status.Text="    Ламарина   ·   Начертайте сгъвка или отворете 3D изглед.";
    }
    string MetalError(string key,double value){
        if(key=="bendRadius"&&value<=0)return "Вътрешният радиус трябва да е над 0 мм.";
        if(doc.metal==null)return null;
        return key switch{
            "thickness" when value<=0=>"Въведете размер над 0 мм.",
            "kFactor" when value<0||value>1=>"K-факторът е между 0 и 1.",
            "a" when value<0||value>=180=>"Изберете ъгъл от 0° до под 180°.",
            _=>null
        };
    }
    Label bendInfo;
    void UpdateBendInfo(){
        UpdatePressSummary();
        if(bendInfo==null||bendInfo.IsDisposed||doc.metal==null||Selected==null||!FullFold(Selected))return;
        var data=BendData.For(doc.metal,Selected["a"]*Math.PI/180,Selected["bendRadius"]);
        bendInfo.Text=$"Добавка BA   {Num(data.BA)} мм\nПриспадане BD   {data.Deduction}\nИзточник   "+(data.Method=="K"?"K-фактор":"Таблица "+data.Method);
    }
    void MetalControls(Item o,bool locked){
        bendInfo=pressSummary=null;
        if(doc.metal==null){
            if(sel<0){
                var convert=ActionButton("Към ламарина","\uE72A",220,ConvertToMetal,false,false);
                convert.Enabled=!locked;
                right.Controls.Add(convert);
                right.Controls.Add(ActionButton("Към 3D детайл","\uE8B0",220,ConvertToPart,false,false));
            }
            return;
        }
        if(sel<0||FullFold(o))right.Controls.Add(ActionButton("Производствена разгъвка","",220,()=>ProductionView(),false,false));
        if(sel<0)right.Controls.Add(ActionButton("Разкрой на листове","",220,()=>NestDialog(),false,false));
        PressPanel();
        if(sel<0||FullFold(o)){
            var seams=ActionButton("Ъгли и фуги","\uE8B0",220,()=>SeamDialog());
            seams.Enabled=!doc.locked;right.Controls.Add(seams);
        }
        if(sel<0){
            right.Controls.Add(new Label{Text=inModel?"Посочете свободен ръб и натиснете десния бутон → „Нова сгъвка“. С Ctrl добавете още ръбове.":"Изберете сгъвка, за да зададете вътрешния ѝ радиус. K-факторът влияе на дължината на зоната на огъване.",
                Width=219,Height=92,ForeColor=muted,Font=Ui(13)});
            if(!inModel)right.Controls.Add(ActionButton("Добави сгъвка","\uE710",220,()=>Choose(2),true));
            string note=FlatBox()!=null?"Ъглите се изрязват автоматично при пресичане на сгъвките.":"Затворените фигури са изрези. Правите линии са помощни.";
            right.Controls.Add(new Label{Text=note,Width=220,Height=45,Font=Ui(13),ForeColor=muted});
        }else if(FullFold(o)){
            if(o["a"]==180){
                var hem=ActionButton(o["bendRadius"]==0?"Затворен подгъв":$"Отвор   {Num(2*o["bendRadius"])} мм","\uE70F",220,()=>{
                    var values=Ask("Подгъв на 180°",["Отвор (мм)"],[o["bendRadius"]*2],a=>a[0]>=0,"Въведете 0 за затворен подгъв. Разгъвката остава със същия размер.");
                    if(values==null)return;
                    Push();o["bendRadius"]=values[0]/2;Choose(0,sel);
                });
                hem.Enabled=!locked;right.Controls.Add(hem);
            }
            right.Controls.Add(Caption("Посока на огъване",215));
            var buttons=new Surface{Width=220,Height=40};
            for(int j=0;j<2;j++){
                int sign=j==0?1:-1;
                var b=Btn(sign>0?"↑  Нагоре":"↓  Надолу",()=>{
                    if(Locked(o)||BendSign(o)==sign)return;
                    Push();o["direction"]=sign;Choose(0,sel);
                },108);
                b.Left=j*111;b.Enabled=!locked;b.Chosen=BendSign(o)==sign;
                buttons.Controls.Add(b);
            }
            right.Controls.Add(buttons);
            bendInfo=Caption("",220,68);right.Controls.Add(bendInfo);UpdateBendInfo();
        }
    }

    void TestMetal(){
        doc=new(){w=300,h=180,metal=new(){Thickness=2,K=.4}};
        history.Clear();Open();Fit();view.Refresh();
        var plate=BuildMetal();
        if(Math.Abs(plate.FlatArea-54000)>.01||plate.Extent.Z!=2)throw new Exception("Sheet thickness");
        var first=Make(2,new(100,30));
        var second=Make(2,new(100,150));
        doc.list.AddRange([first,second]);
        if(doc.Fields().ContainsKey("bendRadius")||first["bendRadius"]!=2)throw new Exception("Sheet radius");
        Choose(0,0);
        var field=right.Controls.OfType<Surface>().SelectMany(row=>row.Controls.OfType<InputFrame>())
            .Single(f=>f.Field.AccessibleName=="Вътрешен радиус").Field;
        field.Focus();field.Text="4,5";view.Focus();
        if(first["bendRadius"]!=4.5||second["bendRadius"]!=2||SetValue(first,"bendRadius",0)||
           Math.Abs(BuildMetal().Allowance-Math.PI/2*(4.5+2+2*.8))>.0001)
            throw new Exception("Independent fold radii");
        Undo();if(doc.list[0]["bendRadius"]!=2)throw new Exception("Undo bend radius");
        Redo();first=doc.list[0];second=doc.list[1];
        if(first["bendRadius"]!=4.5||second["bendRadius"]!=2)throw new Exception("Redo bend radius");
        first["bendRadius"]=second["bendRadius"]=3;
        var profile=BuildMetal();
        double ba=Math.PI*3.8/2;
        if(Math.Abs(profile.Allowance-2*ba)>.0001||Math.Abs(profile.Extent.Y-(120-ba+10))>.001||
           Math.Abs(profile.Extent.Z-(30-ba/2+5))>.001)throw new Exception("Bent channel");
        if(profile.Map(0,100,0).Z<=profile.Map(90,100,0).Z||
           profile.Map(180,100,0).Z<=profile.Map(90,100,0).Z)throw new Exception("Bend direction");
        second["direction"]=-1;
        if(BuildMetal().Map(180,100,0).Z>=profile.Map(90,100,0).Z)throw new Exception("Reverse bend");
        second["direction"]=1;
        doc.list.Add(Make(1,new(40,90)));
        doc.list.Add(Make(3,new(150,90)));
        if(BuildMetal().FlatArea>=53700)throw new Exception("Through cuts");
        Choose(0,0);SwitchMetalView(true);view.Refresh();
        if(!inModel||!view.Ready||model==null)throw new Exception("Metal rendering: "+metalError);
        PlaceFold(second,false,110);view.Refresh();
        if(model==null||metalError!=null)throw new Exception("Crossed folds: "+metalError);
        PlaceFold(first,false,110);view.Refresh();
        if(model!=null)throw new Exception("Coincident folds");
        PlaceFold(first,false,40);view.Refresh();
        if(model==null||!view.Ready)throw new Exception("Vertical bends");
        SwitchMetalView(false);view.Refresh();
        if(inModel||JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc)).metal.Thickness!=2)
            throw new Exception("Metal persistence");
        TestBox();
        TestWallUI();
        TestRulesUI();
        TestSeamsUI();
        TestProductionUI();
    }

    void TestReturnBox(){
        doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/ReturnBox.cntr1"));
        var m=BuildMetal();
        double width=Math.PI*.5*(2+.4*.8);
        if(Math.Abs(m.Allowance-6*width)>.0001||
           Math.Abs(m.Extent.X-(400-width+5.6))>.001||Math.Abs(m.Extent.Y-(200-width+5.6))>.001||
           Math.Abs(m.Extent.Z-(50-width/2+2.8))>.001)
            throw new Exception($"Return box dimensions {m.Extent}");
        var box=FlatBox();
        if(Math.Abs(Math.Abs(Clipper2Lib.Clipper.Area(box.Boundary(SheetPath())))-m.FlatArea)>.01)
            throw new Exception("Return box flat area");
        for(int i=1;i<=6;i++){
            if(box.Zone(i)==null||!m.Faces.Any(f=>f.BendId==i))throw new Exception("Missing box fold "+i);
        }
        var cut=Make(4,new(6,140));cut["w"]=8;cut["h"]=20;doc.list.Add(cut);
        if(Math.Abs(m.FlatArea-BuildMetal().FlatArea-160)>.01)throw new Exception("Cut across return");
        doc.list.Remove(cut);
        var last=doc.list[^1];doc.list.RemoveAt(5);
        var single=BuildMetal();
        if(Math.Abs(single.Allowance-5*width)>.0001||!single.Faces.Any(f=>f.BendId==5))
            throw new Exception("Single return");
        doc.list.Add(last);
        doc.list.Add(Make(2,new(100,10)));doc.list.Add(Make(2,new(100,290)));
        var all=BuildMetal();
        if(Math.Abs(all.Allowance-8*width)>.0001||
           Math.Abs(Math.Abs(Clipper2Lib.Clipper.Area(FlatBox().Boundary(SheetPath())))-all.FlatArea)>.01||
           all.Faces.Where(f=>f.BendId>0).Select(f=>f.BendId).Distinct().Count()!=8)
            throw new Exception("Four returns");
        doc.list.RemoveRange(6,2);
        var (_,sides)=ActiveFolds();
        var profile=new MetalModel(box.Clip([SheetPath()],false),sides,doc.metal,false,doc.w,box);
        foreach(var x in new[]{0,500}){
            var edge=profile.Map(x,150,0);var lip=profile.Map(x==0?5:495,150,0);
            if(Math.Abs(edge.Z-lip.Z)>.001||edge.Z<40||Math.Abs(edge.X-250)>=Math.Abs(lip.X-250))
                throw new Exception("Return does not turn inward");
        }
        doc.list.Reverse();
        if((BuildMetal().Extent-m.Extent).Length()>.001)throw new Exception("Bend order changed box");
        doc.list[0]["direction"]=-1;
        if(BuildMetal().Extent.X<=m.Extent.X+5)throw new Exception("Outward return");
        doc.list[0]["direction"]=1;
        doc.list[1]["bendRadius"]=3;
        if(Math.Abs(BuildMetal().Allowance-m.Allowance-Math.PI/2)>.0001)throw new Exception("Independent return radius");
        doc.list[1]["bendRadius"]=2;
        PlaceFold(doc.list[1],false,49);
        if(FlatBox()!=null)throw new Exception("Overlapping return zones");
        PlaceFold(doc.list[1],false,10);
        (doc.w,doc.h)=(doc.h,doc.w);
        foreach(var bend in doc.list)PlaceFold(bend,!AlongX(bend),bend[PositionKey(bend)]);
        var rotated=BuildMetal();
        if(Math.Abs(rotated.Extent.Y-m.Extent.X)>.001||Math.Abs(rotated.FlatArea-m.FlatArea)>.01)
            throw new Exception("Rotated return box");
    }

    void TestBox(){
        doc=new(){w=300,h=230,metal=new(){Thickness=2,K=.4}};
        Open();Fit();view.Refresh();
        Point At(int x,int y)=>Point.Round(ScreenPt(x,y));
        foreach(var (start,stop,key,reverse) in new[]{
            (At(150,230),At(150,185),"y",true),(At(0,115),At(45,115),"x",false),
            (At(300,115),At(255,115),"x",true),(At(150,0),At(150,45),"y",false)}){
            Choose(2);PointerDown(start);PointerMove(stop);view.Refresh();view.Capture=false;
            if(Selected==null||PositionKey(Selected)!=key||FromEnd(Selected)!=reverse)
                throw new Exception("Box gesture");
            Selected["bendRadius"]=3;MoveAxis(key,45);
            if(BuildMetal().Extent.Z<46)throw new Exception("Partial box");
        }
        var saved=JsonSerializer.Serialize(doc);
        doc=JsonSerializer.Deserialize<Sheet>(saved);Choose(0);view.Refresh();
        var body=BuildMetal();
        double width=3.8*Math.PI/2;
        if(Math.Abs(body.Allowance-4*width)>.001||Math.Abs(body.Extent.X-(210-width+10))>.001||
           Math.Abs(body.Extent.Y-(140-width+10))>.001||Math.Abs(body.Extent.Z-(45-width/2+5))>.001||
           body.Faces.Where(f=>f.BendId>0).Select(f=>f.BendId).Distinct().Count()!=4)
            throw new Exception("Box extent");
        var blank=FlatBox().Boundary(SheetPath());
        if(Math.Abs(Math.Abs(Clipper2Lib.Clipper.Area(blank))-body.FlatArea)>.01||
           body.FlatArea>=doc.w*doc.h-4*40*40||body.FlatArea<=doc.w*doc.h-4*50*50)
            throw new Exception("Box corner relief");
        foreach(var fold in doc.list){
            var ends=Geometry(fold);
            double len=Math.Sqrt(Dist2(ends[0],ends[1]))/scale;
            if(Math.Abs(len-(AlongX(fold)?210:140))>5)throw new Exception("Bend line crosses another flange");
        }
        var cut=Make(4,new(35,90));cut["w"]=60;cut["h"]=15;doc.list.Add(cut);
        if(Math.Abs(BuildMetal().FlatArea-body.FlatArea+900)>.01)throw new Exception("Cut across box bend");
        doc.list.Remove(cut);
        SetValue(doc.Fields(),"h",250);
        if(doc.list[0]["y"]!=205||doc.list[3]["y"]!=45||Math.Abs(BuildMetal().Extent.Y-body.Extent.Y-20)>.001)
            throw new Exception("Resize box");
        Undo();
        if(JsonSerializer.Serialize(doc)!=saved)throw new Exception("Undo box resize");
        doc.list[0]["direction"]=-1;
        if(BuildMetal().Extent.Z<90)throw new Exception("Reverse box wall");
        doc.list[0]["direction"]=1;
        PlaceFold(doc.list[0],true,48);
        SwitchMetalView(true);view.Refresh();
        if(model!=null||metalError==null)throw new Exception("Overlapping bend zones");
        SwitchMetalView(false);
    }
}
