using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics
{
    public class Territory
    {
        #region Properties
        internal Xiv.SheetCatalog Tables { get; }
        public IO.PackCollection Packs { get; private set; }
        public TerritoryParts.Terrain Terrain { get; private set; }
        public Inspection.InstanceEnvironment Instances { get; } = new();
        public Inspection.AmbFile Ambient { get; private set; }
        public Inspection.EnvironmentFile Environment { get; private set; }
        public Inspection.EnvironmentFile SoundEnvironment { get; private set; }
        public Inspection.WaterSettings Underwater { get; private set; }
        public string BasePath { get; private set; }
        public string Name { get; private set; }
        public Lgb.LgbFile[] LgbFiles { get; private set; }
        #endregion

        // Partial distributions may ship level scenes without matching TerritoryType rows.
        public static IEnumerable<string> DiscoverLevels(
            IO.Pack pack,
            System.Threading.CancellationToken token
        )
        {
            foreach (var file in pack)
            {
                token.ThrowIfCancellationRequested();
                if (file is not IO.FileDefault asset || asset.CommonHeader.Length < 48)
                    continue;
                byte[] data;
                try
                {
                    data = asset.ReadPrefix(4096);
                }
                catch (Exception e)
                    when (e is System.IO.IOException or System.IO.InvalidDataException)
                {
                    continue;
                }
                foreach (var path in LayerPaths(data))
                {
                    if (
                        path.StartsWith("bg/", StringComparison.Ordinal)
                        && path.EndsWith("/level/bg.lgb", StringComparison.Ordinal)
                        && pack.FileExists(path)
                    )
                    {
                        yield return path.Substring(3);
                        break;
                    }
                }
            }
        }

        private static IEnumerable<string> LayerPaths(byte[] data)
        {
            if (!data.AsSpan().StartsWith("LVB1"u8))
                yield break;
            int body;
            try
            {
                body = new Inspection.AssetBuffer(data).LayerSection().Body;
            }
            catch (System.IO.InvalidDataException)
            {
                yield break;
            }
            long table = body + (long)BitConverter.ToUInt32(data, body + 20);
            uint count = BitConverter.ToUInt32(data, body + 24);
            if (table + 4L * count > data.Length)
                yield break;
            for (int i = 0; i < count; i++)
            {
                long start = table + BitConverter.ToUInt32(data, (int)table + 4 * i);
                if (start >= data.Length)
                    continue;
                int end = Array.IndexOf(data, (byte)0, (int)start);
                if (end < 0)
                    continue;
                var path = Encoding.ASCII.GetString(data, (int)start, end - (int)start);
                if (path.EndsWith(".lgb", StringComparison.OrdinalIgnoreCase))
                    yield return path;
            }
        }

        #region Constructor
        public Territory(Xiv.TerritoryType type)
            : this(
                type.GameData.Packs,
                type.Name.ToString(),
                type.Bg.ToString(),
                type.GameData.Tables
            ) { }

        /// <param name="levelPath">Not including bg/</param>
        public Territory(
            IO.PackCollection packs,
            string name,
            string levelPath,
            Xiv.SheetCatalog tables = null
        )
        {
            this.Packs = packs;
            Tables = tables;
            this.Name = name;
            this.BasePath = Root(levelPath);

            Build();
        }
        #endregion

        #region Build
        public static bool IsLevel(string path) =>
            path.Contains("/level/", StringComparison.Ordinal);

        static string Root(string path) =>
            "bg/" + path[..(path.IndexOf("/level/", StringComparison.Ordinal) + 1)];

        static readonly string[] Layers =
        {
            "level/bg.lgb",
            "level/planmap.lgb",
            "level/planevent.lgb",
        };
        const string TerrainFile = "bgplate/terrain.tera";

        public static bool IsInstalled(IO.PackCollection packs, string path)
        {
            if (!IsLevel(path))
                return false;
            var root = Root(path);
            if (
                packs.FileExists(root + TerrainFile)
                || Layers.Any(layer => packs.FileExists(root + layer))
            )
                return true;
            var zone = root.TrimEnd('/').Split('/').Last();
            return packs.FileExists(root + "level/" + zone + ".lvb")
                && new Territory(packs, zone, path).LgbFiles.Length > 0;
        }

        private void Build()
        {
            var terrainPath = BasePath + TerrainFile;
            if (Packs.TryGetFile(terrainPath, out var terrainFile))
                this.Terrain = new TerritoryParts.Terrain(terrainFile);

            int? location = null;
            var zone = BasePath.TrimEnd('/').Split('/').Last();
            var paths = Layers.Select(layer => BasePath + layer).ToList();
            try
            {
                if (Packs.TryGetFile(BasePath + "level/" + zone + ".lvb", out var layout))
                {
                    var bytes = layout.GetData();
                    paths.AddRange(LayerPaths(bytes).Where(p => p.StartsWith("bg/")).Take(128));
                    var settings = Inspection.LvbFile.Read(bytes);
                    Instances.Load(Packs, settings);
                    foreach (var env in settings.Environments)
                    {
                        if (
                            !env.Path.EndsWith(".envb", StringComparison.OrdinalIgnoreCase)
                            || !Packs.TryGetFile(env.Path, out var file)
                        )
                            continue;
                        Environment = Inspection.EnvironmentFile.Read(file.GetData());
                        location = env.Location;
                        if (
                            !string.IsNullOrWhiteSpace(env.Sound)
                            && Packs.TryGetFile(env.Sound, out var sound)
                        )
                            SoundEnvironment = Inspection.EnvironmentFile.Read(sound.GetData());
                        break;
                    }
                }
            }
            catch (Exception ex)
                when (ex is System.IO.IOException or System.IO.InvalidDataException) { }
            try
            {
                if (Packs.TryGetFile(BasePath + "level/" + zone + ".uwb", out var underwater))
                    Underwater = Inspection
                        .ZoneGroup.Read(underwater.GetData())
                        .Select(group => group.Water)
                        .FirstOrDefault(water => water != null);
            }
            catch (Exception ex)
                when (ex is System.IO.IOException or System.IO.InvalidDataException) { }
            LgbFiles = paths
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(TryGetLgb)
                .Where(layerFile => layerFile != null)
                .ToArray();
            var entry = LgbFiles
                .SelectMany(layerFile => layerFile.Groups)
                .SelectMany(g => g.Entries)
                .OfType<Lgb.LgbEnvironmentEntry>()
                .FirstOrDefault(e => e.Id == location);
            try
            {
                if (entry != null && Packs.TryGetFile(entry.AmbientPath, out var light))
                    Ambient = Inspection.AmbFile.Read(light.GetData());
            }
            catch (Exception ex)
                when (ex is System.IO.IOException or System.IO.InvalidDataException) { }
        }

        private Lgb.LgbFile TryGetLgb(string path)
        {
            try
            {
                if (Packs.TryGetFile(path, out var file))
                    return new Lgb.LgbFile(file);
            }
            catch (Exception ex)
                when (ex
                        is System.IO.IOException
                            or System.IO.InvalidDataException
                            or ArgumentException
                            or IndexOutOfRangeException
                ) { }
            return null;
        }
        #endregion
    }
}
