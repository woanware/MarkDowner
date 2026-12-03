using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using Windows.Graphics;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace MarkDowner;

/// <summary>
/// The application window. This hosts a Frame that displays pages. Add your
/// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
/// can use Page features such as navigation events and the Loaded lifecycle.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly MainPage page;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppTitleBar.ActualThemeChanged += (_, _) => DispatcherQueue.TryEnqueue(UpdateTitleBarTheme);
        UpdateTitleBarTheme();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(1360 * scale), (int)(860 * scale)));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(1000 * scale);
            presenter.PreferredMinimumHeight = (int)(600 * scale);
        }

        // Navigate the root frame to the main page on startup.
        RootFrame.Navigate(typeof(MainPage));
        page = (MainPage)RootFrame.Content;
        page.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.ViewModel.IsBusy))
            {
                OpenFolderButton.IsEnabled = !page.ViewModel.IsBusy;
                ThemeButton.IsEnabled = !page.ViewModel.IsBusy;
            }
        };
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e) => await page.OpenFolderAsync();

    private void Theme_Click(object sender, RoutedEventArgs e) => page.ToggleTheme();

    private void UpdateTitleBarTheme()
    {
        AppWindow.TitleBar.PreferredTheme = AppTitleBar.ActualTheme == ElementTheme.Dark
            ? TitleBarTheme.Dark
            : TitleBarTheme.Light;
        if (AppTitleBar.Foreground is SolidColorBrush foreground)
            AppWindow.TitleBar.ButtonForegroundColor = foreground.Color;
    }
}
