using Item=System.Collections.Generic.Dictionary<string,double>;
using System.Text.Json;

partial class Contour {
    void TestConstraints(){
        static void Check(bool ok,string name){if(!ok)throw new Exception("Constraint "+name);}
        static void Count(List<Item> items,List<SketchRelation> links,int n){
            var matrix=new ConstraintMatrix(items,links);
            Check(matrix.Freedom==n,$"rank {matrix.Freedom} vs {n}");
        }
        List<Item> items=[CircleAt(10,20,10),CircleAt(30,40,4)];
        List<SketchRelation> links=[new("equal",0,1),new("equal",1,0)];
        Count(items,links,5);
        items[0]["locked"]=1;Count(items,links,2);
        links.Add(new("center",0,1));SolveLinks(items,links,[]);Count(items,links,0);
        Check(new ConstraintMatrix(items,links).Mobile.Count==0,"fully constrained");
        items=[SegmentAt(0,0,10,0),SegmentAt(10,0,10,5),SegmentAt(10,5,0,5),SegmentAt(0,5,0,0)];
        links=[];
        for(int i=0;i<4;i++){links.Add(new(i%2==0?"horizontal":"vertical",i));links.Add(new("joint",i,(i+1)%4,Ends:1));}
        Count(items,links,4);
        items[0]["x2"]=15;SolveLinks(items,links,[0]);
        Check(ErrorNorm(items,links)<1e-14&&Math.Abs(items[1]["x2"]-15)<1e-6&&items[0]["x2"]==15,"closed rectangle");
        links.AddRange([new("pin",0,Ends:0),new("pin",0,Ends:1),new("pin",0,Ends:2,Value:15),new("pin",1,Ends:3,Value:5)]);
        SolveLinks(items,links,[]);Count(items,links,0);
        string before=JsonSerializer.Serialize(items);
        try{SolveLinks(items,[..links,new("vertical",0)],[]);throw new Exception("Conflict expected");}
        catch(InvalidOperationException){}
        Check(before==JsonSerializer.Serialize(items),"atomic conflict");
        var circle=CircleAt(10,30,10);var axis=SegmentAt(50,0,50,60);axis["guide"]=1;
        items=[circle,axis,CircleAt(90,30,10),CircleAt(20,30,10),SegmentAt(5,30,5,45),SegmentAt(5,45,20,45.01)];
        bool Has(int i,string kind)=>Recognize(items,i,.1).Any(l=>l.Kind==kind);
        Check(Has(2,"mirror")&&Has(3,"touch")&&Has(4,"vertical")&&Has(4,"touch")&&Has(5,"joint")&&Has(5,"horizontal"),"inference");
        doc=new(){list=items};
        Check(Infer(5,.1,false)==2&&doc.list[5]["y2"]==45,"automatic");
        doc=JsonSerializer.Deserialize<Sheet>(JsonSerializer.Serialize(doc));
        SolveLinks(doc.list,doc.Links,[]);Check(doc.Links.Count==2,"reload");
        Check(Release.Current>new Version("1.0.44"),"version");
    }
    void TestConstraintUI(){
        doc=new(){list=[CircleAt(20,20,10)]};history.Clear();Open();Fit();Choose(0,0);view.Refresh();
        if(!freedomButton.Visible||degrees!=3||right.Controls["pinDimension"]==null)throw new Exception("Freedom indicator");
        doc.Links=[new("pin",0,Value:20)];
        double dx=8,dy=12;LimitDrag([0],ref dx,ref dy);
        if(dx!=0||dy!=12)throw new Exception("Partially constrained drag");
        doc.Links=[new("pin",0,Value:20),new("pin",0,Value:20,Ends:1),new("pin",0,Value:10,Ends:4)];
        Choose(0);view.Refresh();
        if(degrees!=0||SketchInk(doc.list[0],0,false)!=Color.Black)throw new Exception("Fully defined");
        Choose(0,0);
        if(SetValue(Selected,"d",12)||Selected["d"]!=10||SketchInk(Selected,0,true)!=warning)throw new Exception("Fixed dimension");
        Choose(0,0);view.Refresh();
        if(SketchInk(Selected,0,true)!=selectionInk)throw new Exception("Selection ink");
        doc=new(){list=[SegmentAt(20,20,50,20.01)]};Open();Fit();InferAll();
        if(doc.Links.Count!=0)throw new Exception("Exact scan");
        doc.list[0]["y2"]=20;InferAll();if(doc.Links.Count!=1)throw new Exception("Scan");Undo();
        if(doc.Links.Count!=0)throw new Exception("Undo inference");
    }
}
