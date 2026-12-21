#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Ex;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using LayoutVector = System.Numerics.Vector2;

namespace SaintCoinach.Graphics.Preview;

public sealed record UldElement(
    string Path,
    UldNode Node,
    Matrix3x2 Transform,
    LayoutVector Size,
    float Opacity,
    Pixels? Image,
    int TextureScale,
    string? Text,
    uint TextColor
)
{
    public (Pixels? Image, int Scale)[]? GridCells { get; init; }

    public override string ToString() =>
        $"{Path}   {Node.Payload?.GetType().Name ?? nameof(UldNode)}";
}

public sealed record UldLayout(UldElement[] Elements, string[] MissingTextures)
{
    // Resolve static widget instances only. Live values and timeline states belong to the game.
    public static UldLayout Build(
        UldFile document,
        UldPage[] pages,
        IO.PackCollection packs,
        ExCollection game,
        CancellationToken token
    )
    {
        var textures = new Dictionary<uint, (Pixels Image, int Scale)>();
        var missing = new HashSet<string>();
        var slices = new Dictionary<(uint Group, uint Part), (Pixels Image, int Scale)>();
        long pixelBudget = 48L * 1024 * 1024;
        foreach (var page in pages)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (pixelBudget <= 0)
                    throw new InvalidDataException();
                var texture = page.LoadTexture(packs, token);
                pixelBudget -= (long)texture.Image.Width * texture.Image.Height;
                textures[page.Id] = (texture.Image, texture.Scale);
            }
            catch (Exception error)
                when (error is not (OperationCanceledException or OutOfMemoryException))
            {
                missing.Add(page.Path);
            }
        }
        var components = document.Components.ToDictionary(component => component.Id);
        var lists = document.PartLists.ToDictionary(list => list.Id);
        var elements = new List<UldElement>();
        int remainingNodes = 20000;

        (Pixels? Image, int Scale) ResolvePart(uint group, uint index)
        {
            if (slices.TryGetValue((group, index), out var cached))
                return cached;
            if (!lists.TryGetValue(group, out var list) || index >= list.Parts.Length)
                return (null, 1);
            var part = list.Parts[index];
            if (!textures.TryGetValue(part.Texture, out var texture))
                return (null, 1);
            int scale = texture.Scale;
            var slice = new UldSlice(
                group,
                (int)index,
                part.X * scale,
                part.Y * scale,
                part.Width * scale,
                part.Height * scale
            );
            if (!slice.Fits(texture.Image) || (pixelBudget -= (long)slice.W * slice.H) < 0)
                return (null, 1);
            return slices[(group, index)] = (slice.Crop(texture.Image), scale);
        }

        void AddTree(
            UldNode[] nodes,
            Matrix3x2 parent,
            float opacity,
            string prefix,
            LayoutVector? instanceSize,
            int depth
        )
        {
            if (nodes.Length == 0 || depth > 64)
                return;
            var children = nodes.ToLookup(node => node.Parent);
            var byId = nodes.ToDictionary(node => node.Id);
            void Visit(
                UldNode node,
                Matrix3x2 inherited,
                float inheritedAlpha,
                string path,
                LayoutVector parentSize,
                LayoutVector resize,
                int level
            )
            {
                token.ThrowIfCancellationRequested();
                if (--remainingNodes < 0 || level > 64)
                    throw new InvalidDataException("Excessive ULD nesting or node count");
                if (!node.Flags.HasFlag(UldFlags.Visible) || node.Alpha == 0)
                    return;
                var position = new LayoutVector(node.X, node.Y);
                var original = new LayoutVector(node.Width, node.Height);
                var size = original;
                if (node.Parent == 0 && instanceSize.HasValue)
                    size = instanceSize.Value;
                else if (node.Parent != 0 && node.Flags.HasFlag(UldFlags.Fill))
                {
                    size = parentSize;
                    position = LayoutVector.Zero;
                }
                else
                {
                    if (node.Flags.HasFlag(UldFlags.Right))
                    {
                        if (node.Flags.HasFlag(UldFlags.Left))
                            size.X += resize.X;
                        else
                            position.X += resize.X;
                    }
                    if (node.Flags.HasFlag(UldFlags.Bottom))
                    {
                        if (node.Flags.HasFlag(UldFlags.Top))
                            size.Y += resize.Y;
                        else
                            position.Y += resize.Y;
                    }
                }
                size = LayoutVector.Max(size, LayoutVector.Zero);
                var origin = new LayoutVector(node.OriginX, node.OriginY);
                var transform =
                    Matrix3x2.CreateScale(node.ScaleX, node.ScaleY, origin)
                    * Matrix3x2.CreateRotation(node.Rotation, origin)
                    * Matrix3x2.CreateTranslation(position)
                    * inherited;
                float alpha = inheritedAlpha * node.Alpha / 255f;
                string id = $"{path}/{node.Id}";
                var (image, scale) = node.Payload switch
                {
                    UldImage sprite => ResolvePart(sprite.Parts, sprite.Part),
                    UldNineGrid grid => ResolvePart(grid.Parts, grid.Part),
                    UldCounter counter => ResolvePart(counter.Parts, counter.Part),
                    _ => (null, 1),
                };
                string? label = null;
                uint color = 0xffffffff;
                if (node.Payload is UldText { TextId: > 0, Sheet: 0 } text)
                {
                    try
                    {
                        label = game.GetSheet<Xiv.Addon>()
                            .GetOrDefault((int)text.TextId)
                            ?.Text.ToString();
                        if (game.GetSheet<Xiv.UIColor>().GetOrDefault((int)text.Color) is { } row)
                            color = unchecked((uint)row.Dark.ToArgb());
                    }
                    catch (Exception error)
                        when (error is not (OperationCanceledException or OutOfMemoryException))
                    {
                        // Some clients have texture assets without matching text/color sheets.
                    }
                }
                int before = elements.Count;
                if (
                    image != null
                    || !string.IsNullOrWhiteSpace(label)
                    || node.Payload is UldInstance
                )
                {
                    var element = new UldElement(
                        id,
                        node,
                        transform,
                        size,
                        alpha,
                        image,
                        scale,
                        label,
                        color
                    );
                    if (node.Payload is UldNineGrid { PartsType: 1 } composed)
                    {
                        // Composed grids reference nine consecutive slices, possibly on different pages.
                        var cells = Enumerable
                            .Range(0, 9)
                            .Select(index =>
                                ResolvePart(composed.Parts, checked(composed.Part + (uint)index))
                            )
                            .ToArray();
                        element = element with { GridCells = cells };
                    }
                    elements.Add(element);
                }
                if (
                    node.Payload is UldInstance instance
                    && components.TryGetValue((uint)instance.Component, out var component)
                )
                    AddTree(
                        component.Nodes,
                        transform,
                        alpha,
                        id + "#" + component.Id,
                        size,
                        level + 1
                    );

                // The first child is the back layer. Its Next link points towards the foreground.
                var siblings = children[(int)node.Id];
                if (siblings.Any())
                {
                    var visited = new HashSet<uint>();
                    int next = node.Child;
                    while (
                        next > 0
                        && byId.TryGetValue((uint)next, out var child)
                        && child.Parent == node.Id
                        && visited.Add(child.Id)
                    )
                    {
                        Visit(child, transform, alpha, id, size, size - original, level + 1);
                        next = child.Next;
                    }
                    foreach (var remaining in siblings.Reverse())
                        if (!visited.Contains(remaining.Id))
                            Visit(
                                remaining,
                                transform,
                                alpha,
                                id,
                                size,
                                size - original,
                                level + 1
                            );
                }
                // A runtime-only instance has no drawable descendants to select or export.
                if (node.Payload is UldInstance && elements.Count == before + 1)
                    elements.RemoveAt(before);
            }
            foreach (var root in children[0])
                Visit(root, parent, opacity, prefix, LayoutVector.Zero, LayoutVector.Zero, depth);
        }

        foreach (var widget in document.Widgets)
            AddTree(
                widget.Nodes,
                Matrix3x2.CreateTranslation(widget.X, widget.Y),
                1,
                $"#{widget.Id}",
                null,
                0
            );
        return new(elements.ToArray(), missing.ToArray());
    }
}
