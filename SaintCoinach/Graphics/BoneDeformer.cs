#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using SaintCoinach.IO;
using V3=System.Numerics.Vector3;
using V4=System.Numerics.Vector4;
namespace SaintCoinach.Graphics;

// PBD stores parent-to-child bind-space matrices indexed by bone name.
internal sealed class BoneDeformer
{
    static readonly ConditionalWeakTable<PackCollection,Lazy<BoneDeformer>> cache=new();
    public static BoneDeformer For(PackCollection packs)=>cache.GetValue(packs,p=>new(()=>Load(p))).Value;
    readonly Dictionary<int,(int Parent,Dictionary<string,Matrix4x4> Bones)> entries=[];
    public int? Parent(int body)=>entries.TryGetValue(body,out var entry)?entry.Parent:null;
    static BoneDeformer Load(PackCollection packs)
    {
        try
        {
            if(packs.TryGetFile("chara/xls/bonedeformer/human.pbd",out var file)&&file.CommonHeader.Length<(16<<20))
                return Read(file.GetData());
        }
        catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException){}
        return new();
    }
    static BoneDeformer Read(byte[] bytes)
    {
        int U(int offset)=>BitConverter.ToUInt16(bytes,offset);
        int I(int offset)=>BitConverter.ToInt32(bytes,offset);
        var result=new BoneDeformer();
        int count=I(0);
        if(count is <1 or >1024 || 4+20*count>bytes.Length)throw new InvalidDataException("Invalid PBD header");
        int tree=4+count*12;
        for(int i=0;i<count;i++)
        {
            int header=4+i*12,id=U(header),node=U(header+2),start=I(header+4);
            if(node>=count)throw new InvalidDataException("Invalid node");
            int parent=U(tree+8*node);
            if(parent==65535)continue;
            if(parent>=count||U(tree+8*parent+6)>=count)throw new InvalidDataException("Invalid parent");
            int parentId=U(4+U(tree+8*parent+6)*12);
            int bones=I(start);
            if(bones is <0 or >4096)throw new InvalidDataException("Invalid bone count");
            int matrices=start+4+((2*bones+3)&~3);
            var transforms=new Dictionary<string,Matrix4x4>();
            for(int j=0;j<bones;j++)
            {
                int name=start+U(start+4+2*j);
                int end=Array.IndexOf(bytes,(byte)0,name,Math.Min(256,bytes.Length-name));
                if(end<0)throw new InvalidDataException("Invalid bone name");
                float F(int k)
                {
                    float value=BitConverter.ToSingle(bytes,matrices+j*48+k*4);
                    return float.IsFinite(value)?value:throw new InvalidDataException("Invalid deformation");
                }
                // Transpose packed 3x4 matrices for System.Numerics row vectors.
                transforms[Encoding.UTF8.GetString(bytes,name,end-name)]=new(
                    F(0),F(4),F(8),0,F(1),F(5),F(9),0,F(2),F(6),F(10),0,F(3),F(7),F(11),1);
            }
            result.entries.Add(id,(parentId,transforms));
        }
        return result;
    }
    public Matrix4x4[]? Palette(Mesh mesh,int from,int to)
    {
        if(from==to||from==0)return null;
        var def=mesh.Model.Definition;
        int index=mesh.Header.BoneListIndex;
        if((uint)index>=def.BoneLists.Length)return null;
        var bones=def.BoneLists[index].Bones;
        var palette=new Matrix4x4[bones.Length];
        Array.Fill(palette,Matrix4x4.Identity);
        for(int depth=0;to!=from;depth++)
        {
            if(depth>=entries.Count||!entries.TryGetValue(to,out var link))return null;
            for(int i=0;i<bones.Length;i++)
                if(bones[i]<def.BoneNames.Length && link.Bones.TryGetValue(def.BoneNames[bones[i]],out var m))
                    palette[i]=m*palette[i];
            to=link.Parent;
        }
        return palette;
    }
    public static void Apply(Matrix4x4[] palette,uint indices,V4 weights,uint extraIndices,uint extraWeights,ref V3 point,ref V3 normal)
    {
        V3 p=default,n=default;
        float sum=0;
        for(int j=0;j<(extraWeights==0?4:8);j++)
        {
            int shift=(j%4)*8;
            int id=(byte)((j<4?indices:extraIndices)>>shift);
            float w=j<4?weights[j]:(byte)(extraWeights>>shift)/255f;
            if(w<=0||id>=palette.Length)continue;
            var m=palette[id];
            p+=V3.Transform(point,m)*w;
            n+=V3.TransformNormal(normal,m)*w;
            sum+=w;
        }
        if(sum>0)point=p/sum;
        if(n.LengthSquared()>1e-12f)normal=V3.Normalize(n);
    }
}
