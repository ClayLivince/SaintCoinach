using Godbert.ViewModels;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Godbert {
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application {
        protected override void OnStartup(StartupEventArgs e) {
            Application.Current.DispatcherUnhandledException += new DispatcherUnhandledExceptionEventHandler(AppDispatcherUnhandledException);

            if (e.Args.FirstOrDefault() == "--v2") {
                base.OnStartup(e);
                var model = new V2BrowserModel();
                var window = new Window {
                    Title = "Godbert — V2 sheets", Width = 1100, Height = 740, MinWidth = 740, MinHeight = 420,
                    Content = new Views.V2Browser { DataContext = model }
                };
                window.Closed += (_, _) => model.Dispose();
                window.Show();
                if (e.Args.Length > 1) _ = model.LoadAsync(string.Join("|", e.Args.Skip(1)));
                return;
            }

            StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
            SaintCoinach.Graphics.Viewer.Interop.HavokInterop.InitializeMTA();

            base.OnStartup(e);

            this.Exit += App_Exit;
        }

        private void App_Exit(object sender, ExitEventArgs e) {
            Settings.Default.Save();
        }

        

        #region ExceptionHandler
        void AppDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) {
            // Log the exception, display a user-friendly message, etc.
            //MessageBox.Show($"An application error occurred:\n\n{e.Exception.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Window mainWindowRaw = Application.Current.MainWindow;

            if (mainWindowRaw?.DataContext is MainViewModel vm) {
                vm.LogToView(e.Exception.Message);
                vm.LogToView(e.Exception.StackTrace);
            }

            else MessageBox.Show(e.Exception.Message, "Godbert", MessageBoxButton.OK, MessageBoxImage.Error);

            // Mark the exception as handled to prevent the application from terminating
            e.Handled = true;

            // In debug mode, you might want to leave e.Handled = false so Visual Studio can break at the exception source
            #if DEBUG
            e.Handled = false;
            #endif
        }
        #endregion
    }
}
