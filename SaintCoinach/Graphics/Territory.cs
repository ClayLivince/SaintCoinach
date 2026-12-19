using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics {
    public class Territory {
        #region Properties
        public IO.PackCollection Packs { get; private set; }
        public TerritoryParts.Terrain Terrain { get; private set; }
        public string BasePath { get; private set; }
        public string Name { get; private set; }
        public Lgb.LgbFile[] LgbFiles { get; private set; }
        #endregion

        // Partial distributions may ship level scenes without matching TerritoryType rows.
        public static IEnumerable<string> DiscoverLevels(IO.Pack pack, System.Threading.CancellationToken token) {
            foreach (var file in pack) {
                token.ThrowIfCancellationRequested();
                if (file is not IO.FileDefault asset || asset.CommonHeader.Length < 48) continue;
                byte[] data;
                try { data = asset.ReadPrefix(4096); }
                catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException) { continue; }
                foreach (var path in LayerPaths(data)) {
                    if (path.StartsWith("bg/",StringComparison.Ordinal) && path.EndsWith("/level/bg.lgb",StringComparison.Ordinal)
                        && pack.FileExists(path)) {
                        yield return path.Substring(3);
                        break;
                    }
                }
            }
        }

        private static IEnumerable<string> LayerPaths(byte[] data) {
            if (data.Length < 48 || !data.AsSpan(0,4).SequenceEqual("LVB1"u8) ||
                !data.AsSpan(12,4).SequenceEqual("SCN1"u8)) yield break;
            long table = 20L + BitConverter.ToUInt32(data,40);
            uint count = BitConverter.ToUInt32(data,44);
            if (table + 4L*count > data.Length) yield break;
            for (int i=0; i<count; i++) {
                long start = table + BitConverter.ToUInt32(data,(int)table+4*i);
                if (start >= data.Length) continue;
                int end = Array.IndexOf(data,(byte)0,(int)start);
                if (end < 0) continue;
                var path = Encoding.ASCII.GetString(data,(int)start,end-(int)start);
                if(path.EndsWith(".lgb",StringComparison.OrdinalIgnoreCase))yield return path;
            }
        }

        #region Constructor
        public Territory(Xiv.TerritoryType type) : this(type.Source.Sheet.Source.Excel.PackCollection, type.Name.ToString(), type.Bg.ToString()) { }

        /// <param name="levelPath">Not including bg/</param>
        public Territory(IO.PackCollection packs, string name, string levelPath) {
            this.Packs = packs;
            this.Name = name;
            this.BasePath = Root(levelPath);

            Build();
        }
        #endregion

        #region Build
        public static bool IsLevel(string path) => path.Contains("/level/", StringComparison.Ordinal);
        static string Root(string path) => "bg/" + path[..(path.IndexOf("/level/",StringComparison.Ordinal)+1)];
        static readonly string[] Layers = { "level/bg.lgb", "level/planmap.lgb", "level/planevent.lgb" };
        const string TerrainFile = "bgplate/terrain.tera";

        public static bool IsInstalled(IO.PackCollection packs, string path) {
            if (!IsLevel(path)) return false;
            var root = Root(path);
            if (packs.FileExists(root + TerrainFile) || Layers.Any(layer=>packs.FileExists(root + layer))) return true;
            var zone = root.TrimEnd('/').Split('/').Last();
            return packs.FileExists(root+"level/"+zone+".lvb") && new Territory(packs,zone,path).LgbFiles.Length > 0;
        }

        private void Build() {
            var terrainPath = BasePath + TerrainFile;
            if (Packs.TryGetFile(terrainPath, out var terrainFile))
                this.Terrain = new TerritoryParts.Terrain(terrainFile);

            var zone=BasePath.TrimEnd('/').Split('/').Last();
            var paths=Layers.Select(layer=>BasePath+layer).ToList();
            try {
                if(Packs.TryGetFile(BasePath+"level/"+zone+".lvb",out var layout))
                    paths.AddRange(LayerPaths(layout.GetData()).Where(p=>p.StartsWith("bg/")).Take(128));
            } catch(Exception ex) when(ex is System.IO.IOException or System.IO.InvalidDataException) { }
            LgbFiles=paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(TryGetLgb).Where(l=>l!=null).ToArray();
        }
        private Lgb.LgbFile TryGetLgb(string path) {
            try {
                if (Packs.TryGetFile(path, out var file))return new Lgb.LgbFile(file);
            } catch(Exception ex) when(ex is System.IO.IOException or System.IO.InvalidDataException or ArgumentException or IndexOutOfRangeException) { }
            return null;
        }
        #endregion
    }
}
