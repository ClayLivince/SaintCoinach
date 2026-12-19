#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using SaintCoinach.Graphics.Preview;
namespace SaintCoinach.Inspection;

public enum TimelineReferenceKind { Motion, Effect }

public readonly record struct VisibilityCue(int Frame,int Frames,float From,float To)
{
    public float Sample(float frame)=>float.Lerp(From,To,Math.Clamp((frame-Frame)/Frames,0,1));
}

public sealed record TimelineEvent(TimelineReferenceKind Type,string Value,int Frame,int Duration,EffectPlacement? Placement)
{
    public MotionTiming? Timing {get;init;}
}

public sealed partial class AssetInspector
{
    // AVFX tags are reversed FourCCs. Nested lists must consume the entire parent.
    bool IsBlockList(int start,int end)
    {
        int p=start;
        while(p<end)
        {
            if(end-p<8 || B(p)==0 || I(p+4)<0 || I(p+4)>end-p-8)return false;
            for(int i=0;i<4;i++)
                if(B(p+i)!=0 && (B(p+i)<32||B(p+i)>126))return false;
            p+=8+((I(p+4)+3)&~3);
        }
        return p==end;
    }
    IEnumerable<AssetNode> Vfx(int start,int end,int depth)
    {
        int p=start;
        for(int j=0;p<end;j++)
        {
            if(j>=4096){yield return new("Section preview limit reached"); yield break;}
            if(p>end-8)throw new InvalidDataException("Truncated AVFX tag");
            string tag=Reverse(p);
            int n=I(p+4), data=p+8;
            if(n<0||n>end-data) throw new InvalidDataException("AVFX block size");
            string label=tag switch
            {
                "Schd"=>"Scheduler","TmLn"=>"Timeline","Emit"=>"Emitter","Ptcl"=>"Particle",
                "Efct"=>"Effector","Bind"=>"Binder","Tex"=>"Texture","Modl"=>"Model",
                "Ver"=>"Version","ScCn"=>"Scheduler count","TlCn"=>"Timeline count",
                "EmCn"=>"Emitter count","PrCn"=>"Particle count","TxCn"=>"Texture count",
                "MdCn"=>"Model count","EfCn"=>"Effector count","BdCn"=>"Binder count",_=>tag
            };
            bool nested=n>=8 && depth<12 && IsBlockList(data,data+n);
            if(tag=="Keys" && n>0 && n%16==0)
                yield return Table("Curve keys",data,n/16,16,(q,index)=>new($"Frame {(short)H(q)}   {H(q+2) switch{0=>"Spline",1=>"Linear",2=>"Step",_=>"Unknown"}}   {Vec(q+4)}"));
            else if(tag=="TLst" && n>0)
                yield return Table("Texture indices",data,n,1,(q,index)=>new($"#{index}   Texture {B(q)}"));
            else if(nested)yield return new($"{label}   ·   {n:N0} bytes   @ 0x{p:X}",()=>Vfx(data,data+n,depth+1));
            else if(n==4)
            {
                string value=tag.StartsWith('b') && U(data)<=1?(U(data)!=0).ToString():
                    tag=="Ver"?$"0x{U(data):X8}":$"{I(data)}   /   {F(data):G6}";
                yield return new($"{label}   {value}");
            }
            else if(n>4 && B(data) is >=32 and <=126 && Text(data,Math.Min(n,512)).Contains('/'))yield return Link(label,Text(data,Math.Min(n,512)));
            else yield return new($"{label}   ({n} bytes)   {Hex(data,n)}");
            p=data+((n+3)&~3);
        }
    }
    IEnumerable<AssetNode> Records(int p,int count,int end,Func<int,int> length,Func<int,int,AssetNode> format)
    {
        if(count<0||count>200000)throw new InvalidDataException("Invalid record count");
        var positions=new int[count];
        for(int i=0;i<count;i++)
        {
            positions[i]=p;
            int size=length(p);
            if(size<=0||size>end-p)throw new InvalidDataException($"Invalid size at 0x{p:X}");
            p+=size;
        }
        return AssetNode.Pages(count,i=>format(positions[i],i));
    }
    IEnumerable<AssetNode> Command(int p,int n,string tag)
    {
        if(tag is "TMAC" or "TMAL" or "TMTR")
        {
            int field=p+(tag=="TMAC"?20:tag=="TMTR"?12:8);
            if(tag=="TMAC") yield return new($"Ability delay   {I(p+12)}");
            if(I(field+4)>0)
                yield return Table(tag=="TMAC"?"Track IDs":tag=="TMAL"?"Actor IDs":"Event IDs",
                    Rel(p+8,field),I(field+4),2,(q,i)=>new($"#{i}   {(short)H(q)}"));
        }
        if(tag is "C010" or "C012" or "C063" && n>=24)
        {
            yield return new($"Duration / loop   {I(p+12)}");
            int field=tag=="C010"?32:20;
            if(n>=field+4 && I(p+field)!=0) yield return Link("Path",Name(p+8,p+field));
            if(tag=="C010"&&n>=32)yield return new($"Animation frames   {F(p+24):G5} – {F(p+28):G5}");
            if(tag=="C063"&&n>=28)yield return new($"Sound index   {I(p+24)}");
        }
        yield return Table("Raw words",p+8,(n-8)/4,4,(q,i)=>new($"+0x{q-p:X}    {I(q)}    0x{U(q):X8}    {F(q):G6}"));
    }
    public static IEnumerable<(TimelineReferenceKind Type,string Value,int Frame)> TimelinePaths(byte[] data)=>
        TimelineEvents(data).Select(e=>(e.Type,e.Value,e.Frame));
    public static (TimelineEvent[] Events, VisibilityCue[] Visibility)? ReadActionTimeline(IO.PackCollection packs, string key)
    {
        if (string.IsNullOrEmpty(key) || !packs.TryGetFile("chara/action/"+key+".tmb",out var file) ||
            file.CommonHeader.Length > 4 << 20) return null;
        var cues = new List<VisibilityCue>();
        var events = ReadTimeline(file.GetData(),cues).ToArray();
        return (events,cues.OrderBy(c=>c.Frame).ToArray());
    }

