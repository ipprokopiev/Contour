partial class Contour {
    static void TestFavoriteSettings(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            File.WriteAllText(file,"{broken");
            var prefs=new FavoriteSettings(file);
            if(prefs.Get("2D").Count!=0)throw new Exception("Damaged preferences");
            prefs.Save("2D",["B","A","B"]);prefs.Save("3D",["C"]);
            prefs=new(file);
            if(!prefs.Get("2D").SequenceEqual(["B","A"])||!prefs.Get("3D").SequenceEqual(["C"]))throw new Exception("Toolbar persistence");
        }finally{File.Delete(file);}
    }
    void TestFavoriteBar(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        var original=favoriteSettings;
        try{
            favoriteSettings=new(file);
            doc=new();history.Clear();Open();Fit();
            if(favoriteBar.Visible)throw new Exception("Default bar");
            string circle=tools[1].Text,rect=tools[4].Text;
            CustomizeFavorites(dlg=>{
                var list=(ListBox)dlg.Controls["available"];
                void Press(string title)=>dlg.Controls.OfType<Button>().Single(b=>b.Text==title).PerformClick();
                list.SelectedItem=circle;Press("Добави →");
                list.SelectedItem=rect;Press("Добави →");Press("↑ Нагоре");
                if(Environment.GetEnvironmentVariable("CONTOUR_FAVORITE_SAMPLE") is {} path){
                    using var bmp=new Bitmap(dlg.Width,dlg.Height);
                    dlg.DrawToBitmap(bmp,new(Point.Empty,bmp.Size));bmp.Save(path);
                }
                dlg.AcceptButton.PerformClick();
            });
            if(!favoriteBar.Visible||!Favorites.SequenceEqual([rect,circle])||history.Count!=0)throw new Exception("Customize bar");
            favoriteBar.Controls.OfType<SoftButton>().Single(b=>b.Text==circle).PerformClick();
            if(tool!=1)throw new Exception("Favorite action");
            doc=StockPlate();Open();Fit();
            if(favoriteBar.Visible)throw new Exception("Per-mode favorites");
            ToggleFavorite(filletTool.Text);RunFavorite(filletTool.Text);
            if(rim==null||favoriteBar.Enabled)throw new Exception("Busy favorite");
            Message msg=default;ProcessCmdKey(ref msg,Keys.Escape);
            doc=new();Open();Fit();
            if(!Favorites.SequenceEqual([rect,circle]))throw new Exception("Return to sketch");
            SaveFavorites(FavoriteActions().Keys.ToList());
            if(!overflow.Visible)throw new Exception("Favorites overflow");
            SaveFavorites([]);
            if(favoriteBar.Visible)throw new Exception("Clear bar");
        }finally{favoriteSettings=original;File.Delete(file);}
    }
}
