#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SaintCoinach.Graphics.Preview;
using Vector3=System.Numerics.Vector3;
using Vector4=System.Numerics.Vector4;

public readonly record struct EffectPoint(int Origin,int Type,int Id);
public sealed record EffectPlacement(Vector3 Scale,Vector3 Rotation,Vector3 Position,Vector4 Color,
    EffectPoint Start,EffectPoint Goal);

// Read by the renderer while the playback thread may already be sampling the next frame.
public sealed class EffectPose
{
    readonly IReadOnlyDictionary<string,int> indices;
    readonly Matrix4x4[] pose;
    readonly float height,targetDistance;
    readonly EffectPose? target;
    public static EffectPose Target(IO.PackCollection packs,string skeleton,Scene scene)
    {
        var bones=new Dictionary<string,Matrix4x4>();
        try{if(packs.FileExists(skeleton))bones=Motion.BindTransforms(packs,skeleton);}
        catch(Exception e) when(e is not (OutOfMemoryException or OperationCanceledException)){ }
        var names=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        var transforms=new List<Matrix4x4>();
        foreach(var pair in bones){names[pair.Key]=transforms.Count;transforms.Add(pair.Value);}
        return new EffectPose(names,transforms.ToArray(),scene.BodyScale,0){Center=scene.Center.Y};
    }
    internal float Center {get;init;}
    internal EffectPose(IReadOnlyDictionary<string,int> indices,Matrix4x4[] world,float height,float targetDistance,EffectPose? target=null)
    {
        this.target=target;this.indices=indices;pose=(Matrix4x4[])world.Clone();this.height=height;this.targetDistance=targetDistance;
    }
    internal Matrix4x4 Resolve(EffectPoint point,string? name,int id,bool orient,int mode)
    {
        if(point.Origin==2&&targetDistance>0)
        {
            var at=Matrix4x4.CreateTranslation(0,0,targetDistance);
            if(target==null)return Matrix4x4.CreateTranslation(0,mode==2||mode==3&&id>0&&id!=29?1:0,targetDistance);
            if(mode is 0 or 1)return at;
            return target.Resolve(point,mode==2?"j_sebo_c":name,id,orient,mode)*Matrix4x4.CreateRotationY(MathF.PI)*at;
        }
        if(point.Origin==255)return Matrix4x4.Identity;
        bool weapon=point.Type is 1 or 2;
        if(string.IsNullOrEmpty(name)||!indices.ContainsKey(name))
            name=weapon?(point.Type==2?"n_hte_l":"n_hte_r"):id switch
            {
                1 or 25 or 26 or 27 or 43 or 44=>"j_kao",
                3 or 4 or 5=>"n_hte_r",6=>"j_ude_a_r",7=>"j_ude_a_l",
                8=>"j_ude_b_r",9=>"j_ude_b_l",10=>"j_asi_b_r",11=>"j_asi_b_l",
                28=>"j_sebo_c",29=>"n_root",30=>"n_hara",31=>"j_kosi",
                32=>"j_te_r",33=>"j_te_l",34=>"j_asi_d_r",35=>"j_asi_d_l",_=>""
            };
        if(!indices.TryGetValue(name,out int index))
        {
            if(point.Origin!=2||id==29)return Matrix4x4.Identity;
            if(!indices.TryGetValue("j_sebo_c",out index)&&!indices.TryGetValue("n_hara",out index))
                return Matrix4x4.CreateTranslation(0,Center,0);
        }
        var m=pose[index];
        var anchor=Matrix4x4.CreateTranslation(m.Translation*height);
        return (orient||weapon)&&Matrix4x4.Decompose(m,out _,out var rotation,out _)
            ?Matrix4x4.CreateFromQuaternion(rotation)*anchor:anchor;
    }
}

