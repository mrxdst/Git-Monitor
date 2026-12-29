using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Git_Monitor;

public class MainViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly App App;

    public ObservableCollection<GitRepository> Repositories => App.Repositories;

    private GitRepository? _SelectedRepository;
    public GitRepository? SelectedRepository
    {
        get
        {
            return _SelectedRepository;
        }
        set
        {
            if (_SelectedRepository == value) return;
            _SelectedRepository = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRepository)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasSelection)));
        }
    }

    public bool HasSelection => SelectedRepository != null;

    private bool _UpdateNeeded = false;
    public bool UpdateNeeded
    {
        get
        {
            return _UpdateNeeded;
        }
        set
        {
            if (_UpdateNeeded == value) return;
            _UpdateNeeded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateNeeded)));
        }
    }

    public MainViewModel(App app)
    {
        App = app;
    }

    public void Add(string path) => App.AddRepository(path);

    public void Remove()
    {
        if (SelectedRepository == null) return;
        App.RemoveRepository(SelectedRepository);
    }

    public void OpenFolder() => SelectedRepository?.OpenFolder();

    public void OpenLog() => SelectedRepository?.OpenLog();

    public void OpenPull() => SelectedRepository?.OpenPull();

    public void OpenPush() => SelectedRepository?.OpenPush();

    public void Fetch() => SelectedRepository?.UpdateStatus(fetch: true, notify: true);

    public void Exit() => App.Shutdown();
}
