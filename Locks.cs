using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    const string LockedHint="    Заключено за редакция. Използвайте катинара вдясно за отключване.";
    static bool Locked(Item item)=>item!=null&&item.GetValueOrDefault("locked")==1;
    bool OwnerLocked(int index)=>index<0?doc.locked:Locked(doc.list[index]);

    // Full folds still span a resized sheet, but their locked offset must not move.
    bool WouldShiftLockedFold(string key,double size)=>key is "w" or "h"&&
        doc.list.Any(o=>Locked(o)&&FullFold(o)&&AlongX(o)==(key=="h")&&FoldOffset(o)>size);

    Panel LockRow(Control content,int? index){
        bool master=!index.HasValue;
        bool locked=master?doc.list.Count>0&&doc.list.All(Locked):OwnerLocked(index.Value);
        var row=new Surface{Width=220,Height=content.Height,Margin=new Padding(2,0,2,0)};
        string target=master?"всички елементи":index==-1?"листа":names[TypeOf(doc.list[index.Value])]+" "+(index.Value+1);
        var toggle=ActionButton("",locked?"\uE72E":"\uE785",36,()=>ToggleLock(index));
        toggle.Name=master?"lockAll":index==-1?"lockSheet":"lockItem"+index;
        toggle.AccessibleName=(locked?"Отключи ":"Заключи ")+target;
        toggle.Chosen=locked;
        toggle.ForeColor=muted;
        toggle.Enabled=!master||doc.list.Count>0;
        toggle.Bounds=new Rectangle(184,(row.Height-36)/2,36,36);
        help.SetToolTip(toggle,toggle.AccessibleName);
        row.Controls.AddRange([content,toggle]);
        return row;
    }
    void ToggleLock(int? index){
        if(!index.HasValue&&doc.list.Count==0)return;
        int scroll=-right.AutoScrollPosition.Y;
        view.Focus();
        bool enable=index.HasValue?!OwnerLocked(index.Value):!doc.list.All(Locked);
        Push();
        if(index==-1)doc.locked=enable;
        else for(int i=0;i<doc.list.Count;i++){
            if(index.HasValue&&index.Value!=i)continue;
            if(enable)doc.list[i]["locked"]=1;
            else doc.list[i].Remove("locked");
        }
        corners.RemoveWhere(c=>OwnerLocked(c.Owner));
        Choose(tool,sel,group);
        right.AutoScrollPosition=new Point(0,scroll);
        if(!index.HasValue)status.Text=enable?"    Всички текущи елементи са заключени.":"    Всички елементи са отключени.";
    }

    void TestLocks(){
        doc=new();history.Clear();Fit();
        doc.list.Add(Make(4,new(115,100)));
        doc.list.Add(Make(2,new(100,210)));
        Choose(0);view.Refresh();
        void Press(string name)=>((Button)right.Controls.Find(name,true).First()).PerformClick();
        Press("lockItem0");view.Refresh();
        var pos=Point.Round(ScreenPt(150,115));
        PointerDown(pos);PointerMove(new Point(pos.X+40,pos.Y+30));
        if(sel!=0||!Locked(Selected)||dragging||NearestCorner(Point.Round(ScreenPt(115,100)))!=null)
            throw new Exception("Locked shape picking");
        MoveAxis("x",130);Delete();
        if(SetValue(Selected,"w",30)||doc.list.Count!=2||Selected["x"]!=115||history.Count!=1)
            throw new Exception("Locked item modified");
        Press("lockAll");
        if(!doc.list.All(Locked)||SetValue(doc.Fields(),"h",100))throw new Exception("Locked fold");
        Choose(0);Press("lockSheet");
        var copy=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        if(!copy.locked||!copy.list.All(Locked)||SetValue(doc.Fields(),"w",200))throw new Exception("Lock persistence");
        Press("lockAll");
        if(doc.list.Any(Locked)||!doc.locked)throw new Exception("Unlock all");
        Undo();
        if(!doc.list.All(Locked))throw new Exception("Undo locks");
        Press("lockItem0");
        if(Locked(doc.list[0])||!SetValue(doc.list[0],"x",133))throw new Exception("Unlock selected");
    }
}
