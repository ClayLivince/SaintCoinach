#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Imaging;
using System.Numerics;
namespace SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

public sealed partial class Effect
{
    static readonly Pixels White=new(1,1,[255,255,255,255]);
    readonly record struct Vertex(Vector3 Position,Vector2 UV,Vector4 Color);
    sealed record Mesh(Vertex[] Vertices,ushort[] Indices,float Radius);
    public readonly record struct Draw(Pixels Texture,int First,int Count,int Mode,bool Depth,bool Write,Pixels? Distortion,float Power,bool Screen,
        int WrapU,int WrapV,Pixels? Second,Vector2 Ratio,Vector2 Bias,int Combine,int AlphaMode,int SecondU,int SecondV);
    public (float Blur,float Split) FilterAt(float seconds)
    {
        float blur=0,split=0;
        float now=seconds*60;
        foreach(var (data,type,start,end) in filters)
        {
            if(now<start||now>=end)continue;
            float age=now-start;
            float strength=data.Value("Str",age,1);
            if(type==7)blur+=strength*data.Value("Len",age,.2f);
            if(type==3)split+=strength*data.Value("CSS",age,.1f);
        }
        return (Math.Clamp(blur,-1,1),Math.Clamp(split,-1,1));
    }
    readonly List<Draw> draws=[];
    public IReadOnlyList<Draw> Draws => draws;
    float[] stream=[];
    public ReadOnlySpan<float> Stream => stream;
    public int Used { get; private set; }
    public Scene Stage {get;}=new();
    public bool HasModels=>sprites.Any(s=>s.Geometry!=null);

