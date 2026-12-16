using System;
using System.Collections.Generic;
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
            var dataPath = Properties.Settings.Default.DataPath;
            var version = "global";
            var lang = Ex.Language.English;


            if (args.Length > 1) {
                dataPath = args[0];
                version = args[1];
                args = args.Skip(2).ToArray();
            }

            if (version == "global")
            {
                version = "";
                lang = Ex.Language.English;
            } else if (version == "cn")
            {
                lang = Ex.Language.ChineseSimplified;
            }
                

            if (string.IsNullOrWhiteSpace(dataPath))
                dataPath = SearchForDataPaths().FirstOrDefault(p => System.IO.Directory.Exists(p));
            if (string.IsNullOrWhiteSpace(dataPath) || !System.IO.Directory.Exists(dataPath)) {
                Console.WriteLine($"Need data! The path '{dataPath}' doesn't exist.");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }

            using var packs = new IO.PackCollection(System.IO.Path.Combine(dataPath, "game", "sqpack"));
            var available = new Ex.ExCollection(packs).GetInstalledLanguages("Item");
            if (!available.Contains(lang)) lang = available.First();
            version = lang switch {
                Ex.Language.ChineseSimplified => "cn",
                Ex.Language.TraditionalChinese => "tc",
                Ex.Language.Korean => "ko",
                _ => ""
            };
            V2Command.PrintCompatibility(dataPath, lang);
            var realm = new ARealmReversed(dataPath, $"SaintCoinach.{version}.History.zip", lang, version);
            realm.Packs.GetPack(new IO.PackIdentifier("exd", IO.PackIdentifier.DefaultExpansion, 0)).KeepInMemory = true;
            Console.WriteLine($"Game {realm.GameVersion}, {lang}, legacy commands using definitions {realm.DefinitionVersion}.");

            var cns = new Tharga.Console.Consoles.ClientConsole();
            var cmd = new RootCommand(cns);

            Setup(cmd, realm);

            (new CommandEngine(cmd)).Start(args);
        }

        static void Setup(RootCommand rootCmd, ARealmReversed realm) {
            var assembly = typeof(Program).Assembly;
            foreach (var t in assembly.GetTypes().Where(t => typeof(AsyncActionCommandBase).IsAssignableFrom(t)))
            {
                var cons = t.GetConstructor(new[] { typeof(ARealmReversed) });
                rootCmd.RegisterCommand((AsyncActionCommandBase)cons.Invoke(new[] { realm }));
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
