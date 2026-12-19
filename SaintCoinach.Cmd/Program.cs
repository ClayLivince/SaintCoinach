using System;
using System.Linq;
using Tharga.Console;
using Tharga.Console.Commands;
using Tharga.Console.Commands.Base;

namespace SaintCoinach.Cmd {
    class Program {
        private static void Main(string[] args) {
            if (args.Length > 0 && args[0].Equals("v2", StringComparison.OrdinalIgnoreCase)) {
                Environment.ExitCode = V2Command.Run(args[1..]);
                return;
            }
            if (args.Length > 0 && args[0] is "read" or "csv" or "check" or "shop" or "--help" or "-h") {
                Environment.ExitCode = V2Command.Run(args);
                return;
            }
            var dataPath = Properties.Settings.Default.DataPath;
            var version = "global";

            if (args.Length > 1) {
                dataPath = args[0];
                version = args[1];
                args = args.Skip(2).ToArray();
            }

            var lang = version switch {
                "cn" => Ex.Language.ChineseSimplified,
                "tc" => Ex.Language.TraditionalChinese,
                "ko" or "kr" => Ex.Language.Korean,
                _ => Ex.Language.English
            };

            if (string.IsNullOrWhiteSpace(dataPath))
                dataPath = SearchForDataPaths().FirstOrDefault(p => System.IO.Directory.Exists(p));
            if (string.IsNullOrWhiteSpace(dataPath) || !System.IO.Directory.Exists(dataPath)) {
                Console.WriteLine($"Need data! The path '{dataPath}' doesn't exist.");
                Environment.ExitCode = 2;
                return;
            }

            using var game = new Definitions.DefinitionGame(Ex.Language.None, new Definitions.GameClient(dataPath));
            if (!game.Languages.Contains(lang)) lang = game.DefaultLanguage;
            var context = new CommandContext(game, lang);
            Console.WriteLine($"Game {context.GameVersion}, {lang}, definitions {game.DefinitionSource}.");

            var cns = new Tharga.Console.Consoles.ClientConsole();
            var cmd = new RootCommand(cns);

            Setup(cmd, context);

            (new CommandEngine(cmd)).Start(args);
        }

        static void Setup(RootCommand rootCmd, CommandContext context) {
            var assembly = typeof(Program).Assembly;
            foreach (var t in assembly.GetTypes().Where(t => typeof(AsyncActionCommandBase).IsAssignableFrom(t)))
            {
                var cons = t.GetConstructor(new[] { typeof(CommandContext) });
                rootCmd.RegisterCommand((AsyncActionCommandBase)cons.Invoke(new[] { context }));
            }
        }

        static string[] SearchForDataPaths() {
            const string gameFolder = "FINAL FANTASY XIV - A Realm Reborn";

            string programDir;
            if (Environment.Is64BitProcess)
                programDir = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            else
                programDir = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            return new string[] {
                System.IO.Path.Combine(programDir, "SquareEnix", gameFolder),
                System.IO.Path.Combine(@"D:\Games\SteamApps\common", gameFolder)
            };
        }
    }
}
