using System.Text;
using System.Text.Json;

partial class Contour {
    void TestNest(bool ui){
        var old=doc;
        try{
            doc=new(){metal=new(){Thickness=2},w=200,h=100,list=[CircleAt(40,25,10)]};
            doc.list.Add(Make(2,new(0,55)));
            var before=JsonSerializer.Serialize(doc);
            var part=PrepareBlank(doc,"Планка",5);
            var size=new StockSize(425,225,5,10,false,0);
            var plan=Nest([part],size);
            if(plan.Count!=2||plan[0].Items.Count!=4||plan[1].Items.Count!=1||
                Math.Abs(plan[0].Waste-100*(1-4*(20000-25*Math.PI)/(425*225)))>.001)throw new Exception("Nesting fill");
            var other=PrepareBlank(new(){metal=new(){Thickness=3},w=30,h=40},"Капак",1);
            if(Nest([part,other],size).Count!=3)throw new Exception("Nesting thickness");
            var small=PrepareBlank(new(){metal=new(){Thickness=2},w=30,h=40},"Малка планка",4);
            var mixed=Nest([part with{Count=2},small],size with{Rotate=true});
            if(mixed.Count!=1||mixed[0].Items.Count!=6)throw new Exception("Mixed sheet");
            var placed=mixed[0].Items;
            for(int i=0;i<placed.Count;i++){
                var p=placed[i];var rect=p.Item.Job.Bounds;
                double right=p.X+(p.Turn?rect.Height:rect.Width),bottom=p.Y+(p.Turn?rect.Width:rect.Height);
                if(p.X<10||p.Y<10||right>415||bottom>215)throw new Exception("Nesting margin");
                foreach(var q in placed.Take(i)){
                    var b=q.Item.Job.Bounds;
                    if(right+5>q.X&&bottom+5>q.Y&&q.X+(q.Turn?b.Height:b.Width)+5>p.X&&q.Y+(q.Turn?b.Width:b.Height)+5>p.Y)
                        throw new Exception("Nesting gap");
                }
            }
            var one=part with{Count=1,Grain=1};
            var tall=new StockSize(120,220,3,10,true,2);
            void Reject(StockSize stock){
                try{Nest([one],stock);}catch(InvalidOperationException){return;}
                throw new Exception("Forbidden rotation");
            }
            Reject(tall with{Rotate=false});Reject(tall with{Grain=1});Reject(tall with{Margin=10.01});
            var rotated=Nest([one],tall).Single();
            if(!rotated.Items.Single().Turn)throw new Exception("Missing rotation");
            using var output=new MemoryStream();WriteDxf(output,true,layout:rotated);
            string data=Encoding.ASCII.GetString(output.ToArray());
            if(!data.Contains("CIRCLE\r\n8\r\nCUT\r\n10\r\n85\r\n20\r\n170")||!data.Contains("BEND_UP")||
                before!=JsonSerializer.Serialize(doc))throw new Exception("Nested DXF");
            var sample=Environment.GetEnvironmentVariable("CONTOUR_TEST_NEST");
            if(sample!=null&&!ui)File.WriteAllBytes(sample+".dxf",output.ToArray());
            if(!ui)return;
            Open();Fit();view.Refresh();
            NestDialog(dlg=>{
                var grid=dlg.Controls.OfType<DataGridView>().Single();
                var pages=dlg.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="Лист");
                var inputs=dlg.Controls.OfType<InputFrame>().ToArray();
                inputs[0].Field.Text="425";inputs[1].Field.Text="225";inputs[3].Field.Text="5";
                grid.Rows[0].Cells[1].Value=5;
                dlg.Controls.OfType<Button>().Single(b=>b.Text=="Изчисли разкроя").PerformClick();
                if(pages.Items.Count!=2)throw new Exception("Nest pages "+dlg.Controls.OfType<Label>().First(l=>l.Height==56).Text);
                if(sample!=null){
                    using var bmp=new Bitmap(dlg.Width,dlg.Height);
                    dlg.DrawToBitmap(bmp,new(Point.Empty,bmp.Size));bmp.Save(sample+".png");
                }
                pages.SelectedIndex=1;inputs[2].Field.Text="15";
                if(pages.Enabled)throw new Exception("Stale nesting export");
            });
        }finally{doc=old;}
    }
}
