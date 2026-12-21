#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using SaintCoinach.Inspection;
using Block = SaintCoinach.Inspection.AvfxBlock;

namespace SaintCoinach.Graphics.Effect;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Effect
{
    private static Matrix4x4 BillboardOrientation(
        Matrix4x4 camera,
        AvfxOrientation basis,
        Vector3 anchor,
        Vector3? eye
    )
    {
        var screen = Matrix4x4.Transpose(camera);
        bool upright =
            basis
            is AvfxOrientation.UprightCamera
                or AvfxOrientation.UprightScreen
                or AvfxOrientation.UprightParent;
        if (!upright && basis != AvfxOrientation.Camera)
            return screen;
        var forward =
            basis is AvfxOrientation.Camera or AvfxOrientation.UprightCamera && eye.HasValue
                ? eye.Value - anchor
                : Vector3.TransformNormal(Vector3.UnitZ, screen);
        if (forward.LengthSquared() < 1e-9f)
            return screen;
        forward = Vector3.Normalize(forward);
        var up = upright ? Vector3.UnitY : Vector3.TransformNormal(Vector3.UnitY, screen);
        var across = Vector3.Cross(up, forward);
        if (across.LengthSquared() < 1e-9f)
            return Facing(camera, upright, up);
        across = Vector3.Normalize(across);
        if (upright)
            forward = Vector3.Cross(across, up);
        else
            up = Vector3.Cross(forward, across);
        return new(
            across.X,
            across.Y,
            across.Z,
            0,
            up.X,
            up.Y,
            up.Z,
            0,
            forward.X,
            forward.Y,
            forward.Z,
            0,
            0,
            0,
            0,
            1
        );
    }

    static Matrix4x4 Rotation(Vector3 angles, int order)
    {
        var rotateX = Matrix4x4.CreateRotationX(angles.X);
        var rotateY = Matrix4x4.CreateRotationY(angles.Y);
        var rotateZ = Matrix4x4.CreateRotationZ(angles.Z);
        return order switch
        {
            1 => rotateY * rotateZ * rotateX,
            2 => rotateZ * rotateX * rotateY,
            3 => rotateX * rotateZ * rotateY,
            4 => rotateY * rotateX * rotateZ,
            5 => rotateZ * rotateY * rotateX,
            _ => rotateX * rotateY * rotateZ,
        };
    }

    static Matrix4x4 Compose(Vector3 scale, Matrix4x4 rotation, Vector3 position, int order)
    {
        var scaling = Matrix4x4.CreateScale(scale);
        var translation = Matrix4x4.CreateTranslation(position);
        return order switch
        {
            1 => translation * scaling * rotation,
            2 => rotation * translation * scaling,
            3 => translation * rotation * scaling,
            4 => scaling * translation * rotation,
            5 => rotation * scaling * translation,
            _ => scaling * rotation * translation,
        };
    }

    static Matrix4x4 Transform(Block block, float frame) =>
        Compose(
            block.XYZ(AvfxTag.Scale, frame, 1),
            Rotation(block.XYZ(AvfxTag.Rotation, frame), block.Int(AvfxTag.EmitterRotationOrder)),
            block.XYZ(AvfxTag.Position, frame),
            block.Int(AvfxTag.CoordinateOrder)
        );

