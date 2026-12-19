#nullable enable
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Linq;

namespace SaintCoinach.Graphics.ShPk;

// DX11 resource layouts are separate from the older DX9 ShPkHeader.
// Retain reflection data only, not the entire client shader binary.
public sealed class Dx11ShaderPack
{
    static readonly ConditionalWeakTable<IO.PackCollection,ConcurrentDictionary<string,Lazy<Dx11ShaderPack?>>> Packs=new();
    readonly Dictionary<uint,float[]> defaults=new();
    readonly Dictionary<uint,(int Offset,int Length)> slots=new();
    readonly Dictionary<int,byte[]> programs=new();
    readonly byte[] initial;
    internal byte[]? IrisDiffuse {get;private set;}
    internal byte[]? Program(int index)=>programs.GetValueOrDefault(index);
    internal byte[] Constants(Material m)
    {
        var result=(byte[])initial.Clone();
        foreach(var e in m.UnknownStructs2)
        {
            if(!slots.TryGetValue(e.Unknown1,out var slot)||e.Offset+e.Size>m.Data.Length)continue;
            Array.Copy(m.Data,e.Offset,result,slot.Offset,Math.Min(slot.Length,(int)e.Size));
        }
        return result;
    }
    readonly Dictionary<string,uint> textures=new(StringComparer.Ordinal);

    public int VertexCount {get;}
    public int PixelCount {get;}
    public uint Version {get;}
    public byte[]? HairDepthCandidate {get;}
    public int HairPixelShader {get;}=-1;
    public IEnumerable<string> TextureNames=>textures.Keys;
    public uint NormalId=>textures.GetValueOrDefault("g_SamplerNormal");
    public uint MaskId=>textures.GetValueOrDefault("g_SamplerMask");

    public uint Sampler(string name)=>textures.GetValueOrDefault(name);

