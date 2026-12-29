using H.NotifyIcon;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;

namespace Git_Monitor;

public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 480;
    private const int DefaultHeight = 640;

    private static readonly string IconOK = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "icon_ok.ico");
    private static readonly string IconBad = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "icon_bad.ico");

    public MainViewModel VM { get; }

    private readonly TaskbarIcon TrayIcon;

    public MainWindow(MainViewModel vm)
    {
        VM = vm;
        InitializeComponent();

        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.Closing += WindowClosing;

        TrayIcon = new TaskbarIcon
        {
            ToolTipText = "Git-Monitor",
            DoubleClickCommand = Command(ToggleWindow),
            // The tray menu is a native menu, which runs commands and ignores Click handlers
            ContextFlyout = new MenuFlyout
            {
                Items =
                {
                    new MenuFlyoutItem { Text = "Show/Hide", Command = Command(ToggleWindow) },
                    new MenuFlyoutItem { Text = "Exit", Command = Command(VM.Exit) },
                }
            },
        };

        UpdateIcons();
        TrayIcon.ForceCreate(enablesEfficiencyMode: false);
        VM.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.UpdateNeeded)) UpdateIcons();
        };

        RestorePlacement();
    }

    private static XamlUICommand Command(Action action)
    {
        var command = new XamlUICommand();
        command.ExecuteRequested += (sender, e) => action();
        return command;
    }

    public static Visibility VisibleIfEmpty(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateIcons()
    {
        var path = VM.UpdateNeeded ? IconBad : IconOK;
        AppWindow.SetIcon(path);

        var previous = TrayIcon.Icon;
        TrayIcon.Icon = new System.Drawing.Icon(path);
        previous?.Dispose();
    }

    private void RestorePlacement()
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));

        if (Settings.Default.MainWindowPlacement is { } placement)
        {
            WindowPlacementHelper.SetWindowPlacement(this, placement);
        }
    }

    private void SavePlacement() =>
        Settings.Default.MainWindowPlacement = WindowPlacementHelper.GetWindowPlacement(this);

    public void ShowWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    private void HideWindow()
    {
        SavePlacement();
        AppWindow.Hide();
    }

    private void ToggleWindow()
    {
        if (AppWindow.IsVisible)
        {
            HideWindow();
        }
        else
        {
            ShowWindow();
        }
    }

    // Closing the window only hides it. Use Exit to quit.
    private void WindowClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        e.Cancel = true;
        HideWindow();
    }

    public void CloseForExit()
    {
        HideWindow();
        TrayIcon.Dispose();
    }

    private void PullClick(object sender, RoutedEventArgs e) => VM.OpenPull();

    private void FetchClick(object sender, RoutedEventArgs e) => VM.Fetch();

    private void PushClick(object sender, RoutedEventArgs e) => VM.OpenPush();

    private void OpenClick(object sender, RoutedEventArgs e) => VM.OpenFolder();

    private void LogClick(object sender, RoutedEventArgs e) => VM.OpenLog();

    private void RemoveClick(object sender, RoutedEventArgs e) => VM.Remove();

    private void ExitClick(object sender, RoutedEventArgs e) => VM.Exit();

    private async void AddClick(object sender, RoutedEventArgs e)
    {
        var folders = await new FolderPicker(AppWindow.Id).PickMultipleFoldersAsync();
        foreach (var folder in folders)
        {
            VM.Add(folder.Path);
        }
    }

    private GitRepository? RepositoryAt(object source)
    {
        var element = source as DependencyObject;
        while (element is not null and not ListViewItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }
        return element == null ? null : RepoList.ItemFromContainer(element) as GitRepository;
    }

    private void ListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (RepositoryAt(e.OriginalSource) == null) return;
        switch (e.Key)
        {
            case VirtualKey.Delete:
                VM.Remove();
                e.Handled = true;
                break;
            case VirtualKey.Enter:
                VM.OpenLog();
                e.Handled = true;
                break;
        }
    }

    private void ListDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (RepositoryAt(e.OriginalSource) != null) VM.OpenLog();
    }

    private void ListContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var repository = RepositoryAt(e.OriginalSource);
        if (repository != null)
        {
            // Right click doesn't select, and the menu acts on the selected repository
            VM.SelectedRepository = repository;
        }

        var root = (FrameworkElement)Content;
        var menu = (MenuFlyout)root.Resources[repository != null ? "ItemMenu" : "ListMenu"];
        var target = (FrameworkElement)e.OriginalSource;
        // There is no position when opened from the keyboard
        menu.ShowAt(target, e.TryGetPosition(target, out var position)
            ? new FlyoutShowOptions { Position = position }
            : new FlyoutShowOptions());
        e.Handled = true;
    }

    private void RepositoryDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Link;
        }
    }

    private async void RepositoryDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        foreach (var folder in items.OfType<StorageFolder>())
        {
            VM.Add(folder.Path);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hWnd);
}
