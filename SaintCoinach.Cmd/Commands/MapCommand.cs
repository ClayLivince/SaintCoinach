using SaintCoinach.Xiv;
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands {
    public class MapCommand : AsyncActionCommandBase {
        private ARealmReversed _Realm;

        public MapCommand(ARealmReversed realm)
            : base("maps", "Export all map images.") {
            _Realm = realm;
        }

        public override async Task InvokeAsync(string[] paramList) {
            var format = ImageFormat.Png;
            var rawFileNames = false;
            var wikiFileNames = false;

            if (paramList.Length != 0) {
                var parameters = paramList;
                rawFileNames = parameters.Contains("raw");
                wikiFileNames = parameters.Contains("wiki");
                if (parameters.Contains("jpg"))
                    format = ImageFormat.Jpeg;
                else if (paramList.Contains("png"))
                    format = ImageFormat.Png;
                else
                    OutputError($"Invalid map format {paramList}");
            }

            var c = 0;
            var allMaps = _Realm.GameData.GetSheet<SaintCoinach.Xiv.Map>()
                .Where(m => m.PlaceName != null);
            if (wikiFileNames) {
                allMaps = _Realm.GameData.GetSheet<Xiv.Map>();
            }
            var maxLen = allMaps.Count();
            int i = 1;
            var fileSet = new Dictionary<string, int>();
            foreach (var map in allMaps) {
                if (map == null) {
                    OutputInformation($"[ {i} / {maxLen}] Null, Bypassed.");
                    ++i;
                    continue;
                }
                var img = map.MediumImage;
                if (img == null) {
                    OutputInformation($"[ {i} / {maxLen}] has no Medium Image, Bypassed.");
                    ++i;
                    continue;
                }
                    

                var outPathSb = new StringBuilder("ui/map/");
                if(rawFileNames) {
                    outPathSb.AppendFormat("{0}/{1}", map.Id.ToString().Split('/')[0], map.Id.ToString().Replace("/", "."));
                    outPathSb.Append(FormatToExtension(format));
                } else if (wikiFileNames) {
                    outPathSb.Append("source/");
                    outPathSb.Append(map.Id.ToString().Replace('/', '_'));
                    outPathSb.Append(FormatToExtension(format));
                }
                else {
                    var territoryName = map.TerritoryType?.Name?.ToString();
                    if (!string.IsNullOrEmpty(territoryName)) {
                        if (territoryName.Length < 3) {
                            outPathSb.AppendFormat("{0}/", territoryName);
                        }
                        else {
                            outPathSb.AppendFormat("{0}/", territoryName.Substring(0, 3));
                        }

                        outPathSb.AppendFormat("{0} - ", territoryName);
                    }
                    outPathSb.AppendFormat("{0}", ToPathSafeString(map.PlaceName.Name.ToString()));
                    if (map.LocationPlaceName != null && map.LocationPlaceName.Key != 0 && !map.LocationPlaceName.Name.IsEmpty)
                        outPathSb.AppendFormat(" - {0}", ToPathSafeString(map.LocationPlaceName.Name.ToString()));
                    var mapKey = outPathSb.ToString();
                    fileSet.TryGetValue(mapKey, out int mapIndex);
                    if (mapIndex > 0) {
                        outPathSb.AppendFormat(" - {0}", mapIndex);
                    }
                    fileSet[mapKey] = mapIndex + 1;
                    outPathSb.Append(FormatToExtension(format));
                }

                var outFile = new FileInfo(Path.Combine(_Realm.GameVersion, outPathSb.ToString()));
                if (!outFile.Directory.Exists)
                    outFile.Directory.Create();

                if (outFile.Exists) {
                    OutputInformation($"[ {i} / {maxLen}] {map.Id.ToString()}, Already Exported.");
                    ++i;
                    continue;
                }

                img.Save(outFile.FullName, format);
                OutputInformation($"[ {i} / {maxLen}] {map.Id.ToString()}, exported.");
                ++c;
                ++i;
            }
            OutputInformation($"{c} maps saved");
            
        }
        
        static string FormatToExtension(ImageFormat format) {
            if (format == ImageFormat.Png)
                return ".png";
            if (format == ImageFormat.Jpeg)
                return ".jpg";

            throw new NotImplementedException();
        }

        static string ToPathSafeString(string input, char invalidReplacement = '_') {
            var sb = new StringBuilder(input);
            var invalid = Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
                sb.Replace(c, invalidReplacement);
            return sb.ToString();
        }
    }
}
