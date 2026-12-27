using System.Drawing.Drawing2D;

sealed class InputFrame:Panel{
    public readonly TextBox Field;
    public bool Error {get;private set;}
    public InputFrame(TextBox field,string name,int width){
        DoubleBuffered=true;Field=field;Size=new Size(width,34);
        field.AccessibleName=name;field.BorderStyle=BorderStyle.None;
        field.Font=new Font("Segoe UI",15,FontStyle.Regular,GraphicsUnit.Pixel);
        field.TextAlign=HorizontalAlignment.Right;
        field.Location=new Point(8,(Height-field.PreferredHeight)/2);
        field.Width=width-17;field.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        field.Enter+=(_,_)=>{UpdateColors();field.SelectAll();};
        field.Leave+=(_,_)=>UpdateColors();
        field.KeyDown+=(_,e)=>{if(e.Control&&e.KeyCode==Keys.A){field.SelectAll();e.SuppressKeyPress=true;}};
        MouseDown+=(_,_)=>field.Focus();
        Controls.Add(field);UpdateColors();
    }
    public void ShowError(bool error){Error=error;UpdateColors();}
    void UpdateColors(){
        Field.BackColor=Error?Color.FromArgb(255,239,239):Field.Focused?Color.White:Color.FromArgb(241,244,248);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using var fill=new SolidBrush(Field.BackColor);
        using var outline=new Pen(Error?Color.Firebrick:Field.Focused?Color.FromArgb(0,100,219):Color.FromArgb(224,229,236),Field.Focused?1.8f:1f);
        var bounds=new Rectangle(1,1,Width-3,Height-3);
        g.FillRoundedRectangle(fill,bounds,new Size(8,8));g.DrawRoundedRectangle(outline,bounds,new Size(8,8));
    }
}

partial class Contour{
    double[] AskValues(string title,string[] fields,double[] values,Func<double[],bool> valid,string note){
        bool converting=title=="От скица към ламарина";bool creating=fields.Length>=2&&!converting&&title!="Равнина спрямо лице"&&title!="Положение на детайла"&&title!="Връзка по геометрия"&&title!="Граници на движение"&&title!="Преместване";
        if(title==ExtraName(Extra.Linear)||title==ExtraName(Extra.Circular)||title is "Точка от кривата" or "Зъбна предавка" or "Свързано движение")creating=false;
        int offset=creating?80:60;
        int bottom=offset+fields.Length*48;
        int explanation=note!=null?68:0;
        using var dlg=new Form{Text="Contour",Font=Font,ForeColor=navy,BackColor=Color.White,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            ClientSize=new Size(398,bottom+explanation+103),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false};
        var heading=Title(title,350,18);heading.Location=new Point(22,9);dlg.Controls.Add(heading);
        if(creating)dlg.Controls.Add(new Label{Text="Можете да промените размера и по-късно.",Location=new Point(22,52),Width=357,Height=24,Font=Ui(14),ForeColor=muted});
        var inputs=new List<InputFrame>();
        for(int i=0;i<fields.Length;i++){
            int y=offset+i*48;
            var caption=Title(fields[i],158,11);caption.Location=new Point(22,y);caption.Height=34;
            var control=new InputFrame(new TextBox{Text=Num(values[i])},fields[i],188){Location=new Point(186,y)};
            inputs.Add(control);dlg.Controls.AddRange([caption,control]);
        }
        if(note!=null)dlg.Controls.Add(new Label{Text=note,Left=22,Top=bottom,Width=350,Height=explanation,ForeColor=muted});
        var error=new Label{Left=22,Top=bottom+explanation,Width=355,Height=34,ForeColor=warning,Font=Ui(13)};
        dlg.Controls.Add(error);
        var ok=ActionButton(creating?(fields.Length==2?"Създай скица":"Създай лист"):"Приложи","",165,()=>dlg.DialogResult=DialogResult.OK,true);
        var cancel=Btn("Отказ",()=>dlg.Close(),135);
        ok.Location=new Point(211,dlg.ClientSize.Height-59);cancel.Location=new Point(66,ok.Top);
        dlg.Controls.AddRange([ok,cancel]);dlg.AcceptButton=ok;dlg.CancelButton=cancel;
        void ValidateInputs(){
            string message="";
            for(int i=0;i<inputs.Count;i++){
                bool bad=!Parse(inputs[i].Field.Text,out values[i]);
                if(bad)message="Въведете число с точка или запетая.";
                else if((creating||converting)&&values[i]<=0){bad=true;message="Размерите трябва да са по-големи от нула.";}
                inputs[i].ShowError(bad);
            }
            if(message==""&&!valid(values)){
                message="Стойността е извън допустимите граници.";
                inputs[0].ShowError(true);
            }
            error.Text=message;ok.Enabled=message=="";
            ok.BackColor=ok.Enabled?blue:Color.FromArgb(235,238,244);
        }
        foreach(var input in inputs)input.Field.TextChanged+=(_,_)=>ValidateInputs();
        ValidateInputs();
        dlg.Shown+=(_,_)=>{inputs[0].Field.Focus();inputs[0].Field.SelectAll();};
        return dlg.ShowDialog(this)==DialogResult.OK?values:null;
    }
}
