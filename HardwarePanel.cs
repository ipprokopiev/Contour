partial class Contour {
    void HardwareDialog(Mount seat,Action<Form> check=null){
        using var dlg=new Form{Text="Contour · Стандартни детайли",ClientSize=new(826,568),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,
            MinimizeBox=false,ShowInTaskbar=false,Font=Ui(14),ForeColor=navy};
        void Place(Control control,int x,int y){control.Location=new(x,y);dlg.Controls.Add(control);}
        Place(Title("Стандартни детайли",332,17),20,7);
        double diameter=seat==null?0:seat.Local.Radius*2;
        Place(Caption(seat==null?"Сглобка   ·   Всички размери са в мм":
            $"Детайл №{seat.Owner}   ·   Ø{Num(diameter)} мм   ·   Дължина на отвора {Num(seat.Local.Depth)} мм",495),309,18);
        var group=new ComboBox{Width=265,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Категория"};
        group.Items.Add("Всички категории");group.Items.AddRange(StockGroups);
        group.SelectedIndex=seat==null?1:0;Place(group,21,65);
        var search=new TextBox{PlaceholderText="Търсене по стандарт или размер"};
        Place(new InputFrame(search,"Търсене",265),21,104);search.TextAlign=HorizontalAlignment.Left;
        var list=new ListBox{Width=265,Height=348,BorderStyle=BorderStyle.FixedSingle,Font=Ui(15),
            AccessibleName="Размери",IntegralHeight=false,ItemHeight=24,DrawMode=DrawMode.OwnerDrawFixed};
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=list.Items.Count)return;
            bool selected=e.State.HasFlag(DrawItemState.Selected);
            using var brush=new SolidBrush(selected?pale:Color.White);
            e.Graphics.FillRectangle(brush,e.Bounds);
            TextRenderer.DrawText(e.Graphics,list.Items[e.Index].ToString(),list.Font,new Point(8,e.Bounds.Top+2),selected?blue:navy);
        };
        Place(list,21,150);
        var preview=new GLView{Size=new(495,258),SynchronousTestFrames=check!=null};Place(preview,309,62);
        var detail=Caption("",495,43);detail.ForeColor=navy;Place(detail,309,325);
        var len=new ComboBox{Width=127,AccessibleName="Дължина в мм",DropDownStyle=ComboBoxStyle.DropDown};
        len.Items.AddRange(["6","8","10","12","16","20","25","30","35","40","45","50","60","70","80","90","100","120","150","200","250","300","500","1000","2000"]);
        Place(Caption("Дължина (мм)",130),309,367);Place(len,309,397);
        var reverse=new CheckBox{Text="От другата страна",Width=180,Height=33,Visible=seat!=null};Place(reverse,457,393);
        var info=Caption("",495,72);Place(info,309,428);
        var count=Caption("",265,37);Place(count,21,511);
        var cancel=Btn("Отказ",dlg.Close,116);Place(cancel,483,509);dlg.CancelButton=cancel;
        Component ready=null;RenderMesh mesh=null;
        var add=ActionButton(seat==null?"Добави детайл":"Постави в отвора","\uE710",198,()=>{
            if(ready==null)return;
            try{CommitAssembly([..Parts,ready],Parts.Count+1,seat==null);dlg.Close();}
            catch(Exception e){MessageBox.Show(dlg,e.Message,"Стандартни детайли");}
        },true);
        Place(add,606,509);dlg.AcceptButton=add;
        double az=.67,el=.48,zoom=1;
        Point? drag=null;
        preview.Render=()=>{
            preview.Grid(0,0);
            if(mesh!=null)preview.Solid(mesh,az,el,zoom,PointF.Empty,0);
        };
        preview.MouseDown+=(_,e)=>{drag=e.Location;preview.Focus();preview.Capture=true;};
        preview.MouseMove+=(_,e)=>{
            if(drag is not Point p)return;
            az+=(e.X-p.X)*.012;el=Math.Clamp(el+(e.Y-p.Y)*.012,-1.55,1.55);drag=e.Location;preview.Invalidate();
        };
        preview.MouseCaptureChanged+=(_,_)=>drag=null;
        preview.MouseUp+=(_,_)=>{drag=null;preview.Capture=false;};
        preview.MouseWheel+=(_,e)=>{zoom=Math.Clamp(zoom*Math.Pow(1.15,e.Delta/120d),.3,8);preview.Invalidate();};
        bool loading=false;
        void ShowPart(){
            if(loading)return;
            ready=null;mesh=null;add.Enabled=false;preview.Invalidate();
            var item=list.SelectedItem as Stock;
            len.Enabled=item?.Variable==true;
            reverse.Enabled=item?.Kind!=StockKind.Stud;
            detail.Text=item?.Detail??"Няма подходящ размер.";
            info.ForeColor=muted;
            info.Text=seat==null?"Променете категорията или търсенето.":"За целия каталог отворете „Стандартни детайли“ от сглобката.";
            if(item==null)return;
            double length=0;
            if(item.Variable&&(!Parse(len.Text,out length)||length<.1||length>1e6)){
                info.Text="Въведете положителна дължина в мм.";info.ForeColor=warning;return;
            }
            try{
                var sheet=StockSheet(item,length);
                ready=StockComponent(item,sheet,length,seat,reverse.Checked?-entrySign:entrySign);
                mesh=ComponentMesh(sheet);
                add.Enabled=true;
                info.Text=item.Kind switch{
                    StockKind.Hinge=>"Крилата и оста се поставят като един детайл без относително движение.",
                    StockKind.Section=>"Номинално сечение с остри ъгли. Задайте дължина на профила.",
                    StockKind.Bearing=>"Опростен монтажен модел без сачми. Проверете сглобката и допуска на леглото.",
                    StockKind.Rivet=>"Показан е нит преди занитване. Проверете дължината и необходимата хлабина.",
                    _=>"Опростен модел без витки. Проверете дължината, стъпката и хлабината преди монтаж."};
                if(seat!=null&&item.Kind is StockKind.Bolt or StockKind.Rivet or StockKind.Stud&&length<seat.Local.Depth){
                    info.Text="Дължината е по-малка от дължината на отвора. Проверете размера.";info.ForeColor=warning;
                }
            }catch(Exception e){info.ForeColor=warning;info.Text=e.Message;}
        }
        void Pick(){
            if(loading)return;
            loading=true;
            var item=list.SelectedItem as Stock;
            reverse.Checked=item?.Kind==StockKind.Nut;
            double length=item?.Kind switch{
                StockKind.Section=>500,StockKind.Stud=>100,StockKind.Rivet=>12,_=>25};
            if(seat!=null&&item?.Variable==true){
                double wanted=seat.Local.Depth+item.D;
                length=len.Items.Cast<string>().Select(double.Parse).FirstOrDefault(n=>n>=wanted,Math.Ceiling(wanted));
            }
            len.Text=item?.Variable==true?Num(length):"";
            az=.67;el=item?.Kind==StockKind.Section?.24:.48;zoom=1;
            loading=false;ShowPart();
        }
        void Filter(){
            loading=true;list.BeginUpdate();list.Items.Clear();
            foreach(var item in Catalog()){
                if(group.SelectedIndex>0&&(int)item.Kind!=group.SelectedIndex-1||seat!=null&&!item.Fits(diameter))continue;
                string term=(StockGroups[(int)item.Kind]+" "+item.Title).Replace(" ","").Replace('М','M').Replace('м','m');
                if(term.Contains(search.Text.Replace(" ","").Replace('М','M').Replace('м','m'),StringComparison.OrdinalIgnoreCase))list.Items.Add(item);
            }
            if(list.Items.Count>0)list.SelectedIndex=0;
            list.EndUpdate();count.Text=(seat==null?"Намерени":"По диаметър")+"   ·   "+list.Items.Count;
            loading=false;Pick();
        }
        list.SelectedIndexChanged+=(_,_)=>Pick();search.TextChanged+=(_,_)=>Filter();group.SelectedIndexChanged+=(_,_)=>Filter();
        len.TextChanged+=(_,_)=>ShowPart();reverse.CheckedChanged+=(_,_)=>ShowPart();
        if(check!=null)dlg.Opacity=0;
        dlg.Shown+=(_,_)=>{
            Filter();
            if(check!=null){try{check(dlg);}finally{dlg.Close();}}
        };
        dlg.ShowDialog(this);
    }
}
