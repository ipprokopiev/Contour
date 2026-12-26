partial class Contour {
    string spacingText="10";
    bool centerSpacing;
    void SelectionPanel(){
        var heading=new Surface{Width=220,Height=36};
        heading.Controls.Add(Title($"Избрани   ·   {group.Count}",178,13));
        var clear=ActionButton("","\uE711",36,()=>Choose(0));
        clear.Left=182;clear.Height=36;clear.AccessibleName="Изчисти избора";
        help.SetToolTip(clear,"Изчисти избора   ·   Esc");heading.Controls.Add(clear);right.Controls.Add(heading);
        var source=Caption($"Образец   ·   {names[TypeOf(Selected)]} {sel+1}",220,26);
        source.ForeColor=sideB;right.Controls.Add(source);
        LinkPanel(true);
        if(!GroupWritable){
            PartNote("Отключете елементите, които ще се променят, от списъка по-долу.",65);return;
        }
        var same=ActionButton("Направи еднакви","\uE8C8",220,MatchShape,true);
        same.Name="matchShape";same.Enabled=SameKind;
        help.SetToolTip(same,"Копира размерите и формата на първия избран елемент.");
        right.Controls.Add(same);
        if(!SameKind)PartNote("За еднаква форма изберете елементи от един вид.",46);
        if(HasFolds&&!ParallelFolds){
            PartNote("За подреждане на сгъвки изберете само успоредни сгъвки.",64);return;
        }
        SoftButton ButtonAt(Surface row,string text,string id,int x,int width,Action run){
            var b=Btn(text,run,width);
            b.Name=id;b.Location=new(x,0);b.Height=36;b.Font=Ui(13,true);
            row.Controls.Add(b);return b;
        }
        Surface Row(){
            var row=new Surface{Width=220,Height=36,Margin=new Padding(3,0,3,0)};
            right.Controls.Add(row);return row;
        }
        if(!HasFolds){
            right.Controls.Add(Caption("Подравни по образеца",218));
            var h=Row();
            ButtonAt(h,"Ляво","alignLeft",0,67,()=>AlignGroup(true,-1));
            ButtonAt(h,"Център X","alignX",67,84,()=>AlignGroup(true,0));
            ButtonAt(h,"Дясно","alignRight",151,69,()=>AlignGroup(true,1));
            var v=Row();
            ButtonAt(v,"Горе","alignTop",0,67,()=>AlignGroup(false,-1));
            ButtonAt(v,"Център Y","alignY",67,84,()=>AlignGroup(false,0));
            ButtonAt(v,"Долу","alignBottom",151,69,()=>AlignGroup(false,1));
        }
        right.Controls.Add(Caption("Отстояние (мм)",218));
        var line=Row();
        var input=new InputFrame(new TextBox{Text=spacingText},"Отстояние (мм)",80);
        line.Controls.Add(input);
        var mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=86,Top=5,Width=132,Font=Ui(13)};
        mode.Items.AddRange(["Между ръбове","Между центрове"]);
        mode.SelectedIndex=HasFolds||centerSpacing?1:0;mode.Enabled=!HasFolds;
        line.Controls.Add(mode);
        var actions=Row();
        void Arrange(bool x){
            if(Parse(input.Field.Text,out double gap))SpaceGroup(x,gap,mode.SelectedIndex==1);
        }
        var rowButton=ButtonAt(actions,"В ред","spaceX",0,110,()=>Arrange(true));
        var columnButton=ButtonAt(actions,"В колона","spaceY",110,110,()=>Arrange(false));
        help.SetToolTip(rowButton,"Хоризонтален ред през центъра на образеца.");
        help.SetToolTip(columnButton,"Вертикална колона през центъра на образеца.");
        void CheckGap(){
            bool valid=Parse(spacingText,out double gap)&&gap>=0&&(gap>0||mode.SelectedIndex==0);
            input.ShowError(!valid);
            rowButton.Enabled=valid&&(!HasFolds||!AlongX(Selected));
            columnButton.Enabled=valid&&(!HasFolds||AlongX(Selected));
        }
        input.Field.TextChanged+=(_,_)=>{spacingText=input.Field.Text;CheckGap();};
        mode.SelectedIndexChanged+=(_,_)=>{centerSpacing=mode.SelectedIndex==1;CheckGap();};
        CheckGap();
    }
}
