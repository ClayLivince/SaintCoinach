#nullable enable
using System.Collections.Generic;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

internal sealed partial class Havok
{
    // Member names belong to the tagfile schema. Resolve them once when decoding each
    // column. Only the inspector needs to retain arbitrary fields from unknown classes.
    static Node CreateNode(string type) =>
        type switch
        {
            "hkaAnimationContainer" => new AnimationContainer(),
            "hkaSkeleton" => new Skeleton(),
            "hkaAnimationBinding" => new Binding(),
            "hkaSplineCompressedAnimation" => new Compressed(),
            "hkaInterleavedUncompressedAnimation" => new Interleaved(),

            _ => new Node(type),
        };

    internal class Node(string type)
    {
        #region Properties
        public string Type => type;
        public string Name { get; private set; } = "";
        public List<AssetNode>? Fields { get; private set; }
        #endregion

        internal void Set(string key, object value, bool inspect)
        {
            if (inspect)
                (Fields ??= []).Add(Field(key, value));
            if (key == "name" && value is string name)
                Name = name;
            else
                Decode(key, value);
        }

        protected virtual void Decode(string key, object value) { }

        public AssetNode Tree(string prefix) => new(prefix + Type, () => Fields ?? []);
    }

    internal sealed class AnimationContainer() : Node("hkaAnimationContainer")
    {
        #region Properties
        public int[] Skeletons { get; private set; } = [];
        public int[] Bindings { get; private set; } = [];
        public int[] Animations { get; private set; } = [];
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("skeletons", int[] field):
                    Skeletons = field;
                    break;
                case ("bindings", int[] field):
                    Bindings = field;
                    break;
                case ("animations", int[] field):
                    Animations = field;
                    break;
            }
        }
    }

    internal sealed class Skeleton() : Node("hkaSkeleton")
    {
        #region Properties
        public int[] ParentIndices { get; private set; } = [];
        public Node[] Bones { get; private set; } = [];
        public float[][] ReferencePose { get; private set; } = [];
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("parentIndices", int[] field):
                    ParentIndices = field;
                    break;
                case ("bones", Node[] field):
                    Bones = field;
                    break;
                case ("referencePose", float[][] field):
                    ReferencePose = field;
                    break;
            }
        }
    }

    internal sealed class Binding() : Node("hkaAnimationBinding")
    {
        #region Properties
        public string OriginalSkeletonName { get; private set; } = "";
        public int BlendHint { get; private set; }
        public int[] TransformTrackToBoneIndices { get; private set; } = [];
        public int AnimationId { get; private set; }
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("originalSkeletonName", string field):
                    OriginalSkeletonName = field;
                    break;
                case ("blendHint", int field):
                    BlendHint = field;
                    break;
                case ("transformTrackToBoneIndices", int[] field):
                    TransformTrackToBoneIndices = field;
                    break;
                case ("animation", int field):
                    AnimationId = field;
                    break;
            }
        }
    }

    internal abstract class Animation(string type) : Node(type)
    {
        #region Properties
        public int NumberOfTransformTracks { get; private set; }
        public int NumberOfFloatTracks { get; private set; }
        public float Duration { get; private set; }
        public int NumFrames { get; private set; }
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("numberOfTransformTracks", int field):
                    NumberOfTransformTracks = field;
                    break;
                case ("numberOfFloatTracks", int field):
                    NumberOfFloatTracks = field;
                    break;
                case ("duration", float field):
                    Duration = field;
                    break;
                case ("numFrames", int field):
                    NumFrames = field;
                    break;
            }
        }
    }

    internal sealed class Compressed() : Animation("hkaSplineCompressedAnimation")
    {
        #region Properties
        public int MaxFramesPerBlock { get; private set; }
        public int[] BlockOffsets { get; private set; } = [];
        public int[] FloatBlockOffsets { get; private set; } = [];
        public float FrameDuration { get; private set; }
        public byte[] Data { get; private set; } = [];
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("maxFramesPerBlock", int field):
                    MaxFramesPerBlock = field;
                    break;
                case ("blockOffsets", int[] field):
                    BlockOffsets = field;
                    break;
                case ("floatBlockOffsets", int[] field):
                    FloatBlockOffsets = field;
                    break;
                case ("frameDuration", float field):
                    FrameDuration = field;
                    break;
                case ("data", byte[] field):
                    Data = field;
                    break;
                default:
                    base.Decode(key, value);
                    break;
            }
        }
    }

    internal sealed class Interleaved() : Animation("hkaInterleavedUncompressedAnimation")
    {
        #region Properties
        public float[][] Transforms { get; private set; } = [];
        #endregion

        protected override void Decode(string key, object value)
        {
            switch (key, value)
            {
                case ("transforms", float[][] field):
                    Transforms = field;
                    break;
                default:
                    base.Decode(key, value);
                    break;
            }
        }
    }
}
