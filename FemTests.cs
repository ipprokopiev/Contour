partial class Contour {
    void TestFem(){
        var plate=ComponentMesh(new Sheet{part=new(){Steps=[Block(0) with{Id=1}]}});
        var grid=new Fem(plate,10);
        if(grid.Count!=180)throw new Exception("FEM box volume");
        for(int axis=0;axis<3;axis++){
            int side=2*axis;
            double length=grid.Size[axis],area=120000/length;
            var input=new Fem.Input(side,side+1,side+1,2*area,200000,0,235);
            var result=grid.Solve(input);
            var pressure=grid.Solve(input with{Direction=-1,Value=2});
            foreach(var r in new[]{result,pressure})
                if(Math.Abs(r.Area-area)>.001||Math.Abs(r.PeakMotion-2*length/200000)>1e-8||
                    r.Stress.Any(s=>Math.Abs(s-2)>.0001))throw new Exception("FEM axial patch test");
        }
        var drilled=ComponentMesh(StockPlate());
        try{new Fem(drilled,16);throw new Exception("FEM accepted filled bore");}
        catch(Exception ex) when(ex.Message.Contains("плътен блок")){}
        var bore=new Fem(drilled,24);
        if(bore.Count>=bore.N.Aggregate(1,(a,b)=>a*b))throw new Exception("FEM missing hole");
        var load=new Fem.Input(0,1,4,100,210000,.3,235);
        var bend=grid.Solve(load);
        // Cantilever end deflection FL³/(3EI), with I = width * depth³ / 12.
        var refined=new Fem(plate,24).Solve(load);
        double reference=100d*100*100*100/(3*210000d*40000);
        if(Math.Abs(refined.PeakMotion/reference-1)>.08)throw new Exception("FEM cantilever");
        var twice=grid.Solve(load with{Value=200});
        if(!(bend.PeakMotion>0)||Math.Abs(twice.PeakMotion/bend.PeakMotion-2)>.00001||
            Math.Abs(twice.Stress.Max()/bend.Stress.Max()-2)>.00001)throw new Exception("FEM linearity");
    }
}
