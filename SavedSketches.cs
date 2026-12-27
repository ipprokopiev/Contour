partial class Contour {
    void ShowSketches(int only=0){
        if(!inModel||Part==null||Part.Draft!=null||reviewing||pull!=null)return;
        try{
            var sketches=Part.Steps.Where(s=>!s.Suppressed&&s.Import==null&&s.SketchSource==0&&s.Treatment==null&&(s.Form==null||s.Form.Kind=="Revolve")).ToArray();
            var regions=BuildRegionView(sketches,true);
            if(only!=0)foreach(var step in sketches)if(step.Id!=only)regions.Hidden.Add(step.Id);
            regionView=regions;
            activeStep=-1;choosingPlane=false;requestedCut=null;picked=over=0;
            Choose(0);
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;}
    }
    void HideSketches(){
        regionView=null;over=0;requestedCut=null;
        Choose(0);
    }
    void SketchHeading(PartStep source){
        int id=source.Id;
        bool visible=!regionView.Hidden.Contains(id);
        var areas=regionView.Areas.Where(a=>a.Source.Id==id).ToArray();
        int count=areas.Count(a=>SelectedKeys.Contains(a.Key));
        var row=new Surface{Width=218,Height=50,Margin=new Padding(3,6,3,1)};
        var eye=ActionButton("","\uE7B3",38,()=>{
            if(!regionView.Hidden.Remove(id))regionView.Hidden.Add(id);
            SetAreas(regionView.Areas.Where(a=>regionView.Visible(a)&&SelectedKeys.Contains(a.Key)).Select(a=>a.Key).ToArray());
        });
        eye.Name="eye"+id;eye.Chosen=visible;eye.Bounds=new(0,5,38,38);
        eye.ForeColor=muted;
        eye.AccessibleName=visible?$"Скрий скица D{id}":$"Покажи скица D{id}";
        help.SetToolTip(eye,eye.AccessibleName);
        var group=ActionButton(BrowserName("S"+id,$"Скица D{id}"),"",177,()=>{
            regionView.Hidden.Remove(id);
            var keys=SelectedKeys.ToHashSet();
            foreach(var area in areas){
                if(count==areas.Length)keys.Remove(area.Key);else keys.Add(area.Key);
            }
            SetAreas(keys.ToArray());
        });
        group.Bounds=new(40,0,source.Form==null?137:177,49);group.Name="sketch"+id;
        group.Symbol=count==areas.Length?"\uE73E":"\uE739";
        group.Detail=visible?$"{source.Plane.Name}   ·   {count} от {areas.Length}":"Скрита";
        group.Chosen=count>0;
        help.SetToolTip(group,"Избери или откажи всички контури от тази скица.");
        row.Controls.AddRange([eye,group]);
        if(source.Form==null){
            var edit=ActionButton("","\uE70F",38,()=>EditSourceSketch(id),false,false);
            edit.Name="editSketch"+id;edit.Bounds=new(179,5,38,38);
            edit.AccessibleName=$"Редактирай скица D{id}";
            help.SetToolTip(edit,edit.AccessibleName);row.Controls.Add(edit);
        }
        right.Controls.Add(row);
    }
    IEnumerable<SketchArea> ChosenAreas()=>regionView.Areas.Where(a=>SelectedKeys.Contains(a.Key));

    // A cut usually travels against the sketch normal. On the original base
    // plane the entire part may be on the positive side instead.
    int CutSense(PartStep source){
        if(source==null)return 1;
        var plane=source.Plane;
        foreach(var f in body.Faces){
            if(plane.Distance(new(f.A.X,f.A.Y,f.A.Z))<-.00001||
               plane.Distance(new(f.B.X,f.B.Y,f.B.Z))<-.00001||
               plane.Distance(new(f.C.X,f.C.Y,f.C.Z))<-.00001)return 1;
        }
        return -1;
    }
    PartBody PreviewSaved(bool cut,double depth,bool through,BodyMode mode=BodyMode.Auto,string[] targets=null){
        var steps=Part.Steps.ToList();
        int nextId=Part.NextId;
        var groups=ChosenAreas().GroupBy(a=>a.Source.Id).ToArray();
        foreach(var group in groups){
            var source=group.First().Source;
            steps.Add(new PartStep(source.Plane,source.Width,source.Height,source.Items,
                cut||mode==BodyMode.Intersect?depth*CutSense(source):depth,cut,source.Frame){
                Id=nextId++,SketchSource=source.Id,Through=through,
                Operation=mode,TargetBodies=targets,
                Batch=groups.Length>1&&(mode is BodyMode.Intersect or BodyMode.Join||targets!=null)?Part.NextId:0,
                Regions=group.Select(a=>a.Profile).ToArray()
            });
        }
        if(steps.Count==Part.Steps.Count)throw new InvalidOperationException("Изберете поне един контур.");
        // Build every selected sketch before committing a single undo entry.
        return BuildPart(steps);
    }
}
