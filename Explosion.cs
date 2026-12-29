using System.Numerics;

record ExplosionOptions(double Yaw,double Elevation,bool Lines=true,bool Numbers=true);

partial class Contour {
    sealed class ExplosionScene {
        public readonly PartBody Original;
        public readonly PartBody Frame=new(){MeshOnly=true};
        public readonly RenderMesh Camera=new();
        public readonly Vector3[] Centers,Half,Offsets,Automatic;
        public readonly int[] Numbers;
        public readonly int Anchor;
        readonly int[] edgeOwner;
        public ExplosionScene(Contour app,Bill bill){
            // Solve on a copy. The assembly solver updates the poses of linked components.
            var parts=app.Parts.ToList();
            Original=app.Assemble(new(){Components=parts},true);
            Centers=parts.Select(c=>c.Center.Float()).ToArray();
            Half=parts.Select(c=>Dimensions(app.ComponentMesh(c.Source),Orientation(c.Rotation)).Float()*.5f).ToArray();
            Anchor=Math.Max(0,parts.FindIndex(c=>c.Fixed));
            Numbers=new int[parts.Count];
            for(int j=0;j<bill.Rows.Count;j++)foreach(int i in bill.Rows[j].Members)Numbers[i]=j+1;
            edgeOwner=new int[Original.Edges.Count];
            int start=0;
            for(int i=0;i<parts.Count;i++){
                int length=app.ComponentMesh(parts[i].Source).Edges.Count;
                Array.Fill(edgeOwner,i,start,length);start+=length;
            }
            Frame.Faces.AddRange(Original.Faces);Frame.Edges.AddRange(Original.Edges);
            Automatic=new Vector3[parts.Count];
            Offsets=new Vector3[parts.Count];
            float gap=Math.Max(.1f,Original.Extent.Length()*.22f);
            List<int> placed=[Anchor];
            foreach(int i in Enumerable.Range(0,parts.Count).Where(i=>i!=Anchor)){
                var c=parts[i];int parent=c.Parent>0?c.Parent-1:Anchor;
                Vector3 dir=Centers[i]-Centers[parent];
                if(c.Joint is {} link){
                    var normal=Vector3.TransformNormal(link.Target.Normal.Float(),Orientation(parts[parent].Rotation));
                    if(normal.LengthSquared()>1e-8f)dir=normal;
                }else if(c.Direction!=0&&c.Parent>0)
                    dir=(Math.Abs(c.Direction) switch{1=>Vector3.UnitX,2=>Vector3.UnitY,_=>Vector3.UnitZ})*Math.Sign(c.Direction);
                if(dir.LengthSquared()<1e-8f)dir=(i%3) switch{0=>Vector3.UnitX,1=>Vector3.UnitZ,_=>Vector3.UnitY};
                dir=Vector3.Normalize(dir);
                // Leave a clear gap along the extraction ray, including for concentric parts.
                float distance=gap;
                var origin=Centers[i]+Automatic[parent];
                foreach(int j in placed){
                    var delta=Centers[j]+Automatic[j]-origin;
                    var span=Half[i]+Half[j]+new Vector3(gap*.4f);
                    float enter=0,exit=float.PositiveInfinity;
                    for(int axis=0;axis<3;axis++){
                        if(Math.Abs(dir[axis])<1e-6f){
                            if(Math.Abs(delta[axis])>span[axis]){exit=-1;break;}
                            continue;
                        }
                        float a=(delta[axis]-span[axis])/dir[axis],b=(delta[axis]+span[axis])/dir[axis];
                        enter=Math.Max(enter,Math.Min(a,b));exit=Math.Min(exit,Math.Max(a,b));
                    }
                    if(exit>=enter)distance=Math.Max(distance,exit+gap*.6f);
                }
                Automatic[i]=Automatic[parent]+dir*distance;placed.Add(i);
            }
            for(int i=0;i<parts.Count;i++)Offsets[i]=parts[i].ExplodedOffset?.Float()??Automatic[i];
            Fit();Set(1);
        }
        public void Fit(){
            var lo=Original.Center-Original.Extent*.5f;var hi=lo+Original.Extent;
            for(int i=0;i<Centers.Length;i++){
                var p=Centers[i]+Offsets[i];lo=Vector3.Min(lo,p-Half[i]);hi=Vector3.Max(hi,p+Half[i]);
            }
            Camera.Center=(lo+hi)*.5f;Camera.Extent=hi-lo;
        }
        public void Set(float fraction){
            var lo=new Vector3(float.PositiveInfinity);var hi=-lo;
            for(int i=0;i<Centers.Length;i++){
                var p=Centers[i]+Offsets[i]*fraction;
                lo=Vector3.Min(lo,p-Half[i]);hi=Vector3.Max(hi,p+Half[i]);
            }
            Frame.Center=(lo+hi)*.5f;Frame.Extent=hi-lo;
            for(int i=0;i<Original.Faces.Count;i++){
                var f=Original.Faces[i];var d=Offsets[f.BendId-1]*fraction;
                Frame.Faces[i]=f with{A=f.A+d,B=f.B+d,C=f.C+d,D=f.D+d};
            }
            for(int i=0;i<Original.Edges.Count;i++){
                var (a,b)=Original.Edges[i];var d=Offsets[edgeOwner[i]]*fraction;
                Frame.Edges[i]=(a+d,b+d);
            }
        }
        public int[] ByHeight(Func<Vector3,PointF> map,float fraction)=>Enumerable.Range(0,Centers.Length)
            .OrderBy(i=>map(Centers[i]+Offsets[i]*fraction).Y).ToArray();
    }
    void SaveExplosion(ExplosionScene scene,ExplosionOptions options){
        var next=Parts.Select((c,i)=>{
            var d=scene.Offsets[i];return c with{ExplodedOffset=new P3(d.X,d.Y,d.Z)};
        }).ToList();
        if(Part.Explosion==options&&Parts.SequenceEqual(next))return;
        Push();Part.Components=next;Part.Explosion=options;PanelFields();
    }
}
