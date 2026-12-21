#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using Block = SaintCoinach.Inspection.AvfxBlock;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Graphics.Effect;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Effect
{
    // State belongs to one load. Discard the decoded resource caches after scheduling.
    private sealed class EmissionScheduler(
        Effect owner,
        SC.PackCollection packs,
        AvfxFile file,
        CancellationToken cancellationToken,
        int sustainFrames
    )
    {
        #region Fields

        private const int MaxDepth = 6;
        private const int MaxLifetimeFrames = 1800;
        private const int MaxTextures = 48;
        private const int PreviewTextureSize = 512;
        private readonly Dictionary<int, Pixels?> cache = [];
        private readonly Dictionary<Pixels, Pixels> alphaMasks = [];
        private readonly Dictionary<int, Mesh?> meshes = [];
        private readonly Dictionary<int, Vector3[]?> emissionPoints = [];
        private int meshBudget = 600_000;

        // Seeking rebuilds this schedule. Child emitters must consume random values before particles.
        private readonly Random random = new(1);
        private int remainingWork = 20_000;
        private int missing;

        #endregion
        #region Properties

        public int ResolvedMeshCount => meshes.Values.Count(mesh => mesh != null);
        public int ResolvedTextureCount => cache.Values.Count(texture => texture != null);
        public int MissingCount => missing;
        public bool IsLimited => remainingWork <= 0 || owner.sprites.Count >= MaxSprites;

        #endregion

        public void Build()
        {
            bool scheduled = false;
            foreach (var entry in file.Schedule)
                RunTimeline(entry);
            if (scheduled)
                return;

            // Trigger-only AVFX have no startup event. Preview their timelines
            // without fabricating a scheduler entry in the parsed file.
            owner.PreviewUnscheduled = true;
            for (int index = 0; index < file.Tracks.Count && remainingWork > 0; index++)
                RunTimeline(new AvfxScheduleEntry(true, index, 0));
            if (!scheduled)
                foreach (var emitter in file.Emitters)
                {
                    if (remainingWork <= 0)
                        break;
                    cancellationToken.ThrowIfCancellationRequested();
                    ScheduleEmitter(
                        emitter,
                        0,
                        emitter.Life > 0 ? Math.Min(MaxLifetimeFrames, emitter.Life) : 120,
                        0,
                        null,
                        null,
                        0
                    );
                }

            void RunTimeline(AvfxScheduleEntry entry)
            {
                if (!entry.Enabled || (uint)entry.TimelineIndex >= file.Tracks.Count)
                    return;
                var track = file.Tracks[entry.TimelineIndex];
                foreach (var item in track.Entries)
                {
                    if (--remainingWork < 0)
                        return;
                    if (!item.Enabled || (uint)item.EmitterIndex >= file.Emitters.Count)
                        continue;
                    scheduled = true;
                    var emitter = file.Emitters[item.EmitterIndex];
                    float start = entry.StartFrame + (float)item.StartFrame;
                    float durationFrames = item.EndFrame - (float)item.StartFrame;
                    if (durationFrames <= 0)
                        durationFrames = emitter.Life > 0 ? emitter.Life : 120;
                    int binderIndex = item.BinderIndex < 0 ? track.BinderIndex : item.BinderIndex;
                    var binder =
                        (uint)binderIndex < file.Binders.Count ? file.Binders[binderIndex] : null;
                    // All items on a bound timeline share its flight clock.
                    ScheduleEmitter(
                        emitter,
                        start,
                        Math.Clamp(durationFrames, 1, MaxLifetimeFrames),
                        0,
                        null,
                        binder,
                        binderIndex == track.BinderIndex ? entry.StartFrame : start
                    );
                }
            }
        }

        Pixels? ResolveTexture(int id)
        {
            if (cache.TryGetValue(id, out var cached))
                return cached;
            if ((uint)id >= file.Textures.Count || cache.Count >= MaxTextures)
                return null;
            cache[id] = null;
            string path = file.Textures[id];
            try
            {
                if (
                    packs.TryGetFile(path, out var file)
                    && TextureDecoder.Open(file, path) is { } texture
                )
                {
                    var decoded = TextureDecoder.Decode(
                        texture,
                        PreviewTextureSize,
                        cancellationToken
                    );
                    if (texture.Layers(0) == 6)
                    {
                        var faces = new Pixels[6];
                        for (int face = 0; face < faces.Length; face++)
                            faces[face] = TextureDecoder.Subresource(
                                texture,
                                0,
                                face,
                                PreviewTextureSize,
                                cancellationToken
                            );
                        owner.cubeFaces[decoded] = faces;
                    }
                    owner.texturePaths[decoded] = path;
                    return cache[id] = decoded;
                }
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException and not OutOfMemoryException) { }
            return null;
        }

        private Pixels? ResolveLayer(Block particle, AvfxTag key)
        {
            if (particle.Get(key) is not { } layer || layer.Int(AvfxTag.Enabled, 1) == 0)
                return null;
            var pixels =
                (layer.FirstTextureIndex is byte id ? ResolveTexture(id) : null)
                ?? ResolveTexture(layer.TextureIndex);
            if (pixels == null || layer.Int(AvfxTag.ColorToAlpha) == 0)
                return pixels;
            if (alphaMasks.TryGetValue(pixels, out var mask))
                return mask;
            // Color-to-alpha layers encode coverage in brightness. Keep
            // the source intact for other layers sharing the texture.
            var bytes = (byte[])pixels.Bgra.Clone();
            for (int i = 0; i < bytes.Length; i += 4)
            {
                int value = Math.Max(bytes[i], Math.Max(bytes[i + 1], bytes[i + 2]));
                bytes[i + 3] = (byte)((value * bytes[i + 3] + 127) / 255);
                if (value > 0)
                    for (int c = 0; c < 3; c++)
                        bytes[i + c] = (byte)(bytes[i + c] * 255 / value);
            }
            var converted = pixels with { Bgra = bytes };
            owner.texturePaths[converted] = owner.texturePaths[pixels];
            return alphaMasks[pixels] = converted;
        }

        float RandomUnit() => random.NextSingle() * 2 - 1;

        float Vary(Block emitter, AvfxTag name, float t, float fallback = 0) =>
            emitter.Value(name, t, fallback)
            + emitter.Value(name.WithSuffix(AvfxTag.RandomSuffix), t) * RandomUnit();

        private void ScheduleEmitter(
            Block emitter,
            float start,
            float durationFrames,
            int depth,
            Ancestor? parent,
            Block? binder,
            float baseTime
        )
        {
            if (depth > MaxDepth || --remainingWork < 0 || owner.sprites.Count >= MaxSprites)
                return;
            if (
                emitter.Life > 0
                && emitter.Int(AvfxTag.LoopEnd) <= emitter.Int(AvfxTag.LoopPointStart)
            )
                durationFrames = Math.Min(emitter.Life, durationFrames);
            int filter = emitter.Int(AvfxTag.EffectorIndex, -1);
            if (
                (uint)filter < file.Effectors.Count
                && file.Effectors[filter].EffectorKind
                    is AvfxEffectorKind.ChromaticAberration
                        or AvfxEffectorKind.RadialBlur
                && file.Effectors[filter].Get(AvfxTag.Data) is { } values
            )
                owner.filters.Add(
                    (values, file.Effectors[filter].EffectorKind, start, start + durationFrames)
                );
            ScheduleChildren(emitter, start, durationFrames, depth, parent, binder, baseTime);
            foreach (var link in emitter.ParticleItems)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (--remainingWork < 0)
                    break;
                int target = link.Int(AvfxTag.TargetIndex, -1);
                if (link.Int(AvfxTag.LinkEnabled, 1) == 0 || (uint)target >= file.Particles.Count)
                    continue;
                var particle = file.Particles[target];
                EmitParticles(
                    emitter,
                    particle,
                    link,
                    start,
                    durationFrames,
                    parent,
                    binder,
                    baseTime
                );
            }
        }

        private void ScheduleChildren(
            Block emitter,
            float start,
            float durationFrames,
            int depth,
            Ancestor? parent,
            Block? binder,
            float baseTime
        )
        {
            foreach (var child in emitter.EmitterItems)
            {
                if (--remainingWork < 0)
                    return;
                int id = child.Int(AvfxTag.TargetIndex, -1);
                if (
                    child.Int(AvfxTag.LinkEnabled, 1) == 0
                    || child.Int(AvfxTag.CreateProbability, 100) == 0
                    || (uint)id >= file.Emitters.Count
                )
                    continue;
                float delay = Math.Max(0, child.Int(AvfxTag.GenerateDelay));
                int copies = Math.Clamp(child.Int(AvfxTag.LinkCreateCount, 1), 1, 64);
                for (int i = 0; i < copies && --remainingWork > 0; i++)
                {
                    float birth = delay * (child.Int(AvfxTag.GenerateDelayByOne) == 0 ? 1 : i + 1);
                    if (
                        birth >= durationFrames
                        || random.Next(100) >= child.Int(AvfxTag.CreateProbability, 100)
                    )
                        continue;
                    ScheduleEmitter(
                        file.Emitters[id],
                        start + birth,
                        durationFrames - birth,
                        depth + 1,
                        new Ancestor(emitter, start, parent),
                        binder,
                        baseTime
                    );
                }
            }
        }

        private void EmitParticles(
            Block emitter,
            Block particle,
            Block link,
            float start,
            float durationFrames,
            Ancestor? parent,
            Block? binder,
            float baseTime
        )
        {
            var firstLayer = particle.Get(AvfxTag.ColorTexture1);
            bool copy =
                firstLayer != null
                && firstLayer.Int(AvfxTag.Enabled, 1) != 0
                && firstLayer.Int(AvfxTag.UseScreenCopy) != 0;
            var texture = copy ? White : ResolveLayer(particle, AvfxTag.ColorTexture1);
            var second = ResolveLayer(particle, AvfxTag.ColorTexture2);
            var third = ResolveLayer(particle, AvfxTag.ColorTexture3);
            var fourth = ResolveLayer(particle, AvfxTag.ColorTexture4);
            var palette = ResolveLayer(particle, AvfxTag.PaletteTexture);
            var reflection = ResolveLayer(particle, AvfxTag.ReflectionTexture);
            var normal = ResolveLayer(particle, AvfxTag.NormalTexture);
            var primarySlot = AvfxTag.ColorTexture1;
            void Promote(ref Pixels? layer, AvfxTag slot)
            {
                if (texture != null || layer == null)
                    return;
                primarySlot = slot;
                texture = layer;
                layer = null;
            }
            Promote(ref second, AvfxTag.ColorTexture2);
            Promote(ref third, AvfxTag.ColorTexture3);
            Promote(ref fourth, AvfxTag.ColorTexture4);
            Vector3[]? injectionMesh = null;
            int modelIndex =
                particle.Get(AvfxTag.Simple)?.Int(AvfxTag.InjectionModelIndex, -1) ?? -1;
            if (
                (uint)modelIndex < file.Models.Count
                && !emissionPoints.TryGetValue(modelIndex, out injectionMesh)
            )
                emissionPoints[modelIndex] = injectionMesh = ReadPoints(
                    file.Models[modelIndex],
                    ref meshBudget
                );
            var distortion = ResolveLayer(particle, AvfxTag.DistortionTexture);
            bool screen = copy || texture == null && distortion != null;
            Mesh? geometry = null;
            if (
                particle.ParticleKind
                is AvfxParticleKind.Model
                    or AvfxParticleKind.LightModel
                    or AvfxParticleKind.ModelSkin
            )
            {
                var modelData = particle.Get(AvfxTag.Data);
                int id = modelData?.ModelIndex ?? -1;
                if ((uint)id < file.Models.Count && !meshes.TryGetValue(id, out geometry))
                    meshes[id] = geometry = ReadMesh(file.Models[id], ref meshBudget);
                if (geometry == null)
                {
                    missing++;
                    return;
                }
            }
            // Empty lists and 0xff mean no texture. Enabled slots can still be
            // color-only. Never replace a referenced but missing texture with white.
            static bool ReferencesTexture(Block? slot)
            {
                if (slot == null || slot.Int(AvfxTag.Enabled, 1) == 0)
                    return false;
                return slot.TextureIndex >= 0 || slot.FirstTextureIndex is < 255;
            }
            bool masked =
                ReferencesTexture(firstLayer)
                || ReferencesTexture(particle.Get(AvfxTag.ColorTexture2))
                || ReferencesTexture(particle.Get(AvfxTag.ColorTexture3))
                || ReferencesTexture(particle.Get(AvfxTag.ColorTexture4));
            if (texture == null && !screen && masked)
            {
                missing++;
                return;
            }
            bool untextured =
                particle.ParticleKind
                is AvfxParticleKind.Line
                    or AvfxParticleKind.Laser
                    or AvfxParticleKind.Polyline
                    or AvfxParticleKind.Polygon
                    or AvfxParticleKind.DecalRing
                    or AvfxParticleKind.Disc;
            if (texture == null && geometry == null && !screen && !untextured)
            {
                missing++;
                return;
            }
            texture ??= White;
            int emitted = 0;
            float delay = Math.Max(0, link.Int(AvfxTag.GenerateDelay));
            for (
                float emissionFrame = delay;
                emissionFrame < durationFrames
                    && owner.sprites.Count < MaxSprites
                    && --remainingWork > 0;
                emissionFrame += Math.Max(
                        1,
                        Vary(emitter, AvfxTag.CreationInterval, emissionFrame, durationFrames)
                    )
            )
            {
                float life =
                    link.Int(AvfxTag.OverrideLife) != 0
                        ? link.Int(AvfxTag.OverrideLifeValue)
                        : particle.Life;
                if (!(life > 0))
                    life = durationFrames - emissionFrame;
                int count = Math.Clamp(
                    (int)(
                        Vary(emitter, AvfxTag.EmitterCreateCount, emissionFrame, 1)
                        * Math.Max(1, link.Int(AvfxTag.LinkCreateCount, 1))
                    ),
                    0,
                    256
                );
                for (int j = 0; j < count && owner.sprites.Count < MaxSprites; j++)
                {
                    if (random.Next(100) >= link.Int(AvfxTag.CreateProbability, 100))
                        continue;
                    float birth =
                        emissionFrame + (link.Int(AvfxTag.GenerateDelayByOne) != 0 ? delay * j : 0);
                    if (birth >= durationFrames)
                        break;

                    var (origin, velocity) = SampleEmission(emitter, emissionFrame, emitted++);
                    var spin = new Vector3(RandomUnit(), RandomUnit(), RandomUnit());
                    float spread =
                        link.Int(AvfxTag.OverrideLife) != 0
                            ? link.Int(AvfxTag.OverrideLifeRandom)
                            : particle.LifeVariation;
                    float lifetime = life + (float.IsFinite(spread) ? spread * RandomUnit() : 0);
                    if (link.Int(AvfxTag.InheritParentLife) != 0)
                        lifetime = Math.Min(lifetime, durationFrames - birth);
                    if (link.Int(AvfxTag.InheritParentVelocity) != 0)
                        velocity +=
                            emitter.XYZ(AvfxTag.Position, birth + .5f)
                            - emitter.XYZ(AvfxTag.Position, birth - .5f);
                    var loopEnd = particle.Int(AvfxTag.LoopEnd);
                    float hold =
                        loopEnd > particle.Int(AvfxTag.LoopPointStart) && loopEnd <= lifetime
                            ? Math.Clamp(sustainFrames - start - birth - loopEnd, 0, 3500)
                            : 0;
                    owner.sprites.Add(
                        new Sprite(
                            Emitter: emitter,
                            Particle: particle,
                            Link: link,
                            Texture: texture,
                            Start: start,
                            Born: start + birth,
                            Life: Math.Clamp(lifetime, 1, MaxLifetimeFrames),
                            Origin: origin,
                            Velocity: velocity,
                            Spin: spin,
                            Geometry: geometry,
                            Parent: parent,
                            Binder: binder,
                            BaseTime: baseTime,
                            Distortion: distortion,
                            Screen: screen,
                            Second: second,
                            PrimarySlot: primarySlot,
                            Third: third,
                            Fourth: fourth,
                            Palette: palette,
                            Reflection: reflection,
                            Normal: normal,
                            Hold: hold,
                            Injection: injectionMesh
                        )
                    );
                }
            }
        }

        private (Vector3 Origin, Vector3 Velocity) SampleEmission(
            Block emitter,
            float emissionFrame,
            int ordinal
        )
        {
            var velocity = new Vector3(
                emitter.Value(AvfxTag.RandomVelocityX, emissionFrame) * RandomUnit(),
                emitter.Value(AvfxTag.RandomVelocityY, emissionFrame) * RandomUnit(),
                emitter.Value(AvfxTag.RandomVelocityZ, emissionFrame) * RandomUnit()
            );
            Vector3 origin = default;
            if (emitter.Get(AvfxTag.Data) is { } shape)
            {
                float Sample(AvfxTag key) =>
                    shape.Value(key, emissionFrame)
                    + shape.Value(key.WithSuffix(AvfxTag.RandomSuffix), emissionFrame)
                        * RandomUnit();
                var orientation = Rotation(
                    new(Sample(AvfxTag.AngleX), Sample(AvfxTag.AngleY), Sample(AvfxTag.AngleZ)),
                    shape.Int(AvfxTag.EmitterRotationOrder)
                );
                var method = (AvfxGeneration)shape.Int(AvfxTag.GenerateMethodType);
                bool ordered = (method & AvfxGeneration.Ordered) != 0,
                    onSurface = (method & AvfxGeneration.OnSurface) != 0,
                    excludePoles = (method & AvfxGeneration.ExcludePoles) != 0;
                int columns = Math.Clamp(shape.Int(AvfxTag.DivideX), 1, 1024),
                    rows = Math.Clamp(shape.Int(AvfxTag.DivideY), 1, 1024);
                int point = ordered ? ordinal % (columns * rows) : random.Next(columns * rows);
                float azimuth =
                    shape.Get(AvfxTag.DivideX) != null
                        ? MathF.Tau * (point % columns) / columns
                        : random.NextSingle() * MathF.Tau;
                float row =
                    shape.Get(AvfxTag.DivideY) == null ? random.NextSingle()
                    : excludePoles ? (1 + point / columns) / (rows + 1f)
                    : rows == 1 ? .5f
                    : (point / columns) / (rows - 1f);
                var radial = new Vector3(MathF.Cos(azimuth), 0, MathF.Sin(azimuth));
                var direction = Vector3.UnitY;
                switch (emitter.EmitterKind)
                {
                    case AvfxEmitterKind.Cone:
                    case AvfxEmitterKind.ConeModel:
                        float outer =
                            shape.Get(AvfxTag.OuterSize) == null
                                ? Sample(AvfxTag.Radius)
                                : Sample(AvfxTag.OuterSize);
                        float inner = Sample(AvfxTag.InnerSize);
                        origin =
                            radial
                            * (
                                emitter.EmitterKind == AvfxEmitterKind.ConeModel
                                    ? outer
                                    : MathF.Sqrt(
                                        float.Lerp(
                                            inner * inner,
                                            outer * outer,
                                            random.NextSingle()
                                        )
                                    )
                            );
                        float cone = Sample(AvfxTag.InjectionAngle);
                        direction = radial * MathF.Sin(cone) + Vector3.UnitY * MathF.Cos(cone);
                        break;
                    case AvfxEmitterKind.SphereModel:
                        float y =
                            shape.Get(AvfxTag.DivideY) == null
                                ? 2 * row - 1
                                : MathF.Cos(row * MathF.PI);
                        direction = radial * MathF.Sqrt(1 - y * y) + Vector3.UnitY * y;
                        origin = direction * Sample(AvfxTag.SphereRadius);
                        break;
                    case AvfxEmitterKind.CylinderModel:
                        direction = radial;
                        origin =
                            direction * Sample(AvfxTag.Radius)
                            + Vector3.UnitY
                                * ((row - .5f) * shape.Value(AvfxTag.Length, emissionFrame));
                        break;
                    case AvfxEmitterKind.Model:
                        int id = shape.Int(AvfxTag.ModelIndex, -1);
                        if ((uint)id >= file.Models.Count)
                            break;
                        if (!meshes.TryGetValue(id, out var source))
                            meshes[id] = source = ReadMesh(file.Models[id], ref meshBudget);
                        if (source != null)
                        {
                            origin = source
                                .Vertices[
                                    ordered
                                        ? ordinal % source.Vertices.Length
                                        : random.Next(source.Vertices.Length)
                                ]
                                .Position;
                            if (origin.LengthSquared() > 1e-9f)
                                direction = Vector3.Normalize(origin);
                        }
                        break;
                }
                if (
                    (int)emitter.EmitterKind >= (int)AvfxEmitterKind.ConeModel
                    && !onSurface
                    && shape.Get(AvfxTag.GenerateMethodType) != null
                )
                    origin = default;
                origin = Vector3.TransformNormal(origin, orientation);
                var injection = Rotation(
                    new(
                        Vary(emitter, AvfxTag.InjectionAngleX, emissionFrame),
                        Vary(emitter, AvfxTag.InjectionAngleY, emissionFrame),
                        Vary(emitter, AvfxTag.InjectionAngleZ, emissionFrame)
                    ),
                    emitter.Int(AvfxTag.EmitterRotationOrder)
                );
                velocity +=
                    Vector3.TransformNormal(direction, orientation * injection)
                    * Sample(AvfxTag.InjectionSpeed);
            }

            return (origin, velocity);
        }
    }
}
