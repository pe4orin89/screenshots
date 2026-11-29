using System.Windows;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private void HelpClick(object sender, RoutedEventArgs e) => ShowHelp();
    private void ShowHelp()
    {
        CloseOptions();
        new HelpWindow { Owner = this }.ShowDialog();
    }
}
