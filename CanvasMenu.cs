using Item=System.Collections.Generic.Dictionary<string,double>;

partial class Contour {
    Point? menuPress;
    bool menuPanning;
    int lastSketchCommand;
    void ShowCanvasMenu(Point point){
        var menu=CanvasMenu(point);
        menu.Closed+=(_,_)=>BeginInvoke(menu.Dispose);
        menu.Show(view,point);
    }
    void DuplicateSketchItems(){
        var copies=CurrentMarks().Select(i=>new Item(doc.list[i])).ToList();
        double offset=Math.Min(10,Math.Min(doc.w,doc.h)*.1);
        try{
            foreach(var item in copies){
                item.Remove("uid");item.Remove("locked");
                double shift=FullFold(item)&&item[PositionKey(item)]+offset>FoldLimit(item)?-offset:offset;
                ShiftBy(item,true,shift);ShiftBy(item,false,shift);
            }
        }catch(InvalidOperationException ex){status.Text="    "+ex.Message;return;}
        int first=doc.list.Count;
        Push();doc.list.AddRange(copies);SelectItems(Enumerable.Range(first,copies.Count));
    }
    ContextMenuStrip CanvasMenu(Point pt){
        var menu=new ContextMenuStrip{Font=Ui(15),ShowImageMargin=false,BackColor=Color.White,ForeColor=navy};
        void Add(string name,Action action,bool enabled=true){
            var item=new ToolStripMenuItem(name){Enabled=enabled,Padding=new Padding(8,5,12,5)};
            item.Click+=(_,_)=>action();menu.Items.Add(item);
        }
        void Header(string title)=>menu.Items.Add(new ToolStripLabel(title){ForeColor=muted,Padding=new Padding(8,6,8,6)});
        void Line(){if(menu.Items.Count>0)menu.Items.Add(new ToolStripSeparator());}
        void Field(string key,string title){
            if(right.Controls.Find("property_"+key,true).FirstOrDefault() is not TextBox field)return;
            Add(title+"…",()=>{right.ScrollControlIntoView(field);field.Focus();field.SelectAll();},!field.ReadOnly);
        }
        void Finish(Action<bool> end,bool valid=true){
            Add("Приложи",()=>end(true),valid);Add("Отказ",()=>end(false));
        }
        if(jointMode!=null){Finish(EndJoint,jointMode.Candidate!=null);return menu;}
        if(extension!=null){Finish(EndExtension,extension.Apply.Enabled);return menu;}
        if(feature!=null){Finish(EndForm,feature.Apply.Enabled);return menu;}
        if(rim!=null){Finish(EndRims,rim.Apply.Enabled);return menu;}
        if(pull!=null){Finish(ClosePull,pull.Apply.Enabled);return menu;}
        if(CornerMode&&corners.Count>0){
            Add("Приложи",ApplyCorners,previewSize!=null);Add("Отказ",()=>Choose(0));return menu;
        }
        if(!inModel){
            var corner=NearestCorner(pt);
            int i=corner?.Owner??ItemAt(pt);
            if(i>=0&&Multi&&Marked(i)){
                Header($"Избрани   ·   {group.Count}");
                Add("Направи еднакви",MatchShape,SameKind&&GroupWritable);
                if(!HasFolds){
                    Add("Подравни центровете по X",()=>AlignGroup(true,0),GroupWritable);
                    Add("Подравни центровете по Y",()=>AlignGroup(false,0),GroupWritable);
                }
                Add("Дублирай",DuplicateSketchItems);
                Add("Изтрий избраните",Delete,!group.Any(OwnerLocked));
                Add("Изчисти избора",()=>Choose(0));
            }else if(i>=0||corner!=null){
                Choose(0,i);
                var o=Selected??doc.Fields();
                Header(i<0?(Part==null?"Лист":"Рамка"):$"{ShapeName(o)} {i+1}");
                if(!OwnerLocked(i)){
                    if(CornerCount(o)>0){
                        void CornerTool(int mode){Choose(mode);if(corner!=null)PickCorner(pt,mode);}
                        Add("Закръгляне",()=>CornerTool(7));Add("Фаска",()=>CornerTool(8));
                    }
                    foreach(string k in new[]{"d","w","h","r","n","a","bendRadius","x","y","x2","y2"})
                        if(o.ContainsKey(k))Field(k,FullFold(o)&&k==PositionKey(o)?ReferenceEdge(o):FieldName(o,k));
                }
                Line();
                Add(OwnerLocked(i)?"Отключи":"Заключи",()=>ToggleLock(i));
                if(i>=0){Add("Дублирай",DuplicateSketchItems);Add("Изтрий",Delete,!OwnerLocked(i));}
            }else{
                int last=lastSketchCommand;
                if(last>0&&tools.TryGetValue(last,out var button)&&button.Visible)
                    Add("Повтори · "+names[last],()=>Choose(last));
                Add("Избор",()=>Choose(0));
                if(Part!=null){
                    if(Part.Editing)Add("Приложи промените",ApplySketchChanges);
                    Add("Завърши скицата",CompleteSketch);
                }
                if(doc.metal!=null)Add("3D изглед",()=>SwitchMetalView(true));
            }
        }else if(Parts!=null){
            SelectAtHole(pt,PartHit(pt));int id=picked;
            if(id>0)Header($"{id}   {Parts[id-1].Name}");
            foreach(var b in right.Controls.OfType<SoftButton>())
                if(b.Tag is Action run)Add(b.Text,run,b.Enabled);
        }else if(Part==null){
            if(RimAt(pt) is {} edge){
                Add("Нова сгъвка",()=>BeginFlange(edge),!doc.locked);
                Add("Подгъв на 180°",()=>BeginFlange(edge,true),!doc.locked);
                if(CanExtend(edge))Add("Удължи страна",()=>BeginWallExtension(edge),!doc.locked);
            }
            Add("Разгъвка",()=>SwitchMetalView(false));
        }else if(SelectingRegions){
            int hit=RegionHit(pt);
            if(hit>0){
                var area=regionView.Areas[hit-1];
                bool chosen=SelectedKeys.Contains(area.Key);
                Add(chosen?"Премахни от избора":"Добави към избора",()=>ToggleArea(hit-1));
                if(area.Source is {Form:null} source)Add("Редактирай скицата",()=>EditSourceSketch(source.Id));
            }
            void Use(bool cut){
                if(hit>0&&!SelectedKeys.Contains(regionView.Areas[hit-1].Key))ToggleArea(hit-1);
                StartFeature(cut);
            }
            Add("Изтегли",()=>Use(false),hit>0||SelectedKeys.Length>0);
            Add("Изрежи",()=>Use(true),HasProfileSteps&&(hit>0||SelectedKeys.Length>0));
            Add("Избери всички",SelectVisibleAreas);
            Add(Reusing?"Към детайла":"Редактирай контурите",Reusing?HideSketches:EditContours);
        }else if(reviewing)Add("Целият детайл",()=>SelectOperation(-1));
        else if(!body.MeshOnly){
            int face=PartHit(pt);
            if(choosingPlane)Add("Отказ от избор на равнина",CancelPlaneChoice);
            else if(body.Faces.Count==0){
                if(face>0)Add("Нова скица · "+planeNames[face-1],()=>PrincipalSketch(face-1));
                else Add("Нова скица",()=>StartSketch(null));
            }else{
                if(SelectionKind==PickKind.Bodies){
                    if(BodyAt(pt) is {} key){
                        Header(BrowserName("B"+key,"Тяло "+key));
                        Add("Изолирай",()=>SetBodyVisibility(key,true));
                        Add("Скрий",()=>SetBodyVisibility(key));
                    }
                    Add("Покажи всички",()=>SetBodyVisibility(null,true));
                    Add("Всичко",()=>SetFilter(PickKind.All));return menu;
                }
                if(SelectionKind==PickKind.Sketches){
                    int sourceId=SketchAt(pt);
                    if(sourceId>0){
                        Add("Покажи контурите",()=>ShowSketches(sourceId));
                        if(Part.Steps.First(s=>s.Id==sourceId).Form==null)Add("Редактирай скицата",()=>EditSourceSketch(sourceId));
                    }
                    Add("Всичко",()=>SetFilter(PickKind.All));return menu;
                }
                var edge=SelectionKind is PickKind.All or PickKind.Edges?DrawOrHitRims(pt):null;
                if(edge!=null){
                    Header(EdgeLengthText(body.Rims[edge]));
                    Add("Закръгляне",()=>StartRims(false,initial:edge));
                    Add("Фаска",()=>StartRims(true,initial:edge));
                }
                if(face>0){
                    picked=face;over=0;activeStep=-1;PanelFields();view.Invalidate();
                    if(edge!=null)Line();
                    Header("Плоско лице");
                    Add("Нова скица",()=>StartSketch(null));
                    Add("Изтегли от скица",()=>StartFeature(false));
                    Add("Изрежи от скица",()=>StartFeature(true));
                    Add("Отмести / наклони",CustomPlane);
                }else if(edge==null){
                    picked=0;activeStep=-1;PanelFields();view.Invalidate();
                    var last=Part.Steps.LastOrDefault(s=>!s.Suppressed);
                    if(last?.Treatment is {} t)Add("Повтори · "+OperationName(last),()=>StartRims(t.Bevel));
                    else if(last is {Form:null,Import:null})Add(last.Cut?"Повтори · Изрежи":"Повтори · Изтегли",()=>StartFeature(last.Cut));
                    Add("Нова скица",()=>StartSketch(null));
                    if(Part.Steps.Any(s=>s.Import==null))Add("Покажи скиците",()=>ShowSketches());
                }
            }
        }
        Line();
        Add(inModel?"Изометрия и цял изглед":"Цял лист",Fit);
        Add("Отмени",Undo,history.Count>0);Add("Повтори отмяната",Redo,redo.Count>0);
        return menu;
    }
}
