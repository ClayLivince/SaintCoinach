#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Inspection;
using System.Text;
namespace SaintCoinach.Graphics.Preview;

// Binary tagfile v3. Array-of-struct members are stored column by column.
sealed class Havok(byte[] data,int offset,int end)
{
    internal sealed class Obj(string type):Dictionary<string,object>
    {
        public string Type=>type;
        public int N(string key)=>(int)this.GetValueOrDefault(key,0);
        public float F(string key)=>(float)this.GetValueOrDefault(key,0f);
        public int[] Ints(string key)=>(int[])this.GetValueOrDefault(key,Array.Empty<int>());
        public AssetNode Tree(string prefix)=>new(prefix+Type,()=>this.Select(x=>Field(x.Key,x.Value)));
        static AssetNode Field(string name,object value)=>value switch
        {
            Obj obj=>obj.Tree(name+" "),
            byte[] bytes=>new($"{name}   {bytes.Length:N0} bytes"),
            float[] v when v.Length<=16=>new(name+"   "+string.Join(", ",v.Select(a=>a.ToString("G6")))),
            Array a=>new($"{name}   [{a.Length}]",()=>AssetNode.Pages(a.Length,i=>Field($"#{i}",a.GetValue(i)!))),
            _=>new($"{name}   {value}")
        };
    }
    record Member(string Name,int Kind,int Size,string Class);
    readonly List<string> strings=["",""];
    readonly List<(string Name,List<Member> Fields)> types=[("",[])];
    int p=offset,budget=1000000;
    int Take(int n)
    {
        if(n<0||p<0||p>end-n||end>data.Length)throw new InvalidDataException($"Invalid HKX offset {p:X}");
        p+=n;return p-n;
    }
    int Num()
    {
        long n=0;
        for(int shift=0;shift<35;shift+=7)
        {
            int x=data[Take(1)];
            n|=(long)(x&127)<<shift;
            if(x<128)return unchecked((int)((n&1)==0?n>>1:-(n>>1)));
        }
        throw new InvalidDataException("HKX integer");
    }
    int Count(int limit=65536)
    {
        int n=Num();
        if(n<0||n>limit)throw new InvalidDataException("HKX count");
        return n;
    }
    string Str()
    {
        int n=Num();
        if(n<0)return strings[-n];
        string s=Encoding.UTF8.GetString(data,Take(n),n);
        strings.Add(s);return s;
    }
    public List<Obj> Read()
    {
        if(BitConverter.ToUInt64(data,Take(8))!=0xd011facecab00d1eUL||Num()!=1||Num()!=3)throw new InvalidDataException("Expected Havok binary tagfile v3");
        List<Obj> objects=[new("null")];
        while(true)
        {
            int tag=Num();
            if(tag==7)return objects;
            if(tag==2&&types.Count<512)
            {
                var name=Str();Num();
                var fields=new List<Member>(types[Count(types.Count-1)].Fields);
                int count=Count(256);
                while(count-->0)
                {
                    string key=Str();int kind=Num();
                    fields.Add(new(key,kind,(kind&64)!=0?Count():0,(kind&15) is 8 or 9?Str():""));
                }
                types.Add((name,fields));
            }
            else if(tag==4&&objects.Count<16384)
                objects.Add(Structs(Count(types.Count-1),1,0)[0]);
            else throw new InvalidDataException($"HKX record {tag} at {p:X}");
        }
    }
    Obj[] Structs(int index,int n,int depth)
    {
        var (type,fields)=types[index];
        if(depth>12||(budget-=n)<0)throw new InvalidDataException("HKX nesting");
        int mask=Take((fields.Count+7)/8);
        var rows=new Obj[n];
        for(int j=0;j<n;j++)rows[j]=new(type);
        for(int i=0;i<fields.Count;i++)
        {
            if((data[mask+i/8]&(1<<(i%8)))==0)continue;
            var field=fields[i];
            if((budget-=n)<0)throw new InvalidDataException("HKX fields");
            if(depth>0&&field.Kind==2&&n>1)Num(); // Packed integer columns include a width marker.
            foreach(var obj in rows)
            {
                int kind=field.Kind&15;
                bool array=(field.Kind&16)!=0;
                int len=array?Count(48<<20):field.Size;
                if(array&&kind==1){obj[field.Name]=data.AsSpan(Take(len),len).ToArray();continue;}
                if(len>65536||(budget-=len)<0)throw new InvalidDataException("HKX array");
                if(array&&kind==2)Num();
                object Scalar()=>kind switch
                {
                    0=>0,1=>(int)data[Take(1)],2 or 8=>Num(),3=>BitConverter.ToSingle(data,Take(4)),
                    >=4 and <=7=>Enumerable.Range(0,4*(kind-3)).Select(_=>BitConverter.ToSingle(data,Take(4))).ToArray(),
                    10=>Str(),_=>throw new InvalidDataException($"HKX type {kind}")
                };
                bool many=array||field.Size>0;
                if(kind==9)
                {
                    var children=Structs(types.FindIndex(x=>x.Name==field.Class),many?len:1,depth+1);
                    obj[field.Name]=many?children:children[0];
                }
                else if(!many)obj[field.Name]=Scalar();
                else if(kind is 2 or 8)obj[field.Name]=Enumerable.Range(0,len).Select(_=>Num()).ToArray();
                else obj[field.Name]=Enumerable.Range(0,len).Select(_=>Scalar()).ToArray();
            }
        }
        return rows;
    }
    public IEnumerable<AssetNode> Inspect()
    {
        var all=Read();
        return AssetNode.Pages(all.Count-1,i=>all[i+1].Tree($"#{i+1}   "));
    }
}
