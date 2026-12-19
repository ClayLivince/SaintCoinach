#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using SaintCoinach.Imaging;
using System.Numerics;
using System.Text;
using G = SaintCoinach.Graphics;
using static System.FormattableString;

namespace SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

public sealed record MeshData(Vector3[] Positions, Vector3[] Normals, Vector2[] UV, ushort[] Indices, StudioMaterial? Surface)
{
    public Vector2[]? SecondaryUV {get;init;}
    public System.Numerics.Vector4[]? VertexColor {get;init;}
}
public readonly record struct Camera(float Yaw, float Pitch, float Zoom, float X, float Y, bool Wire)
{
    public static Camera Default => new(.35f, -.15f, 1, 0, 0, false);
}

public sealed partial class Scene
{
    (G.BoneDeformer Data,int From,int To)? fit;
    internal void FitBody(IO.PackCollection packs,int from,int to)=>
        fit=from==0||from==to?null:(G.BoneDeformer.For(packs),from,to);
    CharacterLook? look;
    Dictionary<string,Matrix4x4> anchors=new();
    internal void Customize(CharacterLook? value,Dictionary<string,Matrix4x4> bind)
    {
        look=value;anchors=bind;
    }
    internal SkinTone? Skin {get;set;}
    internal Action<G.Mesh,MeshData>? CaptureMesh;
    public List<MeshData> Parts { get; } = [];
    readonly Dictionary<string, StudioMaterial?> textures = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> ModelPaths => modelPaths;
    readonly HashSet<string> modelPaths = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> Missing => missing;
    readonly HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);
    public int Textured => Parts.Count(p => p.Surface != null);
    public int Triangles { get; private set; }
    public bool Limited { get; private set; }
    Vector3 min = new(float.MaxValue), max = new(float.MinValue);
    public Vector3 Center => (min + max) * .5f;
    public float Diameter => Math.Max(.0001f,(max-min).Length());
    Vector3? focus;
    float? frameSize;
    public Vector3 Focus => focus ?? Center;
    internal float BodyScale=>look?.Height??1;
    public float FrameSize => frameSize ?? Diameter/(look?.Height??1);
    public Camera Home => focus == null ? Camera.Default : Camera.Default with { Pitch = .65f };
    internal void FrameEffect(Vector3 center,float size)
    {
        min=center-new Vector3(size*.5f);max=center+new Vector3(size*.5f);
        focus=center;frameSize=size;
    }
    public void FrameTerrain()
    {
        // Ignore distant sky geometry for framing only. Zooming out still reveals it.
        var sample = Parts.SelectMany(m => m.Positions.Where((_, i) => i % 31 == 0)).ToArray();
        if (sample.Length < 100) return;
        (float Mid,float Range) Axis(Func<Vector3,float> axis)
        {
            var values = sample.Select(axis).Order().ToArray();
            float low = values[values.Length/40], high = values[values.Length-1-values.Length/40];
            return ((low+high)*.5f, high-low);
        }
        var x = Axis(v => v.X); var y = Axis(v => v.Y); var z = Axis(v => v.Z);
        focus = new(x.Mid,y.Mid,z.Mid);
        frameSize = Math.Max(Diameter/8, new Vector3(x.Range,y.Range,z.Range).Length());
    }
    public int Vertices => Parts.Sum(p => p.Positions.Length);
    readonly HashSet<string> materialClients=new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> MaterialClients=>materialClients;
    public string Summary => $"{Parts.Count:N0} meshes   ·   {Textured} textured   ·   {Vertices:N0} vertices   ·   {Triangles:N0} faces" + (MaterialClients.Count>0?" · materials from "+string.Join(", ",MaterialClients):"") + (Limited ? "   ·   partial scene (budget)" : "");
    bool territory;
    const int MaxTriangles = 1_500_000, MaxParts = 25000;
    public static Scene FromModel(G.ModelFile file, CancellationToken ct, G.ImcVariant? variant = null)
    {
        var scene = new Scene(); scene.Add(file.GetModelDefinition(), Matrix4x4.Identity, ct, variant: variant); return scene;
    }
    public void Merge(Scene other)
    {
        if (Parts.Count + other.Parts.Count > MaxParts || Parts.Concat(other.Parts).Select(p=>p.Surface).Distinct().Count()>320 || Triangles + other.Triangles > MaxTriangles) throw new InvalidOperationException("Combined mesh exceeds the scene limit.");
        min = Vector3.Min(min, other.min); max = Vector3.Max(max, other.max);
        materialClients.UnionWith(other.MaterialClients);missing.UnionWith(other.missing); modelPaths.UnionWith(other.modelPaths);
        Parts.AddRange(other.Parts); Triangles += other.Triangles; Limited |= other.Limited;
    }
    static Vector3 V(G.Vector3 v) => new(v.X, v.Y, v.Z);
    public void Add(G.TransformedModel? model, CancellationToken ct, bool low = false)
    {
        if (model?.Model == null) return;
        var r = model.Rotation;
        var transform = Matrix4x4.CreateScale(V(model.Scale)) * Matrix4x4.CreateFromYawPitchRoll(r.Y, r.X, r.Z) * Matrix4x4.CreateTranslation(V(model.Translation));
        Add(model.Model, transform, ct, low);
    }
    public void Add(G.ModelDefinition definition, Matrix4x4 transform, CancellationToken ct, bool low = false, G.ImcVariant? variant = null)
    {
        ct.ThrowIfCancellationRequested();
        if (Limited || !definition.AvailableQualities.Any()) return;
        var model = definition.GetModel(low ? definition.AvailableQualities.Last() : definition.AvailableQualities.First());
        if((!low||territory)&&definition.File.Path.Contains('/'))modelPaths.Add(definition.File.Path);
        foreach (var mesh in model.Meshes)
        {
            ct.ThrowIfCancellationRequested();
            if (mesh.Indices.Length == 0 || mesh.Vertices.Length == 0) continue;
            if (Triangles + mesh.Indices.Length / 3 > (territory?6_500_000:MaxTriangles) || Parts.Count >= (territory?100_000:MaxParts)) { Limited = true; return; }
            var shape=look?.Shape(mesh,anchors);
            var palette=fit is {} rig?rig.Data.Palette(mesh,rig.From,rig.To):null;
            var points = new Vector3[mesh.Vertices.Length]; var uv = new Vector2[points.Length];
            var normals = new Vector3[points.Length];
            Matrix4x4.Invert(transform, out var inverse);
            var normalMatrix = Matrix4x4.Transpose(inverse);
            for (int i = 0; i < points.Length; i++)
            {
                var v = mesh.Vertices[i];
                if (v.Position is not { } pos) throw new InvalidDataException("Mesh missing vertex positions");
                var p = Vector3.Transform(new Vector3(pos.X, pos.Y, pos.Z), transform);
                if (!float.IsFinite(p.LengthSquared())) throw new InvalidDataException("Non-finite vertex");
                if (v.Normal is { } n)
                {
                    var normal = Vector3.TransformNormal(V(n),normalMatrix);
                    if (normal.LengthSquared() > 1e-12f) normals[i] = Vector3.Normalize(normal);
                }
                if(palette!=null&&v.BlendIndices is uint ids&&v.BlendWeights is {} w)
                    G.BoneDeformer.Apply(palette,ids,new(w.X,w.Y,w.Z,w.W),v.ExtraBlendIndices,v.ExtraBlendWeights,ref p,ref normals[i]);
                if(shape!=null&&v.BlendIndices is uint joints&&v.BlendWeights is {} weight)
                    G.BoneDeformer.Apply(shape,joints,new(weight.X,weight.Y,weight.Z,weight.W),v.ExtraBlendIndices,v.ExtraBlendWeights,ref p,ref normals[i]);
                if(look!=null)p*=look.Height;
                points[i] = p; min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                if (v.UV is { } u) uv[i] = new(u.X, 1 - u.Y);
            }
            if (mesh.Indices.Length % 3 != 0 || mesh.Indices.Any(i => i >= points.Length)) throw new InvalidDataException("Invalid mesh indices");
            var indices=mesh.Indices;
            if((variant!=null||look!=null)&&mesh.Parts.Length>0&&mesh.Parts.Sum(part=>part.IndexCount)==indices.Length)
            {
                var visible=new List<ushort>();
                foreach(var part in mesh.Parts)
                {
                    int offset=part.IndexOffset-mesh.Header.IndexBufferOffset;
                    if(offset<0||part.IndexCount%3!=0||offset>indices.Length-part.IndexCount){visible=null;break;}
                    if(part.Attributes.Any(a=>look?.Visible(a.Name)==false || variant is {} imc && (a.AttributeMask&~(uint)imc.PartVisibilityMask)!=0))continue;
                    visible.AddRange(indices.AsSpan(offset,part.IndexCount));
                }
                if(visible!=null)indices=visible.ToArray();
            }
            if(indices.Length==0)continue;
            var surface=Material(mesh,variant,low,ct);
            if(look!=null&&surface?.Shader=="iris.shpk")
            {
                for(int i=0;i<uv.Length;i++)
                {
                    var v=uv[i];
                    float scale=look.Enabled("EyeShape")?1.25f:1.1f;
                    v=(v-new Vector2(.5f))*scale+new Vector2(.5f);
                    float pad=1f/surface.Color.Width;
                    uv[i]=new((Math.Clamp(v.X,pad,1-pad)+(points[i].X<0?1:0))*.5f,
                        Math.Clamp(v.Y,.5f/surface.Color.Height,1-.5f/surface.Color.Height));
                }
            }
            MeshData data=new(points,normals,uv,indices,surface);
            if(surface?.ExtraUV==true)
            {
                bool packed=mesh.Vertices.Any(v=>v.UV is {} u&&(u.Z!=0||u.W!=0));
                data=data with{
                    SecondaryUV=mesh.Vertices.Select(v=>packed&&v.UV is {} u?new Vector2(u.Z,u.W):
                        v.TexCoord1 is {} extra?new Vector2(extra.X,extra.Y):new Vector2(v.UV?.X??0,v.UV?.Y??0)).ToArray(),
                    VertexColor=mesh.Vertices.Select(v=>v.Color is {} c?new System.Numerics.Vector4(c.X,c.Y,c.Z,c.W):System.Numerics.Vector4.One).ToArray()
                };
            }
            Parts.Add(data);
            CaptureMesh?.Invoke(mesh,Parts[^1]);Triangles+=indices.Length/3;
        }
    }
    StudioMaterial? Material(G.Mesh mesh,G.ImcVariant? variant,bool low,CancellationToken ct)
    {
        var binding=mesh.Material;
        string key=binding.Name+"#"+(variant?.Variant??1);
        if(textures.TryGetValue(key,out var cached))return cached;
        if(textures.Count>=(territory?1024:low?256:48)){missing.Add(binding.Name+" (budget)");return null;}
        try
        {
            var requested=variant??G.ImcVariant.Default;
            var packs=mesh.Model.Definition.File.Pack.Collection;
            G.Material? material=null;
            try{material=binding.Get(requested);}
            catch(FileNotFoundException){}
            if(material==null||material.TexturesFiles.Any(x=>x==null))
            {
                if(MaterialSources.Find(packs,binding,requested) is {} alternate)
                {
                    material=alternate;
                    var dir=alternate.File.Pack.Collection.DataDirectory;
                    materialClients.Add(dir.Parent?.Parent?.Name??dir.FullName);
                }
                else if(material==null||material.TexturesFiles is {Length:>0} maps&&maps.All(x=>x==null))
                    throw new InvalidDataException("Material or referenced textures missing");
            }
            int bound=low?128:material.Shader.Equals("charactermultitile.shpk",StringComparison.OrdinalIgnoreCase)?1024:512;
            cached=StudioMaterial.Read(material,bound,ct,Skin,look,mesh);
            if(cached==null)missing.Add(material.File.Path+" (no recognized texture)");
        }
        catch(Exception ex) when(ex is not OperationCanceledException and not OutOfMemoryException)
        {
            missing.Add(binding.Name+"   "+ex.Message);
        }
        return textures[key]=cached;
    }
    public Pixels Render(Camera camera, int width, int height, CancellationToken token)
    {
        if (Parts.Count == 0) throw new InvalidDataException("No drawable meshes");
        int size = checked(width * height);
        var color = new byte[size * 4]; var depth = new float[size]; Array.Fill(depth, float.NegativeInfinity);
        for (int i = 0; i < size; i++)
        {
            byte k = (byte)(17 + 12 * (i / width) / height);
            color[4 * i] = (byte)(k + 13); color[4 * i + 1] = (byte)(k + 5); color[4 * i + 2] = k; color[4 * i + 3] = 255;
        }
        var center = Focus;
        float scale = .88f * Math.Min(width, height) * camera.Zoom / FrameSize;
        var rotate = Matrix4x4.CreateFromYawPitchRoll(camera.Yaw, camera.Pitch, 0);
        var transform = Matrix4x4.CreateTranslation(-center) * rotate * Matrix4x4.CreateScale(scale, -scale, scale) *
            Matrix4x4.CreateTranslation(width * (.5f + camera.X), height * (.5f + camera.Y), 0);
        foreach (var part in Parts)
        {
            token.ThrowIfCancellationRequested();
            var p = new Vector3[part.Positions.Length];
            for (int i = 0; i < p.Length; i++) p[i] = Vector3.Transform(part.Positions[i], transform);
            var indices = part.Indices;
            for (int j = 0; j < indices.Length; j += 3)
            {
                if (j % 768 == 0) token.ThrowIfCancellationRequested();
                var a = p[indices[j]]; var b = p[indices[j + 1]]; var c = p[indices[j + 2]];
                var ab = b - a; var ac = c - a; var normal = Vector3.Cross(ab, ac);
                if (MathF.Abs(normal.Z) < .0001f) continue;
                int x0 = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = Math.Min(width - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
                int y0 = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = Math.Min(height - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
                if (x1 < x0 || y1 < y0) continue;
                float inv = 1 / normal.Z;
                var ta = part.UV[indices[j]]; var tb = part.UV[indices[j + 1]] - ta; var tc = part.UV[indices[j + 2]] - ta;
                var n = Vector3.Normalize(normal) * MathF.Sign(normal.Z);
                float lighting = .22f + .67f * MathF.Max(0, -.4f * n.X - .6f * n.Y + .69f * n.Z) + .12f * (1 - n.Z);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float u = ((x + .5f - a.X) * ac.Y - (y + .5f - a.Y) * ac.X) * inv;
                        float v = (ab.X * (y + .5f - a.Y) - ab.Y * (x + .5f - a.X)) * inv;
                        if (u < 0 || v < 0 || u + v > 1) continue;
                        int idx = y * width + x; float z = a.Z + u * ab.Z + v * ac.Z;
                        if (z <= depth[idx]) continue;

                        float f = camera.Wire ? (Math.Min(Math.Min(u, v), 1 - u - v) < .055f ? 1 : .13f) : lighting;
                        if (!camera.Wire && part.Surface?.Color is { } texture)
                        {
                            var t = ta + tb * u + tc * v;
                            int tx = Math.Clamp((int)((t.X - MathF.Floor(t.X)) * texture.Width), 0, texture.Width - 1);
                            int ty = Math.Clamp((int)((MathF.Ceiling(t.Y) - t.Y) * texture.Height), 0, texture.Height - 1);
                            int o = (ty * texture.Width + tx) * 4;
                            if(texture.Bgra[o+3]<100)continue;
                            depth[idx]=z;
                            for (int ch = 0; ch < 3; ch++) color[idx * 4 + ch] = (byte)Math.Min(255, texture.Bgra[o + ch] * (.38f + f));
                            continue;
                        }
                        depth[idx]=z;
                        color[idx*4]=color[idx*4+1]=color[idx*4+2]=(byte)(218*f);
                    }
            }
        }
        return new(width, height, color, Summary);
    }
    public void Export(string path, CancellationToken token)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var w = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) WriteFbx(w, token);
                else
                {
                    int start = 1;
                    foreach (var (i, part) in Parts.Index())
                    {
                        token.ThrowIfCancellationRequested();
                        w.WriteLine($"o mesh_{i}");
                        foreach (var p in part.Positions) w.WriteLine(Invariant($"v {p.X:R} {p.Y:R} {p.Z:R}"));
                        foreach (var t in part.UV) w.WriteLine(Invariant($"vt {t.X:R} {t.Y:R}"));
                        var indices = part.Indices;
                        for (int j = 0; j < indices.Length; j += 3)
                        {
                            int a = start + indices[j], b = start + indices[j + 1], c = start + indices[j + 2];
                            w.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
                        }
                        start += part.Positions.Length;
                    }
                }
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    void WriteFbx(TextWriter w, CancellationToken ct)
    {
        w.WriteLine("; FBX 7.4.0 project file\nFBXHeaderExtension: {\n FBXHeaderVersion: 1003\n FBXVersion: 7400\n}\nObjects: {");
        foreach (var (index, m) in Parts.Index())
        {
            ct.ThrowIfCancellationRequested();
            long id = 1000 + index * 2;
            w.WriteLine($" Geometry: {id}, \"Geometry::Mesh{index}\", \"Mesh\" {{");
            w.WriteLine($"  Vertices: *{m.Positions.Length * 3} {{\n   a: " + string.Join(",", m.Positions.Select(p => Invariant($"{p.X:R},{p.Y:R},{p.Z:R}"))) + "\n  }");
            w.WriteLine($"  PolygonVertexIndex: *{m.Indices.Length} {{\n   a: " + string.Join(",", m.Indices.Select((n, i) => i % 3 == 2 ? -1 - n : (int)n)) + "\n  }\n }");
            w.WriteLine($" Model: {id + 1}, \"Model::Mesh{index}\", \"Mesh\" {{\n  Version: 232\n }}");
        }
        w.WriteLine("}\nConnections: {");
        for (int i = 0; i < Parts.Count; i++)
        {
            int id = 1000 + i * 2;
            w.WriteLine($" C: \"OO\",{id},{id + 1}\n C: \"OO\",{id + 1},0");
        }
        w.WriteLine("}");
    }
}
