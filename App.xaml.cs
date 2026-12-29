using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Git_Monitor;

public partial class App : Application
{
    public ObservableCollection<GitRepository> Repositories { get; } = new();

    private readonly CancellationTokenSource TokenSource = new();

    // Held for the lifetime of the process, so that it isn't garbage collected and released
    private static Mutex? InstanceMutex;

    private MainWindow? Win;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs e)
    {
        InstanceMutex = new Mutex(true, @"Local\{9D07569F-6BE9-4B90-9F92-B1056DE43C04}", out var createdNew);

        if (!createdNew)
        {
            Exit();
            return;
        }

        Load();
        Repositories.CollectionChanged += (sender, e) => Save();

        Win = new MainWindow(new MainViewModel(this));
        Win.ShowWindow();

        try
        {
            // The handler must be added before registering, or clicks would start a new process
            AppNotificationManager.Default.NotificationInvoked += NotificationInvoked;
            AppNotificationManager.Default.Register();
        }
        catch (Exception)
        {
            // Monitoring still works without notifications
        }

        UpdateStatusLoop();
    }

    public async void Shutdown()
    {
        TokenSource.Cancel();
        Save();
        Win?.CloseForExit();

        try
        {
            await AppNotificationManager.Default.RemoveAllAsync();
            AppNotificationManager.Default.UnregisterAll();
        }
        catch (Exception) { }

        Exit();
    }

    // Raised on a background thread
    private void NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs e)
    {
        Win?.DispatcherQueue.TryEnqueue(() =>
        {
            GitRepository? repo = null;
            if (e.Arguments.TryGetValue("repository", out var repositoryPath))
            {
                repo = Repositories.FirstOrDefault(r => r.Path == repositoryPath);
            }

            e.Arguments.TryGetValue("action", out var action);
            switch (action)
            {
                case "pull":
                    repo?.OpenPull();
                    break;
                case "log":
                    repo?.OpenLog();
                    break;
                case "open":
                    repo?.OpenFolder();
                    break;
                default:
                    Win.VM.SelectedRepository = repo;
                    Win.ShowWindow();
                    break;
            }
        });
    }

    private async void UpdateStatusLoop()
    {
        while (!TokenSource.IsCancellationRequested)
        {
            var start = DateTimeOffset.Now;
            for (int i = 0; i < Repositories.Count; i++)
            {
                var repo = Repositories[i];
                await repo.UpdateStatus(fetch: true, notify: true);
            }

            // Always wait a little, so that a tiny interval can't block the UI thread
            var delta = Settings.Default.UpdateInterval - (DateTimeOffset.Now - start);
            await Task.Delay(delta > TimeSpan.FromSeconds(1) ? delta : TimeSpan.FromSeconds(1));
        }
    }

    private void RepositoryPropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshUpdateNeeded();

    private void RefreshUpdateNeeded()
    {
        if (Win == null) return;
        Win.VM.UpdateNeeded = Repositories.Any(r => r.UpdateNeeded);
    }

    public void AddRepository(string path)
    {
        if (Repositories.Any(r => r.Path == path))
            return;
        var repository = new GitRepository(path);
        repository.PropertyChanged += RepositoryPropertyChanged;
        var _ = repository.UpdateStatus(fetch: true, notify: false);
        int i = 0;
        for (; i < Repositories.Count; i++)
        {
            if (StringComparer.CurrentCulture.Compare(Repositories[i].Path, repository.Path) > 0)
            {
                break;
            }
        }
        Repositories.Insert(i, repository);
    }

    public void RemoveRepository(GitRepository repository)
    {
        Repositories.Remove(repository);
        repository.PropertyChanged -= RepositoryPropertyChanged;
        repository.Dispose();
        RefreshUpdateNeeded();
    }

    private void Load()
    {
        foreach (var path in Settings.Default.RepositoryPaths.Order(StringComparer.CurrentCulture))
        {
            var repository = new GitRepository(path);
            repository.PropertyChanged += RepositoryPropertyChanged;
            Repositories.Add(repository);
        }
    }

    private void Save() => Settings.Default.RepositoryPaths = Repositories.Select(r => r.Path).ToArray();
}
