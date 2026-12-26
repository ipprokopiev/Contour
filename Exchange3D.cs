using OCC.Core.STEPControl;
using OCC.Core.IFSelect;
using OCC.Core.BRepBuilderAPI;
using OCC.Core.TopAbs;
using OCC.Core.TopExp;
using OCC.Core.TopoDS;
using OCC.Core.gp;
using System.Numerics;
using System.Globalization;
using System.Text;

record ImportedGeometry(bool Mesh,byte[] Data);

sealed partial class PartBody {
    public bool MeshOnly;
    public static void WriteFacetedStep(RenderMesh mesh,Stream output){
        if(mesh.Faces.Count>20000)throw new InvalidOperationException("За фасетъчен STEP използвайте мрежа с до 20 000 лица.");
        using var sewing=new BRepBuilderAPI_Sewing(.0001);
        void Face(Vector3 a,Vector3 b,Vector3 c){
            if(Vector3.Cross(b-a,c-a).LengthSquared()<1e-16f)return;
            using var polygon=new BRepBuilderAPI_MakePolygon();
            foreach(var v in new[]{a,b,c})polygon.Add(new gp_Pnt(v.X,v.Y,v.Z));
            polygon.Close();
            using var wire=polygon.Wire();
            using var builder=new BRepBuilderAPI_MakeFace(wire,true);
            using var face=builder.Face();
            sewing.Add(face);
        }
        foreach(var f in mesh.Faces){Face(f.A,f.B,f.C);Face(f.A,f.C,f.D);}
        sewing.Perform();
        if(sewing.NbFreeEdges()!=0||sewing.NbMultipleEdges()!=0)
            throw new InvalidOperationException("Мрежата не образува затворени тела. Използвайте STL.");
        using var joined=sewing.SewedShape();
        using var shells=new TopExp_Explorer(joined,TopAbs_ShapeEnum.TopAbs_SHELL);
        var result=new PartBody();
        try{
            foreach(var s in shells){
                using var shell=TopoDS.Shell(s);
                using var builder=new BRepBuilderAPI_MakeSolid(shell);
                var solid=builder.Solid();
                if(Mass(solid)<0)solid.Reverse();
                result.Store((result.Bodies.Count+1).ToString(),solid,[]);
            }
            result.WriteStep(output);
        }finally{result.ReleaseSolid();}
    }
    public void ImportGeometry(ImportedGeometry source){
        using var input=new MemoryStream(source.Data,false);
        if(source.Mesh){ReadStl(input);return;}
        using var reader=new STEPControl_Reader();
        if(reader.ReadStream("model.step",input)!=IFSelect_ReturnStatus.IFSelect_RetDone||reader.TransferRoots()==0)
            throw new InvalidOperationException("Невалиден STEP файл.");
        using var shape=reader.OneShape();
        foreach(var piece in Pieces(shape))Store((Bodies.Count+1).ToString(),piece,[]);
        if(Bodies.Count==0)throw new InvalidOperationException("STEP файлът няма затворени тела.");
        Volume=Bodies.Values.Sum();Finish();
    }
    public void WriteStep(Stream output){
        using var writer=new STEPControl_Writer();
        foreach(var shape in solids.Values)
            if(writer.Transfer(shape,STEPControl_StepModelType.STEPControl_AsIs)!=IFSelect_ReturnStatus.IFSelect_RetDone)
                throw new InvalidOperationException("Неуспешно преобразуване в STEP.");
        if(solids.Count==0||writer.WriteStream(output)!=IFSelect_ReturnStatus.IFSelect_RetDone)
            throw new InvalidOperationException("Неуспешен запис на STEP.");
    }
    void ReadStl(MemoryStream data){
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        void Add(Vector3 a,Vector3 b,Vector3 c){
            if(!float.IsFinite(a.LengthSquared()+b.LengthSquared()+c.LengthSquared())||Faces.Count>=2000000)
                throw new InvalidDataException("Невалидна или прекалено голяма мрежа.");
            if(Vector3.Cross(b-a,c-a).LengthSquared()==0)return;
            min=Vector3.Min(min,Vector3.Min(a,Vector3.Min(b,c)));
            max=Vector3.Max(max,Vector3.Max(a,Vector3.Max(b,c)));
            Faces.Add(new(a,b,c,c,false));
        }
        using var reader=new BinaryReader(data);
        data.Position=80;
        if(data.Length>=84&&84L+reader.ReadUInt32()*50L==data.Length){
            Vector3 V()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            while(data.Position<data.Length){V();Add(V(),V(),V());reader.ReadUInt16();}
        }else{
            data.Position=0;
            using var ascii=new StreamReader(data);
            Vector3[] tri=new Vector3[3];int count=0;
            while(ascii.ReadLine() is {} line){
                var words=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(words.Length==0||!words[0].Equals("vertex",StringComparison.OrdinalIgnoreCase))continue;
                float F(int i)=>float.Parse(words[i],NumberStyles.Float,CultureInfo.InvariantCulture);
                tri[count++]=new(F(1),F(2),F(3));
                if(count==3){Add(tri[0],tri[1],tri[2]);count=0;}
            }
            if(count!=0)throw new InvalidDataException("Непълен триъгълник.");
        }
        if(Faces.Count==0)throw new InvalidDataException("STL файлът няма триъгълници.");
        Center=(min+max)/2;Extent=max-min;MeshOnly=true;
    }
    public static void WriteStl(RenderMesh mesh,Stream output){
        using var w=new BinaryWriter(output,Encoding.ASCII,true);
        w.Write(new byte[80]);w.Write(0);int count=0;
        void V(Vector3 p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
        void Triangle(Vector3 a,Vector3 b,Vector3 c){
            var n=Vector3.Cross(b-a,c-a);
            if(n.LengthSquared()==0)return;
            V(Vector3.Normalize(n));V(a);V(b);V(c);w.Write((ushort)0);count++;
        }
        foreach(var f in mesh.Faces){Triangle(f.A,f.B,f.C);Triangle(f.A,f.C,f.D);}
        if(count==0)throw new InvalidDataException("Няма повърхности за експорт.");
        output.Position=80;w.Write(count);output.Position=output.Length;
    }
}