    static Matrix4x4 ParentTransform(Sprite sprite, float time, Matrix4x4 camera)
    {
        var link = sprite.Link;
        int mode = link.Int(AvfxTag.ParentInfluenceCoord, 2);
        if (mode == 6)
            return Matrix4x4.Identity;
        float birthFrame = sprite.Born - sprite.Start;
        var emitter = sprite.Emitter;
        var inherited =
            sprite.Parent?.At(sprite.Born + (mode is 0 or 3 or 5 ? 0 : time)) ?? Matrix4x4.Identity;
        bool initial = mode is 0 or 3 or 5;
        bool custom = mode is 1 or 7;
        float SampleFrame(AvfxTag key) =>
            initial || custom && link.Int(key, key == AvfxTag.InfluenceCoordPos ? 1 : 0) == 0
                ? birthFrame
                : birthFrame + time;
        var scale =
            mode == 0
                ? Vector3.One
                : emitter.XYZ(AvfxTag.Scale, SampleFrame(AvfxTag.InfluenceCoordScale), 1);
        var rotation =
            mode == 0
                ? Matrix4x4.Identity
                : Rotation(
                    emitter.XYZ(AvfxTag.Rotation, SampleFrame(AvfxTag.InfluenceCoordRot)),
                    emitter.Int(AvfxTag.EmitterRotationOrder)
                );
        var position = mode is 4 or 5 or 7
            ? Vector3.Zero
            : emitter.XYZ(AvfxTag.Position, SampleFrame(AvfxTag.InfluenceCoordPos));
        var matrix =
            Compose(scale, rotation, position, emitter.Int(AvfxTag.CoordinateOrder)) * inherited;
        var basis = emitter.Orientation(AvfxOrientation.Unspecified);
        if (
            mode != 0
            && basis
                is AvfxOrientation.UprightScreen
                    or AvfxOrientation.Screen
                    or AvfxOrientation.Camera
                    or AvfxOrientation.UprightCamera
                    or AvfxOrientation.UprightParent
            && Matrix4x4.Decompose(matrix, out var size, out _, out _)
        )
            return Matrix4x4.CreateScale(size)
                * rotation
                * Facing(
                    camera,
                    basis
                        is AvfxOrientation.UprightScreen
                            or AvfxOrientation.UprightCamera
                            or AvfxOrientation.UprightParent,
                    Vector3.UnitY
                )
                * Matrix4x4.CreateTranslation(matrix.Translation);
        return matrix;
    }

