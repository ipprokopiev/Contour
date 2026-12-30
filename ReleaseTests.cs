using System.Text.Json;

partial class Contour {
    // These checks do not require a desktop, a GPU or a GitHub connection.
    static void ReleaseTests(){
        using var app=new Contour();
        TestRecovery(false);
        app.TestRevisions(false);
        TestFavoriteSettings();
        app.TestAdvanced();
        app.TestLoft();
        app.TestDirect();
        app.TestConstruction();
        foreach(var name in new[]{"Планка.2","Планка.2.json","Планка.2.CNTR1","Планка.2.JSON.cntr1"})
            if(ProjectPath(name)!="Планка.2.cntr1")throw new Exception("Project extension");
        if(app.tools.ContainsKey(3)||!app.tools.ContainsKey(4))
            throw new Exception("Unexpected sketch tools");
        if(app.updateButton.Right>app.home.Width-176||app.updateLabel.Right>app.updateButton.Left)
            throw new Exception("Update actions overlap");
        var saved=JsonSerializer.Deserialize<Sheet>("""{"metal":{"Radius":4},"list":[{"t":2},{"t":2,"bendRadius":1.5}]}""");
        var roundTrip=JsonSerializer.Serialize(saved);
        if(roundTrip.Contains("\"Radius\"")||saved.list[0]["bendRadius"]!=4||saved.list[1]["bendRadius"]!=1.5)
            throw new Exception("Legacy bend radius migration");
        app.doc=new(){w=300,h=230,metal=new(){Thickness=2,K=.4}};
        foreach(var (along,reverse) in new[]{(true,true),(false,false),(true,false),(false,true)}){
            var fold=app.Make(2,new(0,0));
            fold["bendRadius"]=3;
            fold["fromEnd"]=reverse?1:0;
            app.PlaceFold(fold,along,reverse?(along?230:300)-45:45);
            if(app.FoldOffset(fold)!=45)throw new Exception("Invalid edge reference");
            app.doc.list.Add(fold);
        }
        var body=app.BuildMetal();
        if(Math.Abs(body.Extent.Z-47.0155)>.001||body.Faces.Count<100)
            throw new Exception("Invalid sheet model");
        foreach(var path in new[]{"Examples/Box.json","Examples/U-Bracket.json"}){
            app.doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText(path));
            if(app.BuildMetal().FlatArea<=0)throw new Exception("Invalid example file");
        }
        app.TestReturnBox();
        app.TestWallGrowth();
        app.TestRules();
        app.TestSeams();
        app.TestProduction();
        app.TestPartGeometry();
        app.TestBodies();
        app.TestLinks();
        app.TestConstraints();
        app.TestExchange();
        app.TestAssembly(false);
        app.TestFem();
        app.TestSavedSketchGeometry();
        app.TestDrawingPdf();
        app.TestInspection(false);
        app.TestCurves();
        var fake=new Release("99.0.0",new string('A',64),50000,Convert.ToBase64String(new byte[64]));
        try{Release.Parse(JsonSerializer.SerializeToUtf8Bytes(fake));}
        catch(InvalidDataException){return;}
        throw new Exception("Untrusted update accepted");
    }
}
