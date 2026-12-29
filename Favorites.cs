using System.Text.Json;

sealed class FavoriteSettings(string path){
    Dictionary<string,List<string>> profiles=Load(path);
    static Dictionary<string,List<string>> Load(string file){
        try{
            if(!File.Exists(file))return [];
            var data=JsonSerializer.Deserialize<Dictionary<string,List<string>>>(File.ReadAllText(file));
            return data?.Where(pair=>pair.Value!=null).ToDictionary(p=>p.Key,
                p=>p.Value.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().ToList())??[];
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return [];}
    }
    public List<string> Get(string mode)=>profiles.GetValueOrDefault(mode)??[];
    public void Save(string mode,List<string> order){
        var next=new Dictionary<string,List<string>>(profiles){[mode]=order.Distinct().ToList()};
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid()+".tmp";
        try{
            File.WriteAllText(tmp,JsonSerializer.Serialize(next));
            File.Move(tmp,path,true);
            profiles=next;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

partial class Contour {
    FavoriteSettings favoriteSettings=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Contour","favorites.json"));
    readonly Surface favoriteBar=new(){Dock=DockStyle.Top,Height=42,Visible=false,BackColor=Color.White};
    SoftButton starButton,overflow;
    string FavoriteMode=>Parts!=null?"Сглобка":Part!=null?(inModel?"3D детайл":"Скица на детайл"):
        doc.metal!=null?(inModel?"Ламарина · 3D":"Ламарина · разгъвка"):"2D скица";
    List<string> Favorites=>favoriteSettings.Get(FavoriteMode);
    static string FavoriteName(string title)=>title.StartsWith("Крепеж за Ø",StringComparison.Ordinal)?"Крепеж за отвор":title;
    void InitFavorites(){
        starButton=ActionButton("","\uE734",42,()=>CustomizeFavorites());
        starButton.Dock=DockStyle.Right;starButton.AccessibleName="Любими команди";
        help.SetToolTip(starButton,"Подреди любимите команди за този режим");
        favoriteBar.Paint+=(_,e)=>{using var line=new Pen(divider);e.Graphics.DrawLine(line,0,41,favoriteBar.Width,41);};
        favoriteBar.Resize+=(_,_)=>LayoutFavorites();
        overflow=Btn("Още ▾",()=>{
            var menu=new ContextMenuStrip{Font=Ui(14)};
            foreach(var b in favoriteBar.Controls.OfType<SoftButton>().Where(b=>b.Tag is string&&!b.Visible)){
                var name=(string)b.Tag;
                menu.Items.Add(name,null,(_,_)=>RunFavorite(name)).Enabled=b.Enabled;
            }
            menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
            menu.Show(overflow,0,overflow.Height);
        },82);
        overflow.Height=35;favoriteBar.Controls.Add(overflow);
    }
    IEnumerable<ToolStripMenuItem> FeatureItems(ToolStripItemCollection items){
        foreach(var item in items.OfType<ToolStripMenuItem>().Where(i=>i.Enabled)){
            if(!item.HasDropDownItems)yield return item;
            else foreach(var child in FeatureItems(item.DropDownItems))yield return child;
        }
    }
    Dictionary<string,Action> FavoriteActions(){
        var available=new Dictionary<string,Action>();
        if(!commands.Enabled)return available;
        foreach(var c in AvailableCommands())available.TryAdd(FavoriteName(c.Title),c.Run);
        if(Parts!=null){
            available["Добави детайл…"]=AddComponents;
            if(Parts.Count>1)available["Провери за сблъсъци"]=CheckAssembly;
        }
        if(doc.metal!=null)available["Производствена разгъвка"]=()=>ProductionView();
        if(doc.metal!=null||Parts!=null)available["Разкрой на листове"]=()=>NestDialog();
        if(draftButton.Visible&&draftButton.Enabled)available["Чертеж"]=draftButton.PerformClick;
        if(pdfButton.Visible&&pdfButton.Enabled)available["Габаритен PDF"]=pdfButton.PerformClick;
        if(exchangeButton.Enabled)available["Обмен"]=exchangeButton.PerformClick;
        if(CanCam)available["CAM · Подготовка за CNC"]=()=>CamDialog();
        if(CanFem)available["Якостен анализ (FEM)"]=()=>FemDialog();
        if(CanStudio)available["Визуализация и външен вид"]=()=>StudioDialog();
        if(formsTool.Visible&&formsTool.Enabled&&Parts==null&&Part!=null&&inModel){
            using var menu=FeatureOptions();
            foreach(var item in FeatureItems(menu.Items)){
                string label=item.Text;
                available.TryAdd(label,()=>{
                    using var current=FeatureOptions();
                    FeatureItems(current.Items).FirstOrDefault(c=>c.Text==label)?.PerformClick();
                });
            }
        }
        return available;
    }
    bool SaveFavorites(List<string> names){
        try{favoriteSettings.Save(FavoriteMode,names);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            MessageBox.Show(this,ex.Message,"Любимите команди не са запазени");return false;
        }
        RefreshFavorites();return true;
    }
    void ToggleFavorite(string title){
        string name=FavoriteName(title);
        var order=Favorites.ToList();
        if(!order.Remove(name))order.Add(name);
        SaveFavorites(order);
    }
    void RunFavorite(string name){
        if(!CanUseCommands()||!commands.Enabled)return;
        view.Focus();
        if(Favorites.Contains(name)&&FavoriteActions().TryGetValue(name,out var run))run();
    }
    void RefreshFavorites(){
        var names=Favorites;
        favoriteBar.Visible=names.Count>0;
        starButton.Symbol=names.Count>0?"\uE735":"\uE734";starButton.Invalidate();
        if(names.Count==0)return;
        var actions=FavoriteActions();
        var buttons=favoriteBar.Controls.OfType<SoftButton>().Where(b=>b.Tag is string).ToList();
        if(!buttons.Select(b=>b.Text).SequenceEqual(names)){
            favoriteBar.SuspendLayout();
            foreach(var b in buttons){help.SetToolTip(b,null);b.Dispose();}
            buttons.Clear();
            foreach(var name in names){
                var b=Btn(name,()=>RunFavorite(name),Math.Clamp(TextRenderer.MeasureText(name,Font).Width+30,70,260));
                b.Tag=name;b.Height=35;b.Quiet=true;b.AutoEllipsis=true;
                b.MouseUp+=(_,e)=>{
                    if(e.Button!=MouseButtons.Right)return;
                    var menu=new ContextMenuStrip{Font=Ui(14)};
                    menu.Items.Add("Премахни от любими",null,(_,_)=>ToggleFavorite(name));
                    menu.Items.Add("Подреди лентата…",null,(_,_)=>CustomizeFavorites());
                    menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);menu.Show(b,e.Location);
                };
                buttons.Add(b);favoriteBar.Controls.Add(b);
            }
            favoriteBar.ResumeLayout();
        }
        foreach(var b in buttons){
            b.Enabled=actions.ContainsKey(b.Text);
            b.Chosen=!inModel&&((tools.TryGetValue(tool,out var original)&&original.Text==b.Text&&extra==Extra.None)||
                extra!=Extra.None&&ExtraName(extra)==b.Text);
            help.SetToolTip(b,b.Text+"   ·   Десен бутон за подреждане");
            b.Invalidate();
        }
        LayoutFavorites();
    }
    void LayoutFavorites(){
        if(overflow==null)return;
        var buttons=favoriteBar.Controls.OfType<SoftButton>().Where(b=>b.Tag is string).ToList();
        int x=12,limit=favoriteBar.Width-12;
        bool more=x+buttons.Sum(b=>b.Width+3)>limit;
        if(more)limit-=overflow.Width;
        overflow.Visible=more;overflow.Location=new(limit,3);
        foreach(var b in buttons){
            b.Location=new(x,3);x+=b.Width+3;b.Visible=x<=limit;
        }
    }
}