    // Particle curves start at birth. Emitter curves use the parent timeline.
    // Apply attachment and scene transforms only after evaluating local motion.
    Matrix4x4 Pose(
        Sprite sprite,
        float particleFrame,
        Matrix4x4 camera,
        EffectPlacement? placement = null,
        EffectPose? actor = null,
        Vector3? eye = null
    )
    {
        var particle = sprite.Particle;
        float emitterFrame = particleFrame + sprite.Born - sprite.Start;
        var root = Attachment(
            sprite,
            particleFrame + sprite.Born - sprite.BaseTime,
            camera,
            placement,
            actor
        );
        var parent = ParentTransform(sprite, particleFrame, camera) * Revision * root;
        float age = particleFrame + Math.Max(0, sprite.Link.Int(AvfxTag.StartFrame));
        // The neutral AVFX air-resistance curve is one (retain velocity).
        float retention =
            sprite.Emitter.Value(AvfxTag.AirResistance, emitterFrame, 1)
                * particle.Value(AvfxTag.AirResistance, age, 1)
            + sprite.Spin.X
                * (
                    sprite.Emitter.Value(AvfxTag.AirResistanceRandom, emitterFrame)
                    + particle.Value(AvfxTag.AirResistanceRandom, age)
                );
        float drag = -MathF.Log(Math.Clamp(retention, .001f, 1));
        float travel = drag < .00001f ? age : (1 - MathF.Exp(-drag * age)) / drag;
        var pos =
            sprite.Origin
            + particle.XYZ(AvfxTag.Position, age, 0, sprite.Spin)
            + travel * sprite.Velocity;
        float gravity =
            sprite.Emitter.Value(AvfxTag.Gravity, emitterFrame)
            + particle.Value(AvfxTag.Gravity, age)
            + sprite.Spin.Y
                * (
                    sprite.Emitter.Value(AvfxTag.GravityRandom, emitterFrame)
                    + particle.Value(AvfxTag.GravityRandom, age)
                );
        pos.Y -= gravity * (drag < .00001f ? age * age * .5f : (age - travel) / drag);
        particleFrame = age;
        var angles =
            particle.XYZ(
                AvfxTag.Rotation,
                particleFrame,
                0,
                new(sprite.Spin.Z, sprite.Spin.X, sprite.Spin.Y)
            )
            + new Vector3(
                particle.Value(AvfxTag.RotationVelocityX, particleFrame),
                particle.Value(AvfxTag.RotationVelocityY, particleFrame),
                particle.Value(AvfxTag.RotationVelocityZ, particleFrame)
            ) * particleFrame;
        angles +=
            new Vector3(
                particle.Value(AvfxTag.RandomRotationVelocityX, particleFrame),
                particle.Value(AvfxTag.RandomRotationVelocityY, particleFrame),
                particle.Value(AvfxTag.RandomRotationVelocityZ, particleFrame)
            )
            * sprite.Spin
            * particleFrame;
        var scale = particle.XYZ(
            AvfxTag.Scale,
            particleFrame,
            1,
            new(sprite.Spin.Y, sprite.Spin.Z, sprite.Spin.X)
        );
        var basis = particle.Orientation(AvfxOrientation.FixedZ);
        var rotation = Rotation(angles, particle.Int(AvfxTag.ParticleRotationOrder));
        // Fixed cards span the two axes perpendicular to their base. Scale in
        // that plane, but leave the origin in the authored coordinate system.
        if (
            sprite.Geometry == null
            && particle.ParticleKind is AvfxParticleKind.Powder or AvfxParticleKind.Decal
        )
        {
            var world =
                Compose(scale, rotation, pos, particle.Int(AvfxTag.CoordinateOrder)) * parent;
            var anchor = world.Translation;
            if (
                particle.ParticleKind == AvfxParticleKind.Decal
                && basis
                    is AvfxOrientation.FixedX
                        or AvfxOrientation.FixedY
                        or AvfxOrientation.FixedZ
                        or AvfxOrientation.Unspecified
            )
                basis = AvfxOrientation.FixedY;
            else if (basis == AvfxOrientation.Unspecified)
                basis = AvfxOrientation.Screen;
            if (basis is AvfxOrientation.FixedX or AvfxOrientation.FixedY or AvfxOrientation.FixedZ)
            {
                var plane = basis switch
                {
                    AvfxOrientation.FixedX => Matrix4x4.CreateRotationY(-MathF.PI / 2),
                    AvfxOrientation.FixedY => Matrix4x4.CreateRotationX(MathF.PI / 2),
                    _ => Matrix4x4.Identity,
                };
                return plane * world;
            }
            var scaled =
                scale
                * new Vector3(
                    Vector3.TransformNormal(Vector3.UnitX, parent).Length(),
                    Vector3.TransformNormal(Vector3.UnitY, parent).Length(),
                    Vector3.TransformNormal(Vector3.UnitZ, parent).Length()
                );
            var facing =
                Matrix4x4.CreateRotationZ(angles.Z)
                * BillboardOrientation(camera, basis, anchor, eye);
            return Matrix4x4.CreateScale(scaled) * facing * Matrix4x4.CreateTranslation(anchor);
        }
        bool card =
            sprite.Geometry == null
            && particle.ParticleKind
                is not (
                    AvfxParticleKind.Decal
                    or AvfxParticleKind.DecalRing
                    or AvfxParticleKind.Disc
                );
        if (
            basis
            is AvfxOrientation.UprightScreen
                or AvfxOrientation.Screen
                or AvfxOrientation.Camera
                or AvfxOrientation.ProjectedVelocity
                or AvfxOrientation.UprightCamera
                or AvfxOrientation.UprightParent
        )
        {
            // Resolve the origin in emitter space before changing the facing.
            // Applying the parent rotation afterwards would turn the card twice.
            var anchor = Vector3.Transform(
                Compose(scale, rotation, pos, particle.Int(AvfxTag.CoordinateOrder)).Translation,
                parent
            );
            var axisX = Vector3.TransformNormal(Vector3.UnitX, parent);
            var axisY = Vector3.TransformNormal(Vector3.UnitY, parent);
            var axisZ = Vector3.TransformNormal(Vector3.UnitZ, parent);
            var up = basis == AvfxOrientation.UprightParent ? axisY : Vector3.UnitY;
            if (basis == AvfxOrientation.ProjectedVelocity)
            {
                up = Vector3.TransformNormal(
                    sprite.Velocity
                        + particle.XYZ(AvfxTag.Position, particleFrame + .5f)
                        - particle.XYZ(AvfxTag.Position, particleFrame - .5f),
                    parent
                );
                var view = Vector3.TransformNormal(Vector3.UnitZ, Matrix4x4.Transpose(camera));
                up -= view * Vector3.Dot(up, view);
            }
            var facing = basis is AvfxOrientation.ProjectedVelocity or AvfxOrientation.UprightParent
                ? Facing(camera, true, up)
                : BillboardOrientation(camera, basis, anchor, eye);
            return Matrix4x4.CreateScale(
                    scale * new Vector3(axisX.Length(), axisY.Length(), axisZ.Length())
                )
                * (
                    card && basis is AvfxOrientation.Screen or AvfxOrientation.Camera
                        ? Matrix4x4.CreateRotationZ(angles.Z)
                        : rotation
                )
                * facing
                * Matrix4x4.CreateTranslation(anchor);
        }
        if (basis == AvfxOrientation.Velocity)
        {
            var velocity =
                sprite.Velocity
                + particle.XYZ(AvfxTag.Position, particleFrame + .5f)
                - particle.XYZ(AvfxTag.Position, particleFrame - .5f);
            if (velocity.LengthSquared() > 1e-9f)
                rotation *= Facing(Matrix4x4.Identity, true, velocity);
        }
        if (card && basis == AvfxOrientation.FixedY)
            rotation = Matrix4x4.CreateRotationX(MathF.PI / 2) * rotation;
        if (card && basis == AvfxOrientation.FixedX)
            rotation = Matrix4x4.CreateRotationY(MathF.PI / 2) * rotation;
        return Compose(scale, rotation, pos, particle.Int(AvfxTag.CoordinateOrder)) * parent;
    }

