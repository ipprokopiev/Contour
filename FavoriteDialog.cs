partial class Contour {
    void CustomizeFavorites(Action<Form> check=null){
        if(!CanUseCommands()||!commands.Enabled)return;
        view.Focus();
        var actions=FavoriteActions();
        var order=Favorites.ToList();
        using var dlg=new Form{Text="Contour · Любими команди",ClientSize=new(754,498),BackColor=Color.White,
            Font=Ui(14),ForeColor=navy,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false};
        void Place(Control c,int x,int y){c.Location=new(x,y);dlg.Controls.Add(c);}
        Place(Title("Любими команди   ·   "+FavoriteMode,709,17),20,9);
        Place(Caption("Изберете команда отляво. Подредете лентата с влачене в десния списък.",712),21,49);
        var search=new TextBox{PlaceholderText="Търсене на команда",Width=304};
        Place(new InputFrame(search,"Търсене",304),22,90);search.TextAlign=HorizontalAlignment.Left;
        var count=Caption("",304,36);Place(count,428,90);
        ListBox List(string name,int x){
            var box=new ListBox{Name=name,Width=304,Height=260,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,
                Font=Ui(15),ForeColor=navy,HorizontalScrollbar=true};
            Place(box,x,136);return box;
        }
        var options=List("available",22);
        var pinned=List("pinned",428);
        SoftButton add=null,remove=null,up=null,down=null;
        void Filter(){
            options.BeginUpdate();options.Items.Clear();
            foreach(var name in actions.Keys.Where(n=>!order.Contains(n)&&n.Contains(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)))
                options.Items.Add(name);
            if(options.Items.Count>0)options.SelectedIndex=0;
            options.EndUpdate();
        }
        void UpdateList(int index){
            pinned.BeginUpdate();pinned.Items.Clear();
            foreach(var name in order)pinned.Items.Add(name+(actions.ContainsKey(name)?"":"   ·   неактивна"));
            if(order.Count>0)pinned.SelectedIndex=Math.Clamp(index,0,order.Count-1);
            pinned.EndUpdate();count.Text="В лентата   ·   "+order.Count;Filter();State();
        }
        void Add(){
            if(options.SelectedItem is not string name)return;
            order.Add(name);UpdateList(order.Count-1);
        }
        void Remove(){
            int i=pinned.SelectedIndex;
            if(i<0)return;
            order.RemoveAt(i);UpdateList(i);
        }
        void Move(int from,int to){
            if(from<0||to<0||from>=order.Count||to>=order.Count||from==to)return;
            string name=order[from];order.RemoveAt(from);order.Insert(to,name);UpdateList(to);
        }
        add=Btn("Добави →",Add,96,true);Place(add,329,201);
        remove=Btn("← Махни",Remove,96);Place(remove,329,247);
        up=Btn("↑ Нагоре",()=>Move(pinned.SelectedIndex,pinned.SelectedIndex-1),105);
        down=Btn("↓ Надолу",()=>Move(pinned.SelectedIndex,pinned.SelectedIndex+1),105);
        Place(up,428,398);Place(down,537,398);
        Place(Btn("Изчисти",()=>{order.Clear();UpdateList(0);},90),642,398);
        void State(){
            add.Enabled=options.SelectedIndex>=0;remove.Enabled=pinned.SelectedIndex>=0;
            up.Enabled=pinned.SelectedIndex>0;down.Enabled=pinned.SelectedIndex>=0&&pinned.SelectedIndex<order.Count-1;
        }
        options.SelectedIndexChanged+=(_,_)=>State();pinned.SelectedIndexChanged+=(_,_)=>State();
        search.TextChanged+=(_,_)=>{Filter();State();};
        options.DoubleClick+=(_,_)=>Add();pinned.DoubleClick+=(_,_)=>Remove();
        pinned.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Delete)Remove();};
        Point? start=null;
        pinned.AllowDrop=true;
        pinned.MouseDown+=(_,e)=>start=e.Button==MouseButtons.Left&&pinned.IndexFromPoint(e.Location)>=0?e.Location:null;
        pinned.MouseMove+=(_,e)=>{
            if(start is not Point p||e.Button!=MouseButtons.Left||Math.Abs(e.Y-p.Y)<SystemInformation.DragSize.Height)return;
            start=null;pinned.DoDragDrop(pinned.IndexFromPoint(p),DragDropEffects.Move);
        };
        pinned.DragOver+=(_,e)=>e.Effect=e.Data.GetDataPresent(typeof(int))?DragDropEffects.Move:DragDropEffects.None;
        pinned.DragDrop+=(_,e)=>{
            if(e.Data.GetData(typeof(int)) is not int from)return;
            int dest=pinned.IndexFromPoint(pinned.PointToClient(new(e.X,e.Y)));
            Move(from,dest<0?order.Count-1:dest);
        };
        Place(Caption("Празен списък скрива лентата.",336),22,404);
        var cancel=Btn("Отказ",dlg.Close,105);Place(cancel,500,447);dlg.CancelButton=cancel;
        var apply=ActionButton("Приложи","",120,()=>{if(SaveFavorites(order))dlg.DialogResult=DialogResult.OK;},true);
        Place(apply,612,447);dlg.AcceptButton=apply;
        UpdateList(0);
        if(check!=null){dlg.Opacity=0;dlg.Shown+=(_,_)=>{try{check(dlg);}finally{dlg.Close();}};}
        dlg.ShowDialog(this);
    }
}
