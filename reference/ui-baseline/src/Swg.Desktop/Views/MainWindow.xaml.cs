using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Swg.Desktop.Interop;
using Swg.Desktop.ViewModels;

namespace Swg.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;

    public MainWindow() : this(new ShellViewModel())
    {
    }

    public MainWindow(ShellViewModel shell)
    {
        _shell = shell;
        InitializeComponent();
        DataContext = shell;
        _shell.PropertyChanged += OnShellPropertyChanged;
        SourceInitialized += (_, _) =>
        {
            Dwm.ApplyModernFrame(this, shell.Theme.IsDark);
            _shell.Theme.ThemeApplied += dark => Dwm.ApplyModernFrame(this, dark);
        };
    }

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShellViewModel.CurrentPage))
        {
            return;
        }

        // 页面切换只做 120ms 淡入：桌面软件里这是「可感知但不打断」的上限
        var fade = new DoubleAnimation(0.35, 1.0, (Duration)FindResource("Motion.Base"))
        {
            EasingFunction = (IEasingFunction)FindResource("Easing.Standard")
        };
        PageHost.BeginAnimation(OpacityProperty, fade);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
