using System.Numerics;

partial class Contour {
    readonly HashSet<string> foldedGroups=["Начало"];
    readonly HashSet<string> hiddenBodies=[];
    readonly Dictionary<int,List<Vector3[]>> visibleSketches=[];
    PartBody browserSource,filteredBody;
    bool Browsing=>inModel&&Part!=null&&Parts==null&&!reviewing&&inspection==null&&
        rim==null&&feature==null&&pull==null&&!SelectingRegions&&body==browserSource;
    void ResetBrowser(){
        browserSource=body;filteredBody=null;hiddenBodies.Clear();visibleSketches.Clear();
    }
    void RefreshBrowser(){
        int y=-right.AutoScrollPosition.Y;
        PanelFields();right.AutoScrollPosition=new(0,y);view.Invalidate();
    }
    bool BrowserGroup(string name,int? count=null){
        bool open=!foldedGroups.Contains(name);
        string label=name+(count==null?"":$"   ·   {count}");
        var b=ActionButton((open?"⌄   ":"›   ")+label,"",216,()=>{
            if(!foldedGroups.Remove(name))foldedGroups.Add(name);
            RefreshBrowser();
        });
        b.Name="group"+name;b.TextAlign=ContentAlignment.MiddleLeft;b.Height=32;
        b.Margin=new Padding(3,2,3,0);b.AccessibleName=label;
        right.Controls.Add(b);return open;
    }
    // A single click can rebuild the entire inspector. Wait for the second
    // mouse click before replacing its target. Keyboard commands stay immediate.
    sealed class BrowserRow(Action select,Action edit):SoftButton {
        readonly System.Windows.Forms.Timer wait=new(){Interval=SystemInformation.DoubleClickTime};
        bool mouse;
        protected override void OnMouseDown(MouseEventArgs e){
            mouse=e.Button==MouseButtons.Left;base.OnMouseDown(e);
        }
        protected override void OnClick(EventArgs e){
            if(!mouse){wait.Stop();select();return;}
            mouse=false;
            if(wait.Enabled){wait.Stop();edit();return;}
            wait.Tick-=Single;wait.Tick+=Single;wait.Start();
        }
        void Single(object sender,EventArgs e){wait.Stop();select();}
        protected override void Dispose(bool disposing){if(disposing)wait.Dispose();base.Dispose(disposing);}
    }
    SoftButton BrowserButton(string label,Action select,Action edit){
        var b=new BrowserRow(select,edit){Text=label,Width=216,Height=36,Quiet=true,Font=Ui(14,true),
            ForeColor=navy,TextAlign=ContentAlignment.MiddleLeft,AccessibleName=label};
        help.SetToolTip(b,label+"\nДвойно щракване за редакция · десен бутон за меню");
        return b;
    }
    void BrowserMenu(Control row,params (string Name,Action Run)[] actions){
        var menu=new ContextMenuStrip{Font=Ui(14)};
        foreach(var a in actions)menu.Items.Add(a.Name,null,(_,_)=>a.Run());
        row.ContextMenuStrip=menu;row.Disposed+=(_,_)=>menu.Dispose();
    }
    string BrowserName(string key,string fallback)=>Part.BrowserNames?.GetValueOrDefault(key)??fallback;
    void RenameItem(string current,Action<string> save){
        var name=Microsoft.VisualBasic.Interaction.InputBox("Ново име","Преименувай",current).Trim();
        if(name.Length==0||name==current)return;
        if(name.Length>42){MessageBox.Show(this,"Използвайте до 42 знака.","Contour");return;}
        save(name);
    }
    void RenameNode(string key,string current)=>RenameItem(current,name=>{
        Push();(Part.BrowserNames??=[])[key]=name;RefreshBrowser();
    });
    void RenameOperation(int i){
        var step=Part.Steps[i];
        RenameItem(OperationName(step),name=>{
            Push();Part.Steps[i]=step with{Name=name};RefreshBrowser();
        });
    }
    void EditOperation(int index){
        var s=Part.Steps[index];
        SelectOperation(index);
        if(s.Suppressed||s.Import!=null){RenameOperation(index);return;}
        if(s.Form!=null)StartForm(s.Form.Kind,index);
        else if(s.Treatment!=null)StartRims(s.Treatment.Bevel,index);
        else ParameterDialog(index);
    }
    void BrowserFolders(){
        right.Controls.Add(ActionButton("Параметри","\uE9D9",216,()=>ParameterDialog(-1)));
        if(BrowserGroup("Начало")){
            for(int i=0;i<planeNames.Length;i++){
                int axis=i;
                right.Controls.Add(ActionButton(planeNames[i],"\uE70F",216,()=>PrincipalSketch(axis)));
            }
        }
        if(BrowserGroup("Тела",body.Bodies.Count))BodyList();
        var sources=Part.Steps.Where(s=>!s.Suppressed&&s.Import==null&&s.SketchSource==0&&s.Treatment==null&&(s.Form==null||s.Form.Kind=="Revolve")).ToArray();
        if(!BrowserGroup("Скици",sources.Length))return;
        foreach(var s in sources){
            int id=s.Id;
            string name=BrowserName("S"+id,$"Скица D{id}");
            void Edit(){if(s.Form==null)EditSourceSketch(id);else EditOperation(Part.Steps.IndexOf(s));}
            var row=BrowserButton(name,()=>ShowSketches(id),Edit);
            row.Chosen=visibleSketches.ContainsKey(id);
            BrowserMenu(row,("Преименувай",()=>RenameNode("S"+id,name)),("Редактирай",Edit));
            BrowserLine(row,row.Chosen,()=>ToggleSketch(s),Edit);
        }
    }
    void BrowserLine(SoftButton row,bool visible,Action toggle,Action edit=null){
        var line=new Surface{Width=218,Height=36,Margin=new Padding(2,0,2,1)};
        var eye=ActionButton("",visible?"\uE7B3":"\uED1A",34,toggle);
        eye.Bounds=new(0,0,34,36);eye.ForeColor=visible?blue:muted;
        eye.AccessibleName=(visible?"Скрий ":"Покажи ")+row.Text;
        help.SetToolTip(eye,eye.AccessibleName);
        row.Bounds=new(35,0,edit==null?182:146,36);
        line.Controls.AddRange([eye,row]);
        if(edit!=null){
            var pen=ActionButton("","\uE70F",34,edit);pen.Bounds=new(182,0,34,36);
            pen.AccessibleName="Редактирай "+row.Text;help.SetToolTip(pen,pen.AccessibleName);line.Controls.Add(pen);
        }
        right.Controls.Add(line);
    }
    void ToggleSketch(PartStep s){
        try{
            if(!visibleSketches.Remove(s.Id))
                visibleSketches[s.Id]=BuildRegionView([s],true).Areas.SelectMany(a=>a.Loops)
                    .Select(loop=>loop.Select(p=>s.Plane.World(p).Float()).ToArray()).ToList();
            RefreshBrowser();
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
    }
    void DrawBrowserSketches(Vector3 r,Vector3 d,float k){
        PointF Project(Vector3 point){
            var v=(point-body.Center)*k;
            return new(view.Width*.5f+modelPan.X+Vector3.Dot(r,v),view.Height*.5f+modelPan.Y+Vector3.Dot(d,v));
        }
        foreach(var paths in visibleSketches.Values)foreach(var loop in paths)view.PathGL(2,sideB,loop.Select(Project),2);
    }
    void SetBodyVisibility(string id,bool isolate=false){
        if(isolate){
            hiddenBodies.Clear();
            if(id!=null)hiddenBodies.UnionWith(body.Bodies.Keys.Where(key=>key!=id));
        }else if(!hiddenBodies.Remove(id))hiddenBodies.Add(id);
        picked=over=0;filteredBody=null;RefreshBrowser();
    }
    PartBody BrowserMesh(PartBody shown){
        if(!Browsing||shown!=body||hiddenBodies.Count==0)return shown;
        return filteredBody??=new PartBody{Center=body.Center,Extent=body.Extent,
            Faces=body.Faces.Where(f=>!hiddenBodies.Contains(f.BodyKey)).ToList(),
            Edges=body.Edges.Where((_,i)=>!hiddenBodies.Contains(body.EdgeBodies[i])).ToList()};
    }
}
