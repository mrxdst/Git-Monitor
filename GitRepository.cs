using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Git_Monitor;

public class GitRepository : INotifyPropertyChanged, IDisposable
{
    public string Path { get; }

    public uint CommitsAhead { get; private set; }
    public uint CommitsBehind { get; private set; }
    public uint UncommittedChanges { get; private set; }
    public string? ErrorText { get; private set; }

    public bool Error => !string.IsNullOrEmpty(ErrorText);
    public bool UpdateNeeded => !Error && (CommitsAhead + CommitsBehind > 0);
    public bool IsUpdatingStatus => UpdateTask != null;
    public bool IsFetching { get; private set; }
    public string StatusText
    {
        get
        {
            if (IsFetching)
                return "Fetching";
            if (IsUpdatingStatus)
                return "Updating";
            if (Error)
                return "Error";
            if (!InitialLoaded)
                return "";
            if (UpdateNeeded || UncommittedChanges > 0)
                return $"{CommitsBehind}↓ / {CommitsAhead}↑ / {UncommittedChanges}*";
            return "Up to date";
        }
    }

    private record struct Status(string? ErrorText, uint CommitsBehind = 0, uint CommitsAhead = 0, uint UncommittedChanges = 0);

    private Task<Status>? UpdateTask;
    private bool InitialLoaded = false;
    private readonly CancellationTokenSource TokenSource = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public GitRepository(string path)
    {
        Path = path;
    }

    /// <summary>The name that screen readers use for the list item.</summary>
    public override string ToString() => Path;

    /// <summary>
    /// Must be called on the UI thread. Git runs in the background,
    /// but properties only change on the UI thread since they are bound to controls.
    /// </summary>
    public async Task UpdateStatus(bool fetch, bool notify)
    {
        if (UpdateTask != null)
        {
            await UpdateTask;
            return;
        }

        using var timeoutSource = new CancellationTokenSource(Settings.Default.Timeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(TokenSource.Token, timeoutSource.Token);
        var token = linkedSource.Token;

        if (token.IsCancellationRequested) return;

        var _updateNeeded = UpdateNeeded;

        IsFetching = fetch;
        UpdateTask = Task.Run(() => QueryStatus(fetch, token));
        ReportStatusChange();

        var status = await UpdateTask;

        ErrorText = status.ErrorText;
        if (!Error)
        {
            CommitsBehind = status.CommitsBehind;
            CommitsAhead = status.CommitsAhead;
            UncommittedChanges = status.UncommittedChanges;
        }
        InitialLoaded = true;
        IsFetching = false;
        UpdateTask = null;
        ReportStatusChange();

        if (token.IsCancellationRequested) return;

        if (notify && !_updateNeeded && UpdateNeeded)
        {
            ShowNotification();
        }
        else if (_updateNeeded && !UpdateNeeded)
        {
            RemoveNotification();
        }
    }

    /// <summary>Never throws; failures are returned as an error text.</summary>
    private async Task<Status> QueryStatus(bool fetch, CancellationToken token)
    {
        try
        {
            if (fetch)
            {
                var (fetchExitCode, fetchErr, _) = await RunCommand("git", "fetch --all --quiet", token);
                if (fetchExitCode != 0) return Failed(fetchErr);
            }

            var (behindExitCode, behindErr, behindOut) = await RunCommand("git", "rev-list --count HEAD..@{u}", token);
            if (behindExitCode != 0) return Failed(behindErr);

            var (aheadExitCode, aheadErr, aheadOut) = await RunCommand("git", "rev-list --count @{u}..HEAD", token);
            if (aheadExitCode != 0) return Failed(aheadErr);

            var (statusExitCode, statusErr, statusOut) = await RunCommand("git", "status --untracked-files=all --no-renames --porcelain=1", token);
            if (statusExitCode != 0) return Failed(statusErr);

            return new Status(
                ErrorText: null,
                CommitsBehind: uint.Parse(behindOut, CultureInfo.InvariantCulture),
                CommitsAhead: uint.Parse(aheadOut, CultureInfo.InvariantCulture),
                UncommittedChanges: (uint)statusOut.Split('\n').Count(s => s != ""));
        }
        catch (Exception ex)
        {
            return Failed(ex.Message);
        }

        static Status Failed(string error) => new(error);
    }

    private void ReportStatusChange()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommitsAhead)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommitsBehind)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UncommittedChanges)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ErrorText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Error)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UpdateNeeded)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUpdatingStatus)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFetching)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
    }

    private string NotificationTag => GetHashCode().ToString(CultureInfo.InvariantCulture);

    private void ShowNotification()
    {
        try
        {
            var notification = new AppNotificationBuilder()
                .AddArgument("repository", Path)
                .AddText("Update needed")
                .AddText(Path)
                .AddButton(ActionButton("Pull", "pull"))
                .AddButton(ActionButton("Log", "log"))
                .AddButton(ActionButton("Open", "open"))
                .SetTag(NotificationTag)
                .BuildNotification();
            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception) { }

        AppNotificationButton ActionButton(string text, string action) =>
            new AppNotificationButton(text).AddArgument("repository", Path).AddArgument("action", action);
    }

    private async void RemoveNotification()
    {
        try
        {
            await AppNotificationManager.Default.RemoveByTagAsync(NotificationTag);
        }
        catch (Exception) { }
    }

    public void OpenFolder()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo()
            {
                FileName = Path + System.IO.Path.DirectorySeparatorChar,
                UseShellExecute = true,
                Verb = "open"
            });
        }
        catch (Exception) { }
    }

    public async void OpenLog()
    {
        try
        {
            using var ps = Process.Start("TortoiseGitProc.exe", $"/command:log /path:\"{Path}\"");
            ps.EnableRaisingEvents = true;
            await ps.WaitForExitAsync();
        }
        catch (Exception) { }
        await UpdateStatus(fetch: false, notify: false);
    }

    public async void OpenPull()
    {
        try
        {
            using var ps = Process.Start("TortoiseGitProc.exe", $"/command:pull /path:\"{Path}\"");
            ps.EnableRaisingEvents = true;
            await ps.WaitForExitAsync();
        }
        catch (Exception) { }
        await UpdateStatus(fetch: false, notify: false);
    }

    public async void OpenPush()
    {
        try
        {
            using var ps = Process.Start("TortoiseGitProc.exe", $"/command:push /path:\"{Path}\"");
            ps.EnableRaisingEvents = true;
            await ps.WaitForExitAsync();
        }
        catch (Exception) { }
        await UpdateStatus(fetch: false, notify: false);
    }

    public void Dispose()
    {
        TokenSource.Cancel();
        RemoveNotification();
        GC.SuppressFinalize(this);
    }

    private async Task<(int exitCode, string stdErr, string stdOut)> RunCommand(string fileName, string arguments, CancellationToken cancellationToken)
    {
        using var ps = Process.Start(new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = Path,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        })!;
        // Read both at once: git blocks if either pipe fills up while the other is being read
        var stdErrTask = ps.StandardError.ReadToEndAsync(cancellationToken);
        var stdOutTask = ps.StandardOutput.ReadToEndAsync(cancellationToken);
        var stdErr = (await stdErrTask).TrimEnd('\r', '\n');
        var stdOut = (await stdOutTask).TrimEnd('\r', '\n');
        await ps.WaitForExitAsync(cancellationToken);
        return (ps.ExitCode, stdErr, stdOut);
    }
}
