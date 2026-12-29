using System.IO.Compression;
using System.Xml.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

partial class Contour {
    static byte[] BomPdf(Bill bill){
        using var pdf=new PdfDocument();
        pdf.Info.Title=bill.Title+" - Спецификация";pdf.Info.Creator="Contour";
        const int limit=16;
        int pages=(bill.Rows.Count+limit-1)/limit;
        for(int p=0;p<pages;p++){
            var page=pdf.AddPage();page.Width=XUnit.FromMillimeter(297);page.Height=XUnit.FromMillimeter(210);
            using var g=XGraphics.FromPdfPage(page);
            void Box(int y,int h,XColor color)=>g.DrawRectangle(new XSolidBrush(color),28,y,786,h);
            ShopText(g,"CONTOUR    /    СПЕЦИФИКАЦИЯ",28,19,510,10,ShopBlue,true);
            ShopText(g,bill.Title,28,35,670,18,ShopInk,true);
            ShopText(g,$"Лист {p+1} / {pages}",733,30,82,10,ShopInk,true);
            Box(73,34,ShopPale);
            ShopText(g,$"{bill.Rows.Count} позиции     /     {bill.Count} бр.",39,81,238,11,ShopInk,true);
            ShopText(g,"Общо тегло   "+Kg(bill.Weight)+" кг",280,81,245,11,ShopInk,true);
            ShopText(g,"Себестойност   "+Money(bill.Cost)+" "+bill.Currency,530,81,280,11,ShopInk,true);
            int[] edges=[28,63,268,410,458,542,627,714,814];
            void Line(int y,string[] values,bool header=false){
                for(int i=0;i<values.Length;i++){
                    var font=ShopFont(9.5,header);int width=edges[i+1]-edges[i]-12;
                    double size=9.5*Math.Min(1,width/Math.Max(1,g.MeasureString(values[i],font).Width));
                    var state=g.Save();
                    g.TranslateTransform(edges[i]+6,y);
                    double ratio=Math.Min(1,size/7);
                    g.ScaleTransform(ratio,1);
                    var rect=new XRect(0,0,width/ratio,23);
                    g.DrawString(values[i],ShopFont(Math.Max(7,size),header),header?XBrushes.White:new XSolidBrush(ShopInk),
                        rect,i<3?XStringFormats.CenterLeft:XStringFormats.CenterRight);
                    g.Restore(state);
                }
            }
            Box(120,23,ShopInk);
            Line(120,["№","Детайл","Материал","Брой","кг / бр.","Общо кг","Цена / бр.","Стойност"],true);
            for(int i=0;i<limit&&p*limit+i<bill.Rows.Count;i++){
                int n=p*limit+i,y=143+i*24;
                var r=bill.Rows[n];
                if(i%2==1)Box(y,24,ShopPale);
                Line(y,[(n+1).ToString(),r.Name,r.Data.Material, r.Count.ToString(),Kg(r.Unit),Kg(r.Weight),Money(r.Data.Price),Money(r.Cost)]);
            }
            g.DrawLine(new XPen(ShopBlue,.6),28,537,814,537);
            ShopText(g,"Включени са и скритите детайли. Всички цени са в "+bill.Currency+".",28,543,760,9,ShopInk);
            if(bill.Weight==null||bill.Cost==null)ShopText(g,"Знакът „—“ показва липсващи данни. Непълните суми не са изчислени.",28,559,770,9,ShopOrange);
        }
        using var ms=new MemoryStream();pdf.Save(ms,false);return ms.ToArray();
    }

