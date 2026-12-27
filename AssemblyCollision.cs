partial class Contour {
    readonly record struct ContactPair(int A,int B);
    string PairName(ContactPair pair){
        string Name(int id)=>$"№{id} {Parts[id-1].Name}"+(Parts[id-1].Hidden?" (скрит)":"");
        return Name(pair.A)+"  ↔  "+Name(pair.B);
    }
    void CheckAssembly(){
        UseWaitCursor=true;
        try{
            var mesh=Assemble(new(){Components=Parts.ToList()},true);
            var groups=mesh.Faces.ToLookup(f=>f.BendId);
            var raw=groups.ToDictionary(g=>g.Key,g=>new CollisionMesh(g,false));
            Dictionary<int,CollisionMesh> inside=[];
            CollisionMesh Inner(int id)=>inside.TryGetValue(id,out var m)?m:inside[id]=new CollisionMesh(groups[id],true);
            List<string> report=[];
            body.Contacts=[];
            for(int i=1;i<=Parts.Count;i++)for(int j=i+1;j<=Parts.Count;j++){
                if(!raw[i].Intersects(raw[j]))continue;
                bool overlap=Inner(i).Intersects(Inner(j));
                report.Add((overlap?"Пресичане":"Допир")+"   ·   "+PairName(new(i,j)));
                body.Contacts.Add(i);body.Contacts.Add(j);
            }
            view.Refresh();
            status.Text=report.Count==0?"    Няма открити сблъсъци или допир.":$"    Двойки в контакт   ·   {report.Count}   ·   Изберете детайл за край на прегледа.";
            if(report.Count>0){
                using var dialog=new Form{Text="Проверка за сблъсъци",Size=new(540,330),StartPosition=FormStartPosition.CenterParent};
                dialog.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
                    BackColor=Color.White,Font=Ui(15),Dock=DockStyle.Fill,Text=string.Join(Environment.NewLine,report)});
                UseWaitCursor=false;dialog.ShowDialog(this);
            }
        }finally{UseWaitCursor=false;}
    }

    ContactPair? LimitMotion(JointSession session,ref Component desired){
        if(!session.StopAtContact||session.Candidate is not {} start||desired.Joint.Travel is not {} travel||
           start.Joint.Travel?.Kind!=travel.Kind||start.Joint.Flip!=desired.Joint.Flip)return null;
        var goal=desired;
        double angle=goal.Joint.Twist-start.Joint.Twist,shift=goal.Gap-start.Gap;
        if(angle==0&&shift==0)return null;
        Component At(double t)=>goal with{Gap=start.Gap+t*shift,Joint=goal.Joint with{Twist=start.Joint.Twist+t*angle,Travel=null}};
        var hit=SweepAssembly(session.Id,session.Original,angle,shift,At,out double fraction);
        if(hit==null)return null;
        var limited=At(fraction);
        desired=limited with{Joint=limited.Joint with{Travel=travel}};
        if(!travel.Allows(travel.Position(desired)))desired=start;
        return hit;
    }
    ContactPair? SweepAssembly(int id,PartBody original,double angle,double shift,Func<double,Component> at,out double fraction){
        fraction=1;
        // A rigid branch moves together. A bounds-based link can also change
        // its position relative to its parent when the parent rotates.
        int[] branch=new int[Parts.Count+1];
        branch[id]=id;
        for(int i=id+1;i<=Parts.Count;i++){
            int parent=branch[Parts[i-1].Parent];
            if(parent!=0)branch[i]=angle!=0&&Parts[i-1].Joint==null?i:parent;
        }
        List<ContactPair> pairs=[];
        for(int i=1;i<branch.Length;i++)for(int j=1;j<branch.Length;j++)
            if(branch[i]!=0&&(branch[j]==0||branch[i]>branch[j]))pairs.Add(new(i,j));
        if(pairs.Count==0)return null;
        CollisionMesh[] Pose(double t,CollisionMesh[] fixedPose=null){
            var parts=Parts.ToList();parts[id-1]=at(t);
            var scene=Assemble(new(){Components=parts},true);
            var meshes=new CollisionMesh[branch.Length];
            foreach(var group in scene.Faces.Where(f=>fixedPose==null||branch[f.BendId]!=0).GroupBy(f=>f.BendId))
                meshes[group.Key]=new CollisionMesh(group,true);
            if(fixedPose!=null)for(int i=1;i<branch.Length;i++)if(branch[i]==0)meshes[i]=fixedPose[i];
            return meshes;
        }
        var initial=Pose(0);
        ContactPair? hit=null;
        double stop=1;
        bool Search(double a,CollisionMesh[] left,double b,CollisionMesh[] right,int depth){
            double earliest=double.PositiveInfinity;
            ContactPair pair=default;
            foreach(var p in pairs){
                double time=left[p.A].First(right[p.A],left[p.B],right[p.B]);
                if(time<earliest){earliest=time;pair=p;}
            }
            if(earliest>1)return false;
            if(angle!=0&&depth<13&&(b-a)*Math.Abs(angle)>.0005){
                double mid=(a+b)*.5;
                var middle=Pose(mid,initial);
                return Search(a,left,mid,middle,depth+1)||Search(mid,middle,b,right,depth+1);
            }
            hit=pair;
            // Keep the accepted pose on the approach side of the contact.
            double margin=angle==0?2*CollisionMesh.Skin/Math.Abs(shift):b-a;
            stop=Math.Max(0,a+(b-a)*earliest-margin);
            return true;
        }
        // One turn spans all possible poses of a purely rotary joint.
        double span=shift==0&&Math.Abs(angle)>360?360/Math.Abs(angle):1;
        // Bound chord error for long arms as well as limiting the angle.
        double radius=Math.Max(1,original.Extent.Length());
        double step=Math.Clamp(Math.Sqrt(8*.015/radius)*180/Math.PI,.25,2);
        int segments=Math.Max(1,(int)Math.Ceiling(Math.Abs(angle)*span/step));
        if(segments>1440)throw new InvalidOperationException("Променете отстоянието и ъгъла поотделно.");
        var previous=initial;
        for(int i=1;i<=segments;i++){
            double t=span*i/segments;
            var next=Pose(t,initial);
            if(Search(span*(i-1)/segments,previous,t,next,0))break;
            previous=next;
        }
        fraction=stop;
        return hit;
    }
}
