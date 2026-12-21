using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using SaintCoinach.Xiv;
using SaintCoinach.Cmd.Commands;
using Tharga.Console.Commands.Base;

#pragma warning disable CS1998

/// <summary>
/// Class responsible for saving mdl and texture files for furniteres and housing yards.
/// </summary>
namespace SaintCoinach.Cmd.Commands {
    public class MdlCommand : AsyncActionCommandBase {
        private readonly CommandContext _context;

        public MdlCommand(CommandContext context)
            : base("furn_mdl_tex", "Export all MDL Furniture/Yard files.") {
            _context = context;
        }

        /// <summary>
        /// Loads all furniture and yard information in order to export them.
        /// </summary>
        /// <param name="paramList">List of parameters being used in this function</param>
        /// <return name="result">A boolean indicating if the process failed or not.</return>
        public override async Task InvokeAsync(string[] paramList) {
            var indoor = _context.GameData.GetSheet<Xiv.HousingFurniture>().Where(f => f.Item is { RowId: > 0 })
                .Select(f => f.ScenePath);
            var outdoor = _context.GameData.GetSheet<Xiv.HousingYardObject>().Where(f => f.Item is { RowId: > 0 })
                .Select(f => f.ScenePath);
            var successCount = 0;
            var failCount = 0;
            foreach (var filePath in indoor.Concat(outdoor).Distinct()) {
                try {

                    if (string.IsNullOrWhiteSpace(filePath))
                        continue;

                    if (ExportFile(filePath)) {
                        ++successCount;
                    }
                    else {
                        OutputError($"File {filePath} not found.");
                        ++failCount;
                    }
                }
                catch (Exception e) {
                    OutputError($"Export of {filePath} failed!");
                    OutputError(e, true);
                    ++failCount;
                }
            }
            OutputInformation($"{successCount} files exported, {failCount} failed");
        }

        /// <summary>
        /// Exports files to mdl and text using the function that exports any asset object type.
        /// </summary>
        /// <param name="filePath">File path to where the item's sgb file is located</param>
        /// <return name="result">A boolean indicating if the file was saved correctly.</return>
        private bool ExportFile(string filePath) {
            var result = false;
            var resultMdl = false;
            var resultTexD = false;
            var resultTexN = false;
            var resultTexS = false;

            try {

                //Running for mdl
                resultMdl = WriteFunction(filePath.Replace("asset", "bgparts").Replace("sgb", "mdl"));

                //Running for all three textures
                resultTexD = WriteFunction(filePath.Replace("asset", "texture").Replace(".sgb", "_1a_d.tex"));
                resultTexN = WriteFunction(filePath.Replace("asset", "texture").Replace(".sgb", "_1a_n.tex"));
                resultTexS = WriteFunction(filePath.Replace("asset", "texture").Replace(".sgb", "_1a_s.tex"));

                // Only return true when mdl exports was sucessfull
                result = resultMdl;
            }
            catch (Exception e) {
                OutputError(e.Message);
                return result;
            }

            return result;
        }

        private bool WriteFunction(string filePath) {
            if (!_context.Packs.TryGetFile(filePath, out var file)) return false;
            try {
                var target = new FileInfo(Path.Combine(_context.GameVersion, file.Path));
                if (!target.Directory.Exists)
                    target.Directory.Create();

                var data = file.GetData();
                File.WriteAllBytes(target.FullName, data);
            }
            catch (Exception e) {
                OutputError(e.Message);
                return false;
            }

            return true;
        }

    }
}