public sealed partial class Effect
{
    static EffectPoint Reference(Block? point,EffectPlacement? placement,bool goal=false)
    {
        bool target=point?.Int("BPT",goal?1:0)==1;
        var reference=(target?placement?.Goal:placement?.Start)??default;
        return target&&reference.Origin==0?new EffectPoint(2,reference.Type,reference.Id):reference;
    }
    // Only target emitters count. A projectile references the target at launch
    // via PrpG, but does not apply damage there until the impact event.
    public bool StartsOnTarget(EffectPlacement? placement)=>sprites.Exists(s=>
        Reference(s.Binder?.Get("PrpS"),placement).Origin==2);
    public bool UsesTarget(EffectPlacement? placement)=>sprites.Exists(s=>
        Reference(s.Binder?.Get("PrpS"),placement).Origin==2||
        (s.Binder?.Int("BnVr") is 1 or 2 or 4&&Reference(s.Binder.Get("PrpG"),placement,true).Origin==2));

    static Matrix4x4 Attachment(Sprite s,float age,Matrix4x4 camera,EffectPlacement? placement,EffectPose? actor)
    {
        var binder=s.Binder;
        var start=binder?.Get("PrpS");
        Matrix4x4 Point(Block? point,EffectPoint reference)
        {
            int mode=point?.Int("BPTP",3)??3;
            int id=mode==3?point?.Int("BPID",reference.Id)??reference.Id:0;
            var name=mode==3?point?.Get("Name")?.Path.Split('\0')[0]:null;
            var pose=actor?.Resolve(reference,name,id,binder?.Int("bFTO")!=0,mode)??Matrix4x4.Identity;
            var offset=point?.XYZ("Pos",age)??Vector3.Zero;
            return Matrix4x4.CreateTranslation(offset)*pose;
        }
        var m=Point(start,Reference(start,placement));
        if(binder!=null)
        {
            if(binder.Int("BnVr") is 1 or 2 or 4 && binder.Get("PrpG") is {} goal)
            {
                float life=binder.Int("Life");
                var end=Point(goal,Reference(goal,placement,true)).Translation;
                // COF can start negative for a wind-up, and often reaches one
                // well before Life expires. Do not stretch it to the binder lifetime.
                float linear=Math.Clamp(age/(life>0?life:s.Life),0,1);
                float u=Math.Clamp(binder.Get("Data")?.Value("COF",age,linear)??linear,-4,4);
                if(binder.Int("BnVr")==2&&binder.Get("Prp1") is {} a&&binder.Get("Prp2") is {} b)
                {
                    var p1=Point(a,Reference(a,placement)).Translation;
                    var p2=Point(b,Reference(b,placement)).Translation;
                    float v=1-u;
                    m.Translation=v*v*v*m.Translation+3*v*v*u*p1+3*v*u*u*p2+u*u*u*end;
                }
                else m.Translation=Vector3.Lerp(m.Translation,end,u);
            }
            int mode=binder.Int("RoTp");
            if(mode is 1 or 2 or 3 or 4)
                m=Facing(camera,mode is 2 or 4,Vector3.UnitY)*Matrix4x4.CreateTranslation(m.Translation);
        }
        return placement==null?m:Compose(placement.Scale,Rotation(placement.Rotation,0),placement.Position,0)*m;
    }
    static Matrix4x4 Facing(Matrix4x4 camera,bool lockAxis,Vector3 up)
    {
        var inverse=Matrix4x4.Transpose(camera);
        if(!lockAxis||up.LengthSquared()<1e-10f)return inverse;
        up=Vector3.Normalize(up);
        var right=Vector3.Cross(up,Vector3.TransformNormal(Vector3.UnitZ,inverse));
        if(right.LengthSquared()<1e-9f)right=Vector3.Cross(up,Vector3.TransformNormal(Vector3.UnitY,inverse));
        right=Vector3.Normalize(right);
        var front=Vector3.Cross(right,up);
        return new(right.X,right.Y,right.Z,0,up.X,up.Y,up.Z,0,front.X,front.Y,front.Z,0,0,0,0,1);
    }
}
