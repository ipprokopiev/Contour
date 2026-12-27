using Clipper2Lib;
using System.Drawing.Drawing2D;

record Seam(string Shape,double Size,string Joint,double Gap,double? SizeY=null){
    public void Validate(){
        if(Shape is not ("Auto" or "Rect" or "Round" or "Bevel")||
           Joint is not ("Auto" or "X" or "Y" or "Weld")||!(Gap>=0&&Gap<=1e8)||
           !(Size>=0&&Size<=1e8)||Shape!="Auto"&&Size<.001||SizeY is <.001 or >1e8)
            throw new InvalidOperationException("Проверете размера на освобождаването и фугата.");
    }
    public PathD Cut(double x,double y){
        double r=Size;
        double h=SizeY??r;
        if(Shape=="Rect")return [new(x-r,y-h),new(x+r,y-h),new(x+r,y+h),new(x-r,y+h)];
        int count=Shape=="Round"?96:4;
        return new(Enumerable.Range(0,count).Select(i=>new PointD(x+r*Math.Cos(i*Math.Tau/count),y+r*Math.Sin(i*Math.Tau/count))));
    }
}

partial class Contour {
    Seam[] ChangeSeams(int index,Seam value,Seam[] previous){
        value?.Validate();
        var result=Enumerable.Range(0,4).Select(i=>index<0||index==i?value:previous?[i]).ToArray();
        return result.All(s=>s==null)?null:result;
    }
    void SeamDialog(Action<Form> check=null){
        if(doc.locked)return;
        using var dlg=new Form{Text="Contour · Ламарина",ClientSize=new(722,474),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,
            MinimizeBox=false,ShowInTaskbar=false,Font=Ui(14),ForeColor=navy};
        void Place(Control c,int x,int y){c.Location=new(x,y);dlg.Controls.Add(c);}
        Place(Title("Ъгли и фуги",330,17),20,6);
        ComboBox Options(string name,int y,string[] names){
            Place(Caption(name,273),20,y);
            var box=new ComboBox{Width=273,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=name};
            box.Items.AddRange(names);Place(box,20,y+28);return box;
        }
        InputFrame Number(string title,int y,int x=20,int width=273){
            Place(Caption(title,width),x,y);
            var f=new InputFrame(new(),title,width);Place(f,x,y+27);return f;
        }
        var where=Options("Ъгъл на разгъвката",51,["Всички ъгли","Горе вляво","Горе вдясно","Долу вляво","Долу вдясно"]);
        var shape=Options("Освобождаване",114,["Автоматично","Правоъгълно","Кръгло","Скосено на 45°"]);
        var size=Number("X / радиус (мм)",176,20,131);
        var sizeY=Number("Y (мм)",176,162,131);
        var joint=Options("Съединение на стените",244,["Автоматично","Стена по X покрива Y","Стена по Y покрива X","Фуга за заваряване"]);
        var gap=Number("Фуга (мм)",307);
        string[] shapes=["Auto","Rect","Round","Bevel"],joints=["Auto","X","Y","Weld"];
        var preview=new Surface{Size=new(381,248),BackColor=secondary};
        Place(preview,318,52);
        var note=Caption("",382,99);Place(note,318,305);
        PointF[] outline=[];
        preview.Paint+=(_,e)=>{
            if(outline.Length<3)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var brush=new SolidBrush(Color.FromArgb(212,232,255));
            using var pen=new Pen(blue,1.6f);
            g.FillPolygon(brush,outline);g.DrawPolygon(pen,outline);
            int i=where.SelectedIndex-1;
            if(i>=0)g.FillEllipse(Brushes.DodgerBlue,i%2==0?7:preview.Width-17,i<2?7:preview.Height-17,10,10);
        };
        Seam[] draft=doc.metal.Seams;
        bool loading=false;
        var apply=ActionButton("Приложи","\uE73E",152,()=>{
            Push();doc.metal.Seams=draft;dlg.Close();
        },true);
        Place(apply,547,416);
        Place(Btn("Отказ",dlg.Close,124),414,416);
        void Update(bool reset=false,bool selecting=false){
            if(loading)return;
            var old=doc.metal.Seams;
            var camera=(ox,oy,scale);
            try{
                size.Enabled=shape.SelectedIndex>0;
                sizeY.Enabled=shape.SelectedIndex==1;
                bool goodSize=Parse(size.Field.Text,out double s)&&s>=.001;
                bool goodY=Parse(sizeY.Field.Text,out double sy)&&sy>=.001;
                bool goodGap=Parse(gap.Field.Text,out double g)&&g>=0;
                size.ShowError(size.Enabled&&!goodSize);gap.ShowError(!goodGap);
                sizeY.ShowError(sizeY.Enabled&&!goodY);
                if(size.Error||sizeY.Error||gap.Error)throw new InvalidOperationException("Задайте положителен размер и фуга поне 0 мм.");
                var opt=reset?null:new Seam(shapes[shape.SelectedIndex],size.Enabled?s:0,joints[joint.SelectedIndex],g,sizeY.Enabled?sy:null);
                var candidate=selecting?draft:ChangeSeams(where.SelectedIndex-1,opt,draft);
                doc.metal.Seams=candidate;ox=oy=0;scale=8;
                var (h,v)=ActiveFolds();
                if(h.Count==0||v.Count==0)throw new InvalidOperationException("Първо създайте пресичащи се сгъвки по X и Y.");
                var box=new BoxLayout(doc,h,v);
                int i=where.SelectedIndex-1;
                if(i>=0&&(!box.HasWall(i<2?1:2)||!box.HasWall(i%2==0?3:4)))
                    throw new InvalidOperationException("На този ъгъл няма две съседни стени.");
                var mesh=BuildMetal();
                double k=Math.Min((preview.Width-36)/doc.w,(preview.Height-36)/doc.h);
                outline=box.Boundary(SheetPath()).Select(p=>new PointF((float)(preview.Width/2+(p.x-doc.w/2)*k),
                    (float)(preview.Height/2+(p.y-doc.h/2)*k))).ToArray();
                note.ForeColor=muted;
                note.Text=$"Площ с изрезите   {Num(mesh.FlatArea)} мм²\n"+(reset?"Автоматично оформяне на ъглите.":
                    joint.SelectedIndex==3?"Симетрична фуга между вътрешните ръбове на две стени, огънати на 90° в една посока.":
                    "Фугата важи за съседни стени на 90° в една посока. Размерът е радиус или отстъп от върха.");
                draft=candidate;apply.Enabled=true;
            }catch(InvalidOperationException ex){
                apply.Enabled=false;outline=[];note.Text=ex.Message;note.ForeColor=warning;
            }finally{doc.metal.Seams=old;(ox,oy,scale)=camera;preview.Invalidate();}
        }
        void LoadCorner(bool reset){
            loading=true;
            var seam=reset?null:draft?[Math.Max(0,where.SelectedIndex-1)];
            shape.SelectedIndex=Array.IndexOf(shapes,seam?.Shape??"Auto");
            joint.SelectedIndex=Array.IndexOf(joints,seam?.Joint??"Auto");
            size.Field.Text=PressNumber(seam is {Size:>0}?seam.Size:doc.metal.Thickness);
            sizeY.Field.Text=seam?.SizeY is double y?PressNumber(y):size.Field.Text;
            gap.Field.Text=PressNumber(seam?.Gap??Math.Min(.2,doc.metal.Thickness*.1));
            loading=false;Update(reset||seam==null,!reset);
        }
        where.SelectedIndexChanged+=(_,_)=>LoadCorner(false);
        shape.SelectedIndexChanged+=(_,_)=>Update();
        joint.SelectedIndexChanged+=(_,_)=>Update();
        size.Field.TextChanged+=(_,_)=>Update();
        sizeY.Field.TextChanged+=(_,_)=>Update();
        gap.Field.TextChanged+=(_,_)=>Update();
        Place(Btn("Върни автоматично",()=>LoadCorner(true),197),20,416);
        where.SelectedIndex=doc.metal.Seams==null||doc.metal.Seams.Distinct().Count()==1?0:Array.FindIndex(doc.metal.Seams,s=>s!=null)+1;
        dlg.AcceptButton=apply;
        if(check!=null){dlg.Opacity=0;dlg.Shown+=(_,_)=>{try{check(dlg);}finally{dlg.Close();}};}
        dlg.ShowDialog(this);
        Choose(0,sel);
    }
}