    public static Dx11ShaderPack? Open(IO.PackCollection packs,string shader)
    {
        if(!shader.EndsWith(".shpk",StringComparison.OrdinalIgnoreCase)||shader.Length>96||
            shader.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not ('_' or '.' or '-')))return null;
        return Packs.GetValue(packs,_=>new(StringComparer.OrdinalIgnoreCase))
            .GetOrAdd(shader,name=>new(()=>Load(packs,name))).Value;
    }
    static Dx11ShaderPack? Load(IO.PackCollection p,string name)
    {
        try
        {
            if(p.TryGetFile("shader/sm5/shpk/"+name,out var file)&&file.CommonHeader.Length<=96<<20)
                return new Dx11ShaderPack(file.GetData(),name.Equals("hair.shpk",StringComparison.OrdinalIgnoreCase),name.ToLowerInvariant());
        }
        catch(Exception e) when(e is not (OutOfMemoryException or OperationCanceledException)){}
        return null;
    }

    public static byte[]? CopyPixelShader(IO.PackCollection packs)
    {
        try
        {
            if(!packs.TryGetFile("shader/sm5/shcd/copyps.shcd",out var file)||file.CommonHeader.Length>65536)return null;
            var data=file.GetData();
            int start=data.AsSpan().IndexOf("DXBC"u8);
            if(start<0||start>data.Length-32)return null;
            int length=BitConverter.ToInt32(data,start+24);
            if(length>=32&&length<=data.Length-start)return data[start..(start+length)];
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or NotSupportedException){}
        return null;
    }

    public Dx11ShaderPack(byte[] data,bool hair=false,string shader="")
    {
        int U(int offset)=>BitConverter.ToUInt16(data,offset);
        int I(int offset)=>BitConverter.ToInt32(data,offset);
        if(data.Length<72||!data.AsSpan().StartsWith("ShPk"u8)||!data.AsSpan(8,4).SequenceEqual("DX11"u8)||
            I(12)!=data.Length)throw new InvalidDataException("Expected DX11 SHPK");
        Version=(uint)I(4);
        int code=I(16),names=I(20),cursor=72;
        if(code<72||names<code||names>data.Length)throw new InvalidDataException("SHPK offsets");
        int Take(int length)
        {
            if(length<0||length>code-cursor)throw new InvalidDataException("SHPK metadata bounds");
            int position=cursor;cursor+=length;return position;
        }
        VertexCount=I(24);
        int pixels=I(28),extra=0;
        if(Version>=0x0D01)
        {
            int extraAt=Take(12);
            extra=checked(I(extraAt)+I(extraAt+4)+I(extraAt+8));
        }
        if(Version>=0x0E01)Take(4);
        if(VertexCount<0||pixels<0||extra<0||(long)VertexCount+pixels+extra>65536)
            throw new InvalidDataException("SHPK stages");
        PixelCount=pixels;
        var pixelTextures=new List<HashSet<uint>>(pixels);
        for(int j=0;j<VertexCount+pixels+extra;j++)
        {
            int h=Take(20),offset=I(h),size=I(h+4);
            if(offset<0||size<0||offset>names-code-size)throw new InvalidDataException("Shader bounds");
            int count=U(h+8)+U(h+10)+U(h+12)+U(h+14);
            int start=Take(count*16);
            if(j<VertexCount||j>=VertexCount+pixels)continue;
            if(hair&&j==VertexCount&&size is >32 and <8192&&data.AsSpan(code+offset,size).StartsWith("DXBC"u8))
                HairDepthCandidate=data.AsSpan(code+offset,size).ToArray();
            int index=j-VertexCount;
            if((shader switch{"hair.shpk" or "charactermultitile.shpk"=>index==1,"bg.shpk"=>index is 3 or 5 or 7 or 9,"iris.shpk"=>index==1||U(h+14)==3,_=>false})
                &&size is >32 and <32768&&data.AsSpan(code+offset,size).StartsWith("DXBC"u8))
                programs[index]=data.AsSpan(code+offset,size).ToArray();
            var ids=new HashSet<uint>();
            if(data.AsSpan(code+offset,size).StartsWith("DXBC"u8))
                for(int t=count-U(h+14);t<count;t++)ids.Add((uint)I(start+16*t));
            pixelTextures.Add(ids);
        }
        int entries=Take(U(36)*8);
        int sizeBytes=U(38)!=0?I(32):0,values=Take(sizeBytes);
        if(I(32) is <0 or >65536)throw new InvalidDataException("SHPK parameter buffer");
        initial=new byte[(I(32)+15)&~15];
        if(sizeBytes>0)Array.Copy(data,values,initial,0,sizeBytes);
        for(int j=0;j<U(36);j++)
        {
            int at=entries+j*8,pos=U(at+4),len=U(at+6);
            if(pos+len<=initial.Length)slots[(uint)I(at)]=(pos,len);
            if(pos+len>sizeBytes||len>64||len%4!=0)continue;
            defaults[(uint)I(at)]=Enumerable.Range(0,len/4).Select(k=>BitConverter.ToSingle(data,values+pos+4*k)).ToArray();
        }
        Take((U(40)+U(44))*16);
        for(int j=0;j<U(46);j++)
        {
            int at=Take(16),offset=I(at+4),len=U(at+8);
            if(offset<0||offset>data.Length-names-len)throw new InvalidDataException("Shader resource name");
            textures[Encoding.ASCII.GetString(data,names+offset,len)]=(uint)I(at);
        }
        if(shader=="iris.shpk")
        {
            var diffuse=Sampler("g_SamplerDiffuse");
            foreach(var (index,program) in programs)
                if(pixelTextures[index].SetEquals([diffuse,NormalId,MaskId]))
                {
                    IrisDiffuse=program;
                    break;
                }
            foreach(var index in programs.Keys.Where(k=>k!=1).ToArray())programs.Remove(index);
        }
        if(NormalId!=0&&MaskId!=0)
            HairPixelShader=pixelTextures.FindIndex(ids=>ids.Contains(NormalId)&&ids.Contains(MaskId));
    }

    internal float Parameter(Material material,uint key,int channel,float fallback)
    {
        foreach(var entry in material.UnknownStructs2)
            if(entry.Unknown1==key&&entry.Size>=4*(channel+1)&&entry.Offset+entry.Size<=material.Data.Length)
            {
                float value=BitConverter.ToSingle(material.Data,entry.Offset+channel*4);
                if(float.IsFinite(value))return value;
            }
        return defaults.TryGetValue(key,out var values)&&channel<values.Length&&float.IsFinite(values[channel])
            ?values[channel]:fallback;
    }

    public static bool SupportsDepthOrCopy(string assembly, bool hair)
    {
        var lines=assembly.Split('\n').Select(l=>l.Trim()).Where(l=>l!=""&&!l.StartsWith("//")).ToArray();
        if(lines.Length==0||lines[0]!="ps_5_0"||lines.Count(l=>l.StartsWith("dcl_resource"))!=1||
            !lines.Contains("dcl_resource_texture2d (float,float,float,float) t0")||
            !lines.Contains("dcl_output o0.xyzw")||!lines.Contains("dcl_sampler s0, mode_default"))return false;
        if(hair)
        {
            if(!lines.Contains("dcl_input_ps linear v1.w")||!lines.Contains("dcl_input_ps linear v2.xy")||
                !lines.Contains("dcl_constantbuffer CB0[17], immediateIndexed")||
                !lines.Contains("dcl_constantbuffer CB1[1], immediateIndexed")||
                !lines.Contains("discard_nz r0.x")||!lines.Contains("max r0.y, cb0[0].w, l(0.500000)")||
                !lines.Contains("mad r0.x, r0.x, v1.w, -r0.y")||lines.Length!=18)return false;
        }
        else if(!lines.Contains("dcl_input_ps linear v1.xy")||!lines.Any(l=>l.EndsWith("o0.xyzw, v1.xyxx, t0.xyzw, s0"))||lines.Length!=8)return false;
        return true;
    }

    public static bool SupportsGBuffer(string assembly, int kind, int inputs)
    {
        var lines=assembly.Split('\n').Select(l=>l.Trim()).Where(l=>l.StartsWith("dcl_")).ToArray();
        if(!lines.Contains("dcl_output o2.xyzw")||!lines.Contains("dcl_output o4.xyzw")||
            lines.Count(l=>l.StartsWith("dcl_resource"))!=inputs||
            lines.Count(l=>l.StartsWith("dcl_resource_texture2d "))!=inputs||
            lines.Any(l=>l.StartsWith("dcl_uav")))return false;
        if(!lines.Contains(kind switch{
            1=>"dcl_input_ps linear v9.xyw",2=>"dcl_input_ps linear v7.xyw",
            3=>"dcl_input_ps linear v2.xy",7=>"dcl_input_ps linear v8.xyw",8=>"dcl_input_ps linear v7.xyw",_=>"dcl_input_ps linear v4.w"}))return false;
        return true;
    }
}
