partial class Contour {
    void TestShortcuts(){
        TestFavoriteBar();
        Message message=default;
        void Press(Keys key){
            if(!ProcessCmdKey(ref message,key))throw new Exception("Shortcut missing "+key);
        }
        doc=new(){list=[CircleAt(20,25,10)]};history.Clear();redo.Clear();Open();Fit();
        foreach(var (key,id) in new[]{(Keys.L,6),(Keys.C,1),(Keys.R,4),(Keys.F,7)}){
            Press(key);if(tool!=id)throw new Exception("Sketch shortcut "+key);
        }
        Press(Keys.Escape);Choose(0,0);Press(Keys.D);
        if(!right.Controls.Find("property_d",true).Single().Focused||TryShortcut(Keys.L,false)||TryShortcut(Keys.S,false))
            throw new Exception("Text field shortcut conflict");
        view.Focus();if(!TryShortcut(Keys.R,true)||tool!=0)throw new Exception("Keyboard repeat");
        doc=new(){part=new()};Open();Fit();
        BeginSketch(Block(0).Plane,100,60);
        Press(Keys.E);if(pull==null||TryShortcut(Keys.L,false))throw new Exception("Extrusion shortcut");
        Press(Keys.Enter);view.Refresh();Press(Keys.F);
        if(rim==null)throw new Exception("3D radius shortcut");
        Press(Keys.Escape);
        BeginSketch(Block(0).Plane,100,60);doc.list=[CircleAt(50,30,10)];
        Press(Keys.Q);ToggleArea(0);Press(Keys.Q);
        if(pull?.Automatic!=true)throw new Exception("Quick pull shortcut");
        Press(Keys.Escape);EditContours();
        var source=new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}};
        doc=new(){part=new(){Components=[new("Test",source)]}};Open();Fit();SelectComponent(1);
        if(AvailableCommands().Count(c=>c.Key==Keys.M)!=1||TryShortcut(Keys.E,false))throw new Exception("Assembly shortcuts");
        CommitAssembly([Parts[0] with{Fixed=true}],1);
        if(AvailableCommands().Any(c=>c.Key==Keys.M))throw new Exception("Fixed component shortcut");
    }
}