    // Write a self-contained Office Open XML package without requiring Excel on the CAD workstation.
    static void BomExcel(Bill bill,Stream output){
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,true);
        void Put(string name,XElement xml){
            using var file=zip.CreateEntry(name).Open();
            xml.Save(file,SaveOptions.DisableFormatting);
        }
        XNamespace main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace pkg="http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace ct="http://schemas.openxmlformats.org/package/2006/content-types";
        XAttribute A(string key,object value)=>new(key,value);
        XElement E(string key,params object[] contents)=>new(main+key,contents);
        XElement Type(string path,string kind)=>new(ct+"Override",A("PartName","/xl/"+path),
            A("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml."+kind+"+xml"));
        Put("[Content_Types].xml",new(ct+"Types",
            new XElement(ct+"Default",A("Extension","rels"),A("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ct+"Default",A("Extension","xml"),A("ContentType","application/xml")),
            Type("workbook.xml","sheet.main"),Type("styles.xml","styles"),Type("worksheets/sheet1.xml","worksheet")));
        XElement Link(int n,string kind,string path)=>new(pkg+"Relationship",A("Id","rId"+n),A("Type",rel.NamespaceName+"/"+kind),A("Target",path));
        Put("_rels/.rels",new(pkg+"Relationships",Link(1,"officeDocument","xl/workbook.xml")));
        Put("xl/_rels/workbook.xml.rels",new(pkg+"Relationships",Link(1,"worksheet","worksheets/sheet1.xml"),Link(2,"styles","styles.xml")));
        Put("xl/workbook.xml",E("workbook",new XAttribute(XNamespace.Xmlns+"r",rel.NamespaceName),
            E("sheets",E("sheet",A("name","Спецификация"),A("sheetId",1),new XAttribute(rel+"id","rId1"))),
            E("calcPr",A("calcMode","autoNoTable"),A("fullCalcOnLoad",1),A("iterate",1),A("iterateCount",100),A("iterateDelta","0.001"))));
        XElement FontDef(string color,int size=10,bool bold=false)=>E("font",bold?E("b"):null,E("sz",A("val",size)),E("color",A("rgb","FF"+color)),E("name",A("val","Arial")));
        XElement Fill(string kind,string rgb=null)=>E("fill",E("patternFill",A("patternType",kind),rgb==null?null:E("fgColor",A("rgb","FF"+rgb))));
        XElement Style(int font,int fill=0,int format=0,int border=0)=>E("xf",A("numFmtId",format),A("fontId",font),A("fillId",fill),
            A("borderId",border),A("xfId",0),A("applyNumberFormat",1),A("applyFill",1),A("applyFont",1),A("applyBorder",1),A("applyAlignment",1),
            E("alignment",A("vertical","center"),A("wrapText",1)));
        Put("xl/styles.xml",E("styleSheet",
            E("numFmts",A("count",2),E("numFmt",A("numFmtId",164),A("formatCode","#,##0.000###")),E("numFmt",A("numFmtId",165),A("formatCode","#,##0.00##"))),
            E("fonts",A("count",5),FontDef("192F4A"),FontDef("192F4A",14,true),FontDef("FFFFFF",10,true),FontDef("0059BC"),FontDef("192F4A",10,true)),
            E("fills",A("count",4),Fill("none"),Fill("gray125"),Fill("solid","192F4A"),Fill("solid","EAF3FF")),
            E("borders",A("count",2),E("border"),E("border",E("bottom",A("style","thin"),E("color",A("rgb","FF0059BC"))))),
            E("cellStyleXfs",A("count",1),E("xf",A("numFmtId",0),A("fontId",0),A("fillId",0),A("borderId",0))),
            E("cellXfs",A("count",10),Style(0),Style(1,0,0,1),Style(2,2),Style(3),Style(0,0,164),Style(3,0,165),Style(0,0,165),Style(4,3),Style(4,3,164),Style(4,3,165)),
            E("cellStyles",A("count",1),E("cellStyle",A("name","Normal"),A("xfId",0),A("builtinId",0)))));
        var data=E("sheetData");
        void Row(int n,int height,params XElement[] cells)=>data.Add(E("row",A("r",n),A("ht",height),A("customHeight",1),cells));
        XElement Text(string at,string text,int style=0)=>E("c",A("r",at),A("s",style),A("t","inlineStr"),E("is",E("t",text)));
        XElement Cell(string at,object value,int style=0,string formula=null)=>E("c",A("r",at),A("s",style),
            formula!=null&&value==null?A("t","str"):null,formula!=null?E("f",formula):null,
            value==null&&formula==null?null:E("v",value??"—"));
        Row(2,28,Text("B2",bill.Title,1));
        Row(3,20,Text("B3","Спецификация",7));
        Row(4,22,Text("B4","Включени са скритите детайли. Попълнете липсващото тегло или цена за пълни суми."));
        string[] labels=["№","Детайл","Материал","Брой","кг / бр.","Общо кг","Цена / бр. ("+bill.Currency+")","Стойност ("+bill.Currency+")"];
        Row(5,32,labels.Select((s,i)=>Text(((char)('B'+i))+"5",s,2)).ToArray());
        int n=5;
        foreach(var r in bill.Rows){
            n++;
            Row(n,Math.Max(28,16*Math.Max(1+r.Name.Length/30,1+r.Data.Material.Length/20)),
                Cell("B"+n,n-5),Text("C"+n,r.Name),Text("D"+n,r.Data.Material),Cell("E"+n,r.Count,3),Cell("F"+n,r.Unit,4),
                Cell("G"+n,r.Weight,4,$"IF(COUNT(E{n}:F{n})=2,E{n}*F{n},\"—\")"),Cell("H"+n,r.Data.Price,5),
                Cell("I"+n,r.Cost,6,$"IF(COUNT(E{n},H{n})=2,E{n}*H{n},\"—\")"));
        }
        string Total(string col)=>$"IF(COUNT({col}6:{col}{n})=ROWS({col}6:{col}{n}),SUM({col}6:{col}{n}),\"—\")";
        Row(n+1,24,Text("B"+(n+1),"",7),Text("C"+(n+1),"Общо",7),Text("D"+(n+1),"",7),
            Cell("E"+(n+1),bill.Count,7,Total("E")),Text("F"+(n+1),"",7),Cell("G"+(n+1),bill.Weight,8,Total("G")),
            Text("H"+(n+1),"",7),Cell("I"+(n+1),bill.Cost,9,Total("I")));
        int[] widths=[2,6,40,28,10,16,16,19,21];
        Put("xl/worksheets/sheet1.xml",E("worksheet",E("sheetPr",E("pageSetUpPr",A("fitToPage",1))),
            E("sheetViews",E("sheetView",A("showGridLines",0),A("workbookViewId",0),
                E("pane",A("ySplit",5),A("topLeftCell","A6"),A("activePane","bottomLeft"),A("state","frozen")))),
            E("cols",widths.Select((w,i)=>E("col",A("min",i+1),A("max",i+1),A("width",w),A("customWidth",1)))),data,
            E("autoFilter",A("ref","B5:I"+n)),E("mergeCells",A("count",3),Enumerable.Range(2,3).Select(i=>E("mergeCell",A("ref",$"B{i}:I{i}")))),
            E("pageSetup",A("orientation","landscape"),A("paperSize",9),A("fitToWidth",1),A("fitToHeight",0))));
    }
}
