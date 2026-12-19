#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using SC = SaintCoinach.IO;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using System.Numerics;
using System.Text;
namespace SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

// Deterministic emission schedule for playback and seeking.
public sealed partial class Effect
{
    sealed class Block(byte[] b,int start,int end)
    {
        readonly Dictionary<string,List<Block>> fields=[];
        public void Parse(int depth,ref int left,string parent="")
        {
            if(depth>12)return;
            for(int i=start;i<=end-8;)
            {
                if(--left<0)throw new InvalidDataException("AVFX block limit");
                int size=BitConverter.ToInt32(b,i+4);
                if(size<0||size>end-i-8)throw new InvalidDataException("AVFX length");
                string key=new(Encoding.ASCII.GetString(b,i,4).TrimEnd('\0').Reverse().ToArray());
                i+=8;
                var sub=new Block(b,i,i+size);
                if(!fields.TryGetValue(key,out var list))fields.Add(key,list=[]);
                list.Add(sub);
                if(((parent is "Emit" or "Ptcl" or "Efct" or "Bind")&&key=="Data")||key is "Prp1" or "Prp2" or "COF" or "Smpl" or "Bind" or "PrpS" or "PrpG" or "Efct" or "TD" or "DPow" or "Len" or "Str" or "CSS" or "ORad" or "WID" or "Modl" or "RB" or "RE" or "WB" or "WE" or "Ang" or "HBI" or "HBO" or "HEI" or "HEO" or "AnX" or "AnY" or "AnXR" or "AnYR"||key is "IjA" or "IjAR" or "XR" or "YR" or "ZR" or "VRXR" or "VRYR" or "VRZR" or "Wd" or "WdB" or "WdC" or "WdE" or "Wdt" or "Cnt" or "IjS" or "IjSR" or "Rad" or "Rads" or "OuS" or "InS" or "AnZ" or "AnZR" or "Schd" or "Item" or "TmLn" or "Emit" or "Ptcl" or "ItPr" or "ItEm" or "Gra" or "Life" or "CrI" or "CrC"
                    or "CrCR" or "CrIR" or "IAX" or "IAY" or "IAZ" or "IAXR" or "IAYR" or "IAZR"
                    or "ARs" or "ARsR" or "GraR" or "RadR" or "InSR" or "OuSR"
                    or "Col" or "ColB" or "ColC" or "ColE" or "RGB" or "A" or "SclA" or "Pos" or "Rot" or "Scl" or "X" or "Y" or "Z"
                    or "VRX" or "VRY" or "VRZ" or "TC1" or "TC2" or "UvSt" or "Scr")sub.Parse(depth+1,ref left,key);
                i+=(size+3)&~3;
            }
        }
        public List<Block> All(string key)=>fields.GetValueOrDefault(key)??[];
        // Some writers store cumulative lists. Only the final container is complete.
        public IEnumerable<Block> Items(string name)
        {
            var blocks=All(name);
            if(blocks.Count==0)yield break;
            var last=blocks[^1];
            string flag=name=="Item"?"bEna":"bEnb";
            var markers=last.All(flag);
            if(markers.Count<2)
            {
                foreach(var entry in blocks)yield return entry;
                yield break;
            }
            int left=100000;
            for(int i=0;i<markers.Count;i++)
            {
                int from=markers[i].Start-8,to=i+1<markers.Count?markers[i+1].Start-8:last.End;
                var entry=new Block(b,from,to);
                entry.Parse(1,ref left);
                yield return entry;
            }
        }
        int Start=>start;
        int End=>end;
        public Block? Get(string key)=>fields.TryGetValue(key,out var a)?a[0]:null;
        public int Int(string key,int fallback=0)=>Get(key)?.Integer(fallback)??fallback;
        int Integer(int fallback)=>end-start>=4?BitConverter.ToInt32(b,start):end-start==2?BitConverter.ToInt16(b,start):end>start?b[start]:fallback;
        public string Path=>Encoding.UTF8.GetString(b,start,Math.Min(end-start,512)).TrimEnd('\0');
        public float Scalar(string key,float fallback=0)
        {
            if(Get(key) is not {} field)return fallback;
            var value=BitConverter.Int32BitsToSingle(field.Integer(0));
            return float.IsFinite(value)?value:fallback;
        }
        public float Life=>BitConverter.Int32BitsToSingle(Get("Life")?.Int("Val")??0);
        public float Value(string name,float time,float fallback=0,int channel=2)
        {
            var curve=Get(name);
            if(curve?.Get("Keys") is not {} keys)return fallback;
            var result=keys.Read(time,channel,curve,name=="RGB");
            return float.IsFinite(result)?result:fallback;
        }
        float Read(float time,int channel,Block curve,bool rgb)
        {
            int count=(end-start)/16;
            if(count<1)return float.NaN;
            int Frame(int index)=>BitConverter.ToInt16(b,start+16*index);
            float Data(int index,int component)=>BitConverter.ToSingle(b,start+16*index+4+component*4);
            float At(int index)=>Data(index,channel);
            if(count==1)return At(0);
            int last=count-1,period=Frame(last)-Frame(0);
            float delta=0;
            if(period>0&&(time<Frame(0)||time>Frame(last)))
            {
                bool before=time<Frame(0);
                int rule=curve.Int(before?"BvPr":"BvPo");
                if(rule is not (1 or 2))return before&&rule is not (-1 or 255)?At(0):At(last);
                int loops=before?-1-(int)((Frame(0)-time)/period):1+(int)((time-Frame(last))/period);
                time-=loops*period;
                if(rule==2)delta=loops*(At(last)-At(0));
            }
            int lo=0,hi=count;
            while(lo+1<hi)
            {
                int mid=(lo+hi)/2;
                if(Frame(mid)<=time)lo=mid;else hi=mid;
            }
            float a=At(lo);
            if(lo==last||time<=Frame(lo))return a+delta;
            // AVFX stores the segment type on its destination key. Scalar
            // curves store quantized out/in tangent weights in X and Y.
            int type=BitConverter.ToInt16(b,start+16*hi+2);
            if(type==2)return a+delta;
            int span=Frame(hi)-Frame(lo);
            float z=At(hi);
            if(span<=0)return z+delta;
            float u=(time-Frame(lo))/span;
            if(type!=0||rgb)return float.Lerp(a,z,u)+delta;
            float Tangent(int k)
            {
                int prev=Math.Max(0,k-1),next=Math.Min(last,k+1);
                float Weight(int component)=>unchecked((sbyte)(int)(Data(k,component)*15))/15f;
                float rise=Weight(1)*(At(k)-At(prev))+Weight(0)*(At(next)-At(k));
                return rise*span/Math.Max(1,Frame(next)-Frame(prev));
            }
            return float.Lerp(a,z,u*u*(3-2*u))+u*(1-u)*((1-u)*Tangent(lo)-u*Tangent(hi))+delta;
        }
        public Vector2 XY(string name,float time,float fallback=0)
        {
            var a=Get(name);if(a==null)return new(fallback);
            float x=a.Value("X",time,fallback),y=a.Value("Y",time,fallback);
            return a.Int("ACT") switch{1=>new(x),2 or 4 or 5=>new(y),7=>new(a.Value("Z",time,fallback)),_=>new(x,y)};
        }
        public ReadOnlySpan<byte> Bytes=>b.AsSpan(start,end-start);
        public Vector3 XYZ(string name,float time,float fallback=0,Vector3 random=default)
        {
            var a=Get(name);if(a==null)return new(fallback);
            var value=Axes(a.Int("ACT"),a.Value("X",time,fallback),a.Value("Y",time,fallback),a.Value("Z",time,fallback));
            if(random==default)return value;
            return value+Axes(a.Int("ACTR"),random.X*a.Value("XR",time),random.Y*a.Value("YR",time),random.Z*a.Value("ZR",time));
        }
        static Vector3 Axes(int mode,float x,float y,float z)
        {
            return mode switch
            {
                1=>new(x),2=>new(x,x,z),3=>new(x,y,x),4=>new(y),5=>new(y,y,z),
                6=>new(x,y,y),7=>new(z),8=>new(z,y,z),9=>new(x,z,z),_=>new(x,y,z)
            };
        }
        public Vector4 Tint(float t,string key="Col")
        {
            var c=Get(key);if(c==null)return Vector4.One;
            return new(c.Value("RGB",t,1,0),c.Value("RGB",t,1,1),c.Value("RGB",t,1,2),c.Value("A",t,1)*c.Value("SclA",t,1));
        }
    }
    sealed record Ancestor(Block E,float Start,Ancestor? Parent)
    {
        public Matrix4x4 At(float now)=>Transform(E,now-Start)*(Parent?.At(now)??Matrix4x4.Identity);
    }
    record Sprite(Block E,Block P,Block Link,Pixels Texture,float Start,float Born,float Life,Vector3 Origin,Vector3 Velocity,Vector3 Spin,Mesh? Geometry,Ancestor? Parent,Block? Binder,float BaseTime,Pixels? Distortion,bool Screen,Pixels? Second,float Hold,Vector3[]? Injection);
    readonly List<(Block Data,int Type,float Start,float End)> filters=[];
    public byte[]? CopyShader {get;}
    public bool ReferenceGrid=>sprites.All(s=>s.Screen);
    public bool HasFilters=>filters.Count>0;
    readonly List<Sprite> sprites=[];
    public float Duration {get;}
    public string Summary {get;}
    public Effect(SC.PackCollection packs,byte[] bytes,CancellationToken ct,int sustainFrames=0)
    {
        if (bytes.Length < 8 || AssetData.Identify(bytes) != AssetKind.Avfx ||
            (uint)BitConverter.ToInt32(bytes,4) > bytes.Length - 8)
            throw new InvalidDataException("Invalid AVFX header.");
        int budget=100000;
        var root=new Block(bytes,8,checked(8+BitConverter.ToInt32(bytes,4)));
        root.Parse(0,ref budget);
        var textures=root.All("Tex");var particles=root.All("Ptcl");var emitters=root.All("Emit");
        var timelines=root.All("TmLn");var binders=root.All("Bind");
        Dictionary<int,Pixels?> cache=[];
        var alphaMasks=new Dictionary<Pixels,Pixels>();
        Pixels? Resolve(int id)
        {
            if(cache.TryGetValue(id,out var cached))return cached;
            if((uint)id>=textures.Count||cache.Count>=48)return null;
            cache[id]=null;
            string path=textures[id].Path;
            try
            {
                if(packs.TryGetFile(path,out var f)&&TextureDecoder.Open(f,path) is {} tex)
                    return cache[id]=TextureDecoder.Decode(tex,512,ct);
            }
            catch(Exception ex) when(ex is not OperationCanceledException and not OutOfMemoryException){}
            return null;
        }
        var models=root.All("Modl");var effects=root.All("Efct");
        var meshes=new Dictionary<int,Mesh?>();
        var emissionPoints=new Dictionary<int,Vector3[]?>();
        int meshBudget=600000;
        var random=new Random(1);
        int left=20000,missing=0;
        foreach(var entry in root.Get("Schd")?.Items("Item")??[])
        {
            int tl=entry.Int("TlNo");
            if(entry.Int("bEna",1)==0||(uint)tl>=timelines.Count)continue;
            foreach(var item in timelines[tl].Items("Item"))
            {
                if(--left<0)break;
                int id=item.Int("EmNo",-1);
                if(item.Int("bEna",1)==0||(uint)id>=emitters.Count)continue;
                var e=emitters[id];
                float start=entry.Int("StTm")+(float)item.Int("StTm");
                float end=item.Int("EdTm")-(float)item.Int("StTm");
                if(end<=0)end=e.Life>0?e.Life:120;
                int bind=item.Int("BdNo",-1);
                if(bind<0)bind=timelines[tl].Int("BnNo",-1);
                var binder=(uint)bind<binders.Count?binders[bind]:null;
                // All items on a bound timeline share its flight clock.
                Schedule(e,start,Math.Clamp(end,1,1800),0,null,binder,bind==timelines[tl].Int("BnNo",-1)?entry.Int("StTm"):start);
            }
        }
        void Schedule(Block e,float start,float end,int depth,Ancestor? parent,Block? binder,float baseTime)
        {
                if(depth>6||--left<0||sprites.Count>=4096)return;
                if(e.Life>0&&e.Int("LpEd")<=e.Int("LpSt"))end=Math.Min(e.Life,end);
                float RandomUnit()=>random.NextSingle()*2-1;
                float Vary(string name,float t,float fallback=0)=>e.Value(name,t,fallback)+e.Value(name+"R",t)*RandomUnit();
                int filter=e.Int("EfNo",-1);
                if((uint)filter<effects.Count&&effects[filter].Int("EfVT") is 3 or 7&&effects[filter].Get("Data") is {} values)
                    filters.Add((values,effects[filter].Int("EfVT"),start,start+end));
                foreach(var child in e.Items("ItEm"))
                {
                    if(--left<0)return;
                    int id=child.Int("TgtB",-1);
                    if(child.Int("bEnb",1)==0||child.Int("CrPr",100)==0||(uint)id>=emitters.Count)continue;
                    float delay=Math.Max(0,child.Int("GenD"));
                    int copies=Math.Clamp(child.Int("CrCn",1),1,64);
                    for(int i=0;i<copies&&--left>0;i++)
                    {
                        float birth=delay*(child.Int("bGD")==0?1:i+1);
                        if(birth>=end||random.Next(100)>=child.Int("CrPr",100))continue;
                        Schedule(emitters[id],start+birth,end-birth,depth+1,new Ancestor(e,start,parent),binder,baseTime);
                    }
                }
                foreach(var link in e.Items("ItPr"))
                {
                    ct.ThrowIfCancellationRequested();
                    if(--left<0)break;
                    int target=link.Int("TgtB",-1);
                    if(link.Int("bEnb",1)==0||(uint)target>=particles.Count)continue;
                    var p=particles[target];
                    Pixels? Layer(string key)
                    {
                        if(p.Get(key) is not {} layer||layer.Int("bEna",1)==0)return null;
                        var ids=layer.Get("TLst");
                        var pixels=(ids!=null&&ids.Bytes.Length>0?Resolve(ids.Bytes[0]):null)??Resolve(layer.Int("TxNo",-1));
                        if(pixels==null||layer.Int("bC2A")==0)return pixels;
                        if(alphaMasks.TryGetValue(pixels,out var mask))return mask;
                        // Color-to-alpha layers encode coverage in brightness. Keep
                        // the source intact for other layers sharing the texture.
                        var bytes=(byte[])pixels.Bgra.Clone();
                        for(int i=0;i<bytes.Length;i+=4)
                        {
                            int value=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]));
                            bytes[i+3]=(byte)((value*bytes[i+3]+127)/255);
                            if(value>0)for(int c=0;c<3;c++)bytes[i+c]=(byte)(bytes[i+c]*255/value);
                        }
                        return alphaMasks[pixels]=pixels with{Bgra=bytes};
                    }
                    var firstLayer=p.Get("TC1");
                    bool copy=firstLayer!=null&&firstLayer.Int("bEna",1)!=0&&firstLayer.Int("bUSC")!=0;
                    var tex=copy?White:Layer("TC1");
                    var second=tex==null?null:Layer("TC2");
                    tex??=Layer("TC2");
                    Vector3[]? injectionMesh=null;
                    int modelIndex=p.Get("Smpl")?.Int("IJMN",-1)??-1;
                    if((uint)modelIndex<models.Count&&!emissionPoints.TryGetValue(modelIndex,out injectionMesh))
                        emissionPoints[modelIndex]=injectionMesh=ReadPoints(models[modelIndex],ref meshBudget);
                    var distortion=Layer("TD");
                    bool screen=copy||tex==null&&distortion!=null;
                    Mesh? geometry=null;
                    if(p.Int("PrVT") is 5 or 13 or 14)
                    {
                        var d=p.Get("Data");
                        int id=d?.Get("MdNo") is {} ids&&ids.Bytes.Length>0?ids.Bytes[0]:d?.Int("MNO",-1)??-1;
                        if((uint)id<models.Count&&!meshes.TryGetValue(id,out geometry))
                            meshes[id]=geometry=ReadMesh(models[id],ref meshBudget);
                        if(geometry==null){missing++;continue;}
                    }
                    // A failed texture lookup must not turn a masked mesh into a solid silhouette.
                    if(tex==null&&!screen&&firstLayer!=null&&firstLayer.Int("bEna",1)!=0&&
                        (firstLayer.Get("TLst")!=null||firstLayer.Int("TxNo",-1)>=0)){missing++;continue;}
                    bool untextured=p.Int("PrVT") is 3 or 4 or 6 or 9 or 11 or 12 && p.Get("TC1")==null&&p.Get("TC2")==null;
                    if(tex==null&&geometry==null&&!screen&&!untextured){missing++;continue;}
                    tex??=White;
                    int emitted=0;
                    float delay=Math.Max(0,link.Int("GenD"));
                    for(float at=delay;at<end&&sprites.Count<4096&&--left>0;at+=Math.Max(1,Vary("CrI",at,end)))
                    {
                        float life=link.Int("bOvr")!=0?link.Int("OvrV"):p.Life;
                        if(!(life>0))life=end-at;
                        int count=Math.Clamp((int)(Vary("CrC",at,1)*Math.Max(1,link.Int("CrCn",1))),0,256);
                        for(int j=0;j<count&&sprites.Count<4096;j++)
                        {
                            if(random.Next(100)>=link.Int("CrPr",100))continue;
                            float birth=at+(link.Int("bGD")!=0?delay*j:0);
                            if(birth>=end)break;
                            int ordinal=emitted++;
                            var v=new Vector3(e.Value("VRX",at)*RandomUnit(),e.Value("VRY",at)*RandomUnit(),e.Value("VRZ",at)*RandomUnit());
                            Vector3 origin=default;
                            if(e.Get("Data") is {} shape)
                            {

                                float Sample(string key)=>shape.Value(key,at)+shape.Value(key+"R",at)*RandomUnit();
                                var orient=Rotation(new(Sample("AnX"),Sample("AnY"),Sample("AnZ")),shape.Int("ROT"));
                                int method=shape.Int("GeMT");
                                bool ordered=(method&1)!=0,onSurface=(method&2)!=0,excludePoles=(method&4)!=0;
                                int nx=Math.Clamp(shape.Int("DivX"),1,1024),ny=Math.Clamp(shape.Int("DivY"),1,1024);
                                int point=ordered?ordinal%(nx*ny):random.Next(nx*ny);
                                float phi=shape.Get("DivX")!=null?MathF.Tau*(point%nx)/nx:random.NextSingle()*MathF.Tau;
                                float row=shape.Get("DivY")==null?random.NextSingle():
                                    excludePoles?(1+point/nx)/(ny+1f):ny==1?.5f:(point/nx)/(ny-1f);
                                var radial=new Vector3(MathF.Cos(phi),0,MathF.Sin(phi));
                                var dir=Vector3.UnitY;
                                switch(e.Int("EVT"))
                                {
                                    case 1: case 2:
                                        float outer=shape.Get("OuS")==null?Sample("Rad"):Sample("OuS");
                                        float inner=Sample("InS");
                                        origin=radial*(e.Int("EVT")==2?outer:MathF.Sqrt(float.Lerp(inner*inner,outer*outer,random.NextSingle())));
                                        float cone=Sample("IjA");
                                        dir=radial*MathF.Sin(cone)+Vector3.UnitY*MathF.Cos(cone);
                                        break;
                                    case 3:
                                        float y=shape.Get("DivY")==null?2*row-1:MathF.Cos(row*MathF.PI);
                                        dir=radial*MathF.Sqrt(1-y*y)+Vector3.UnitY*y;
                                        origin=dir*Sample("Rads");
                                        break;
                                    case 4:
                                        dir=radial;
                                        origin=dir*Sample("Rad")+Vector3.UnitY*((row-.5f)*shape.Value("Len",at));
                                        break;
                                    case 5:
                                        int id=shape.Int("MdNo",-1);
                                        if((uint)id>=models.Count)break;
                                        if(!meshes.TryGetValue(id,out var source))
                                            meshes[id]=source=ReadMesh(models[id],ref meshBudget);
                                        if(source!=null)
                                        {
                                            origin=source.Vertices[ordered?ordinal%source.Vertices.Length:random.Next(source.Vertices.Length)].Position;
                                            if(origin.LengthSquared()>1e-9f)dir=Vector3.Normalize(origin);
                                        }
                                        break;
                                }
                                if(e.Int("EVT")>=2&&!onSurface&&shape.Get("GeMT")!=null)origin=default;
                                origin=Vector3.TransformNormal(origin,orient);
                                var injection=Rotation(new(Vary("IAX",at),Vary("IAY",at),Vary("IAZ",at)),e.Int("ROT"));
                                v+=Vector3.TransformNormal(dir,orient*injection)*Sample("IjS");
                            }
                            var spin=new Vector3(RandomUnit(),RandomUnit(),RandomUnit());
                            float spread=link.Int("bOvr")!=0?link.Int("OvrR"):BitConverter.Int32BitsToSingle(p.Get("Life")?.Int("ValR")??0);
                            float lifetime=life+(float.IsFinite(spread)?spread*RandomUnit():0);
                            if(link.Int("IPbL")!=0)lifetime=Math.Min(lifetime,end-birth);
                            if(link.Int("IPbV")!=0)v+=e.XYZ("Pos",birth+.5f)-e.XYZ("Pos",birth-.5f);
                            var loopEnd=p.Int("LpEd");
                            float hold=loopEnd>p.Int("LpSt")&&loopEnd<=lifetime?
                                Math.Clamp(sustainFrames-start-birth-loopEnd,0,3500):0;
                            sprites.Add(new(e,p,link,tex,start,start+birth,Math.Clamp(lifetime,1,1800),origin,v,spin,geometry,parent,binder,baseTime,distortion,screen,second,hold,injectionMesh));
                        }
                    }
                }
        }
        if(sprites.Count==0&&!HasFilters)throw new NotSupportedException("No playable textured particles. See the structure for models, nested emitters or missing textures.");
        if(HasFilters||sprites.Any(s=>s.Screen))CopyShader=SaintCoinach.Graphics.ShPk.Dx11ShaderPack.CopyPixelShader(packs);
        Duration=Math.Clamp(sprites.Select(s=>s.Born+s.Life+s.Hold).Concat(filters.Select(s=>s.End)).Max(),1,3600)/60;
        InitializeBounds();
        Summary=(ReferenceGrid?"Reference grid · ":"")+$"3D · {meshes.Values.Count(m=>m!=null)} meshes · {sprites.Count} particles · {cache.Values.Count(v=>v!=null)} textures · {missing} unresolved"+(left<=0||sprites.Count>=4096?" · limited":"");
    }

    public static (Effect Fx,TimelineClip Event)[] LoadTimeline(SC.PackCollection packs,
        IEnumerable<TimelineClip> selectedFx,CancellationToken token,Action<string>? log=null)
    {
        var result=new List<(Effect Fx,TimelineClip Event)>();
        var cache=new Dictionary<(string,int),Effect>();
        foreach(var fx in selectedFx.OrderBy(x=>x.Frame))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var key=(fx.Path,Math.Max(0,fx.CastFrames-fx.Frame)*2);
                if(!cache.TryGetValue(key,out var asset))
                {
                    var file=packs.GetFile(fx.Path);
                    if(file.CommonHeader.Length>48<<20)continue;
                    cache[key]=asset=new Effect(packs,file.GetData(),token,key.Item2);
                }
                result.Add((asset,fx));
            }
            catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){log?.Invoke(fx.Path+" "+ex.Message);}
        }
        return result.ToArray();
    }
}
