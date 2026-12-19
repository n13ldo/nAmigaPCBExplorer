using System.Windows;

namespace AmigaPcbExplorer.Views;

public partial class WelcomeWindow : Window
{
    public WelcomeWindow()
    {
        InitializeComponent();
    }

    void Ok_Click(object sender, RoutedEventArgs e) => Close();
}