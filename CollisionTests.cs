partial class Contour {
    void TestCollisions(){
        var original=doc;
        try{
            Sheet Plate(double depth)=>new(){part=new(){Steps=[Block(0) with{Id=1,Depth=depth}]}};
            var plate=Plate(10);
            JointAnchor center=new(new(0,0,5),new(0,0,1));
            JointAnchor moving=new(new(0,0,5),new(0,0,-1));
            var slide=new JointTravel(TravelKind.Slider,0,200);
            Component part=new("Slide",plate,Parent:1,Gap:20){Joint=new(moving,center){Travel=slide}};
            Component stop=new("Stop",Plate(.1),new(0,0,50),Hidden:true);
            doc=new(){part=new(){Components=[new("Base",plate,Fixed:true),part,stop]}};
            var session=new JointSession(Assemble(Part),2){Candidate=part};
            var goal=slide.At(part,160);
            var pair=LimitMotion(session,ref goal);
            if(pair!=new ContactPair(2,3)||Math.Abs(goal.Gap-44.95)>.002)throw new Exception($"Thin hidden stop {goal.Gap}");
            session.Candidate=goal;
            var back=slide.At(goal,20);
            if(LimitMotion(session,ref back)!=null||back.Gap!=20)throw new Exception("Cannot retreat");
            session.Candidate=part;
            var down=slide.At(part,0);
            if(LimitMotion(session,ref down)==null||Math.Abs(down.Gap-10)>.002)throw new Exception("Parent contact");
            var meshes=Assemble(Part,true).Faces.ToLookup(f=>f.BendId);
            var raw=new CollisionMesh(meshes[1],false);
            var touching=meshes[2].Select(f=>{
                var v=new System.Numerics.Vector3(0,0,10);
                return f with{A=f.A-v,B=f.B-v,C=f.C-v,D=f.D-v};
            }).ToArray();
            if(!raw.Intersects(new(touching,false))||new CollisionMesh(meshes[1],true).Intersects(new(touching,true)))
                throw new Exception("Resting contact classification");
            if(raw.Intersects(new(meshes[2],false)))throw new Exception("False collision");
            var small=new CollisionMesh(meshes[1].Select(f=>new RenderMesh.Face(f.A*.2f,f.B*.2f,f.C*.2f,f.C*.2f,false)),false);
            if(!raw.Intersects(small))throw new Exception("Contained part");
            doc=System.Text.Json.JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Motion.cntr1"));
            var arm=Parts[1];var turn=arm.Joint.Travel;
            session=new(Assemble(Part),2){Candidate=arm};
            var rotated=turn.At(arm,90);
            if(LimitMotion(session,ref rotated)!=null)throw new Exception("Demo blocked");
            doc=System.Text.Json.JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Contact.cntr1"));
            session=new(Assemble(Part),2){Candidate=Parts[1]};
            if(LimitMotion(session,ref rotated)==null||rotated.Joint.Twist<=30||rotated.Joint.Twist>=90)
                throw new Exception($"Rotation contact {rotated.Joint.Twist}");
            session.Candidate=rotated;
            var retreat=Parts[1];
            if(LimitMotion(session,ref retreat)!=null)throw new Exception("Cannot reverse rotation");
            session=new(Assemble(Part),3){Candidate=Parts[2]};
            var pin=Parts[2] with{Gap=12};
            if(LimitMotion(session,ref pin)!=new ContactPair(3,5)||Math.Abs(pin.Gap-5)>.002)
                throw new Exception($"Pin contact {pin.Gap}");
        }finally{doc=original;}
    }
}
