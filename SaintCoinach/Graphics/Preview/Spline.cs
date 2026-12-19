#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;
namespace SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

// Decode one block at a time. Control points are shared across all samples in it.
sealed class Spline(Havok.Obj animation)
{
    readonly byte[] data=(byte[])animation["data"];
    int pos,last=-1;
    public float Duration=>animation.F("duration");
    record Curve(byte[] Knots,int Degree,Vector4[] Points)
    {
        public Vector4 Sample(float frame)
        {
            if(Points.Length==1)return Points[0];
            int span=Degree;
            while(span+1<Points.Length&&Knots[span+1]<=frame)span++;
            Span<Vector4> tmp=stackalloc Vector4[5];
            for(int i=0;i<=Degree;i++)tmp[i]=Points[span-Degree+i];
            for(int r=1;r<=Degree;r++)
                for(int i=Degree;i>=r;i--)
                {
                    int k=span-Degree+i;
                    int range=Knots[k+Degree-r+1]-Knots[k];
                    float t=range==0?0:Math.Clamp((frame-Knots[k])/range,0,1);
                    tmp[i]=Vector4.Lerp(tmp[i-1],tmp[i],t);
                }
            return tmp[Degree];
        }
    }
    (Curve T,Curve R,Curve S)[] tracks=[];
    int Byte()=>data[pos++];
    int Word()=>Byte()|(Byte()<<8);
    float Real(){float v=BitConverter.ToSingle(data,pos);pos+=4;return v;}
    void Align(int n=4)=>pos=(pos+n-1)&-n;
    Curve Header(bool dynamic,int alignment)
    {
        int count=dynamic?Word()+1:1,degree=dynamic?Byte():0;
        if(count>256||degree>4||degree>=count)throw new InvalidDataException($"Spline at {pos:X}");
        int size=dynamic?count+degree+1:0;
        var knots=data.AsSpan(pos,size).ToArray();pos+=size;Align(alignment);
        return new(knots,degree,new Vector4[count]);
    }
    Curve VectorTrack(int mask,int encoding,Vector4 value)
    {
        var curve=Header((mask&112)!=0,4);
        Vector4 lo=default,range=default;
        for(int k=0;k<3;k++)
        {
            if((mask&(16<<k))!=0){lo[k]=Real();range[k]=Real()-lo[k];}
            else if((mask&(1<<k))!=0)value[k]=Real();
        }
        for(int i=0;i<curve.Points.Length;i++)
        {
            for(int k=0;k<3;k++)
                if((mask&(16<<k))!=0)value[k]=lo[k]+range[k]*(encoding==0?Byte()/255f:Word()/65535f);
            curve.Points[i]=value;
        }
        Align();return curve;
    }
    Curve Rotation(int mask,int encoding)
    {
        var curve=Header((mask&240)!=0,encoding switch{1=>1,2=>2,_=>4});
        for(int i=0;i<curve.Points.Length;i++)
            curve.Points[i]=mask==0?Vector4.UnitW:encoding switch
            {
                0=>Polar(),1 or 2=>Smallest(encoding),5=>new(Real(),Real(),Real(),Real()),
                _=>throw new NotSupportedException($"Rotation quantization {encoding}")
            };
        Align();return curve;
    }
    Vector4 Smallest(int encoding)
    {
        int index,mid;bool negative;
        Span<int> q=stackalloc int[3];
        if(encoding==2)
        {
            int x=Word(),y=Word(),z=Word();
            index=(x>>15)|((y>>14)&2);negative=z>=32768;mid=16383;
            q[0]=x&32767;q[1]=y&32767;q[2]=z&32767;
        }
        else
        {
            long bits=(long)(uint)(Word()|(Word()<<16))|((long)Byte()<<32);
            index=(int)(bits>>36)&3;negative=(bits&(1L<<38))!=0;mid=2047;
            for(int i=0;i<3;i++)q[i]=(int)(bits>>(12*i))&4095;
        }
        Vector4 result=default;
        for(int i=0,j=0;i<4;i++)if(i!=index)result[i]=(q[j++]-mid)*(.70710678f/mid);
        result[index]=(negative?-1:1)*MathF.Sqrt(Math.Max(0,1-result.LengthSquared()));
        return result;
    }
    Vector4 Polar()
    {
        uint bits=(uint)(Word()|(Word()<<16));
        int code=(int)(bits&0x3ffff),ring=(int)Math.Sqrt(code);
        float phi=ring*(MathF.PI/1022),theta=ring==0?0:(code-ring*ring)*MathF.PI/(4*ring);
        float r=((bits>>18)&1023)/1023f,w=1-r*r,s=MathF.Sqrt(1-w*w);
        var v=new Vector4(s*MathF.Sin(phi)*MathF.Cos(theta),s*MathF.Sin(phi)*MathF.Sin(theta),s*MathF.Cos(phi),w);
        for(int i=0;i<4;i++)if((bits&(1u<<(28+i)))!=0)v[i]=-v[i];
        return v;
    }
    void Load(int block)
    {
        int start=animation.Ints("blockOffsets")[block],n=animation.N("numberOfTransformTracks");
        if(n is <1 or >2048)throw new InvalidDataException("Track count");
        pos=checked(start+animation.N("maskAndQuantizationSize"));Align();
        tracks=new (Curve,Curve,Curve)[n];
        for(int i=0;i<n;i++)
        {
            int a=start+i*4,q=data[a];
            tracks[i]=(VectorTrack(data[a+1],q&3,default),Rotation(data[a+2],(q>>2)&15),VectorTrack(data[a+3],q>>6,Vector4.One));
        }
        int end=start+animation.Ints("floatBlockOffsets")[block];
        if(pos!=end)throw new InvalidDataException($"Spline size {pos:X} expected {end:X}");
        last=block;
    }
    public void Sample(float time,Action<int,Vector3,Quaternion,Vector3> apply)
    {
        int block=Math.Min((int)(time*animation.F("blockInverseDuration")),animation.N("numBlocks")-1);
        if(last!=block)Load(block);
        float frame=(time-block*animation.F("blockDuration"))/animation.F("frameDuration");
        for(int i=0;i<tracks.Length;i++)
        {
            var (t,r,s)=tracks[i];var a=t.Sample(frame);var b=r.Sample(frame);var c=s.Sample(frame);
            var q=Quaternion.Normalize(new Quaternion(b.X,b.Y,b.Z,b.W));
            if(!float.IsFinite(q.W+a.LengthSquared()+c.LengthSquared()))throw new InvalidDataException("Invalid pose");
            apply(i,new(a.X,a.Y,a.Z),q,new(c.X,c.Y,c.Z));
        }
    }
}
