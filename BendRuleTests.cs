using System.Text.Json;

partial class Contour {
    static PressRule SampleRule()=>new("Тест","Машина 1",.4,2.5,12,4,
        ParseTable(["Thickness;Angle;Radius;Method;Value","2;90;2;BA;4,5","2;90;3;BD;4,2"]));
    void TestRules(){
        var rule=SampleRule();
        void Near(double a,double b){
            if(Math.Abs(a-b)>1e-6)throw new Exception($"Press rule {a} expected {b}");
        }
        var m=new MetalSettings{Rule=rule,Thickness=2};
        var ba=BendData.For(m,-Math.PI/2,2);
        Near(ba.BA,4.5);Near(ba.BD,3.5);
        var bd=BendData.For(m,Math.PI/2,3);
        Near(bd.BA,5.8);Near(bd.BD,4.2);
        Near(BendData.For(m,Math.PI/3,2).BA,Math.PI/3*2.8);
        Near(BendData.For(new(){Thickness=1,Rule=rule},Math.PI/2,3).BA,Math.PI/2*3.4);
        if(!ParseTable(PressCsv(rule.Rows)).SequenceEqual(rule.Rows))throw new Exception("Press CSV");
        foreach(var bad in new[]{new[]{"2;90;3;BD;11"},new[]{"2;0;2;BA;4"},new[]{"2;90;2;BA;4","2;90;2;BD;4"}}){
            try{ParseTable(bad);}
            catch(InvalidOperationException){continue;}
            throw new Exception("Bad press table");
        }
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            WriteRule(path,rule);WriteRule(path,rule with{Factor=.42});
            Near(ReadRules(path).Single().Factor,.42);
        }finally{if(File.Exists(path))File.Delete(path);}
        doc=new(){metal=m,w=100,h=80};
        var next=AddFlanges(BuildMetal(),[1],20,90,3,1,BendPlacement.Outside);
        Near(next.Sheet.h,105.8);Near(next.Mesh.Allowance,5.8);
        doc.list.Add(Make(2,new(0,12)));
        doc.list.Add(CircleAt(50,22,10));
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        Near(BuildMetal().Allowance,4.5);
        var warnings=PressWarnings(doc);
        if(warnings.Count!=3||!warnings.Any(w=>w.Contains("изрез 2")))throw new Exception(string.Join(" / ",warnings));
        doc.list[1]["y"]=26;
        if(PressWarnings(doc).Count!=2)throw new Exception("Hole clearance");
        doc.list[0]["a"]=60;
        if(!PressWarnings(doc).Any(t=>t.Contains("няма точен ред")))throw new Exception("Missing table row");
        doc.list[0]["a"]=90;
        doc.metal.Rule=null;
        if(PressWarnings(doc).Count!=0)throw new Exception("Legacy rules");
        Near(BuildMetal().Allowance,Math.PI/2*2.8);
    }
    void TestRulesUI(){
        doc=new(){metal=new(){Thickness=2},w=180,h=120};
        doc.list.Add(Make(2,new(0,10)));
        history.Clear();Open();Fit();Choose(0,0);
        ApplyPressRule(SampleRule());
        if(!bendInfo.Text.Contains("4,5")||!pressSummary.Text.Contains("Проверки"))throw new Exception("Press summary");
        PressDialog(dialog=>{
            var tabs=dialog.Controls.OfType<TabControl>().Single();
            if(tabs.SelectedIndex!=1||!tabs.SelectedTab.Controls.OfType<TextBox>().Single().Text.Contains("BA 4,5"))
                throw new Exception("Press report");
            tabs.SelectedIndex=0;
            var grid=tabs.SelectedTab.Controls.OfType<DataGridView>().Single();
            grid.Rows[0].Cells[4].Value="4,7";
            dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="Приложи").PerformClick();
        });
        if(doc.metal.Rule.Rows[0].Value!=4.7)throw new Exception("Press table edit");
        Undo();Undo();
        if(doc.metal.Rule!=null)throw new Exception("Undo press rule");
        Redo();
        if(doc.metal.Rule?.Rows.Length!=2)throw new Exception("Redo press rule");
    }
}
