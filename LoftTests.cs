partial class Contour {
    void TestLoft(){
        var bottom=Block(0) with{Id=1,SketchOnly=true,Items=[CircleAt(50,30,20)]};
        var top=bottom with{Id=2,Items=[CircleAt(50,30,10)]};
        var loft=Block(0) with{Id=3,Operation=BodyMode.New,
            Form=new FormFeature("Loft",null,0,0,2){Sections=[new(1,"1.1"),new(2,"1.1",30)]}};
        CheckVolume(BuildPart([bottom,top,loft]),1750*Math.PI);
        CheckVolume(BuildPart([bottom,top with{Items=bottom.Items},loft]),3000*Math.PI);
        var square=bottom with{Items=[],Width=60,Plane=SketchPlane.Principal(0,60,60)};
        var transition=loft with{Form=loft.Form with{Sections=[new(1,"frame"),new(2,"1.1",40)]}};
        var result=BuildPart([square,top,transition]);
        if(result.Volume<Math.PI*25*40||result.Volume>3600*40||result.Bodies.Count!=1)throw new Exception("Square to circle");
        var three=loft with{Form=loft.Form with{Ruled=true,Count=3,Sections=[new(1,"1.1"),new(2,"1.1",15),new(1,"1.1",30)]}};
        CheckVolume(BuildPart([bottom,top,three]),1750*Math.PI);
        var stock=Block(0) with{Id=4};
        CheckVolume(BuildPart([bottom,top,stock,loft with{Operation=BodyMode.Cut}]),120000-Math.PI*20*(100+200d/3+400d/9)/3);
        try{BuildPart([bottom,loft]);throw new Exception("Missing Loft section");}catch(InvalidOperationException){}
    }
    void TestLoftUI(){
        doc=new(){part=new()};Open();Fit();
        BeginSketch(Block(0).Plane,100,60);
        doc.list=[CircleAt(50,30,20)];CompleteSketch();SaveSection();
        if(Part.Steps.Count!=1||body.Faces.Count!=0)throw new Exception("Standalone sketch");
        BeginSketch(Block(0).Plane,100,60);
        doc.list=[CircleAt(50,30,10)];CompleteSketch();SelectVisibleAreas();
        StartForm("Loft");view.Refresh();
        if(feature?.Preview==null)throw new Exception("Loft preview "+feature?.Note.Text);
        CheckVolume(feature.Preview,1750*Math.PI);
        EndForm(true);
        doc=System.Text.Json.JsonSerializer.Deserialize<Sheet>(System.Text.Json.JsonSerializer.Serialize(doc));
        Open();view.Refresh();CheckVolume(body,1750*Math.PI);
        StartForm("Loft",2);view.Refresh();
        feature.Amount.Text="0";feature.Update();
        if(feature.Apply.Enabled)throw new Exception("Coplanar sections");
        feature.Amount.Text="60";feature.Update();CheckVolume(feature.Preview,3500*Math.PI);
        EndForm(false);
        EditSourceSketch(1);doc.list[0]["d"]=10;ApplySketchChanges();CheckVolume(body,750*Math.PI);
    }
}
