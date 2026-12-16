using System.Windows;
using System.Windows.Controls;
using Godbert.ViewModels;
using Microsoft.Win32;

namespace Godbert.Views;

public partial class V2Browser : UserControl
{
    public V2Browser() => InitializeComponent();

    private void AddClient(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFolderDialog { Title = "Add a client directory" };
        if (dialog.ShowDialog() != true || DataContext is not V2BrowserModel model) return;
        model.ClientPaths = (model.ClientPaths + "|" + dialog.FolderName).Trim('|');
        model.Reload.Execute(null);
    }

    private void PickDefinitions(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a V2 definitions directory" };
        if (dialog.ShowDialog() != true || DataContext is not V2BrowserModel model) return;
        model.Definitions = dialog.FolderName;
        model.Reload.Execute(null);
    }
}
