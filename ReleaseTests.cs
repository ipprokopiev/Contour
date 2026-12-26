using System.Text.Json;

partial class Contour {
    // These checks do not require a desktop, a GPU or a GitHub connection.
    static void ReleaseTests(){
        using var app=new Contour();
        app.doc=new(){w=300,h=230,metal=new(){Thickness=2,Radius=3,K=.4}};
        foreach(var (along,reverse) in new[]{(true,true),(false,false),(true,false),(false,true)}){
            var fold=app.Make(2,new(0,0));
            fold["fromEnd"]=reverse?1:0;
            app.PlaceFold(fold,along,reverse?(along?230:300)-45:45);
            if(app.FoldOffset(fold)!=45)throw new Exception("Invalid edge reference");
            app.doc.list.Add(fold);
        }
        var body=app.BuildMetal();
        if(Math.Abs(body.Extent.Z-47.0155)>.001||body.Faces.Count<100)
            throw new Exception("Invalid sheet model");
        var fake=new Release("99.0.0",new string('A',64),50000,Convert.ToBase64String(new byte[64]));
        try{Release.Parse(JsonSerializer.SerializeToUtf8Bytes(fake));}
        catch(InvalidDataException){return;}
        throw new Exception("Untrusted update accepted");
    }
}