    // Model injection is a separate stream from the indexed render mesh.
    static Vector3[]? ReadPoints(Block model,ref int budget)
    {
        if(model.Get("VEmt") is not {} emission||emission.Bytes.Length%28!=0)
            return ReadMesh(model,ref budget)?.Vertices.Select(v=>v.Position).ToArray();
        var order=model.Get("VNum");
        int count=order==null?emission.Bytes.Length/28:order.Bytes.Length/2;
        if(count>65536||(budget-=count)<0)return null;
        var points=new Vector3[count];
        for(int i=0;i<count;i++)
        {
            int index=order==null?i:BitConverter.ToUInt16(order.Bytes[(i*2)..]);
            if(index>=emission.Bytes.Length/28)return null;
            var b=emission.Bytes[(index*28)..];
            points[i]=new(BitConverter.ToSingle(b),BitConverter.ToSingle(b[4..]),BitConverter.ToSingle(b[8..]));
            if(!float.IsFinite(points[i].LengthSquared()))return null;
        }
        return points;
    }
    static Mesh? ReadMesh(Block model,ref int budget)
    {
        if(model.Get("VDrw") is not {} raw||model.Get("VIdx") is not {} faces)return null;
        var b=raw.Bytes;var indices=faces.Bytes;
        if(b.Length%36!=0||indices.Length%6!=0||b.Length==0||indices.Length==0||
            b.Length/36>65536||(budget-=indices.Length/2+b.Length/36)<0)return null;
        var vertices=new Vertex[b.Length/36];
        float radius=0;
        static float Half(ReadOnlySpan<byte> src,int offset)=>(float)BitConverter.ToHalf(src[offset..]);
        for(int i=0;i<vertices.Length;i++)
        {
            var src=b[(i*36)..];
            var pos=new Vector3(Half(src,0),Half(src,2),Half(src,4));
            var uv=new Vector2(Half(src,20),Half(src,22));
            if(!float.IsFinite(pos.LengthSquared()+uv.LengthSquared()))return null;
            vertices[i]=new(pos,uv,new Vector4(src[16],src[17],src[18],src[19])/255);
            radius=MathF.Max(radius,pos.Length());
        }
        var tris=new ushort[indices.Length/2];
        for(int i=0;i<tris.Length;i++)
        {
            tris[i]=BitConverter.ToUInt16(indices[(i*2)..]);
            if(tris[i]>=vertices.Length)return null;
        }
        return new(vertices,tris,radius);
    }
    static Matrix4x4 Rotation(Vector3 angles,int order)
    {
        var x=Matrix4x4.CreateRotationX(angles.X);
        var y=Matrix4x4.CreateRotationY(angles.Y);
        var z=Matrix4x4.CreateRotationZ(angles.Z);
        return order switch{1=>y*z*x,2=>z*x*y,3=>x*z*y,4=>y*x*z,5=>z*y*x,_=>x*y*z};
    }
    static Matrix4x4 Compose(Vector3 scale,Matrix4x4 r,Vector3 position,int order)
    {
        var s=Matrix4x4.CreateScale(scale);
        var t=Matrix4x4.CreateTranslation(position);
        return order switch{1=>t*s*r,2=>r*t*s,3=>t*r*s,4=>s*t*r,5=>r*s*t,_=>s*r*t};
    }
    static Matrix4x4 Transform(Block b,float t)=>Compose(b.XYZ("Scl",t,1),
        Rotation(b.XYZ("Rot",t),b.Int("ROT")),b.XYZ("Pos",t),b.Int("CCOT"));
    static Matrix4x4 ParentTransform(Sprite s,float time,Matrix4x4 camera)
    {
        var link=s.Link;
        int mode=link.Int("PICd",2);
        if(mode==6)return Matrix4x4.Identity;
        float born=s.Born-s.Start;
        var e=s.E;
        var inherited=s.Parent?.At(s.Born+(mode is 0 or 3 or 5?0:time))??Matrix4x4.Identity;
        bool initial=mode is 0 or 3 or 5;
        bool custom=mode is 1 or 7;
        float Sample(string key)=>initial||custom&&link.Int(key,key=="ICbP"?1:0)==0?born:born+time;
        var scale=mode==0?Vector3.One:e.XYZ("Scl",Sample("ICbS"),1);
        var rot=mode==0?Matrix4x4.Identity:Rotation(e.XYZ("Rot",Sample("ICbR")),e.Int("ROT"));
        var pos=mode is 4 or 5 or 7?Vector3.Zero:e.XYZ("Pos",Sample("ICbP"));
        var m=Compose(scale,rot,pos,e.Int("CCOT"))*inherited;
        int basis=e.Int("RBDT",10);
        if(mode!=0&&basis is 4 or 5 or 6 or 8 or 9&&Matrix4x4.Decompose(m,out var size,out _,out _))
            return Matrix4x4.CreateScale(size)*rot*Facing(camera,basis is 4 or 8 or 9,Vector3.UnitY)*
                Matrix4x4.CreateTranslation(m.Translation);
        return m;
    }
    static Matrix4x4 Pose(Sprite s,float t,Matrix4x4 camera,EffectPlacement? placement=null,EffectPose? actor=null)
    {
        var p=s.P;float u=t+s.Born-s.Start;
        var root=Attachment(s,t+s.Born-s.BaseTime,camera,placement,actor);
        var parent=ParentTransform(s,t,camera)*root;
        float age=t+Math.Max(0,s.Link.Int("StFr"));
        // The neutral AVFX air-resistance curve is one (retain velocity).
        float retention=s.E.Value("ARs",u,1)*p.Value("ARs",age,1)+s.Spin.X*(s.E.Value("ARsR",u)+p.Value("ARsR",age));
        float drag=-MathF.Log(Math.Clamp(retention,.001f,1));
        float travel=drag<.00001f?age:(1-MathF.Exp(-drag*age))/drag;
        var pos=s.Origin+p.XYZ("Pos",age,0,s.Spin)+travel*s.Velocity;
        float gravity=s.E.Value("Gra",u)+p.Value("Gra",age)+s.Spin.Y*(s.E.Value("GraR",u)+p.Value("GraR",age));
        pos.Y-=gravity*(drag<.00001f?age*age*.5f:(age-travel)/drag);
        t=age;
        var r=p.XYZ("Rot",t,0,new(s.Spin.Z,s.Spin.X,s.Spin.Y))+new Vector3(p.Value("VRX",t),p.Value("VRY",t),p.Value("VRZ",t))*t;
        r+=new Vector3(p.Value("VRXR",t),p.Value("VRYR",t),p.Value("VRZR",t))*s.Spin*t;
        var scale=p.XYZ("Scl",t,1,new(s.Spin.Y,s.Spin.Z,s.Spin.X));
        int basis=p.Int("RBDT",2);
        var rot=Rotation(r,p.Int("RoOT"));
        if(p.Int("PrVT")==10)rot=Matrix4x4.CreateRotationX(MathF.PI/2)*rot;
        bool card=s.Geometry==null&&p.Int("PrVT") is not (10 or 11 or 12);
        if(basis is 4 or 5 or 6 or 7 or 8 or 9)
        {
            // Resolve the origin in emitter space before changing the facing.
            // Applying the parent rotation afterwards would turn the card twice.
            var anchor=Vector3.Transform(Compose(scale,rot,pos,p.Int("CCOT")).Translation,parent);
            var x=Vector3.TransformNormal(Vector3.UnitX,parent);
            var y=Vector3.TransformNormal(Vector3.UnitY,parent);
            var z=Vector3.TransformNormal(Vector3.UnitZ,parent);
            var up=basis==9?y:Vector3.UnitY;
            if(basis==7)
            {
                up=Vector3.TransformNormal(s.Velocity+p.XYZ("Pos",t+.5f)-p.XYZ("Pos",t-.5f),parent);
                var view=Vector3.TransformNormal(Vector3.UnitZ,Matrix4x4.Transpose(camera));
                up-=view*Vector3.Dot(up,view);
            }
            var facing=Facing(camera,basis is 4 or 7 or 8 or 9,up);
            return Matrix4x4.CreateScale(scale*new Vector3(x.Length(),y.Length(),z.Length()))*
                (card&&basis is 5 or 6?Matrix4x4.CreateRotationZ(r.Z):rot)*facing*Matrix4x4.CreateTranslation(anchor);
        }
        if(basis==3)
        {
            var velocity=s.Velocity+p.XYZ("Pos",t+.5f)-p.XYZ("Pos",t-.5f);
            if(velocity.LengthSquared()>1e-9f)rot*=Facing(Matrix4x4.Identity,true,velocity);
        }
        if(card&&basis==1)rot=Matrix4x4.CreateRotationX(MathF.PI/2)*rot;
        if(card&&basis==0)rot=Matrix4x4.CreateRotationY(MathF.PI/2)*rot;
        return Compose(scale,rot,pos,p.Int("CCOT"))*parent;
    }
    void InitializeBounds()
    {
        if(sprites.Count==0){Stage.FrameEffect(Vector3.Zero,2);return;}
        var min=new Vector3(float.MaxValue);var max=-min;
        foreach(var s in sprites.Take(1024))
        for(int i=0;i<3;i++)
        {
            float t=s.Life*i*.45f;
            var m=Pose(s,t,Matrix4x4.Identity);
            float radius=s.Geometry?.Radius??Math.Max(.6f,s.P.Get("Data")?.Value("RB",t)??0);
            if(s.P.Int("PrVT") is 3 or 4 or 6)radius=Math.Max(radius,Math.Abs(s.P.Get("Data")?.Value("Len",t)??1));
            float extent=radius*Math.Max(Vector3.TransformNormal(Vector3.UnitX,m).Length(),
                Math.Max(Vector3.TransformNormal(Vector3.UnitY,m).Length(),Vector3.TransformNormal(Vector3.UnitZ,m).Length()));
            if(!float.IsFinite(extent+m.Translation.Length())||extent>100000)continue;
            min=Vector3.Min(min,m.Translation-new Vector3(extent));
            max=Vector3.Max(max,m.Translation+new Vector3(extent));
        }
        if(max.X<min.X)throw new InvalidDataException("Invalid particle bounds");
        Stage.FrameEffect((max+min)/2,Math.Max(.1f,Math.Max(max.X-min.X,Math.Max(max.Y-min.Y,max.Z-min.Z))));
    }
    static Vector4 SimpleColor(Block simple,float age)
    {
        if(simple.Get("Cols") is not {} colors||simple.Get("Frms") is not {} frames)return Vector4.One;
        int count=Math.Min(colors.Bytes.Length/4,frames.Bytes.Length/2);
        if(count==0)return Vector4.One;
        Vector4 Color(int i)
        {
            var c=colors.Bytes[(i*4)..];
            return new Vector4(c[2],c[1],c[0],c[3])/255;
        }
        int Frame(int i)=>BitConverter.ToUInt16(frames.Bytes[(i*2)..]);
        for(int i=1;i<count;i++)
            if(age<=Frame(i))return Vector4.Lerp(Color(i-1),Color(i),Math.Clamp((age-Frame(i-1))/Math.Max(1,Frame(i)-Frame(i-1)),0,1));
        return Color(count-1);
    }
    const int MaxVertices=300000;
    public void Build(float seconds,Matrix4x4 camera,EffectPlacement? placement=null,EffectPose? actor=null)
    {
        Used=0;draws.Clear();
        if(seconds<0||seconds>Duration)return;
        float now=seconds*60;
        var visible=new List<(Sprite Sprite,float T,Matrix4x4 Matrix,float Depth)>();
        foreach(var s in sprites)
        {
            float t=now-s.Born;
            if(t<0||t>=s.Life+s.Hold)continue;
            int end=s.P.Int("LpEd"),begin=s.P.Int("LpSt");
            if(s.Hold>0&&t>=end)t=t>=end+s.Hold?t-s.Hold:begin+(t-begin)%(end-begin);
            var m=Pose(s,t,camera,placement,actor);
            float depth=Vector3.Transform(m.Translation,camera).Z;
            if(float.IsFinite(depth))visible.Add((s,t,m,depth));
        }
        foreach(var (s,t,m,_) in visible.OrderBy(v=>v.Sprite.P.Int("DwPr")).ThenByDescending(v=>v.Sprite.P.Int("DsDw")).ThenBy(v=>v.Depth))
        {
            var inheritedColor=s.Link.Int("PICo",2) switch
            {
                0=>Vector4.One,1=>s.E.Tint(s.Born-s.Start),_=>s.E.Tint(now-s.Start)
            };
            var tint=s.P.Tint(t+Math.Max(0,s.Link.Int("StFr")))*inheritedColor*(placement?.Color??Vector4.One);
            if(!(tint.W>.001f))continue;
            var primary=s.P.Get("TC1");
            if(primary?.Int("bEna",1)==0)primary=s.P.Get("TC2");
            var secondary=s.P.Get("TC2");
            var sets=s.P.All("UvSt");
            Block? Set(Block? layer)=>sets.ElementAtOrDefault(layer?.Int("UvSN")??0)??s.P.Get("UvSt");
            var uv=Set(s.Screen&&s.Distortion!=null?s.P.Get("TD"):primary);
            var repeat=uv?.XY("Scl",t,1)??Vector2.One;
            var shift=uv?.XY("Scr",t)??Vector2.Zero;
            var other=Set(secondary);
            var ratio=(other?.XY("Scl",t,1)??Vector2.One)/new Vector2(Math.Abs(repeat.X)<1e-6f?1:repeat.X,Math.Abs(repeat.Y)<1e-6f?1:repeat.Y);
            var bias=(other?.XY("Scr",t)??Vector2.Zero)-shift*ratio;
            var simple=s.P.Int("bSCt")!=0&&s.P.Int("PrVT") is 1 or 3?s.P.Get("Smpl"):null;
            int first=Used/10;
            var d=s.P.Get("Data");
            int type=s.P.Int("PrVT");
            bool ring=type is 11 or 12;
            if(type==10)shift+=(Vector2.One-repeat)*.5f;
            // Windmill glow masks may contain just one quadrant, with their
            // peak at the final texel. Reflect around the center of each blade.
            bool quadrant=type==2&&s.Texture.Width>1&&s.Texture.Height>1&&
                s.Texture.Bgra[^1]>128&&s.Texture.Bgra[3]<10&&
                s.Texture.Bgra[4*((s.Texture.Height/2)*s.Texture.Width+s.Texture.Width/2)+3]<s.Texture.Bgra[^1]/2;
            int segments=type==6?Math.Clamp(d?.Int("PnC",12)??12,2,48)-1:1;
            int sides=type==9?Math.Clamp((int)(d?.Value("Cnt",t,6)??6),3,64):0;
            int steps=Math.Clamp(d?.Int("PrtC",32)??32,8,96);
            int need=s.Geometry?.Indices.Length??(ring?steps*6:type==9?sides*3:type==2?(quadrant?48:12):segments*6);
            int copies=simple==null?1:Math.Clamp(simple.Int("CCnt",1),1,512);
            if(simple!=null)need=copies*6;
            if(first+need>MaxVertices)break;
            if(Stream.Length<Used+10*need)Array.Resize(ref stream,Math.Max(Used+10*need,Math.Min(MaxVertices*10,Stream.Length*2+4096)));
            void Emit(Vector3 p,Vector2 tex,Vector4 color,bool world=false)
            {
                if(!world)p=Vector3.Transform(p,m);
                tex=tex*repeat+shift;color*=tint;
                stream[Used++]=p.X;stream[Used++]=p.Y;stream[Used++]=p.Z;
                stream[Used++]=color.X;stream[Used++]=color.Y;stream[Used++]=color.Z;
                stream[Used++]=tex.X;stream[Used++]=tex.Y;stream[Used++]=color.W;stream[Used++]=0;
            }
            if(simple!=null)
            {
                // Smpl owns a pool of children. Derive the seed from the instance,
                // slot and generation so seeking never depends on the previous draw.
                int per=Math.Clamp(simple.Int("CrIC",1),1,copies);
                int interval=Math.Clamp(simple.Int("CrI",1),1,1800);
                int life=Math.Clamp(simple.Int("CrIL",30),1,1800);
                var inverse=Matrix4x4.Transpose(camera);
                var right=Vector3.TransformNormal(Vector3.UnitX,inverse);
                var up=Vector3.TransformNormal(Vector3.UnitY,inverse);
                var view=Vector3.TransformNormal(Vector3.UnitZ,inverse);
                int columns=Math.Clamp(simple.Int("UvCU"),1,1024),rows=Math.Clamp(simple.Int("UvCV"),1,1024);
                int cells=columns*rows,step=Math.Clamp(simple.Int("UvIv"),1,65535);
                int randomStart=Math.Clamp(simple.Int("UvNR"),0,cells-1);
                int loops=simple.Int("UvLC");
                var cellSize=new Vector2(1f/columns,1f/rows);
                for(int slot=0;slot<copies;slot++)
                {
                    float age=now-s.Born-slot/per*interval;
                    if(age<0)break;
                    int cycle=(int)(age/life);
                    if(cycle>0&&simple.Int("bCrN")==0)continue;
                    age%=life;
                    uint seed=unchecked((uint)(12345+slot*73856093+cycle*19349663+(int)(s.Spin.X*16777216)));
                    float Unit(){seed=unchecked(seed*1664525+1013904223);return (seed>>8)/16777216f;}
                    float Angle(string a,string b)=>float.Lerp(simple.Scalar(a),simple.Scalar(b),Unit());
                    float theta=Unit()*MathF.Tau,phi=Angle("IRD0","IRD1");
                    var dir=new Vector3(MathF.Cos(theta)*MathF.Sin(phi),MathF.Cos(phi),MathF.Sin(theta)*MathF.Sin(phi));
                    var speed=Angle("VMin","VMax");
                    var origin=new Vector3((2*Unit()-1)*simple.Scalar("CrAX"),(2*Unit()-1)*simple.Scalar("CrAY"),(2*Unit()-1)*simple.Scalar("CrAZ"));
                    if(s.Injection is {Length:>0} source)origin+=source[slot%source.Length];
                    float Travel(string axis,float v)
                    {
                        float retain=Math.Clamp(simple.Scalar("CA"+axis,1),0,1);
                        float distance=retain>.99999f?age:(1-MathF.Pow(retain,age))/(1-retain);
                        return v*speed*distance+simple.Scalar("CG"+axis)*age*age*.5f;
                    }
                    var center=Vector3.Transform(origin+new Vector3(Travel("X",dir.X),Travel("Y",dir.Y),Travel("Z",dir.Z)),m);
                    float sizeX=float.Lerp(simple.Scalar("SBX",1),simple.Scalar("SEX",1),age/life);
                    float sizeY=float.Lerp(simple.Scalar("SBY",1),simple.Scalar("SEY",1),age/life);
                    var x=right*sizeX*.5f;var y=up*sizeY*.5f;
                    if(type==3)
                    {
                        var axis=Vector3.TransformNormal(dir,m);
                        if(axis.LengthSquared()<1e-9f)continue;
                        axis=Vector3.Normalize(axis);
                        var span=Vector3.Cross(axis,view);
                        x=(span.LengthSquared()<1e-9f?right:Vector3.Normalize(span))*Math.Min(.003f,sizeX*.5f);
                        y=axis*Angle("LLin","LLax")*.5f;
                    }
                    var color=SimpleColor(simple,age);
                    // Each child has its own flipbook clock, independent of the emitter.
                    int frame=(int)(age/step)+(int)(Unit()*(randomStart+1));
                    int cell=loops>0&&frame/cells>=loops?cells-1:frame%cells;
                    if(simple.Int("bRUV")!=0)cell=cells-1-cell;
                    var lo=new Vector2(cell%columns,cell/columns)*cellSize;
                    var hi=lo+cellSize;
                    Emit(center-x+y,lo,color,true);Emit(center+x+y,new(hi.X,lo.Y),color,true);Emit(center+x-y,hi,color,true);
                    Emit(center-x+y,lo,color,true);Emit(center+x-y,hi,color,true);Emit(center-x-y,new(lo.X,hi.Y),color,true);
                }
                need=Used/10-first;
                if(need==0)continue;
            }
            else if(s.Geometry is {} mesh)
            {
                foreach(var index in mesh.Indices)
                {
                    var v=mesh.Vertices[index];Emit(v.Position,v.UV,v.Color);
                }
            }
            else if(type is 3 or 4 or 6)
            {
                float length=d?.Value("Len",t,1)??1;
                float width=d?.Value(type==4?"Wdt":"Wd",t,type==3?.05f:1)??1;
                var span=Vector3.TransformNormal(Vector3.UnitX,m)*(.5f*width);
                var axis=Vector3.TransformNormal(Vector3.UnitY,m)*length;
                bool trail=type==6&&d?.Int("LnCT")==1;
                float history=Math.Min(t,segments);
                Vector3 Center(float u)=>trail?Pose(s,t-history*u,camera,placement,actor).Translation:m.Translation+axis*u;
                var viewAxis=Vector3.TransformNormal(Vector3.UnitZ,Matrix4x4.Transpose(camera));
                var startColor=d?.Tint(t,"ColB")??Vector4.One;
                var endColor=d?.Tint(t,"ColE")??Vector4.One;
                var midColor=d?.Get("ColC")!=null?d.Tint(t,"ColC"):Vector4.Lerp(startColor,endColor,.5f);
                Vector4 Shade(float u)=>u<.5f?Vector4.Lerp(startColor,midColor,2*u):Vector4.Lerp(midColor,endColor,2*u-1);
                (Vector3 Left,Vector3 Right) Section(float u)
                {
                    var center=Center(u);
                    if(trail&&d?.Int("bNtB")==0)
                    {
                        var tangent=Center(Math.Min(1,u+1f/segments))-Center(Math.Max(0,u-1f/segments));
                        var cross=Vector3.Cross(tangent,viewAxis);
                        if(cross.LengthSquared()>1e-10f)span=Vector3.Normalize(cross)*span.Length();
                    }
                    float taper=1;
                    if(type==6&&d!=null)
                    {
                        float mid=d.Value("WdC",t,1);
                        taper=u<.5f?float.Lerp(d.Value("WdB",t,1),mid,u*2):float.Lerp(mid,d.Value("WdE",t,1),u*2-1);
                    }
                    return (center-span*taper,center+span*taper);
                }
                var a=Section(0);
                for(int i=1;i<=segments;i++)
                {
                    float u=(i-1f)/segments,v=(float)i/segments;
                    var b=Section(v);
                    Emit(a.Left,new(0,u),Shade(u),true);Emit(a.Right,new(1,u),Shade(u),true);Emit(b.Right,new(1,v),Shade(v),true);
                    Emit(a.Left,new(0,u),Shade(u),true);Emit(b.Right,new(1,v),Shade(v),true);Emit(b.Left,new(0,v),Shade(v),true);
                    a=b;
                }
            }
            else if(type==9)
            {
                void Edge(int i)
                {
                    float angle=MathF.Tau*i/sides;
                    float x=.5f*MathF.Cos(angle),y=.5f*MathF.Sin(angle);
                    Emit(new(x,y,0),new(.5f+x,.5f-y),Vector4.One);
                }
                for(int i=0;i<sides;i++){Emit(Vector3.Zero,new(.5f),Vector4.One);Edge(i);Edge(i+1);}
            }
            else if(ring)
            {
                float Curve(string key,float fallback=0)=>d?.Value(key,t,fallback)??fallback;
                float angle=Curve("Ang",MathF.Tau),r=Curve("RB",.5f),w=Curve("WB",Curve("WID",r));
                float endR=Curve("RE",r),endW=Curve("WE",w);
                void Point(float u,bool outer)
                {
                    var radius=float.Lerp(r,endR,u)-(outer?0:float.Lerp(w,endW,u));
                    float y=outer?float.Lerp(Curve("HBO"),Curve("HEO"),u):float.Lerp(Curve("HBI"),Curve("HEI"),u);
                    Emit(new(MathF.Sin(angle*u)*radius,y,MathF.Cos(angle*u)*radius),new(u,outer?0:1),Vector4.One);
                }
                for(int i=0;i<steps;i++)
                {
                    float a=(float)i/steps,b=(float)(i+1)/steps;
                    Point(a,false);Point(a,true);Point(b,true);Point(a,false);Point(b,true);Point(b,false);
                }
            }
            else
            {
                void Blade(Vector3 right)
                {
                    void Corner(float x,float y)=>Emit(right*(x-.5f)+Vector3.UnitY*(.5f-y),
                        quadrant?new(1-Math.Abs(x*2-1),1-Math.Abs(y*2-1)):new(x,y),Vector4.One);
                    float step=quadrant?.5f:1;
                    for(float x=0;x<1;x+=step)
                    for(float y=0;y<1;y+=step)
                    {
                        Corner(x,y);Corner(x+step,y);Corner(x+step,y+step);
                        Corner(x,y);Corner(x+step,y+step);Corner(x,y+step);
                    }
                }
                Blade(Vector3.UnitX);
                if(type==2)Blade(Vector3.UnitZ);
            }
            var draw=new Draw(s.Texture,first,need,s.P.Int("RMT"),s.P.Int("DsDt",1)!=0,s.P.Int("DsDw")!=0,
                s.Distortion,s.P.Get("TD")?.Value("DPow",t,.02f)??0,s.Screen,primary?.Int("TBUT")??0,primary?.Int("TBVT")??0,
                s.Second,ratio,bias,secondary?.Int("TCCT")??0,secondary?.Int("TCAT")??0,
                secondary?.Int("TBUT")??0,secondary?.Int("TBVT")??0);
            if(Draws.Count>0&&(Draws[^1] with{First=first,Count=need})==draw)
                draws[^1]=Draws[^1] with{Count=Draws[^1].Count+need};
            else draws.Add(draw);
        }
    }
}
