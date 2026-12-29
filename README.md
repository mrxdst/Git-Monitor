# Git-Monitor

A simple tray app to auto-fetch and monitor git repos for new commits.  
Requires [git](https://git-scm.com/) and [TortoiseGit](https://tortoisegit.org/).


![main window](Doc/poster.png)

## Settings

Settings are stored in the registry, under `HKEY_CURRENT_USER\Software\Git-Monitor`.

| Value | Type | Default | |
|---|---|---|---|
| `RepositoryPaths` | `REG_MULTI_SZ` | | Monitored folders, one per line |
| `UpdateInterval` | `REG_DWORD` | 60 | Time between fetches, in seconds |
| `Timeout` | `REG_DWORD` | 300 | Time before a fetch is cancelled, in seconds |

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build
```

Build a single, self-contained exe in `bin\Publish\win-x64`:

```powershell
dotnet publish -c Release -p:PublishProfile=win-x64
```

To build and start the app with the [winapp CLI](https://github.com/microsoft/winappcli):

```powershell
winapp run .
```