    public static IEnumerable<TimelineEvent> TimelineEvents(byte[] data)=>ReadTimeline(data,null);
    public static VisibilityCue[] TimelineVisibility(byte[] data)
    {
        var cues=new List<VisibilityCue>();
        foreach(var _ in ReadTimeline(data,cues)) { }
        return cues.OrderBy(c=>c.Frame).ToArray();
    }
    static IEnumerable<TimelineEvent> ReadTimeline(byte[] data,List<VisibilityCue>? cues)
    {
        if(data.Length<12||!data.AsSpan().StartsWith("TMLB"u8))yield break;
        var t=new AssetInspector(data,default);
        int p=12,count=t.I(8),end=Math.Min(data.Length,t.I(4));
        var trackTimes=new Dictionary<ushort,int>();
        // TMTR event IDs refer to commands, not offsets into the record list.
        for(int i=0,q=p;i<count&&q<=end-12;i++)
        {
            int n=t.I(q+4);
            if(n<12||n>end-q)yield break;
            if(n>=20&&t.Tag(q)=="TMTR")
            {
                int rel=t.I(q+12),length=t.I(q+16);
                if(rel>0&&rel<=end-q-8&&length>0&&length<=Math.Min(count,(end-q-8-rel)/2))
                    for(int j=0;j<length;j++)trackTimes.TryAdd((ushort)t.H(q+8+rel+2*j),(short)t.H(q+10));
            }
            q+=n;
        }
        for(int i=0;i<count&&p<=end-12;i++)
        {
            string tag=t.Tag(p);
            int size=t.I(p+4);
            if(size<12||size>end-p)yield break;
            if(cues!=null&&tag=="C094"&&size>=32&&t.I(p+28)==0)
            {
                // Do not apply filtered visibility to the entire actor.
                int start=(short)t.H(p+10)+trackTimes.GetValueOrDefault((ushort)t.H(p+8));
                float from=t.F(p+20),to=t.F(p+24);
                if(from is >=0 and <=1&&to is >=0 and <=1&&t.I(p+12) is >0 and <=36000)
                    cues.Add(new(start,t.I(p+12),from,to));
            }
            int field=tag=="C010"?32:tag is "C009" or "C012" or "C173"?20:0;
            if(field!=0&&field+4<=size)
            {
                int rel=t.I(p+field);
                if(rel>0&&rel<end-p-8)
                {
                    EffectPlacement? placement=null;
                    if(tag=="C012"&&size>=72)
                    {
                        // C012 stores offset/count pairs relative to the command payload.
                        Vector4 Read(int field,int count,Vector4 fallback)
                        {
                            int offset=t.I(p+field);
                            if(t.I(p+field+4)!=count||offset<=0||offset>end-p-8-count*4)return fallback;
                            int at=p+8+offset;
                            var v=new Vector4(t.F(at),t.F(at+4),t.F(at+8),count==4?t.F(at+12):0);
                            return v.LengthSquared()<1e10f?v:fallback;
                        }
                        Vector3 Triple(int field,Vector4 fallback=default)
                        {
                            var a=Read(field,3,fallback);
                            return new(a.X,a.Y,a.Z);
                        }
                        var scale=Triple(32,Vector4.One);
                        placement=new(scale==Vector3.Zero?Vector3.One:scale,Triple(40),Triple(48),
                            Read(56,4,Vector4.One),new(t.B(p+24),t.B(p+25),(short)t.H(p+26)),
                            new(t.B(p+28),t.B(p+29),(short)t.H(p+30)));
                    }
                    // C173 stores a loop/wait flag in the usual duration slot.
                    if(tag=="C173"&&size>=28)
                        placement=new(Vector3.One,default,default,Vector4.One,new(t.B(p+24),t.B(p+25),(short)t.H(p+26)),default);
                    int duration=tag=="C173"?0:Math.Clamp(t.I(p+12),0,36000);
                    int frame=(short)t.H(p+10)+trackTimes.GetValueOrDefault((ushort)t.H(p+8));
                    yield return new TimelineEvent(tag is "C010" or "C009"?TimelineReferenceKind.Motion:TimelineReferenceKind.Effect,
                        t.Name(p+8,p+field),frame,duration,placement)
                    {
                        Timing=tag=="C010"&&t.B(p+20)!=0&&duration>0?
                            MotionTiming.Create(duration,t.F(p+24),t.F(p+28)):null
                    };
                }
            }
            p+=size;
        }
    }
    AssetNode[] Timeline(int start)
    {
        int size=I(start+4),count=I(start+8);
        At(start,size);
        return [new($"TMLB   {count} records   ·   {size:N0} bytes"),
            ..Records(start+12,count,start+size,p=>I(p+4),(p,i)=>{
                string tag=Tag(p);
                string name=tag switch {"TMAC"=>"Actor","TMTR"=>"Track","TMFC"=>"F-curve","TMDH"=>"Header","TMAL"=>"Actor list",_=>CommandName(tag)};
                int n=I(p+4);
                var detail=tag=="TMDH" && n>=16?$"length {H(p+12)}":tag=="TMAL"&&n>=16?$"{I(p+12)} actors":
                    n>=12?$"ID {(short)H(p+8)}   {(tag.StartsWith('C')?"time":"value")} {(short)H(p+10)}":"";
                return new AssetNode($"{tag}   {name}   {detail}   @ 0x{p:X}",()=>Command(p,n,tag));
            })];
    }
    AssetNode[] Pap()
    {
        var header=SaintCoinach.Graphics.PapFile.ReadHeader(bytes);
        var clips=SaintCoinach.Graphics.PapFile.ReadClips(bytes);
        int havok=header.HavokDataOffset,footer=header.ParametersOffset;
        return [new($"PAP   model {header.ModelId}   type {header.ModelType}   variant {header.Variant}   v{U(4):X}"),
            new($"Animations   ({clips.Length:N0})",()=>AssetNode.Pages(clips.Length,i=>{
                var c=clips[i];
                return new($"#{i}   {c.Name}   type {c.Type}   Havok {c.Index}   face {c.IsFace}");
            })),
            footer-havok<=8?new("No embedded Havok animation"):new($"Havok   0x{havok:X}   {footer-havok:N0} bytes",new Havok(bytes,havok,footer).Inspect),
            new($"Timelines   0x{footer:X}",()=>{
                var list=new List<AssetNode>();
                int p=At(footer,0);
                while(p<=Size-12 && list.Count<clips.Length)
                {
                    if(Tag(p)!="TMLB"){ if(B(p)!=0&&B(p)!=255)break;p++;continue; }
                    int at=p,len=I(p+4);
                    if(len<12)break;
                    At(at,len);
                    list.Add(new($"Timeline {list.Count}   ·   {I(at+8)} records",()=>Timeline(at)));
                    p+=len;
                }
                return list;
            })];
    }
    AssetNode[] Layout()
    {
        var result=new List<AssetNode>{new("ULD   "+Tag(4))};
        int first=I(8),second=I(12);
        foreach(var (section,index,title) in new[]{(first,0,"Textures"),(first,1,"Parts"),(first,2,"Components"),(first,3,"Timelines"),(second,4,"Widgets")})
        {
            if(section==0 || I(section+8+4*index)==0)continue;
            int p=Rel(section,section+8+index*4),count=I(p+8),start=p+16;
            var caption=$"{title}   ({count})   {Tag(p)} {Tag(p+4)}";
            if(index==0)
            {
                int stride=B(p+7)=='1'?56:52;
                result.Add(Table(title,start,count,stride,(q,i)=>Link($"#{U(q)}   icon {U(q+48)}",Text(q+4,44))));
                continue;
            }
            result.Add(new(caption,()=>Records(start,count,Size,q=>index switch
            {
                1=>I(q+8),2=>H(q+12),3=>I(q+4),_=>H(q+14)
            },(q,i)=>index switch
            {
                1=>Table($"Part {U(q)}",q+12,I(q+4),12,(r,j)=>new($"#{j}   texture {U(r)}   ({H(r+4)}, {H(r+6)})   {H(r+8)} × {H(r+10)}")),
                2=>new($"Component {U(q)}   type {B(q+7)}   nodes {I(q+8)}",()=>Nodes(q+H(q+14),I(q+8),q+H(q+12))),
                3=>new($"Timeline {U(q)}   frames {H(q+8)} + {H(q+10)}   {U(q+4)} bytes"),
                _=>new($"Widget {U(q)}   ({(short)H(q+8)}, {(short)H(q+10)})   nodes {H(q+12)}",()=>Nodes(q+16,H(q+12),q+H(q+14)))
            })));
        }
        return result.ToArray();
    }
    IEnumerable<AssetNode> Nodes(int start,int count,int end)=>Records(start,count,end,p=>H(p+24),(p,i)=>
        new($"Node {U(p)}   type {U(p+20)}   parent {U(p+4)}   child {U(p+16)}",()=>[
            new($"Next {U(p+8)}   previous {U(p+12)}   size {H(p+24)} bytes   @ 0x{p:X}"),
            new($"Position   {(short)H(p+44)}, {(short)H(p+46)}   dimensions {H(p+48)} × {H(p+50)}")]));
    AssetNode[] Chunks(string magic)
    {
        int count=I(8);
        return [new($"{magic}   {count} sections   ·   {Size:N0} bytes"),
            ..Records(12,count,Size,p=>I(p+4),(p,i)=>new($"{Tag(p)}   0x{p:X}   {I(p+4)} bytes",
                ()=>[new(Hex(p+8,I(p+4)-8))]))];
    }
}
