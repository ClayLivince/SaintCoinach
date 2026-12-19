#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Numerics;
using G = SaintCoinach.Graphics;
using SaintCoinach.Imaging;
namespace SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;
using Vector2 = System.Numerics.Vector2;

// Albedo is stored in BGRA. The second map packs normal XY, roughness and emission.
public sealed record StudioMaterial(string Path,string Shader,Pixels Color,Pixels? Detail,bool Blend,
    Pixels? Strands=null,float Cutoff=.46f,float VertexAlpha=1)
{
    public bool Unlit => Shader == "bgnolighting.shpk";
    public sealed record Layer(Pixels Color,Pixels Detail,Vector2 Scale,Vector3 Gain);
    // RGB specular weight, A metalness. Keep independent of opacity and emission.
    public Pixels? Reflectance {get;init;}
    public Pixels? SecondReflectance {get;init;}
    public Layer? Terrain {get;init;}
    public Layer[] Tiles {get;init;}=[];
    public Pixels? TileWeights {get;init;}
    public Vector2 PrimaryScale {get;init;}=Vector2.One;
    // A blend flag describes the whole material, even if only the fur or
    // fabric fringe is translucent. Write depth for covered texels first.
    public bool SolidPass=>!Blend||HasOpaqueTexels||Path.Contains("/obj/hair/");
    public bool HasOpaqueTexels {get;init;}
    public float DepthCutoff=>Blend&&!Path.Contains("/obj/hair/")? .999f : HasShaderPack?Math.Max(.01f,Cutoff):.46f;
    public bool ExtraUV=>Strands!=null||Terrain!=null||Tiles.Length>0;
    public sealed record MaterialPass(int Kind,byte[] Code,byte[] Constants,Pixels[] Inputs,Vector3 Tint,Vector3 Accent);
    public MaterialPass? Native {get;init;}
    public byte[]? NativeHairDepth {get;init;}
    public bool HasShaderPack {get;init;}
    public Vector3 HairGain {get;init;}=Vector3.One;
    public static StudioMaterial? Read(G.Material m,int limit,CancellationToken ct,SkinTone? tone=null)=>Read(m,limit,ct,tone,null,null);
    internal static StudioMaterial? Read(G.Material m,int limit,CancellationToken ct,SkinTone? tone,CharacterLook? look,G.Mesh? mesh)
    {
        string shader=m.Shader.ToLowerInvariant();
        bool hair=shader=="hair.shpk",skin=shader=="skin.shpk",legacy=shader=="characterlegacy.shpk";
        // Multi-tile normals carry a material mask in B, not coverage. Detail tiles
        // can precede the base maps in the sampler list.
        bool multi=shader=="charactermultitile.shpk";
        bool character=shader.StartsWith("character");
        bool overlay=shader is "characterocclusion.shpk" or "charactertattoo.shpk";
        var baseMap=multi?m.TexturesFiles.FirstOrDefault(t=>t?.Path.EndsWith("_base.tex",StringComparison.OrdinalIgnoreCase)==true):null;
        Pixels? Map(uint sampler,params string[] suffixes)
        {
            var main=baseMap==null||suffixes.Length==0?null:m.TexturesFiles.FirstOrDefault(t=>t!=null &&
                suffixes.Any(x=>t.Path.Equals(baseMap.Path[..^9]+x+".tex",StringComparison.OrdinalIgnoreCase)));
            var file=main??m.FindTexture(sampler)??m.TexturesFiles.FirstOrDefault(t=>t!=null&&
                suffixes.Any(x=>t.Path.EndsWith(x+".tex",StringComparison.OrdinalIgnoreCase)));
            if(file==null||file.Path.EndsWith("/dummy.tex",StringComparison.OrdinalIgnoreCase))return null;
            try{return TextureDecoder.Decode(file,limit,ct);}
            catch(Exception ex) when(ex is not OutOfMemoryException and not OperationCanceledException){return null;}
        }
        var package=G.ShPk.Dx11ShaderPack.Open(m.File.Pack.Collection,shader);
        uint Binding(uint fallback,params string[] names)
        {
            if(package!=null)
                foreach(var name in names)
                    if(package.Sampler(name) is >0 and var id&&m.FindTexture(id)!=null)return id;
            return fallback;
        }
        var color=Map(Binding(0x115306BE,"g_SamplerDiffuse","g_SamplerColorMap0","g_SamplerColorMap","g_SamplerBaseColor"),
            "_d","_base","_diffuse","_dif","_albedo","_d1");
        var normal=Map(Binding(0x0C5EC1F1,"g_SamplerNormal","g_SamplerNormalMap0","g_SamplerNormalMap","g_SamplerSkinNormal","g_SamplerWaveMap"),"_n","_norm","_normal");
        var index=Map(Binding(0x565F8FD8,"g_SamplerIndex"),"_id","_index");
        var mask=Map(Binding(0x8A4E82B6,"g_SamplerMask","g_SamplerSpecularMap0","g_SamplerSpecularMap","g_SamplerSkinMask"),"_mask","_m");
        bool water=shader is "river.shpk" or "water.shpk";
        if(water&&color==null&&normal==null&&package?.Sampler("g_SamplerWaveMap1") is >0 and var wave)
            normal=Map(wave);
        var table=m.DataSetData;
        int stride=table.Length>=2048?64:table.Length>=512?32:0;
        var source=color??normal??index??mask;
        if(source==null&&stride==0)return null;
        int w=source?.Width??1,h=source?.Height??1;
        byte[] rgba=new byte[w*h*4];
        byte[]? detail=(limit>=256||package!=null)&&(normal!=null||stride!=0)?new byte[rgba.Length]:null;
        float Half(int p)=>Math.Clamp((float)BitConverter.ToHalf(table,p),0,8);
        Vector3 Row(int p)=>new(Half(p),Half(p+2),Half(p+4));
        static Vector3 Rgb(SkinTone c)=>new Vector3(c.R,c.G,c.B)/255;
        bool face=m.File.Path.Contains("/obj/face/");
        bool iris=look!=null && shader=="iris.shpk";
        var baseTint=water?new Vector3(.18f,.39f,.47f):hair?new Vector3(.31f,.20f,.14f):overlay?new Vector3(.14f):Vector3.One;
        if(look!=null&&hair)baseTint=Rgb(look.Hair);
        if(look!=null&&shader=="charactertattoo.shpk")baseTint=Rgb(look.Tattoo);
        bool blend=water||(m.ShaderFlags&0x10)!=0||overlay;
        // SM5 hair pass: XY addresses surface data, ZW addresses strand
        // coverage and highlights. Keep the two samples separate on GPU.
        byte[]? strands=hair&&!face&&package?.HairPixelShader>=0&&normal!=null&&mask!=null&&detail!=null?new byte[rgba.Length]:null;
        float Param(uint key,int channel,float fallback)=>package?.Parameter(m,key,channel,fallback)??fallback;
        float cutoff=Math.Clamp(Param(0x29AC0223,0,.46f),0,.99f);
        float normalStrength=Math.Clamp(Param(0xB5545FBB,0,1),0,4);
        bool background=shader.StartsWith("bg")||shader is "grass.shpk" or "crystal.shpk" or "river.shpk" or "water.shpk";
        Vector3 ColorParam(uint key,float fallback)=>Vector3.Clamp(new(Param(key,0,fallback),
            Param(key,1,fallback),Param(key,2,fallback)),Vector3.Zero,new Vector3(4));
        var emissionColor=ColorParam(0x38A64362,0);
        // g_SpecularColor / g_SpecularColorMask, with MTRL overrides over SHPK defaults.
        var specular=ColorParam(background?0x141722D5u:0xCB0338DCu,1);
        var secondarySpecular=ColorParam(0x86D60CB8,1);
        var reflection=new byte[rgba.Length];
        Pixels? secondReflection=null;
        static void Store(byte[] buffer,int i,Vector3 weight,float metal)
        {
            buffer[i]=Byte(weight.Z);buffer[i+1]=Byte(weight.Y);buffer[i+2]=Byte(weight.X);buffer[i+3]=Byte(metal);
        }
        float normalByte(byte value)=>Math.Clamp((value-128)*normalStrength+128,0,255);
        float Scale(uint key,int channel)
        {
            float value=Param(key,channel,1);
            return Math.Abs(value) is >.0001f and <4096?value:1;
        }
        Pixels? Named(string name)=>package?.Sampler(name) is >0 and var id?Map(id):null;
        Vector2 bgScale=background?new(Scale(0xBB99CF76,0),Scale(0xBB99CF76,1)):Vector2.One;
        MaterialPass? native=null;
        var inputs=new System.Collections.Generic.List<Pixels>();
        Pixels? secondSpec=null,secondNormal=null;
        Layer? terrain=null;
        // A dummy second sampler selects a single-layer pass even when all
        // the slots exist. Its white texels otherwise replace real terrain.
        bool placeholder=package?.Sampler("g_SamplerColorMap1") is >0 and var slot&&
            m.FindTexture(slot)?.Path.EndsWith("/dummy_d.tex",StringComparison.OrdinalIgnoreCase)==true;
        if(background&&!placeholder&&Named("g_SamplerColorMap1") is {} secondColor)
        {
            var norm=secondNormal=Named("g_SamplerNormalMap1");
            var spec=secondSpec=Named("g_SamplerSpecularMap1");
            var aux=new byte[secondColor.Bgra.Length];
            var secondary=new byte[aux.Length];
            secondReflection=new(secondColor.Width,secondColor.Height,secondary);
            for(int y=0;y<secondColor.Height;y++)
            {
                ct.ThrowIfCancellationRequested();
                for(int x=0;x<secondColor.Width;x++)
                {
                    int At(Pixels p)=>4*(y*p.Height/secondColor.Height*p.Width+x*p.Width/secondColor.Width);
                    int i=At(secondColor);
                    aux[i]=spec!=null?spec.Bgra[At(spec)+1]:(byte)170;
                    Store(secondary,i,secondarySpecular*(spec!=null?spec.Bgra[At(spec)+2]/255f:.25f),spec!=null?spec.Bgra[At(spec)]/255f:0);
                    aux[i+1]=norm!=null?norm.Bgra[At(norm)+1]:(byte)128;
                    aux[i+2]=norm!=null?norm.Bgra[At(norm)+2]:(byte)128;
                    aux[i+3]=norm!=null?norm.Bgra[At(norm)+3]:(byte)128;
                }
            }
            terrain=new(secondColor,new(secondColor.Width,secondColor.Height,aux),
                new(Scale(0xBB99CF76,2),Scale(0xBB99CF76,3)),ColorParam(0x3F8AC211,1));
        }
        var weights=multi?Named("g_SamplerMultiTile_BlendMask"):null;
        Layer[] tiles=[];
        if(weights!=null)
        {
            uint[] keys=[0xE96E969F,0xEB2828C6,0x7067C725,0x7221797C,0x0760F7B3,0x052649EA];
            for(int tile=0;tile<3;tile++)
            {
                var nm=Named($"g_SamplerMultiTile{tile+1}_Normal");
                var sm=Named($"g_SamplerMultiTile{tile+1}_Mask");
                if(nm==null||sm==null)break;
                inputs.Add(sm);inputs.Add(nm);
                // Pack per-tile roughness with tangent XY to stay within ES texture limits.
                var packed=(byte[])nm.Bgra.Clone();
                for(int y=0;y<nm.Height;y++)
                for(int x=0;x<nm.Width;x++)
                    packed[4*(y*nm.Width+x)]=sm.Bgra[4*(y*sm.Height/nm.Height*sm.Width+x*sm.Width/nm.Width)+1];
                var tileMap=new Pixels(nm.Width,nm.Height,packed);
                tiles=[..tiles,new(tileMap,tileMap,new(Scale(keys[tile*2],0),Scale(keys[tile*2+1],0)),Vector3.One)];
            }
        }
        float vertexAlpha=Math.Clamp(Param(0xAD94E254,0,1),0,1);
        var gain=Vector3.Clamp(new Vector3(Param(0x2C2A34DD,0,1),Param(0x2C2A34DD,1,1),Param(0x2C2A34DD,2,1)),Vector3.Zero,new Vector3(4));
        if(package!=null&&OperatingSystem.IsWindows())
        {
            if(strands!=null&&normal!=null&&mask!=null&&package.Program(1) is {} hairPass)
                native=new(1,hairPass,package.Constants(m),[normal,mask],baseTint,
                    look?.Enabled("HairHighlight")==true?Rgb(look.Highlight):baseTint);
            else if(multi&&color!=null&&normal!=null&&mask!=null&&weights!=null&&inputs.Count==6&&package.Program(1) is {} tilePass)
                native=new(2,tilePass,package.Constants(m),[color,normal,mask,weights,..inputs],default,default);
            else if(iris&&look!=null&&color!=null&&normal!=null&&mask!=null&&package.IrisDiffuse is {} eye)
                native=new(7,eye,package.Constants(m),[color,normal,mask],Rgb(look.Left),Rgb(look.Right));
            else if(iris&&look!=null&&normal!=null&&mask!=null&&package.Program(1) is {} simpleEye)
                native=new(8,simpleEye,package.Constants(m),[normal,mask],Rgb(look.Left),Rgb(look.Right));
            else if(shader=="bg.shpk"&&color!=null&&mask!=null&&!blend)
            {
                if(terrain!=null&&secondSpec!=null&&normal!=null&&secondNormal!=null&&package.Program(7) is {} full)
                    native=new(5,full,package.Constants(m),[color,terrain.Color,normal,secondNormal,mask,secondSpec],default,default);
                else if(terrain==null&&normal!=null&&package.Program(9) is {} normalMapped)
                    native=new(6,normalMapped,package.Constants(m),[color,normal,mask],default,default);
                else if(terrain!=null&&secondSpec!=null&&package.Program(5) is {} dual)
                    native=new(4,dual,package.Constants(m),[color,terrain.Color,mask,secondSpec],default,default);
                else if(terrain==null&&package.Program(3) is {} single)
                    native=new(3,single,package.Constants(m),[color,mask],default,default);
            }
        }
        int visible=0;bool opaque=false;
        static byte Byte(float f)=>(byte)Math.Clamp(f*255+.5f,0,255);
        for(int y=0;y<h;y++)
        {
            ct.ThrowIfCancellationRequested();
            for(int x=0;x<w;x++)
            {
                int At(Pixels map)=>((y*map.Height/h)*map.Width+x*map.Width/w)*4;
                int i=(y*w+x)*4;
                var rgb=baseTint;
                byte alpha=water?(byte)170:(byte)255;
                if(color!=null)
                {
                    int a=At(color);var c=color.Bgra;
                    rgb=new Vector3(c[a+2],c[a+1],c[a])/255;
                    if(multi||!skin&&!hair&&!character)alpha=c[a+3];
                }
                if(look!=null&&hair)
                {
                    float mix=look.Enabled("HairHighlight")&&!face&&normal!=null?normal.Bgra[At(normal)]/255f:0;
                    var accent=Rgb(look.Highlight);
                    rgb=strands==null?Vector3.Lerp(baseTint,accent,mix):
                        Vector3.SquareRoot(Vector3.Lerp(baseTint*baseTint,accent*accent,Math.Clamp((mix-.015f)/.985f,0,1)));
                    // Facial hair cards include lashes and brows. Keep the diffuse
                    // contrast even with white hair and no highlight mask.
                    if(face)
                    {
                        float value=color==null?.55f:color.Bgra[At(color)+1]/255f;
                        rgb*=.22f+.5f*value;
                    }
                }
                float rough=.62f,glow=0,metal=0;
                var weight=specular*(water||iris?1:skin?.32f:hair?.48f:.45f);
                if(mask!=null&&!legacy&&!hair&&!iris&&!background)
                {
                    int a=At(mask);
                    weight=specular*(mask.Bgra[a+2]/255f)*(skin?.45f:1);
                    rough=mask.Bgra[a+1]/255f;
                    if(multi)metal=mask.Bgra[a]/255f;
                }
                int n=normal==null?0:At(normal);
                if(!multi&&normal!=null&&(character||hair))
                    alpha=normal.Bgra[n+(legacy||hair||overlay?3:0)];
                if(shader=="characterocclusion.shpk")alpha=(byte)(alpha*.4f);
                if(stride>0)
                {
                    int id=index==null?0:At(index);
                    int row=index!=null?(int)MathF.Round(index.Bgra[id+2]/17f):normal!=null&&stride==32?(int)MathF.Round(normal.Bgra[n+3]/17f):0;
                    int first=row*(stride==64?2:1)*stride;
                    float mix=stride==64&&index!=null?index.Bgra[id+1]/255f:0;
                    int second=stride==64?first+stride:first;
                    var tint=Vector3.Lerp(Row(first),Row(second),mix);
                    var emission=Vector3.Lerp(Row(first+16),Row(second+16),mix);
                    rgb*=Vector3.SquareRoot(tint);
                    rgb+=Vector3.SquareRoot(emission)*.65f;
                    glow=Math.Clamp(emission.Length(),0,1);
                    var specTint=Vector3.Lerp(Row(first+8),Row(second+8),mix);
                    if(stride==64)
                    {
                        rough=Math.Clamp(float.Lerp(Half(first+32),Half(second+32),mix),.05f,1);
                        metal=float.Lerp(Half(first+36),Half(second+36),mix);
                        weight=specular*specTint*(mask==null?1:mask.Bgra[At(mask)+2]/255f);
                    }
                    else
                    {
                        // Legacy color rows store a Blinn exponent and specular strength.
                        var power=Math.Max(0,(float)BitConverter.ToHalf(table,first+14));
                        rough=MathF.Pow(2/(power+2),.25f);
                        weight=specular*specTint*Half(first+6);
                    }
                }
                if(strands!=null)
                {
                    strands[i]=Byte(rgb.Z);strands[i+1]=Byte(rgb.Y);strands[i+2]=Byte(rgb.X);strands[i+3]=alpha;
                    glow=mask!.Bgra[At(mask)+3]/255f;
                    rgb*=gain*glow;
                    rough=Math.Clamp(mask.Bgra[At(mask)+1]/255f,.28f,.8f);
                }
                else if(background&&package!=null)
                {
                    if(mask!=null)
                    {
                        int a=At(mask);
                        rough=mask.Bgra[a+1]/255f;
                        weight=specular*(mask.Bgra[a+2]/255f);
                        if(shader=="bg.shpk")metal=mask.Bgra[a]/255f;
                    }
                    rgb*=gain;
                    if(water)rough=.14f;
                    // Layered foliage still uses the primary diffuse alpha for cutout.
                    if((terrain!=null||shader=="bg.shpk")&&cutoff<=0)alpha=255;
                }
                else if(mask!=null&&!legacy)
                {
                    int a=At(mask);float ao=mask.Bgra[a+2]/255f;
                    rgb*=.65f+.35f*ao;
                    if(skin&&!face&&look!=null)rgb*=1+(look.Tone-.5f)*(ao-.7f)*.8f;
                    if(hair)rgb*=.85f+.5f*(mask.Bgra[a+1]/255f);

                }
                if(package!=null&&!hair&&!skin&&!background&&!iris&&!overlay)rgb*=gain;
                if(emissionColor!=Vector3.Zero&&!hair)
                {
                    float amount=mask==null?1:mask.Bgra[At(mask)+3]/255f;
                    // Crystal emission modulates its color ramp. Adding HDR color
                    // directly to 8-bit albedo clips the entire ramp to white.
                    if(shader=="crystal.shpk"&&color!=null)
                    {
                        var a=At(color);
                        var ramp=new Vector3(color.Bgra[a+2],color.Bgra[a+1],color.Bgra[a])/255;
                        var intensity=gain+emissionColor*amount;
                        float peak=Math.Max(intensity.X,Math.Max(intensity.Y,intensity.Z));
                        rgb=ramp*intensity/Math.Max(1,peak);
                    }
                    else rgb+=emissionColor*amount*.35f;
                    glow=Math.Clamp(glow+amount*emissionColor.Length()*.5f,0,1);
                }
                rgba[i]=Byte(rgb.Z);rgba[i+1]=Byte(rgb.Y);rgba[i+2]=Byte(rgb.X);rgba[i+3]=alpha;
                if(alpha>=32)visible++;
                if(alpha==255)opaque=true;
                if(detail!=null)
                {
                    detail[i]=Byte(rough);detail[i+1]=(byte)normalByte(normal?.Bgra[n+1]??128);
                    detail[i+2]=(byte)normalByte(normal?.Bgra[n+2]??128);
                    detail[i+3]=terrain!=null&&normal!=null?normal.Bgra[n+3]:Byte(glow);
                }
            }
        }
        if(skin && tone is {} swatch)
        {
            // Older clients bake a warm cast into diffuse textures. Normalize
            // each channel before applying CMP so neutral and warm bases match.
            long b=0,g=0,r=0;
            for(int i=0;i<rgba.Length;i+=4){b+=rgba[i];g+=rgba[i+1];r+=rgba[i+2];}
            float count=w*h;
            var scale=new Vector3(swatch.B*count/Math.Max(b,1),swatch.G*count/Math.Max(g,1),swatch.R*count/Math.Max(r,1))/255;
            for(int i=0;i<rgba.Length;i+=4)
            {
                rgba[i]=Byte(rgba[i]*scale.X);rgba[i+1]=Byte(rgba[i+1]*scale.Y);rgba[i+2]=Byte(rgba[i+2]*scale.Z);
            }
        }
        if(look!=null&&skin&&face)
        {
            var lips=look.Enabled("Mouth")&&mesh!=null?LipMask(mesh,w,h):null;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int i=4*(y*w+x);
                var rgb=new Vector3(rgba[i+2],rgba[i+1],rgba[i])/255;
                // Blend pigment in linear light, retaining the diffuse shading.
                Vector3 Pigment(Vector3 tint,float opacity)
                {
                    float shade=Math.Clamp((rgb.X+rgb.Y+rgb.Z)*.55f,.35f,1);
                    return Vector3.SquareRoot(Vector3.Lerp(rgb*rgb,tint*tint*shade,Math.Clamp(opacity,0,1)));
                }
                if(lips!=null)rgb=Pigment(Rgb(look.Lip),lips[i/4]*(look.Enabled("LipColor")?.14f:.36f));
                if(look.Decal is {} paint)
                {
                    int u=(look.Enabled("FacePaint")?w-1-x:x)*paint.Width/w;
                    int j=4*(y*paint.Height/h*paint.Width+u);
                    float amount=paint.Bgra[j+2]/255f*(paint.Bgra[j+3]/255f);
                    float density=(look.Get("FacePaint")&127)==1?.26f:.87f;
                    rgb=Pigment(Rgb(look.Paint),amount*density*(look.Enabled("FacePaintColor")?.5f:1));
                }
                rgba[i]=Byte(rgb.Z);rgba[i+1]=Byte(rgb.Y);rgba[i+2]=Byte(rgb.X);
            }
        }
        if(iris&&look!=null)
        {
            // One shared material, two independent iris colors.
            var atlas=new byte[rgba.Length*2];
            var normals=detail==null?null:new byte[atlas.Length];
            for(int side=0;side<2;side++)
            {
                var tintEye=Rgb(side==0?look.Left:look.Right);
                for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    int i=4*(y*w+x),j=4*(y*w*2+side*w+x);
                    var diffuse=new Vector3(rgba[i+2],rgba[i+1],rgba[i])/255;
                    float value=(diffuse.X+diffuse.Y+diffuse.Z)/3;
                    // Blue isolates the iris. The rest of the map contains the
                    // sclera, blood vessels and the baked shadow under the lid.
                    float coverage=mask!=null?mask.Bgra[4*(y*mask.Height/h*mask.Width+x*mask.Width/w)]/255f:
                        Math.Clamp((.21f-Vector2.Distance(new((x+.5f)/w,(y+.5f)/h),new(.5f)))*65,0,1);
                    var pigment=Vector3.SquareRoot(tintEye)*1.33f+new Vector3(.12f);
                    var rgb=Vector3.Lerp(diffuse*1.14f,pigment*value,coverage);
                    atlas[j]=Byte(rgb.Z);atlas[j+1]=Byte(rgb.Y);atlas[j+2]=Byte(rgb.X);atlas[j+3]=255;
                    if(normals!=null)
                    {
                        Array.Copy(detail!,i,normals,j,4);
                        normals[j]=48;
                        normals[j+3]=55;
                    }
                }
            }
            w*=2;rgba=atlas;detail=normals;blend=false;
        }
        // Several background shaders reuse the alpha channel for unrelated masks.
        if(visible==0&&!overlay&&!blend&&!hair)
            for(int i=3;i<rgba.Length;i+=4)rgba[i]=255;
        return new(m.File.Path,shader,new(w,h,rgba),detail==null?null:new(w,h,detail),blend,strands==null?null:new(w,h,strands),cutoff,vertexAlpha){HasOpaqueTexels=opaque,HairGain=strands!=null?gain:Vector3.One,HasShaderPack=package!=null,
            Reflectance=iris?null:new(w,h,reflection),SecondReflectance=secondReflection,Native=native,NativeHairDepth=strands!=null?package?.HairDepthCandidate:null,Terrain=terrain,PrimaryScale=bgScale,Tiles=tiles,TileWeights=weights};
    }
    static float[]? LipMask(G.Mesh mesh,int width,int height)
    {
        var def=mesh.Model.Definition;
        if(mesh.Header.BoneListIndex>=def.BoneLists.Length)return null;
        var lip=def.BoneLists[mesh.Header.BoneListIndex].Bones.Select(i=>i<def.BoneNames.Length&&def.BoneNames[i].Contains("lip")).ToArray();
        if(!lip.Any(x=>x))return null;
        var result=new float[width*height];
        var points=new System.Numerics.Vector2[mesh.Vertices.Length];
        var weights=new float[points.Length];
        for(int i=0;i<points.Length;i++)
        {
            var v=mesh.Vertices[i];
            if(v.UV is not {} uv||v.BlendIndices is not uint ids||v.BlendWeights is not {} bw)continue;
            points[i]=new(uv.X*width,uv.Y*height);
            var w=new System.Numerics.Vector4(bw.X,bw.Y,bw.Z,bw.W);
            for(int j=0;j<8;j++)
            {
                int shift=(j%4)*8;
                int id=(byte)((j<4?ids:v.ExtraBlendIndices)>>shift);
                if(id<lip.Length&&lip[id])weights[i]+=j<4?w[j]:(byte)(v.ExtraBlendWeights>>shift)/255f;
            }
        }
        // Rasterize weights over each UV triangle. Stamping individual vertices
        // leaves unpainted holes between the control points around the mouth.
        for(int i=0;i+2<mesh.Indices.Length;i+=3)
        {
            int a=mesh.Indices[i],b=mesh.Indices[i+1],c=mesh.Indices[i+2];
            if(weights[a]+weights[b]+weights[c]<.25f)continue;
            var p=points[a];var u=points[b]-p;var v=points[c]-p;
            float det=u.X*v.Y-u.Y*v.X;
            if(Math.Abs(det)<1e-5f)continue;
            var min=System.Numerics.Vector2.Min(p,System.Numerics.Vector2.Min(points[b],points[c]));
            var max=System.Numerics.Vector2.Max(p,System.Numerics.Vector2.Max(points[b],points[c]));
            for(int y=Math.Max(0,(int)min.Y);y<=Math.Min(height-1,(int)max.Y);y++)
            for(int x=Math.Max(0,(int)min.X);x<=Math.Min(width-1,(int)max.X);x++)
            {
                float dx=x+.5f-p.X,dy=y+.5f-p.Y;
                float s=(dx*v.Y-dy*v.X)/det,t=(dy*u.X-dx*u.Y)/det;
                if(s<0||t<0||s+t>1)continue;
                float amount=weights[a]*(1-s-t)+weights[b]*s+weights[c]*t;
                result[y*width+x]=Math.Max(result[y*width+x],Math.Clamp((amount-.70f)*3.7f,0,1));
            }
        }
        return result;
    }
}
