namespace PoeLurker.UI.Services;

using System.IO;

internal sealed class BuildFileWatcher(Action<string> refresh) : IDisposable
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly object _gate = new();
    private FileSystemWatcher _watcher;
    private Timer _timer;
    private long _generation;

    public void Watch(string path)
    {
        lock (_gate)
        {
            Dispose();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                _watcher.Changed += OnChanged;
                _watcher.Created += OnChanged;
                _watcher.Renamed += OnChanged;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException)
            {
                Dispose();
                Logger.Warn(ex, "Could not watch the selected build file.");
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
            Logger.Warn(ex, "Could not refresh the selected build.");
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
                _watcher.Dispose();
                _watcher = null;
            }
        }
    }
}
