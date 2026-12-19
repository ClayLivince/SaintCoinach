#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Text;

using SaintCoinach.Graphics.Preview;
namespace SaintCoinach.Inspection;

public sealed partial class AssetInspector
{
    AssetNode[] Eid()
    {
        bool modern=H(4)==0x3132;
        return [new($"EID   v{Reverse(4)}"),Table("Bind points",16,I(8),modern?64:44,(p,i)=>{
            int id=modern?p+32:p;
            return new($"{I(id)}   {(modern?Text(p,32):Text(p+28,12))}",()=>[
                new("Position   "+Vec(id+4)),new($"Rotation ({(modern?"rad":"deg")})   {Vec(id+16)}")]);
        })];
    }
    AssetNode Layers(int p,out int end)
    {
        int n=H(p+4),q=p+6+n*2;
        var offsets=new int[n];
        for(int i=0;i<n;i++)
        {
            offsets[i]=q;
            int size=6+H(q+4)*2;
            q=At(q,size)+size;
        }
        end=q;
        return new($"Animation layers   ({n})",()=>AssetNode.Pages(n,i=>{
            int a=offsets[i];
            return Table($"Layer {U(a)}   bones",a+6,H(a+4),2,(r,j)=>new($"#{j}   {(short)H(r)}"));
        }));
    }
    AssetNode[] SkeletonParameters()
    {
        var parts=new List<AssetNode>{new($"SKP   v{Reverse(4)}   flags 0x{U(8):X8}"),
            new($"Animation   {(U(8)&1)!=0}   Look at   {(U(8)&2)!=0}   Slope   {(U(8)&16)!=0}")};
        int p=int.TryParse(Reverse(4),out int version)&&version>1000?32:28;
        if((U(8)&1)!=0)parts.Add(Layers(p,out p));
        if((U(8)&2)!=0)
        {
            int parameters=B(p),groups=B(p+1);
            parts.Add(Table("Look-at groups",p+2,groups,1,(r,i)=>new($"Group {i}   {B(r)} items")));
            parts.Add(Table("Look-at parameters",p+2+groups,parameters,53,(r,i)=>new($"#{B(r+52)}   gain {F(r+48):G5}",()=>[
                new($"Angles   {Vec(r)}, {F(r+12):G6}"),new($"Forward   {Vec(r+16)}"),new($"Eye position   {Vec(r+32)}"),new($"Flags   0x{U(r+44):X}") ])));
        }
        return parts.ToArray();
    }
    AssetNode[] Skeleton()
    {
        bool modern=H(6)==0x3133;
        int havok=SaintCoinach.Graphics.SklbFile.ReadHavokOffset(bytes);
        return [new($"SKLB   v{Reverse(4)}   {(modern?"new":"legacy")}"),
            new($"Havok   0x{havok:X}   {Size-havok:N0} bytes",new Havok(bytes,havok,Size).Inspect),
            Layers(modern?I(8):H(8),out _),
            Table("Header words",8,(havok-8)/4,4,(p,i)=>new($"0x{p:X}   {H(p)}, {H(p+2)}"))];
    }
    AssetNode[] Pbd()
    {
        int n=I(0);
        return [Table("PBD deformers",4,n,12,(p,i)=>{
            int start=I(p+4);
            string name=$"Skeleton {H(p)}   connection {H(p+2)}   scale {F(p+8):G5}";
            if(start==0)return new(name+"   disabled");
            int bones=I(start),matrix=checked(start+4+bones*2+3)&~3;
            return Table(name+"   bones",matrix,bones,48,(q,j)=>new(Text(start+H(start+4+j*2)),()=>AssetNode.Pages(3,k=>
                new($"{Vec(q+16*k)}, {F(q+16*k+12):G6}"))));
        }),Table("Connections",checked(4+12*n),n,8,(p,i)=>new($"#{i}   parent {(short)H(p)}   child {(short)H(p+2)}   sibling {(short)H(p+4)}   deformer {H(p+6)}"))];
    }
    AssetNode[] Attachments()
    {
        int n=H(0),states=H(2),flags=4+4*n;
        if(n>256)throw new InvalidDataException("ATCH bitfield overflow");
        return [Table("ATCH points",4,n,4,(p,i)=>Table($"{Reverse(p)}   accessory {(B(flags+i/8)&(1<<(i%8)))!=0}   states",
            checked(flags+32+i*states*32),states,32,(q,j)=>new($"#{j}   {Text(I(q))}   scale {F(q+4):G5}",
                ()=>[new("Offset   "+Vec(q+8)),new("Rotation   "+Vec(q+20))])))];
    }
    public static AssetNode[] Model(SaintCoinach.Graphics.ModelDefinition def)
    {
        AssetNode Rows(string label,int count,Func<int,AssetNode> row)=>new($"{label}   ({count})",()=>AssetNode.Pages(count,row));
        AssetNode Mesh(int i)
        {
            var h=def.MeshHeaders[i];
            var elements=def.VertexFormats[i].Elements;
            return new($"Mesh {i}   {h.VertexCount:N0} vertices   {h.IndexCount/3:N0} triangles",()=>[
                new($"Material {h.MaterialIndex}   bone palette {h.BoneListIndex}   index offset {h.IndexBufferOffset}"),
                Rows("Streams",h.VertexBufferCount&3,j=>new($"#{j}   offset {h.VertexOffsets[j]}   stride {h.BytesPerVertexPerBuffer[j]}")),
                Rows("Vertex layout",elements.Length,j=>{
                    var e=elements[j];
                    return new($"{e.Attribute}   {e.DataType}   stream {e.SourcePart} +{e.Offset}");
                }),
                Rows("Submeshes",h.PartCount,j=>{
                    var p=def.MeshPartHeaders[h.PartOffset+j];
                    return new($"#{j}   indices {p.IndexOffset} +{p.IndexCount}   attribute mask 0x{p.AttributesMask:X8}   bones {p.BoneReferenceOffset} +{p.BoneReferenceCount}");
                })]);
        }
        return [new($"MDL   0x{def.File.Version:X8}   {def.MeshHeaders.Length} meshes   {def.BoneNames.Length} bones"),
            ..def.AvailableQualities.Select(lod=>{
                var h=def.ModelHeaders[(int)lod];
                return Rows($"LOD {lod}   vertices {h.VertexDataSize:N0} B   indices {h.IndexDataSize:N0} B",h.MeshCount,i=>Mesh(h.MeshOffset+i));
            }),
            Rows("Materials",def.Materials.Length,i=>new($"#{i}   {def.Materials[i].Name}")),
            Rows("Attributes",def.Attributes.Length,i=>new($"0x{def.Attributes[i].AttributeMask:X8}   {def.Attributes[i].Name}")),
            Rows("Bones",def.BoneNames.Length,i=>new($"#{i}   {def.BoneNames[i]}")),
            Rows("Bone palettes",def.BoneLists.Length,i=>{
                var list=def.BoneLists[i];
                return Rows($"#{i}",(int)Math.Min(list.ActualCount,list.Bones.Length),j=>{
                    int id=list.Bones[j];
                    return new($"[{j}]   #{id}   {def.BoneNames.ElementAtOrDefault(id)}");
                });
            })];
    }
    AssetNode[] Physics()
    {
        int p=I(0)==0?4:8,collision=At(I(p),0),sim=At(I(p+4),0);
        var result=new List<AssetNode>{new($"PHYB   v0x{U(0):X8}   {(p==8?"type "+U(4):"")}"),
            new($"Collision 0x{collision:X}   simulation 0x{sim:X}")};
        if(collision<sim)
        {
            int cursor=collision+8;
            string[] kinds=["Capsules","Ellipsoids","Normal planes","Three-point planes","Spheres"];
            int[] sizes=[124,116,92,168,80];
            for(int i=0;i<5;i++)
            {
                int type=i,n=B(collision+i),size=sizes[i];
                if(n!=0)result.Add(Table(kinds[i],cursor,n,size,(a,j)=>new($"{Text(a,32)}   {Text(a+32,32)}",()=>type switch
                {
                    0=>[new($"End bone   {Text(a+64,32)}"),new($"Start   {Vec(a+96)}   End   {Vec(a+108)}"),new($"Radius   {F(a+120)}")],
                    1=>[new($"Radius   {F(a+112)}"),..AssetNode.Pages(4,k=>new($"Offset {k}   {Vec(a+64+12*k)}"))],
                    2=>[new($"Offset   {Vec(a+64)}"),new($"Normal   {Vec(a+76)}   thickness   {F(a+88)}")],
                    3=>[new($"Offset   {Vec(a+128)}   thickness   {F(a+164)}"),..AssetNode.Pages(4,k=>new($"Vector {k}   {Vec(a+64+16*k)}, {F(a+76+16*k)}"))],
                    _=>[new($"Offset   {Vec(a+64)}   thickness   {F(a+76)}")]
                })));
                cursor+=n*size;
            }
        }
        if(sim<Size)result.Add(Table("Simulators",sim+4,I(sim),72,(q,i)=>new($"#{i}   chains {B(q+2)}   springs {B(q+6)}",()=>Simulator(sim+4,q))));
        return result.ToArray();
    }
    IEnumerable<AssetNode> Simulator(int start,int q)
    {
        yield return new($"Gravity   {Vec(q+8)}   wind   {Vec(q+20)}");
        yield return new($"Constraint loops {H(q+32)}   collision loops {H(q+34)}   group {B(q+37)}");
        string[] labels=["Collisions","Collision links","Chains","Connectors","Attractors","Pins","Springs","Post alignment"];
        int[] stride=[36,36,48,32,52,48,16,36];
        for(int i=0;i<8;i++)
        {
            if(B(q+i)==0)continue;
            int k=i;
            yield return Table(labels[i],Rel(start,q+40+4*i),B(q+i),stride[i],(a,j)=>k switch
            {
                0 or 1=>new($"{Text(a,32)}   type {U(a+32)}"),
                2=>new($"Chain {j}   type {I(a+36)}   nodes {H(a+2)}",()=>Chain(start,a)),
                3 or 6=>new($"Chain {H(a)} [{H(a+4)}] → {H(a+2)} [{H(a+6)}]   "+
                    (k==3?$"radius {F(a+8)}   friction {F(a+12)}   damping {F(a+16)}   repulsion {F(a+20)}":$"stretch {F(a+8)}   compress {F(a+12)}")),
                7=>new($"{Text(a,32)}   chain {H(a+32)} [{H(a+34)}]"),
                _=>new($"{Text(a,32)}   offset {Vec(a+32)}   chain {H(a+44)} [{H(a+46)}]"+(k==4?$"   stiffness {F(a+48)}":""))
            });
        }
    }
    IEnumerable<AssetNode> Chain(int start,int a)
    {
        yield return new($"Damping {F(a+4)}   max speed {F(a+8)}   friction {F(a+12)}");
        yield return new($"Collision damping {F(a+16)}   repulsion {F(a+20)}   end {Vec(a+24)}");
        if(H(a)>0)yield return Table("Collisions",Rel(start,a+40),H(a),36,(b,i)=>new($"{Text(b,32)}   type {U(b+32)}"));
        if(H(a+2)>0)yield return Table("Nodes",Rel(start,a+44),H(a+2),84,(b,i)=>new($"#{i}   {Text(b,32)}   radius {F(b+32)}",()=>[
            new($"Animation {F(b+36)}   wind {F(b+40)}   gravity {F(b+44)}"),
            new($"Cone angle {F(b+48)}   axis {Vec(b+52)}   normal {Vec(b+64)}"),
            new($"Collision flags 0x{U(b+76):X8}   continuous 0x{U(b+80):X8}")]));
    }
    AssetNode[] Kdb()
    {
        string[] types=["Unknown","Sync pose","Source","Source translation","Source rotation","Other source",
            "Target translation","Target scale","Target rotation","Bend roll","Bend ST roll","Exponential map",
            "Position constraint","Orientation constraint","Direction constraint","Other target","Inverse","Link",
            "EZ parameter","Linear EZ parameter","RBF interpolation","Expression","Connection"];
        AssetNode Node(int p,int i)
        {
            int type=B(p+4),body=Rel(p+24,p+24);
            string name=type<types.Length?types[type]:$"Type {type}";
            return new($"#{U(p)}   {name}   0x{U(p+8):X8}",()=>type==22?[
                new($"Source #{I(body+8)}   slot {U(body+12)}   hash {U(body):X8}"),
                new($"Target #{I(body+28)}   slot {U(body+32)}   hash {U(body+20):X8}   input {I(body+36)}"),
                new($"Coefficient {BitConverter.ToDouble(bytes,At(body+48,8)):G8}")]:
                [new($"Body 0x{body:X}   flags 0x{U(p+16):X8}   0x{U(p+20):X8}"),new(Hex(body,Math.Min(32,Size-body)))]);
        }
        return [new($"KDB   {U(0)}.{U(4)}.{U(8)}   name hash 0x{U(20):X8}"),
            Table("Arrays",Rel(32,32),I(28),8,(p,i)=>{
                int q=Rel(p+4,p+4),count=I(q),type=H(p);
                if(count==0)return new($"Type {type}   empty");
                int a=Rel(q+4,q+4);
                return type switch
                {
                    0=>Table("Operations",a,count,28,Node),
                    5=>Table("Coordinates",a,count,8,(b,j)=>new($"#{U(b)}   {BitConverter.UInt16BitsToHalf(H(b+4))}, {BitConverter.UInt16BitsToHalf(H(b+6))}")),
                    _=>new($"Type {type}   count {count}   @ 0x{a:X}")
                };
            })];
    }
    AssetNode[] Imc()
    {
        int parts=H(2),count=H(0)+1;
        int[] keys=Enumerable.Range(0,16).Where(k=>(parts&(1<<k))!=0).ToArray();
        if(keys.Length==0)throw new InvalidDataException("IMC has no parts");
        return [new($"IMC   mask 0x{parts:X4}"),Table("Variants including default",4,count,keys.Length*6,(p,i)=>
            Table(i==0?"Default":$"Variant {i}",p,keys.Length,6,(q,j)=>
                new($"Part {keys[j]}   material {B(q)}   decal {B(q+1)}   mask 0x{H(q+2):X4}   VFX {B(q+4)}   animation {B(q+5)}")))];
    }
    AssetNode[] Material()
    {
        int textures=B(12),uv=B(13),colors=B(14),strings=16+4*(textures+uv+colors);
        int p=At(strings+H(8)+B(15)+H(6),12),keys=H(p+2),constants=H(p+4),samplers=H(p+6);
        int c=p+12+8*keys,s=c+8*constants,values=s+12*samplers;
        At(values,H(p));
        return [new($"MTRL   v{U(0):X}   {Text(strings+H(10))}   flags 0x{U(p+8):X}"),
            Table("Textures",16,textures,4,(q,i)=>Link($"#{i}   0x{H(q+2):X}",Text(strings+H(q)))),
            Table("UV and color sets",16+textures*4,uv+colors,4,(q,i)=>new($"{(i<uv?"UV":"Color")}   {Text(strings+H(q))}   {H(q+2)}")),
            Table("Shader keys",p+12,keys,8,(q,i)=>new($"{U(q):X8}   →   {U(q+4):X8}")),
            Table("Constants",c,constants,8,(q,i)=>Table($"0x{U(q):X8}",values+H(q+4),H(q+6)/4,4,(r,j)=>new($"[{j}]   {F(r):G7}"))),
            Table("Samplers",s,samplers,12,(q,i)=>new($"0x{U(q):X8}   texture {B(q+8)}   flags 0x{U(q+4):X8}"))];
    }
    AssetNode[] Stains()
    {
        int n=H(4),basePos=8+n*8,colors=H(2)==257?3:B(6),scalars=H(2)==257?2:B(7);
        return [new($"STM   version {H(2):X4}   colors {colors}   scalars {scalars}"),
            Table("Dye templates",8,n,4,(p,i)=>{
                int start=checked(basePos+2*I(p+n*4));
                return Table($"Template {U(p)}",start,colors+scalars,2,(q,j)=>new($"{(j<colors?"Color":"Scalar")} {j}   end +{2*H(q)}"));
            })];
    }
    AssetNode[] Shader()
    {
        bool package=Tag(0)=="ShPk";
        int code=At(I(16),0),names=At(I(20),0);
        var result=new List<AssetNode>{new($"{Tag(0)}   version 0x{U(4):X}   {Tag(8)}"),
            new($"Bytecode 0x{code:X}   names 0x{names:X}")};
        bool resources=package||B(5)!=3;
        int header=resources?20:16;
        int Params(int q)=>H(q+8)+H(q+10)+(resources?H(q+12)+H(q+14):0);
        int p=24;
        if(package)
        {
            result.Add(new($"Material parameters {H(36)}   system keys {U(52)}   scene keys {U(56)}   material keys {U(60)}   nodes {U(64)}"));
            p=U(4)>=0xe01?88:U(4)>=0xd01?84:72;
        }
        int[] counts=package?(U(4)>=0xd01?[I(24),I(28),I(72),I(76),I(80)]:[I(24),I(28)]):[1];
        string[] stages=["Vertex","Pixel","Hull","Domain","Geometry"];
        for(int stage=0;stage<counts.Length;stage++)
        {
            int n=counts[stage];
            if(n<0||n>100000)throw new InvalidDataException("Invalid shader count");
            int[] offsets=new int[n];
            for(int i=0;i<n;i++)
            {
                offsets[i]=p;
                p=At(p,header+16*Params(p))+header+16*Params(p);
            }
            if(n>0)result.Add(new($"{(package?stages[stage]:"Stage "+B(7))} shaders   ({n})",()=>AssetNode.Pages(n,i=>{
                int q=offsets[i];
                At(checked(code+I(q)),I(q+4));
                return Table($"#{i}   {U(q+4):N0} bytes   ·   parameters",q+header,Params(q),16,(r,j)=>
                    new($"{Text(checked(names+I(r+4)))}   slot {H(r+12)}   registers {H(r+14)}   ID 0x{U(r):X8}"));
            })));
        }
        return result.ToArray();
    }
    AssetNode[] Excel()
    {
        int Big(int p)=>BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(At(p,4)));
        return [new($"EXDF   data {Big(12):N0} bytes"),Table("Rows",32,Big(8)/8,8,(p,i)=>{
            int q=Big(p+4),len=Big(q);
            At(q+6,len);
            return new($"Row {Big(p)}   0x{q:X}   {len} bytes   subrows {BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(q+4))}",
                ()=>[new(Hex(q+6,len))]);
        })];
    }
    AssetNode[] Font()
    {
        int p=I(8),k=I(12);
        return [new($"FDT   {F(p+20)} pt   {H(p+16)} × {H(p+18)}   line height {U(p+24)}   ascent {U(p+28)}"),
            Table("Glyphs",p+32,I(p+4),16,(q,i)=>{
                var code=BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(U(q)));
                return new($"#{i}   {Encoding.UTF8.GetString(code).TrimStart('\0')}   atlas {H(q+6)}   ({H(q+8)}, {H(q+10)})   {B(q+12)} × {B(q+13)}");
            }),Table("Kerning",k+16,I(k+4),16,(q,i)=>new($"{U(q):X}   {U(q+4):X}   {I(q+12)}"))];
    }
}
