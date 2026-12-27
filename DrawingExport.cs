using System.Diagnostics;

partial class Contour {
    bool CanExportDrawing=>extension==null&&pull==null&&!reviewing&&!SelectingRegions&&body?.MeshOnly!=true&&
        (doc.metal!=null||Part!=null&&Part.Draft==null&&body?.Faces.Count>0);
    void ExportDrawing(){
        if(!CanExportDrawing||dragging||radiusDrag!=null||selectionDrag!=null)return;
        view.Focus();
        try{
            UseWaitCursor=true;
            DrawingPdf drawing;
            try{drawing=new DrawingPdf(doc.metal!=null?BuildMetal():BuildPart(Part.Steps,Part.Parameters,measure:true));}
            finally{UseWaitCursor=false;}
            DrawingDialog(drawing);
        }catch(Exception e){
            MessageBox.Show(this,e.Message,"Чертеж в PDF",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    void DrawingDialog(DrawingPdf drawing){
        using var dlg=new Form{Text="Contour",ClientSize=new Size(604,520),MaximizeBox=false,MinimizeBox=false,
            FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,
            BackColor=Color.White,Font=Ui(14),ForeColor=navy};
        var heading=Title("Габаритен чертеж в PDF",550,18);
        heading.Location=new(21,8);
        var hint=Caption("Изометрия и изгледи отпред, отляво и отгоре  ·  Първи ъгъл  ·  мм",562);
        hint.Location=new(22,48);
        dlg.Controls.AddRange([heading,hint]);
        TextBox Input(string label,int x,int y,int width,int length,string value=""){
            var cap=Caption(label,width);cap.Location=new(x,y);
            var field=new TextBox{MaxLength=length,Text=value};
            var frame=new InputFrame(field,label,width){Left=x,Top=y+28};
            field.TextAlign=HorizontalAlignment.Left;
            dlg.Controls.AddRange([cap,frame]);return field;
        }
        var name=Input("Наименование",24,85,315,38,documentName);
        var number=Input("Номер на чертежа",355,85,141,16,"001");
        var revision=Input("Ревизия",512,85,68,6,"01");
        var material=Input("Материал",24,154,270,30,doc.metal?.Rule?.Material is {} stock&&stock!="Без материал"?stock:"");
        var owner=Input("Собственик",310,154,270,30);
        var author=Input("Изработил",24,223,270,18);
        var approved=Input("Одобрил",310,223,270,18);
        var paperLabel=Caption("Формат",150);paperLabel.Location=new(24,299);
        var paper=new ComboBox{Location=new(24,328),Width=184,DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName="Формат",Font=Ui(15)};
        paper.Items.AddRange(["A4   210 × 297 мм","A3   420 × 297 мм","A2   594 × 420 мм"]);
        string Format()=>"A"+(4-paper.SelectedIndex);
        var scales=Caption("",356,58);scales.Location=new(224,303);
        paper.SelectedIndexChanged+=(_,_)=>{
            var layout=drawing.Arrange(Format());
            scales.Text="Мащаб   "+DrawingPdf.Ratio(layout.Scale)+"      Изометрия   "+DrawingPdf.Ratio(layout.IsoScale)+
                "\nПри печат изберете „Действителен размер“ (100%).";
        };
        paper.SelectedIndex=1;
        var hidden=new CheckBox{Left=24,Top=374,AutoSize=true,Text="Покажи скритите ръбове",Checked=true};
        var open=new CheckBox{Left=310,Top=374,AutoSize=true,Text="Отвори PDF след запис",Checked=true};
        var note=Caption("Чертежът съдържа само габаритните размери. Проверете ги преди производство.",560,42);
        note.Location=new(22,399);
        var cancel=ActionButton("Отказ","",96,dlg.Close);
        cancel.Location=new(304,457);cancel.DialogResult=DialogResult.Cancel;
        var save=ActionButton("Запази PDF","\uE74E",175,SaveDrawing,true);
        save.Location=new(405,457);
        dlg.Controls.AddRange([paperLabel,paper,scales,hidden,open,note,cancel,save]);
        dlg.AcceptButton=save;dlg.CancelButton=cancel;
        dlg.ShowDialog(this);
        void SaveDrawing(){
            if(string.IsNullOrWhiteSpace(name.Text)||string.IsNullOrWhiteSpace(number.Text)){
                note.Text="Въведете наименование и номер на чертежа.";note.ForeColor=warning;
                (string.IsNullOrWhiteSpace(name.Text)?name:number).Focus();return;
            }
            var info=new DrawingInfo(name.Text.Trim(),number.Text.Trim(),owner.Text.Trim(),author.Text.Trim(),
                approved.Text.Trim(),material.Text.Trim(),revision.Text.Trim(),Format(),hidden.Checked,doc.metal?.Thickness);
            using var file=new SaveFileDialog{Title="Запази чертеж",Filter="Чертеж в PDF (*.pdf)|*.pdf",
                AddExtension=true,DefaultExt="pdf",FileName=documentName+".pdf",OverwritePrompt=true};
            if(file.ShowDialog(dlg)!=DialogResult.OK)return;
            string path=file.FileName;
            if(!Path.GetExtension(path).Equals(".pdf",StringComparison.OrdinalIgnoreCase)){
                MessageBox.Show(dlg,"Изберете файл с разширение .pdf.","Contour");return;
            }
            try{
                dlg.UseWaitCursor=true;
                var bytes=drawing.Generate(info);
                string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid()+".tmp");
                try{File.WriteAllBytes(temp,bytes);File.Move(temp,path,true);}
                finally{if(File.Exists(temp))File.Delete(temp);}
            }catch(Exception e){
                MessageBox.Show(dlg,e.Message,"Неуспешен запис на PDF",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;
            }finally{dlg.UseWaitCursor=false;}
            status.Text="    Чертежът е записан в "+path;
            bool launch=open.Checked;
            dlg.Close();
            if(launch){
                try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
                catch(Exception){MessageBox.Show(this,"Чертежът е записан. Не успях да го отворя автоматично.\n"+path,"Contour");}
            }
        }
    }
}
