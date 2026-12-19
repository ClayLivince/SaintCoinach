#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using SC = SaintCoinach.IO;
using System.Text;
using SaintCoinach.Graphics.Lgb;

namespace SaintCoinach.Inspection;

// Read-only, bounded views. Relative offsets are resolved against the individual
// structure. Resource links are exposed without opening their targets.
public sealed partial class AssetInspector(byte[] bytes,CancellationToken token)
{
    int Size=>bytes.Length;
    int At(int offset,int length=1)
    {
        if(offset<0 || length<0 || offset>Size-length) throw new InvalidDataException($"Outside file at 0x{offset:X} ({length:N0} bytes)");
        return offset;
    }
    byte B(int p)=>bytes[At(p)];
    ushort H(int p)=>BitConverter.ToUInt16(bytes,At(p,2));
    int I(int p)=>BitConverter.ToInt32(bytes,At(p,4));
    uint U(int p)=>(uint)I(p);
    int Rel(int start,int field)=>At(checked(start+I(field)),0);
    float F(int p)=>BitConverter.ToSingle(bytes,At(p,4));
    string Vec(int p)=>$"{F(p):G6}, {F(p+4):G6}, {F(p+8):G6}";
    string Text(int p,int max=512)
    {
        int n=Math.Min(max,Size-At(p,0));
        var s=bytes.AsSpan(p,n);
        int end=s.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end<0?s:s[..end]).Trim();
    }
    string Name(int p,int field)=>I(field)==0?"":Text(Rel(p,field));
    string Tag(int p)=>Encoding.ASCII.GetString(bytes,At(p,4),4).TrimEnd('\0');
    string Reverse(int p)=>new(Tag(p).Reverse().ToArray());
    string Hex(int p,int length)=>Convert.ToHexString(bytes.AsSpan(At(p,length),Math.Min(length,48)))+(length>48?" …":"");
    AssetNode Link(string name,string path)=>new($"{name}   {path}",Link:path.Contains('/')?path:null);
    AssetNode Table(string title,int p,int count,int stride,Func<int,int,AssetNode> row)
    {
        At(p,checked(count*stride));
        if(count<0||count>3000000)throw new InvalidDataException("Invalid table count");
        return new($"{title}   ({count:N0})",count==0?null:()=>AssetNode.Pages(count,i=>row(p+i*stride,i)));
    }
    public static AssetNode[]? Inspect(string path,byte[] data,CancellationToken ct)
    {
        if(data.Length<4)return null;
        var view=new AssetInspector(data,ct);
        try
        {
            var parts=view.Parse(Path.GetExtension(path).ToLowerInvariant());
            if(parts==null)return null;
            var refs=view.Paths();
            if(refs.Length!=0)parts=[..parts,new($"Resource paths   ({refs.Length})",()=>AssetNode.Pages(refs.Length,i=>view.Link("",refs[i])))];
            return parts;
        }
        catch(Exception ex) when(ex is InvalidDataException or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            return [new("Incomplete or unsupported layout   "+ex.Message)];
        }
    }
    string[] Paths()
    {
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int begin=0,limit=Math.Min(Size,4194304);
        for(int i=0;i<limit && paths.Count<512;i++)
        {
            if((i&65535)==0)token.ThrowIfCancellationRequested();
            if(bytes[i] is >=33 and <=126)continue;
            if(bytes[i]==0 && i-begin is >=6 and <=512)
            {
                var text=bytes.AsSpan(begin,i-begin);
                int slash=text.IndexOf((byte)'/'), dot=text.LastIndexOf((byte)'.');
                if(slash>0 && dot>slash && text.Length-dot is >=3 and <=6)
                {
                    string name=Encoding.ASCII.GetString(text).ToLowerInvariant();
                    if(SC.PackIdentifier.KeyToTypeMap.Values.Contains(name[..slash])&&!name.Contains(".."))paths.Add(name);
                }
            }
            begin=i+1;
        }
        return paths.ToArray();
    }
    AssetNode[]? Parse(string ext)
    {
        string magic=Tag(0);
        if(magic=="LGB1"&&Tag(12)=="LGP1")return [new($"LGB   sections {U(8)}   ·   {Size:N0} bytes"),Group(20)];
        if(magic is "SGB1" or "LVB1" && Tag(12)=="SCN1")
        {
            int p=Rel(20,20);
            var parts=new List<AssetNode>{new($"{magic}   SCN1   ·   {Size:N0} bytes")};
            for(int i=0;i<I(24)&&i<1024;i++)
            {
                parts.Add(Group(p));
                p=checked(p+I(p+8)+4*I(p+12));
            }
            if(I(44)>0)parts.Add(Table("Layer resources",Rel(20,40),I(44),4,(q,i)=>Link($"#{i}",Name(Rel(20,40),q))));
            return parts.ToArray();
        }
        return magic switch
        {
            "XFVA"=>[new($"AVFX   {I(4):N0} bytes"),..Vfx(8,At(8,I(4))+I(4),0)],
            "TMLB"=>Timeline(0),
            "uldh"=>Layout(),
            "pap "=>Pap(),
            "die"=>Eid(),
            "blks"=>Skeleton(),
            "plks"=>SkeletonParameters(),
            "ShCd" or "ShPk"=>Shader(),
            "EXDF"=>Excel(),
            "fcsv"=>Font(),
            "gftd"=>[new("GFD   "+Tag(4)),Table("Glyphs",16,I(8),16,(p,i)=>new($"#{H(p)}   ({H(p+2)}, {H(p+4)})   {H(p+6)} × {H(p+8)}   {Hex(p+10,6)}"))],
            "CUTB" or "ENVB" or "ESSB" or "OBSB" or "LCB1" or "SVB1" or "UWB1"=>Chunks(magic),
            "\u001bLua"=>[new($"Lua bytecode   v{B(4)>>4}.{B(4)&15}   format {B(5)}"),new($"Endian {(B(6)==1?"LE":"BE")}   int {B(7)}   size_t {B(8)}   instruction {B(9)}   number {B(10)}")],
            _=>ext switch
            {
                ".imc"=>Imc(),".mtrl"=>Material(),".pbd"=>Pbd(),".atch"=>Attachments(),
                ".kdb"=>Kdb(),".phyb"=>Physics(),".stm"=>Stains(),
                ".est"=>[Table("Skeleton overrides",4,I(0),4,(p,i)=>new($"Set {H(p)}   race {H(p+2)}   skeleton {H(4+4*I(0)+i*2)}"))],
                ".eqdp"=>[new($"EQDP   version {H(0)}   block size {H(2)}"),Table("Block offsets",6,H(4),2,(p,i)=>new($"#{i}   {(H(p)==65535?"absent":H(p).ToString())}"))],
                ".eqp" or ".gmp"=>[Table(ext[1..].ToUpperInvariant()+" flag words",0,Size/8,8,(p,i)=>new($"0x{p:X}   0x{BitConverter.ToUInt64(bytes,p):X16}"))],
                ".tera"=>[new($"Terrain   version 0x{U(0):X8}   grid {I(8)}"),Table("Plates",52,I(4),4,(p,i)=>new($"#{i}   X {(short)H(p)}   Z {(short)H(p+2)}"))],
                ".pcb"=>Collision(),
                ".cmp"=>[Table("Packed color words",0,Size/4,4,(p,i)=>new($"#{i}   {Hex(p,4)}"))],
                ".wtd"=>[Table("WTD records",4,Math.Min(H(2),(Size-4)/8),8,(p,i)=>new($"{U(p)}   {Reverse(p+4)}"))],
                ".aet" when magic=="tea"=>[new($"AET   v{Reverse(4)}   {H(8)} / {H(10)}"),new("Animation names",()=>StringList(12))],
                ".atex"=>[new($"ATEX   {H(8)} × {H(10)} × {H(12)}   format 0x{U(4):X}   mip levels {B(14)&127}"),Table("Mip offsets",28,Math.Min(13,B(14)&127),4,(p,i)=>new($"#{i}   0x{U(p):X}"))],
                _=>null
            }
        };
    }
    IEnumerable<AssetNode> StringList(int start)
    {
        var items=new List<AssetNode>();
        for(int p=start;p<Size && items.Count<4096;)
        {
            int q=p;
            while(q<Size && q-p<256 && B(q) is >=32 and <=126)q++;
            if(q-p<2 || q==Size || B(q)!=0)break;
            items.Add(new AssetNode($"0x{p:X}   {Text(p,256)}"));
            p=q+1;
        }
        return AssetNode.Pages(items.Count,i=>items[i]);
    }
    AssetNode[] Collision()
    {
        var result=new List<AssetNode>{new($"PCB   version {U(4)}   entries {U(8):N0}   indices {U(12):N0}")};
        if(Size>=64 && U(4)==1)
            result.Add(new($"Root block   type 0x{U(24):X}   length {U(28):N0}",()=>[
                new("Bounds min   "+Vec(32)),new("Bounds max   "+Vec(44)),
                new($"Packed vertices {H(56)}   vertices {U(60)}   indices {H(58)}")]));
        return result.ToArray();
    }
    AssetNode Group(int p)
    {
        int offsets=Rel(p,p+8);
        return Table($"Group {U(p)}   {Name(p,p+4)}   /   layers",offsets,I(p+12),4,(field,i)=>{
            int layer=Rel(offsets,field), entries=Rel(layer,layer+8);
            var objects=Table("Objects",entries,I(layer+12),4,(q,j)=>Instance(Rel(entries,q),j));
            return new AssetNode($"Layer {i}   {Name(layer,layer+4)}   ({I(layer+12):N0})",()=>
                new AssetNode[]{new($"ID {U(layer)}   ·   flags 0x{U(layer+16):X8}   ·   festival {H(layer+24)}   ·   0x{layer:X}")}.Concat(objects.Children?.Invoke()??[]));
        });
    }
    AssetNode Instance(int p,int index)
    {
        var kind=(LgbEntryType)I(p);
        IEnumerable<AssetNode> Details()
        {
            yield return new($"Instance {U(p+4)}   ·   type {(int)kind}   ·   0x{p:X}");
            yield return new("Position   "+Vec(p+12));
            yield return new("Rotation   "+Vec(p+24));
            yield return new("Scale   "+Vec(p+36));
            switch(kind)
            {
                case LgbEntryType.Model:
                    yield return Link("Model",Name(p,p+48));
                    if(I(p+52)!=0)yield return Link("Collision",Name(p,p+52));
                    break;
                case LgbEntryType.Gimmick: case LgbEntryType.Vfx:
                    if(I(p+48)!=0)yield return Link("Resource",Name(p,p+48));break;
                case LgbEntryType.EventNpc: case LgbEntryType.BattleNpc: case LgbEntryType.EventObject:
                case LgbEntryType.Gathering: case LgbEntryType.Aetheryte:
                    yield return new($"Base ID   {U(p+48)}");break;
            }
        }
        return new($"#{index}   {kind}   {U(p+4)}   {Name(p,p+8)}",Details);
    }
}
