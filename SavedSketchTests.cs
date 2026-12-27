using System.Text.Json;
using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    static Sheet SketchSample()=>JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Sketches.cntr1"));

    void TestSavedSketchGeometry(){
        doc=SketchSample();RestorePart();ShowSketches();
        regionView.SavedSelection=["2/1.2","2/1.3","3/4.2"];
        double volume=body.Volume,area=98*Math.PI+540;
        var cut=PreviewSaved(true,-5,false);
        CheckVolume(cut,volume-5*area);
        CheckVolume(PreviewSaved(true,-1,true),volume-15*area);
        CheckVolume(PreviewSaved(false,8,false),volume+8*area);
        if(cut.Resolved.Count!=5||cut.Resolved[3].SketchSource!=2||cut.Resolved[3].Regions.Length!=2||
           cut.Resolved[4].SketchSource!=3||Part.Steps.Count!=3)throw new Exception("Batch selection");
        var saved=JsonSerializer.Deserialize<List<PartStep>>(JsonSerializer.Serialize(cut.Resolved));
        saved[0]=saved[0] with{Depth=22};
        saved[1].Items[1]["d"]=10;
        var resized=BuildPart(saved);
        if(resized.Resolved[3].Items[1]["d"]!=10||Math.Abs(resized.Resolved[4].Plane.Origin.Z-22)>.001)
            throw new Exception("Sketch link did not follow source");
        saved.RemoveAt(1);
        try{BuildPart(saved);throw new Exception("Dangling sketch source");}
        catch(InvalidOperationException){}
        // Reuse two profiles on perpendicular faces.
        var side=new SketchPlane("Лице",new(80,45,15),new(0,-1,0),new(0,0,-1));
        Item slot=new(){{"t",4},{"x",30},{"y",4},{"w",10},{"h",6}};
        Part.Steps.Add(new(side,90,15,[slot,new(slot){["x"]=52}],-4,true,new(){{"w",90},{"h",15}}){Id=4,Regions=["4.1"]});
        RestorePart();ShowSketches();
        regionView.SavedSelection=["2/1.2","4/4.2"];
        CheckVolume(PreviewSaved(true,-2,false),body.Volume-2*(49*Math.PI+60));
        CheckVolume(PreviewSaved(false,4,false),body.Volume+4*(49*Math.PI+60));
    }

    void TestSavedSketchUI(){
        doc=SketchSample();history.Clear();redo.Clear();Open();Fit();view.Refresh();
        var original=JsonSerializer.Serialize(doc);
        void Click(string name)=>((SoftButton)right.Controls.Find(name,true).Single()).PerformClick();
        sketchesTool.PerformClick();view.Refresh();
        if(!Reusing||!SelectingRegions||addTool.Enabled||cutTool.Enabled||regionView.Areas.Count!=7)
            throw new Exception("Sketch list");
        Click("eye1");Click("sketch2");
        if(SelectedKeys.Length!=3)throw new Exception("Select whole sketch");
        Click("eye2");
        if(SelectedKeys.Length!=0)throw new Exception("Hidden selection");
        Click("eye2");
        var pt=Point.Round(RegionPoint(new(80,23),Part.Steps[1]));
        var e=new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0);
        ModelDown(e);PartMouseUp(e);
        Click("region3");Click("region5");view.Refresh();
        if(!SelectedKeys.ToHashSet().SetEquals(["2/1.2","2/1.3","3/4.2"])||!cutTool.Enabled||!addTool.Enabled)
            throw new Exception("Pick profiles from two sketches");
        MouseEventArgs MoveBy(int y)=>new(MouseButtons.Left,1,pt.X,pt.Y+y,0);
        var camera=regionView.Camera;
        var scale3=view.Basis(camera,yaw,elevation,modelZoom).Factor;
        int travel=Math.Max(5,(int)Math.Round(6*scale3*Math.Cos(elevation)));
        ModelDown(e);ModelMove(MoveBy(-travel));view.Refresh();
        if(pull is not {Drag:true,Cut:false,Value:>0}||pull.Targets.Count!=3||pull.Camera!=camera||pullTimer.Enabled)
            throw new Exception("Live multi-profile pull");
        PartMouseUp(MoveBy(-travel));view.Capture=false;view.Refresh();
        double area=98*Math.PI+540;
        CheckVolume(pull.Result,body.Volume+area*pull.Value);
        // Grab the raised cap and push back through the sketch in the same gesture.
        ModelDown(MoveBy(-travel));ModelMove(MoveBy(travel));view.Refresh();
        if(pull is not {Drag:true,Cut:true,Value:>0}||pull.ThroughButton==null||StepCount!=3)
            throw new Exception("Pull to cut transition");
        PartMouseUp(MoveBy(travel));view.Capture=false;view.Refresh();
        CheckVolume(pull.Result,body.Volume-area*pull.Value);
        ClosePull(false);
        if(history.Count!=0||SelectedKeys.Length!=3||JsonSerializer.Serialize(doc)!=original)
            throw new Exception("Cancel direct pull");
        addTool.PerformClick();view.Refresh();
        if(pull?.Result==null||!view.Ready)throw new Exception("Saved extrude preview");
        ClosePull(false);
        if(!SelectingRegions||SelectedKeys.Length!=3||JsonSerializer.Serialize(doc)!=original)
            throw new Exception("Return from preview");
        cutTool.PerformClick();pull.ThroughButton.PerformClick();ClosePull(true);view.Refresh();
        if(StepCount!=5||Reusing||history.Count!=1||!Part.Steps[^1].Through)throw new Exception("Apply group");
        Undo();view.Refresh();
        if(StepCount!=3||JsonSerializer.Serialize(doc)!=original)throw new Exception("Undo batch");
        Redo();view.Refresh();
        if(StepCount!=5||Part.Steps[3].SketchSource!=2)throw new Exception("Redo batch");
        ShowSketches(3);
        if(regionView.Areas.Count!=7)throw new Exception("Duplicate source sketches");
        Message m=default;
        ProcessCmdKey(ref m,Keys.Control|Keys.A);
        if(SelectedKeys.Length!=3)throw new Exception("Select visible profiles");
        ProcessCmdKey(ref m,Keys.Escape);
        if(SelectingRegions||!inModel)throw new Exception("Exit sketch list");
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));Open();Fit();
        double before=body.Volume;
        SelectOperation(3);Click("editSource");
        if(!Part.Editing||StepCount!=1||doc.list.Count!=3)throw new Exception("Edit reused source");
        doc.list[1]["d"]=10;
        Click("applySketch");view.Refresh();
        if(!inModel||Part.Steps.Count!=5||Part.Steps[3].Items[1]["d"]!=10||
            !Part.Steps[3].Through||Part.Steps[1].Depth!=-6)throw new Exception("Update reused cut");
        CheckVolume(body,before+15*24*Math.PI);
        ShowSketches();Click("editSketch2");
        doc.list[0]["d"]=12;
        finishTool.PerformClick();Click("applySketch");
        CheckVolume(body,before+(15*24+6*13)*Math.PI);
        ShowSketches();Click("editSketch1");
        doc.w=170;Click("applySketch");
        if(Part.Steps.Count!=5||Part.Steps[0].Width!=170||Part.Steps[0].Depth!=15)
            throw new Exception("Edit extrusion after cuts");
        CheckVolume(body,before+(15*24+6*13)*Math.PI+10*90*15);
    }
}
