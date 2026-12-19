#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using System.Text;

namespace SaintCoinach.Graphics.Preview;

public sealed record UldPage(uint Id,string Path,UldSlice[] Parts)
{
    public override string ToString()=>$"#{Id}   {Path}   ({Parts.Length})";
    public (Pixels Image, string Path, int Scale, UldSlice[] Parts) LoadTexture(IO.PackCollection packs, System.Threading.CancellationToken ct)
    {
        string path=Path;int scale=1;
        if(!packs.TryGetFile(path,out var f)&&path.EndsWith(".tex",StringComparison.Ordinal))
        {
            path=path[..^4]+"_hr1.tex";scale=2;
            packs.TryGetFile(path,out f);
        }
        if(f==null||TextureDecoder.Open(f,path) is not {} tex)throw new IOException("Texture unavailable: "+Path);
        if((long)tex.Width*tex.Height>16777216)throw new IOException("Texture exceeds preview limit");
        var slices=Parts.Select(s=>s with {X=s.X*scale,Y=s.Y*scale,W=s.W*scale,H=s.H*scale}).ToArray();
        return (TextureDecoder.Decode(tex,0,ct),path,scale,slices);
    }

    public static UldPage[] Read(byte[] b)
    {
        if (AssetData.Identify(b) != AssetKind.Uld || b.Length < 16) return [];
        int I(int p) => p >= 0 && p <= b.Length - 4
            ? BitConverter.ToInt32(b,p) : throw new InvalidDataException("Truncated ULD directory.");
        int H(int p)=>BitConverter.ToUInt16(b,p);
        uint U(int p)=>BitConverter.ToUInt32(b,p);
        int section=I(8);
        if(section<=0 || section>b.Length-16)return [];
        if(I(section+8)==0||I(section+12)==0)return [];
        int textures=checked(section+I(section+8)),groups=checked(section+I(section+12));
        if(textures<0 || textures>b.Length-16 || groups<0 || groups>b.Length-16)return [];
        int nt=I(textures+8),ng=I(groups+8),stride=b[textures+7]=='1'?56:52;
        if(nt is <1 or >4096||ng is <1 or >65536)return [];
        if(nt>(b.Length-textures-16)/stride)return [];
        Dictionary<uint,List<UldSlice>> parts=[];
        int q=groups+16,total=0;
        for(int i=0;i<ng;i++)
        {
            if(q>b.Length-12)return [];
            int n=I(q+4),length=I(q+8);
            if(n is <0 or >65536||(total+=n)>65536||length<12+n*12||length>b.Length-q)return [];
            for(int j=0;j<n;j++)
            {
                int r=q+12+j*12;
                var part=new UldSlice(U(q),j,H(r+4),H(r+6),H(r+8),H(r+10));
                if(part.W==0||part.H==0)continue;
                if(!parts.TryGetValue(U(r),out var list))parts[U(r)]=list=[];
                list.Add(part);
            }
            q+=length;
        }
        List<UldPage> result=[];
        for(int i=0;i<nt;i++)
        {
            q=textures+16+i*stride;
            string path=Encoding.UTF8.GetString(b,q+4,44).Split('\0')[0].Replace('\\','/').ToLowerInvariant();
            if(path.Length>0&&parts.TryGetValue(U(q),out var list))
                result.Add(new(U(q),path,list.OrderBy(s=>(long)s.W*s.H).ToArray()));
        }
        return result.ToArray();
    }
}

public sealed record UldSlice(uint Group,int Index,int X,int Y,int W,int H)
{
    public override string ToString()=>$"Part {Group}  #{Index}    ({X}, {Y})    {W} × {H}";
    public bool Fits(Pixels p)=>X>=0&&Y>=0&&W>0&&H>0&&X<=p.Width-W&&Y<=p.Height-H;
    public Pixels Crop(Pixels p)
    {
        if(!Fits(p))throw new InvalidDataException("Slice outside texture");
        var dst=new byte[checked(W*H*4)];
        for(int y=0;y<H;y++)Buffer.BlockCopy(p.Bgra,((Y+y)*p.Width+X)*4,dst,y*W*4,W*4);
        return new(W,H,dst);
    }
}
