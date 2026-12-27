partial class Contour {
    void TestDirectUI(){
        var block=Block(0) with{Id=1};
        using var step=new MemoryStream();
        BuildPart([block],stepOutput:step);
        doc=new(){part=new(){Steps=[block with{Import=new(false,step.ToArray())}],NextId=2}};
        Open();Fit();view.Refresh();
        StartDirect("PressPull");view.Refresh();
        var pt=new Point(view.Width/2,view.Height/2);
        var click=new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0);
        ModelDown(click);PartMouseUp(click);view.Capture=false;view.Refresh();
        if(feature.Preview==null)throw new Exception("STEP face "+feature.Note.Text);
        if(feature.Preview.Volume<=120000)throw new Exception("Direct preview");
        EndForm(true);
        double volume=body.Volume;
        doc=System.Text.Json.JsonSerializer.Deserialize<Sheet>(System.Text.Json.JsonSerializer.Serialize(doc));
        Open();view.Refresh();CheckVolume(body,volume);
        StartForm("PressPull",1);feature.Amount.Text="-2";feature.Update();
        if(feature.Preview==null||feature.Preview.Volume>=120000)throw new Exception("Direct edit");
        EndForm(false);CheckVolume(body,volume);
    }
    void TestDirect(){
        var block=Block(0) with{Id=1};
        var stock=BuildPart([block]);
        DirectFace Top(PartBody b)=>b.FaceReference(b.Faces.FindIndex(t=>t.BendId>0&&b.Planes[t.BendId-1].Plane.N.Z>.999));
        var top=Top(stock);
        PartStep Edit(string kind,double value,int axis=0,DirectFace face=null,double angle=0)=>block with{
            Id=3,Depth=value,Form=new FormFeature(kind,"1",axis,0,2,angle){Direct=new(face,"2")}};
        PartBody Run(PartStep edit)=>BuildPart([block,edit]);
        CheckVolume(Run(Edit("PressPull",5,0,top)),150000);
        CheckVolume(Run(Edit("PressPull",-5,0,top)),90000);
        CheckVolume(Run(Edit("Scale",2)),960000);
        var split=Run(Edit("SplitBody",0));
        if(split.Bodies.Count!=2)throw new Exception("Split body");
        CheckVolume(split,120000);
        var divided=Run(Edit("SplitFace",0,0,top));
        if(divided.Planes.Count!=7)throw new Exception("Split face");
        CheckVolume(divided,120000);
        if(divided.Edges.Count<=stock.Edges.Count)throw new Exception("Split edge display");
        var draft=Run(Edit("Draft",4,0,top));
        CheckVolume(draft,120000);
        if(draft.Extent.Z<23)throw new Exception("Draft "+draft.Extent);
        CheckVolume(Run(Edit("MoveFace",2,0,top,4)),132000);
        var other=block with{Id=2,Operation=BodyMode.New,Plane=block.Plane with{Origin=block.Plane.Origin+new P3(25,0,0)}};
        for(int i=0;i<3;i++)CheckVolume(BuildPart([block,other,Edit("Combine",1,i)]),new[]{150000,30000,90000}[i]);
        var hole=block with{Id=2,Cut=true,Items=[CircleAt(50,30,10)]};
        var cut=BuildPart([block,hole]);
        var wall=cut.FaceReference(cut.Faces.FindIndex(t=>t.BendId==0));
        CheckVolume(BuildPart([block,hole,Edit("DeleteFace",1,0,wall)]),120000);
    }
}
