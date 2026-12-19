using System;
using System.IO;
using System.Threading.Tasks;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

namespace SaintCoinach.Cmd.Commands {
    public class HDUiCommand : AsyncActionCommandBase {
        const string UiImagePathFormat = "ui/icon/{0:D3}000{1}/{2:D6}_hr1.tex";
        static readonly string[] UiVersions = new string[] {
            "",
            "/en",
            "/ja",
            "/fr",
            "/de",
            "/hq",
            "/chs",
            "/tc"
        };

        private readonly CommandContext _context;

        public HDUiCommand(CommandContext context)
            : base("uiHD", "Export all, a single, or a range of HD UI icons.") {
            _context = context;
        }

        public override async Task InvokeAsync(string[] paramList) {
            var min = 0;
            var max = 999999;

            if (paramList.Length != 0) {
                if (paramList.Length == 1) {
                    if (int.TryParse(paramList[0], out var parsed))
                        min = max = parsed;
                    else {
                        OutputError("Failed to parse parameters.");
                    }
                }
                else if (paramList.Length == 2) {
                    if (!int.TryParse(paramList[0], out min) || !int.TryParse(paramList[1], out max)) {
                        OutputError("Failed to parse parameters.");
                        return;
                    }

                    if (max < min) {
                        OutputError("Invalid parameters.");
                        return;
                    }
                }
                else {
                    OutputError("Failed to parse parameters.");
                    return;
                }
            }

            var count = 0;
            for (int i = min; i <= max; ++i) {
                if (i % 1000 == 0) {
                    Output($"Processing {i} / {max}", Tharga.Console.Entities.OutputLevel.Information);
                }
                try {
                    count += Process(i);
                }
                catch (Exception e) {
                    OutputError($"{i:D6}: {e.Message}");
                }
            }
            OutputInformation($"{count} images processed");
        }

        private int Process(int i) {
            var count = 0;
            foreach (var v in UiVersions) {
                if (Process(i, v))
                    ++count;
            }
            return count;
        }
        private bool Process(int i, string version) {
            var filePath = string.Format(UiImagePathFormat, i / 1000, version, i);

            if (_context.Packs.TryGetFile(filePath, out var file)) {
                if (file is Imaging.ImageFile imgFile) {
                    var img = imgFile.GetImage();

                    var target = new FileInfo(Path.Combine(_context.GameVersion, file.Path));
                    if (!target.Directory.Exists)
                        target.Directory.Create();
                    var pngPath = target.FullName.Substring(0, target.FullName.Length - target.Extension.Length) + ".png";
                    img.Save(pngPath);

                    return true;
                }
                else {
                    OutputError($"{filePath} is not an image.");
                }
            }
            return false;
        }
    }
}