    void InitializeBounds()
    {
        if (sprites.Count == 0)
        {
            Stage.FrameEffect(Vector3.Zero, 2);
            return;
        }
        var min = new Vector3(float.MaxValue);
        var max = -min;
        foreach (var sprite in sprites.Take(1024))
            for (int i = 0; i < 3; i++)
            {
                float frame = sprite.Life * i * .45f;
                var matrix = Pose(sprite, frame, Matrix4x4.Identity);
                float radius =
                    sprite.Geometry?.Radius
                    ?? Math.Max(
                        .6f,
                        sprite.Particle.Get(AvfxTag.Data)?.Value(AvfxTag.RadiusBegin, frame) ?? 0
                    );
                if (
                    sprite.Particle.ParticleKind
                    is AvfxParticleKind.Line
                        or AvfxParticleKind.Laser
                        or AvfxParticleKind.Polyline
                )
                    radius = Math.Max(
                        radius,
                        Math.Abs(
                            sprite.Particle.Get(AvfxTag.Data)?.Value(AvfxTag.Length, frame) ?? 1
                        )
                    );
                float extent =
                    radius
                    * Math.Max(
                        Vector3.TransformNormal(Vector3.UnitX, matrix).Length(),
                        Math.Max(
                            Vector3.TransformNormal(Vector3.UnitY, matrix).Length(),
                            Vector3.TransformNormal(Vector3.UnitZ, matrix).Length()
                        )
                    );
                if (!float.IsFinite(extent + matrix.Translation.Length()) || extent > 100000)
                    continue;
                min = Vector3.Min(min, matrix.Translation - new Vector3(extent));
                max = Vector3.Max(max, matrix.Translation + new Vector3(extent));
            }
        if (max.X < min.X)
            throw new InvalidDataException("Invalid particle bounds");
        Stage.FrameEffect(
            (max + min) / 2,
            Math.Max(.1f, Math.Max(max.X - min.X, Math.Max(max.Y - min.Y, max.Z - min.Z)))
        );
    }
}
