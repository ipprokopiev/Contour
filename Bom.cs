using System.Globalization;
using System.Text.Json;
using System.Security.Cryptography;

record BomData(string Material,double? Density,double? Weight=null,decimal? Price=null);

partial class Contour {
    sealed class BomRow(string name,double? volume,BomData data){
        public readonly List<int> Members=[];
        public string Name=>name;
        public double? Volume=>volume;
        public BomData Data=data;
        public int Count=>Members.Count;
        public double? Unit=>Data.Weight??(Volume*Data.Density/1e9);
        public double? Weight=>Unit*Count;
        public decimal? Cost=>Data.Price*Count;
    }
    sealed record Bill(string Title,string Currency,List<BomRow> Rows){
        public int Count=>Rows.Sum(r=>r.Count);
        public double? Weight=>Rows.Any(r=>r.Weight==null)?null:Rows.Sum(r=>r.Weight);
        public decimal? Cost=>Rows.Any(r=>r.Cost==null)?null:Rows.Sum(r=>r.Cost);
    }
    static string Kg(double? value)=>value?.ToString("0.000###",CultureInfo.InvariantCulture).Replace('.',',')??"—";
    static string Money(decimal? value)=>value?.ToString("0.00##",CultureInfo.InvariantCulture).Replace('.',',')??"—";
    static string BomName(string name){
        const string suffix=" · копие";
        while(name.EndsWith(suffix,StringComparison.Ordinal))name=name[..^suffix.Length];
        return name;
    }
    static BomData BomDefaults(Sheet s){
        string material=s.metal?.Rule?.Material;
        if(string.IsNullOrWhiteSpace(material)||material=="Без материал")material=s.Drawing?.Info.Material??"";
        if(material=="Без материал")material="";
        double rho=s.metal?.Density??StockDensity(material);
        return new(material,rho>0?rho:null);
    }
    Bill MakeBill(){
        Dictionary<Sheet,string> keys=[];
        Dictionary<(string,string,BomData),BomRow> groups=[];
        List<BomRow> rows=[];
        for(int i=0;i<Parts.Count;i++){
            var c=Parts[i];var s=c.Source;
            if(!keys.TryGetValue(s,out string key)){
                // Placement, joints, display names in the browser and drawing annotations do not define a part.
                var bytes=JsonSerializer.SerializeToUtf8Bytes(new{s.metal,s.w,s.h,s.list,s.extra,s.Links,s.part?.Steps,s.part?.Parameters});
                keys[s]=key=Convert.ToHexString(SHA256.HashData(bytes));
            }
            string name=BomName(c.Name);
            var data=c.Specification??BomDefaults(s);
            var identity=(key,name,data);
            if(!groups.TryGetValue(identity,out var row)){
                double? volume=ComponentMesh(s) switch{
                    MetalModel m=>m.FlatArea*s.metal.Thickness,
                    PartBody {MeshOnly:false,Volume:>0} solid=>solid.Volume,
                    _=>null};
                groups[identity]=row=new(name,volume,data);
                rows.Add(row);
            }
            row.Members.Add(i);
        }
        return new(documentName,Part.BomCurrency??"EUR",rows);
    }
    void StoreBill(Bill bill){
        var next=Parts.ToList();
        foreach(var row in bill.Rows)foreach(int i in row.Members){
            var c=next[i];
            next[i]=c with{Specification=row.Data==BomDefaults(c.Source)?null:row.Data};
        }
        string currency=bill.Currency=="EUR"?null:bill.Currency;
        if(Part.BomCurrency==currency&&Parts.SequenceEqual(next))return;
        Push();Part.Components=next;Part.BomCurrency=currency;
    }
}
