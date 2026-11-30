namespace PoeLurker.UI.Services;

using NAudio.Wave;

internal sealed class SoundPreview
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private CancellationTokenSource _pending;
    private WaveOutEvent _current;

    public async Task PlayAsync(Func<WaveOutEvent> play)
    {
        Stop();
        using var pending = new CancellationTokenSource();
        _pending = pending;
        try
        {
            await Task.Delay(300, pending.Token);
            _current = play();
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not play the settings sound preview.");
        }
        finally
        {
            if (_pending == pending)
            {
                _pending = null;
            }
        }
    }

    public void Stop()
    {
        _pending?.Cancel();
        _current?.Stop();
        _current = null;
    }
}
