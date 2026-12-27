using System.Numerics;
using System.Text.Json;
using FreeEdge=MetalModel.FreeEdge;

partial class Contour {
    enum BendPlacement { Outside,Centered,Inside }
    // Length is the straight portion beyond the outer tangency line.
    // Placement determines how much of the neutral arc uses existing material.
    (Sheet Sheet,MetalModel Mesh,Vector3 Shift) AddFlanges(MetalModel source,HashSet<int> sides,
        double length,double angle,double radius,int sign,BendPlacement placement){
        if(doc.locked)throw new InvalidOperationException("Първо отключете листа.");
        if(!double.IsFinite(length)||length<.001||length>1e8)
            throw new InvalidOperationException("Задайте дължина поне 0,001 мм.");
        if(!(angle>0&&angle<=180))throw new InvalidOperationException("Ъгълът трябва да е между 0° и 180°.");
        if(!(radius>=0&&radius<=1e8)||angle<180&&radius==0)throw new InvalidOperationException("Вътрешният радиус трябва да е над 0 мм.");
        if(sides.Count==0||sides.Any(i=>!source.FreeEdges.Any(e=>e.Side==i)))
            throw new InvalidOperationException("Изберете свободен ръб.");
        var m=doc.metal;
        double width=new MetalModel.Bend(0,angle*Math.PI/180,radius,0).Width(m);
        if(width<=0)throw new InvalidOperationException("Задайте K над 0 или измерена добавка BA за подгъва.");
        double inside=placement switch{BendPlacement.Inside=>width,BendPlacement.Centered=>width/2,_=>0};
        double growth=length+(width-inside);
        double Grow(int side)=>sides.Contains(side)?growth:0;
        double dx=Grow(3),dy=Grow(1);
        foreach(var axis in new[]{true,false}){
            int low=axis?1:3;
            if(!sides.Contains(low)&&!sides.Contains(low+1))continue;
            double limit=axis?doc.h:doc.w;
            foreach(var o in doc.list.Where(o=>FullFold(o)&&AlongX(o)==axis&&o["a"]!=0)){
                double pos=o[PositionKey(o)];
                double half=BendData.For(m,o["a"]*Math.PI/180,o["bendRadius"]).BA/2;
                if(sides.Contains(low)&&pos-half<=inside||sides.Contains(low+1)&&limit-pos-half<=inside)
                    throw new InvalidOperationException("Зоната достига съседна сгъвка. Намалете радиуса или изберете „Отвън“.");
            }
        }
        var original=doc;
        try{
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(original));
            doc.h+=dy+Grow(2);doc.w+=dx+Grow(4);
            foreach(var o in doc.list){
                if(FullFold(o)){
                    bool y=AlongX(o);
                    if(Locked(o)&&sides.Contains((y?1:3)+(FromEnd(o)?1:0)))
                        throw new InvalidOperationException("Отключете сгъвката, измерена от този ръб.");
                    PlaceFold(o,y,o[PositionKey(o)]+(y?dy:dx));
                }else if(dx>0||dy>0){
                    if(Locked(o))throw new InvalidOperationException("Отключете елементите, чиито координати се променят.");
                    ShiftBy(o,true,dx);ShiftBy(o,false,dy);
                }
            }
            foreach(int side in sides.Order()){
                bool y=side<=2,high=side is 2 or 4;
                var fold=Make(2,default);
                fold["a"]=angle;fold["direction"]=sign;fold["bendRadius"]=radius;fold["fromEnd"]=high?1:0;
                double offset=length+width/2;
                PlaceFold(fold,y,high?(y?doc.h:doc.w)-offset:offset);
                doc.list.Add(fold);
            }
            // Hold the original base horizontal even when a flange is longer than the base.
            var (h,v)=ActiveFolds();
            double Anchor(List<MetalModel.Bend> bends,double center,double limit){
                double lo=0,hi=limit;
                foreach(var b in bends){
                    bool low=b.Index>original.list.Count?!FromEnd(doc.list[b.Index-1]):b.Offset<center;
                    if(low)lo=Math.Max(lo,b.Offset+b.Width(m)/2);
                    else hi=Math.Min(hi,b.Offset-b.Width(m)/2);
                }
                if(hi-lo<.001)throw new InvalidOperationException("Няма място за сгъвката. Намалете радиуса или изберете „Отвън“.");
                return (lo+hi)/2;
            }
            doc.metal.FloorX=v.Count==0?null:Anchor(v,source.FloorX+dx,doc.w);
            doc.metal.FloorY=h.Count==0?null:Anchor(h,source.FloorY+dy,doc.h);
            var mesh=BuildMetal();
            if(sides.Any(i=>!mesh.FreeEdges.Any(e=>e.Side==i))||
                Enumerable.Range(original.list.Count+1,sides.Count).Any(id=>!mesh.Faces.Any(f=>f.BendId==id)))
                throw new InvalidOperationException("Не остава материал за сгъвката.");
            return (doc,mesh,new((float)dx,(float)dy,0));
        }finally{doc=original;}
    }

    void BeginFlange(FreeEdge edge,bool hem=false){
        extension=new(edge){Sides=[edge.Side],Hem=hem};
        Choose(0);
        status.Text="    Влачете стрелката   ·   Ctrl + щракване за още ръбове   ·   Enter за прилагане   ·   Esc за отказ";
    }
    void ToggleFlange(int side){
        var s=extension;
        if(s.Sides.Contains(side)){
            if(s.Sides.Count==1)return;
            s.Sides.Remove(side);
        }else s.Sides.Add(side);
        s.Edge=model.FreeEdges.First(e=>e.Side==(s.Sides.Contains(side)?side:s.Sides.First()));
        foreach(var (id,button) in s.SideButtons){button.Chosen=s.Sides.Contains(id);button.Invalidate();}
        PreviewExtension();
    }
    void FlangeInspector(WallEdit s){
        right.Controls.Add(Title(s.Hem?"Подгъв на 180°":"Нова сгъвка",220,15));
        right.Controls.Add(Caption("Ръбове на разгъвката",218));
        var panel=new Surface{Width=220,Height=78};
        foreach(var (id,name) in new[]{(1,"Горе"),(2,"Долу"),(3,"Ляво"),(4,"Дясно")}){
            var b=Btn(name,()=>ToggleFlange(id),107);
            b.Left=(id-1)%2*110;b.Top=(id-1)/2*39;b.Chosen=s.Sides.Contains(id);
            b.Enabled=model.FreeEdges.Any(e=>e.Side==id);
            panel.Controls.Add(b);s.SideButtons[id]=b;
        }
        right.Controls.Add(panel);
        InputFrame Field(string title,double value){
            right.Controls.Add(Caption(title,218));
            var frame=new InputFrame(new(){Text=Num(value)},title,215);
            frame.Field.TextChanged+=(_,_)=>PreviewExtension();
            right.Controls.Add(frame);return frame;
        }
        s.Frame=Field("Права дължина (мм)",s.Hem?12:30);s.Field=s.Frame.Field;
        if(s.Hem){
            var kind=new ComboBox{Width=215,DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui(14),AccessibleName="Вид подгъв"};
            kind.Items.AddRange(["Затворен","Отворен"]);kind.SelectedIndex=0;
            right.Controls.Add(kind);
            s.Radius=Field("Отвор между слоевете (мм)",0);s.Radius.Enabled=false;
            kind.SelectedIndexChanged+=(_,_)=>{
                s.Radius.Enabled=kind.SelectedIndex==1;
                s.Radius.Field.Text=s.Radius.Enabled?Num(Math.Max(.01,doc.metal.Thickness)):"0";
                PreviewExtension();
            };
        }else{
            s.Angle=Field("Ъгъл (°)",90);s.Radius=Field("Вътрешен радиус (мм)",MetalSettings.InitialBendRadius);
        }
        var row=new Surface{Width=220,Height=40};
        void Direction(int sign){
            s.Sign=sign;
            foreach(SoftButton b in row.Controls){b.Chosen=(int)b.Tag==sign;b.Invalidate();}
            PreviewExtension();
        }
        s.SetSign=Direction;
        foreach(int sign in new[]{1,-1}){
            var b=Btn(sign==1?"↑  Нагоре":"↓  Надолу",()=>Direction(sign),107);
            b.Tag=sign;b.Left=sign==1?0:110;b.Chosen=sign==1;row.Controls.Add(b);
        }
        right.Controls.Add(row);
        right.Controls.Add(Caption("Зона спрямо стария ръб",218));
        var position=new ComboBox{Width=215,DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui(14)};
        position.Items.AddRange(["Отвън","По средата","Отвътре"]);position.SelectedIndex=0;
        position.SelectedIndexChanged+=(_,_)=>{s.Placement=(BendPlacement)position.SelectedIndex;PreviewExtension();};
        right.Controls.Add(position);
        s.Note=Caption("",217,60);s.Note.Font=Ui(13);right.Controls.Add(s.Note);
        s.Apply=ActionButton("Приложи","\uE73E",218,()=>EndExtension(true),true);
        right.Controls.Add(s.Apply);
        right.Controls.Add(ActionButton("Отказ","\uE711",218,()=>EndExtension(false)));
        PreviewExtension();
    }
}
