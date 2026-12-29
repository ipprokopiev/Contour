using System.Numerics;

partial class Contour {
    static Keys SketchKey(int tool)=>tool switch{
        1=>Keys.C,4=>Keys.R,6=>Keys.L,7=>Keys.F,_=>Keys.None
    };
    static string EdgeLengthText(Vector3[] points){
        double length=0;
        for(int i=1;i<points.Length;i++)length+=Vector3.Distance(points[i-1],points[i]);
        return $"Ръб   ·   {(points.Length>2?"≈ ":"")}{Num(length)} мм";
    }
    void MoveSketchSelection(){
        var marks=CurrentMarks();
        if(marks.Count==0){Choose(0);status.Text="    Изберете елемент или група и натиснете M.";return;}
        if(marks.Any(OwnerLocked)){status.Text=LockedHint;return;}
        var amount=Ask("Преместване",["Δ X (мм)","Δ Y (мм)"],[0,0],_=>true,
            "Въведете преместването спрямо текущото положение. Отрицателните стойности местят наляво и нагоре.");
        if(amount==null||amount.All(x=>x==0))return;
        var trial=CopyItems(doc.list);
        try{
            foreach(int i in marks){
                ShiftBy(trial[i],true,amount[0]);ShiftBy(trial[i],false,amount[1]);
            }
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
        if(ResolveSketch(trial,doc.Links,marks,true))SelectItems(marks);
    }
    void FocusSize(){
        if(Multi){status.Text="    Изберете един елемент за редакция на размер.";return;}
        if(OwnerLocked(sel)){status.Text=LockedHint;return;}
        Choose(0,sel);
        string key=Selected==null?"w":TypeOf(Selected) switch{
            1=>"d",2=>FullFold(Selected)?PositionKey(Selected):"a",5=>"r",6=>"x2",_=>"w"};
        if(right.Controls.Find("property_"+key,true).FirstOrDefault() is TextBox field){
            right.ScrollControlIntoView(field);field.Focus();field.SelectAll();
        }
    }
    void QuickPull(){
        requestedCut=null;
        if(!inModel){CompleteSketch();return;}
        if(!SelectingRegions){StartSketch(null);return;}
        if(SelectedKeys.Length==0){status.Text="    Влачете контур или го изберете и натиснете Q.";return;}
        Extrude(false);
        if(pull!=null)pull.Automatic=HasProfileSteps;
    }
    sealed record QuickCommand(Keys Key,string Title,Action Run){
        public override string ToString()=>Key==Keys.None?Title:$"{Title}     ·     {Key}";
    }
    List<QuickCommand> AvailableCommands(){
        List<QuickCommand> list=[];
        void Add(Keys key,string text,Action action)=>list.Add(new(key,text,action));
        void Button(SoftButton b,Keys key=Keys.None){
            if(b.Visible&&b.Enabled)Add(key,b.Text,b.PerformClick);
        }
        if(!inModel){
            foreach(var (id,b) in tools)Button(b,SketchKey(id));
            foreach(var mode in Enum.GetValues<Extra>().Skip(1))
                if(mode!=Extra.Project||Part?.Draft!=null&&body?.Rims.Count>0)Add(Keys.None,ExtraName(mode),()=>StartExtra(mode));
            Add(Keys.D,"Редактирай размер",FocusSize);
            Add(Keys.M,"Премести избора",MoveSketchSelection);
            if(doc.metal!=null)Add(Keys.None,"3D изглед",()=>SwitchMetalView(true));
            if(Part!=null)Button(finishTool);
        }else if(Parts!=null){
            foreach(var b in right.Controls.OfType<SoftButton>().Where(b=>b.Tag is Action))
                Button(b,b.Name=="moveComponent"?Keys.M:Keys.None);
        }else if(Part==null){
            Add(Keys.None,"Разгъвка",()=>SwitchMetalView(false));
        }
        if(Part!=null&&Parts==null&&body?.MeshOnly!=true&&!reviewing&&!choosingPlane){
            Button(sketchTool);Button(sketchesTool);Button(addTool,Keys.E);Button(cutTool);
            Add(Keys.Q,"Избутване / издърпване по контур",QuickPull);
            Button(filletTool,Keys.F);Button(bevelTool);Button(parameterTool);
        }
        if(inspectButton.Enabled){
            var pixel=view.PointToClient(Cursor.Position);
            Add(Keys.I,"Измерване",()=>StartInspection(DefaultInspection,pixel));
            if(inModel)Add(Keys.None,"Разрез",()=>StartInspection(InspectKind.Section));
        }
        Add(Keys.Home,inModel?"Изометрия и цял изглед":"Цял лист",Fit);
        return list;
    }
    bool CanUseCommands()=>editor.Visible&&pull==null&&rim==null&&feature==null&&extension==null&&
        jointMode==null&&selectionDrag==null&&radiusDrag==null&&!dragging&&!panning&&!view.Capture&&
        menuPress==null&&modelDrag==MouseButtons.None;
    bool TryShortcut(Keys key,bool repeat){
        if(!CanUseCommands()||ActiveControl is TextBoxBase or ComboBox or NumericUpDown||
            right.ContainsFocus&&ActiveControl is not Button)return false;
        if(key==Keys.S){if(!repeat)ShowCommands();return true;}
        if(key is not (Keys.L or Keys.C or Keys.R or Keys.D or Keys.E or Keys.Q or Keys.F or Keys.M or Keys.I))return false;
        var command=AvailableCommands().Find(c=>c.Key==key);
        if(command==null)return false;
        if(!repeat)command.Run();
        return true;
    }
    void ShowCommands(){
        if(!CanUseCommands())return;
        var commands=AvailableCommands();
        using var dialog=new Form{Text="Бързи команди",ClientSize=new(374,399),StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White,KeyPreview=true};
        var search=new TextBox{Font=Ui(16),Bounds=new(15,15,344,30),PlaceholderText="Търсене по име или клавиш"};
        var results=new ListBox{Font=Ui(15),ForeColor=navy,BorderStyle=BorderStyle.None,Bounds=new(18,58,338,250)};
        void Filter(){
            results.BeginUpdate();results.Items.Clear();
            foreach(var c in commands)if(c.ToString().Contains(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase))results.Items.Add(c);
            if(results.Items.Count>0)results.SelectedIndex=0;
            results.EndUpdate();
        }
        void Accept(){if(results.SelectedItem!=null)dialog.DialogResult=DialogResult.OK;}
        search.TextChanged+=(_,_)=>Filter();results.DoubleClick+=(_,_)=>Accept();
        dialog.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Escape)dialog.DialogResult=DialogResult.Cancel;
            else if(e.KeyCode==Keys.Enter)Accept();
            else if(e.KeyCode is Keys.Up or Keys.Down&&results.Items.Count>0)
                results.SelectedIndex=Math.Clamp(results.SelectedIndex+(e.KeyCode==Keys.Up?-1:1),0,results.Items.Count-1);
            else return;
            e.SuppressKeyPress=true;
        };
        var hint=Caption("↑ ↓  Избор      Enter  Изпълни      Esc  Затвори",342);
        SoftButton pin=null;
        pin=Btn("",()=>{
            if(results.SelectedItem is QuickCommand c)ToggleFavorite(c.Title);
            PinText();
        },344,true);
        void PinText(){
            pin.Enabled=results.SelectedItem is QuickCommand;
            pin.Text=results.SelectedItem is QuickCommand c&&Favorites.Contains(FavoriteName(c.Title))
                ?"Премахни от любими":"Добави в любими";
        }
        pin.Location=new(15,349);dialog.Controls.Add(pin);
        results.SelectedIndexChanged+=(_,_)=>PinText();
        search.TextChanged+=(_,_)=>PinText();
        hint.Location=new(15,312);dialog.Controls.AddRange([search,results,hint]);Filter();
        if(dialog.ShowDialog(this)==DialogResult.OK&&results.SelectedItem is QuickCommand command){
            view.Focus();command.Run();
        }
    }
}
