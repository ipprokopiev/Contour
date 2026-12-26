using Item=System.Collections.Generic.Dictionary<string,double>;
using System.Globalization;
using System.Text.Json;

partial class Contour {
    // The A side precedes the vertex clockwise, B follows it.
    double chamferRatio=1;
    static readonly Color sideA=Color.FromArgb(25,94,189),sideB=Color.FromArgb(0,122,98);
    static string ExactSize(double size)=>size.ToString("0.##########",CultureInfo.InvariantCulture).Replace('.',',');
    static double SideLimit(Item o,int index,bool second){
        if(TypeOf(o)==5)return CornerLimit(o,true);
        bool horizontal=(index%2==0)==second;
        return o[horizontal?"w":"h"]/2;
    }
    static double FieldLimit(Item o,string key)=>key[0]=='r'?CornerLimit(o,false):
        SideLimit(o,int.Parse(key.AsSpan(1)),key[0]=='b');
    double MaxSide(bool second)=>corners.Min(c=>SideLimit(OwnerFields(c.Owner),c.Index,second));

    (PointF A,PointF B) ChamferEnds(Vertex v,double a,double b){
        var (x,y,dir,q)=v;
        return (ScreenPt(x+a*Math.Sin(dir-q),y-a*Math.Cos(dir-q)),
                ScreenPt(x-b*Math.Sin(dir+q),y+b*Math.Cos(dir+q)));
    }
    static double AngleFromRatio(double ratio,double turn){
        double radians=turn*Math.PI/180;
        return Math.Atan2(ratio*Math.Sin(radians),1+ratio*Math.Cos(radians))*180/Math.PI;
    }
    void ChamferPanel(Button apply){
        double turn=360d/CornerCount(OwnerFields(corners.First().Owner));
        bool mixed=corners.Any(c=>360d/CornerCount(OwnerFields(c.Owner))!=turn);
        var hint=new Label{Width=218,Height=mixed?50:20,Font=Ui(13),ForeColor=muted,
            Text=mixed?"Ъглите са за означения връх. Всички избрани върхове получават същите отстъпи.":$"Сбор на ъглите   A + B = {Num(turn)}°"};
        right.Controls.Add(hint);
        TextBox AddField(string id,string name,Color color){
            var row=new Surface{Width=220,Height=35,Margin=new Padding(3,1,3,1)};
            var label=Title(name,117,10);label.ForeColor=color;label.Height=34;
            var input=new TextBox{Name=id};
            row.Controls.AddRange([label,new InputFrame(input,name,103){Left=117}]);right.Controls.Add(row);
            return input;
        }
        var a=AddField("angleA","Ъгъл A (°)",sideA);
        var b=AddField("angleB","Ъгъл B (°)",sideB);
        var first=AddField("offsetA","Отстъп A (мм)",sideA);
        var second=AddField("offsetB","Отстъп B (мм)",sideB);
        var range=new Label{Width=218,Height=34,Font=Ui(13)};
        double maxA=MaxSide(false),maxB=MaxSide(true);
        bool syncing=false;
        first.Text=cornerText;
        void Sync(TextBox edited){
            if(syncing)return;
            syncing=true;
            bool valid=Parse(first.Text,out double size)&&size>=0;
            string error="Въведете отстъп в мм.";
            if(edited==a||edited==b){
                if(Parse(edited.Text,out double angle)&&angle>0&&angle<turn){
                    double angleA=edited==a?angle:turn-angle;
                    // Law of sines in the removed triangle.
                    chamferRatio=Math.Sin(angleA*Math.PI/180)/Math.Sin((turn-angleA)*Math.PI/180);
                }else{
                    valid=false;error=$"Ъгълът трябва да е между 0° и {Num(turn)}°.";
                }
            }else if(edited==second){
                if(valid&&size>0&&Parse(second.Text,out double other)&&other>0)chamferRatio=other/size;
                else{valid=false;error="Въведете положителни отстъпи A и B.";}
            }
            double alpha=AngleFromRatio(chamferRatio,turn);
            if(edited!=a)a.Text=Num(alpha);
            if(edited!=b)b.Text=Num(turn-alpha);
            if(edited!=second)second.Text=valid?Num(size*chamferRatio):"";
            cornerText=first.Text;
            if(valid&&(size>maxA||size*chamferRatio>maxB)){
                valid=false;error=$"Максимални отстъпи\nA: {Num(maxA)} мм   B: {Num(maxB)} мм";
            }
            previewSize=valid?size:null;
            apply.Enabled=valid;apply.BackColor=valid?blue:Color.SlateGray;
            range.ForeColor=valid?muted:warning;
            range.Text=valid?"Промяната на ъгъла запазва отстъп A.":error;
            foreach(var field in new[]{a,b,first,second})((InputFrame)field.Parent).ShowError(!valid&&edited==field);
            syncing=false;
            view.Invalidate();
        }
        foreach(var field in new[]{a,b,first,second})field.TextChanged+=(_,_)=>Sync(field);
        var flip=Btn("Размени A и B",()=>{
            if(!Parse(first.Text,out double size)||size<=0)return;
            syncing=true;
            first.Text=ExactSize(size*chamferRatio);chamferRatio=1/chamferRatio;
            syncing=false;Sync(null);
        });
        flip.Height=34;flip.Symbol="\uE8AB";
        right.Controls.AddRange([range,flip]);
        Sync(null);
    }
    TextBox ChamferField(string name)=>(TextBox)right.Controls.Find(name,true).Single();
    void TestAsymmetricChamfer(){
        void Pick(int owner,int index){
            Begin(Point.Round(Marker(OwnerFields(owner),index)),8,false);
        }
        Choose(8);Pick(-1,0);Pick(0,2);
        ChamferField("offsetA").Text="10";
        ChamferField("angleA").Text="30";
        if(ChamferField("angleB").Text!="60")throw new Exception("Chamfer angle A");
        ChamferField("angleB").Text="90";ApplyCorners();
        if(!CornerMode||previewSize!=null)throw new Exception("Invalid chamfer angle");
        ChamferField("angleB").Text="30";
        if(ChamferField("angleA").Text!="60")throw new Exception("Chamfer angle B");
        ChamferField("angleB").Text="60";
        view.Refresh();ApplyCorners();
        var copy=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        var pts=Geometry(copy.Fields());
        double expected=10/Math.Sqrt(3);
        if(Math.Abs(copy.list[0]["b2"]-expected)>1e-8||Math.Abs(pts[0].Y-oy-10*scale)>.001||
           Math.Abs(pts[1].X-ox-expected*scale)>.001)throw new Exception("Asymmetric endpoints");
        Pick(-1,0);
        if(ChamferField("angleA").Text!="30")throw new Exception("Reopen chamfer");
        right.Controls.OfType<Button>().Single(btn=>btn.Text=="Размени A и B").PerformClick();
        if(ChamferField("angleA").Text!="60")throw new Exception("Reverse chamfer");
        Undo();
        Choose(8);Pick(1,0);
        ChamferField("angleB").Text="20,5";
        if(ChamferField("angleA").Text!="39,5")throw new Exception("Polygon chamfer");
        Choose(0);
    }
}
