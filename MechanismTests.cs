using System.Text.Json;
using System.Numerics;

partial class Contour {
    void TestMechanisms(){
        var original=doc;
        try{
            var plate=new Sheet{part=new(){Steps=[Block(0) with{Id=1,Depth=10}]}};
            JointAnchor socket=new(new(0,0,5),new(0,0,1),2);
            Component root=new("Base",plate,Fixed:true);
            Component Moving(JointTravel t,double x=0)=>new("Moving",plate,Parent:1,Gap:25){
                Joint=new(socket,socket with{Point=new(x,0,5)}){Travel=t}};
            Component Pose(Component c){
                PartState state=new(){Components=[root,c]};
                Assemble(state);
                return state.Components[1];
            }
            void Near(double a,double b){
                if(!double.IsFinite(a)||Math.Abs(a-b)>.002)throw new Exception($"Mechanism {a} expected {b}");
            }
            var cyl=new JointTravel(TravelKind.Cylindrical,-180,180);
            var shaft=Pose(cyl.At(cyl.At(Moving(cyl),45),38,1));
            Near(shaft.Center.Z,38);Near(shaft.Rotation.Z,45);
            var ball=new JointTravel(TravelKind.Ball,-180,180);
            var tilted=Pose(ball.At(ball.At(Moving(ball),30,1),45,2));
            Near(tilted.Rotation.X,30);Near(tilted.Rotation.Y,45);Near(tilted.Center.Z,25);
            var planar=new JointTravel(TravelKind.Planar,-20,20);
            var xy=Pose(planar.At(planar.At(planar.At(Moving(planar),14),-10,1),60,2));
            Near(xy.Center.X,14);Near(xy.Center.Y,-10);Near(xy.Rotation.Z,60);
            var slot=new JointTravel(TravelKind.Slot,-10,10){Bearing=90};
            var pin=Pose(slot.At(slot.At(Moving(slot),50),-15,1));
            Near(pin.Center.Y,10);Near(pin.Center.X,0);Near(pin.Rotation.Z,-15);
            var screw=new JointTravel(TravelKind.Screw,-720,720){Pitch=-4};
            var nut=Pose(screw.At(Moving(screw),540));
            Near(nut.Center.Z,19);Near(screw.At(nut,0).Gap,25);
            var turn=new JointTravel(TravelKind.Revolute,-360,360);
            var gear=turn with{Drive=new(2,0,0,-.5,0,10,20,40)};
            var rack=new JointTravel(TravelKind.Slider,0,50){Drive=new(3,0,0,-.25,10,25)};
            doc=new(){part=new(){Components=[root,Moving(turn),Moving(gear,180),Moving(rack,360)]}};
            var session=new JointSession(Assemble(Part),2){Candidate=Parts[1],StopAtContact=false};
            var goal=turn.At(Parts[1],320);
            LimitMotion(session,ref goal);Near(goal.Joint.Twist,200);
            Parts[1]=goal;Assemble(Part);Near(Parts[2].Joint.Twist,-90);Near(Parts[3].Gap,50);
            doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
            Assemble(Part);Near(Parts[3].Center.Z,50);
            session.Candidate=Parts[1];goal=turn.At(Parts[1],-300);LimitMotion(session,ref goal);
            Near(goal.Joint.Twist,-200);
            if(AfterRemoval(Parts[3],2).Joint.Travel.Drive.Source!=2)throw new Exception("Renumber drive");
            doc=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/LinkedMotion.cntr1"));
            session=new(Assemble(Part),2){Candidate=Parts[1]};
            goal=Parts[1].Joint.Travel.At(Parts[1],60);
            if(LimitMotion(session,ref goal)!=null)throw new Exception("Motion example blocked");
            Parts[1]=goal;Assemble(Part);Near(Parts[2].Gap,3);
            var slide=new JointTravel(TravelKind.Slider,0,200);
            var driven=slide with{Drive=new(2,0,0,2,25,25)};
            Component stop=new("Stop",plate,new(180,0,75),Fixed:true);
            doc=new(){part=new(){Components=[root,Moving(slide),Moving(driven,180),stop]}};
            session=new(Assemble(Part),2){Candidate=Parts[1]};
            goal=slide.At(Parts[1],90);
            if(LimitMotion(session,ref goal)!=new ContactPair(3,4))throw new Exception("Driven part contact");
            Near(goal.Gap,45);
            Parts[1]=Moving(driven);
            try{Assemble(Part);throw new Exception("Self drive accepted");}catch(InvalidDataException){}
        }finally{doc=original;}
    }

    void TestMechanismUI(){
        var demo=JsonSerializer.Deserialize<Sheet>(File.ReadAllText("Examples/Motion.cntr1"));
        CommitAssembly(demo.part.Components,3,true);BeginJoint(Parts[2]);jointMode.StopAtContact=false;
        foreach(var type in new[]{TravelKind.Cylindrical,TravelKind.Ball,TravelKind.Planar,TravelKind.Slot,TravelKind.Screw}){
            ((ComboBox)right.Controls["jointKind"]).SelectedIndex=(int)type+1;
            var t=jointMode.Candidate.Joint.Travel;
            if(t.Kind!=type)throw new Exception("Motion selector");
            for(int i=0;i<t.Count();i++){
                if(i>0)((ComboBox)right.Controls["motionAxis"]).SelectedIndex=i;
                jointMode.Move(5+i);
                if(Math.Abs(t.Position(jointMode.Candidate,i)-5-i)>.001)throw new Exception("Axis movement");
            }
        }
        EndJoint(true);view.Refresh();Undo();Redo();
        if(Parts[2].Joint.Travel.Kind!=TravelKind.Screw)throw new Exception("Screw redo");
    }
}
