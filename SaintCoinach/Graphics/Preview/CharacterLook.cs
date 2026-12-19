#nullable enable
using System;
using System.Linq;
using System.IO;
using System.Numerics;
using System.Collections.Generic;
using System.Threading;
using SaintCoinach.Imaging;
using SaintCoinach.Xiv;
using G=SaintCoinach.Graphics;
namespace SaintCoinach.Graphics.Preview;
using Vector3=System.Numerics.Vector3;

// A snapshot of the active client's customization resources, shared by stills and PAPs.
public sealed partial class CharacterBuilder
{
    public SkinTone[] Palette(CharacterPreset c,string field)
    {
        if(colors.Value is not {} data)return [];
        int group=field switch {
            "HairColor"=>12+10*c.Tribe+5*c.Gender,
            "SkinColor"=>11+10*c.Tribe+5*c.Gender,
            "HairHighlightColor"=>1,"LipColor"=>2,"EyeColor" or "EyeHeterochromia"=>3,
            "FacePaintColor"=>4,_=>0
        };
        if(group<0||group>=178||group*1024+1024>data.Length)return [];
        var result=new SkinTone[256];
        for(int i=0;i<256;i++)
        {
            int offset=group*1024+4*i;
            result[i]=new(i,data[offset],data[offset+1],data[offset+2]);
        }
        return result;
    }

    public Dictionary<int,int> Options(CharacterPreset c)
    {
        var result=new Dictionary<int,int>();
        if(game.CanReadSheet("CharaMakeType",lang))
        {
            var row=tables.CharaMakeType.FirstOrDefault(r=>Number(r.Source,"Tribe")==c.Tribe && r.Gender==c.Gender);
            if(row!=null&&row.Source.Sheet.Binding.Find("CharaMakeStruct")!=null)
                foreach(var m in row.CharaMakeStruct)
                    if(m.Customize>0&&m.SubMenuNum>0)result[(int)m.Customize]=m.SubMenuNum;
        }
        if(result.Count==0)
        {
            // Partial clients can omit the menu array.
            result=new(){[3]=100,[14]=5,[15]=2,[16]=6,[17]=6,[18]=4,[19]=4,[24]=27};
            if(c.Gender==1)result[23]=100;
            if(c.Race is 1 or 4 or 5 or 6 or 7 or 8)result[21]=100;
        }
        return result;
    }
    public int[] Paints()=>Enumerable.Range(1,127).Where(i=>packs.FileExists(PaintPath(i))).Prepend(0).ToArray();
    static string PaintPath(int id)=>$"chara/common/texture/decal_face/_decal_{id}.tex";
    CharacterLook Look(CharacterPreset c,CancellationToken ct,List<string> warnings)
    {
        var values=new Dictionary<string,int>(c.Parameters);
        int Value(string key,int fallback=0)=>values.GetValueOrDefault(key,fallback);
        SkinTone Color(string key,int fallback)
        {
            var palette=Palette(c,key);
            int id=Value(key,fallback)&255;
            return id<palette.Length?palette[id]:new(id,150,120,100);
        }
        // The CMP race scaling table follows 178 palettes. Each record has 14 floats.
        int offset=178*1024+(1+c.Tribe)*56;
        float Range(int first,string key,float min,float max)
        {
            if(colors.Value is {} bytes && offset>=0 && offset+56<=bytes.Length && c.Tribe is >=1 and <=16)
            {
                float a=BitConverter.ToSingle(bytes,offset+first*4),b=BitConverter.ToSingle(bytes,offset+(first+1)*4);
                if(a is >0 and <3 && b>=a && b<3){min=a;max=b;}
            }
            return float.Lerp(min,max,Math.Clamp(Value(key,50),0,100)/100f);
        }
        int sex=c.Gender*4;
        int paint=Value("FacePaint")&127;
        Pixels? decal=null;
        if(paint>0)
        {
            try
            {
                if(packs.TryGetFile(PaintPath(paint),out var file)&&file is ImageFile image)
                    decal=TextureDecoder.Decode(image,512,ct);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException){}
            if(decal==null)warnings.Add($"Face paint {paint} unavailable");
        }
        return new(values,Color("HairColor",5),Color("HairHighlightColor",1),Color("EyeColor",37),
            Color("EyeHeterochromia",Value("EyeColor",37)),Color("FacialFeatureColor",5),
            Color("LipColor",20),Color("FacePaintColor",5),decal,
            Range(sex,"Height",.96f,1.04f),Range(sex+2,"BustOrTone1",.8f,1.2f),
            c.Gender==1?Math.Clamp(Value("ExtraFeature2OrBust",50),0,100)/100f:.5f,
            c.Race is 1 or 5?Math.Clamp(Value("BustOrTone1",50),0,100)/100f:.5f);
    }
}

internal sealed record CharacterLook(Dictionary<string,int> Values,SkinTone Hair,SkinTone Highlight,SkinTone Left,SkinTone Right,
    SkinTone Tattoo,SkinTone Lip,SkinTone Paint,Pixels? Decal,float Height,float Tail,float Bust,float Tone)
{
    internal FaceRig? Rig {get;init;}
    public int Get(string field)=>Values.GetValueOrDefault(field);
    public bool Enabled(string field)=>(Get(field)&128)!=0;
    public bool Visible(string attribute)=>!attribute.StartsWith("atr_fv_",StringComparison.Ordinal) ||
        attribute.Length!=8 || attribute[7] is <'a' or >'g' || (Get("FacialFeature")&(1<<(attribute[7]-'a')))!=0;

    // Facial options alter local bone influences. Relative offsets approximate the
    // menu shapes without substituting a different face or moving the neck seam.
    public Matrix4x4[]? Shape(G.Mesh mesh,Dictionary<string,Matrix4x4> anchors)
    {
        var def=mesh.Model.Definition;
        int table=mesh.Header.BoneListIndex;
        if((uint)table>=def.BoneLists.Length)return null;
        var path=def.File.Path;
        bool face=path.Contains("/obj/face/"),ears=path.Contains("/obj/zear/"),tail=path.Contains("/obj/tail/");
        if(!face&&!ears&&!tail&&(Bust==.5f||!path.EndsWith("_top.mdl")))return null;
        Matrix4x4 For(string name)
        {
            if(tail&&name.Contains("sippo")&&anchors.TryGetValue("n_sippo_a",out var root))
                return Matrix4x4.CreateScale(Tail,root.Translation);
            if(ears&&name.Contains("mimi"))
            {
                var pivot=anchors.GetValueOrDefault("j_kao").Translation;
                return Matrix4x4.CreateScale(new Vector3(1,Tail,1),pivot+new Vector3(0,.14f,0));
            }
            if(name.Contains("mune")&&anchors.TryGetValue(name,out var chest))
                return Matrix4x4.CreateScale(new Vector3(1+(Bust-.5f)*.16f,1+(Bust-.5f)*.4f,1+(Bust-.5f)*.368f),chest.Translation);
            if(!face||!name.StartsWith("j_f_"))return Matrix4x4.Identity;
            return Rig?.Transform(name,this)??Matrix4x4.Identity;
        }
        return def.BoneLists[table].Bones.Select(i=>i<def.BoneNames.Length?For(def.BoneNames[i]):Matrix4x4.Identity).ToArray();
    }
}
