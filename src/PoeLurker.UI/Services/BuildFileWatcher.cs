namespace PoeLurker.UI.Services;

using System.IO;

internal sealed class BuildFileWatcher(Action<string> refresh) : IDisposable
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly object _gate = new();
    private FileSystemWatcher _watcher;
    private Timer _timer;
    private long _generation;

    public void Watch(string path, bool watchForCreation = false)
    {
        lock (_gate)
        {
            Dispose();
            if (string.IsNullOrEmpty(path) || (!watchForCreation && !File.Exists(path)))
            {
                return;
            }

            var directory = Path.GetDirectoryName(path);
            if (!Directory.Exists(directory))
            {
                return;
            }

            try
            {
                _watcher = new FileSystemWatcher(directory, Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                _watcher.Changed += OnChanged;
                _watcher.Created += OnChanged;
                _watcher.Renamed += OnChanged;
                if (watchForCreation)
                {
                    _watcher.Deleted += OnChanged;
                }

                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException)
            {
                Dispose();
                Logger.Warn(ex, "Could not watch {0}.", path);
            }
        }
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(sender, _watcher))
            {
                return;
            }

            _timer?.Dispose();
            var generation = ++_generation;
            _timer = new Timer(_ => Refresh(e.FullPath, generation), null, 500, Timeout.Infinite);
        }
    }

    private void Refresh(string path, long generation)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }
        }

        try
        {
            refresh(path);
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not refresh {0}.", path);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _generation++;
            _timer?.Dispose();
            _timer = null;
            if (_watcher != null)
            {
                _watcher.Changed -= OnChanged;
                _watcher.Created -= OnChanged;
                _watcher.Renamed -= OnChanged;
                _watcher.Deleted -= OnChanged;
                _watcher.Dispose();
                _watcher = null;
            }
        }
    }
}
