namespace PoeLurker.UI.Services;

using System.IO;
using System.IO.Pipes;
using System.Text;
using Microsoft.Win32;

internal sealed class ItemInspectionActivation(ItemInspectionWindowService windows) : IDisposable
{
    private const string PipeName = "PoeLurker.AffixLens";
    private const string Prefix = "poelurker://affix-lens/";
    private const int MaximumLength = 160;
    private readonly CancellationTokenSource _lifetime = new();

    internal static bool IsInvite(string argument) =>
        argument.Length <= MaximumLength && argument.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    internal void Start()
    {
        var executable = Environment.ProcessPath;
        if (executable != null && !Path.GetFileName(executable).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var scheme = Registry.CurrentUser.CreateSubKey(@"Software\Classes\poelurker");
                scheme.SetValue(string.Empty, "URL:Poe Lurker");
                scheme.SetValue("URL Protocol", string.Empty);
                using var command = scheme.CreateSubKey(@"shell\open\command");
                command.SetValue(string.Empty, $"\"{executable}\" \"%1\"");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                NLog.LogManager.GetCurrentClassLogger().Warn("Could not register the Affix Lens app link.");
            }
        }

        _ = ListenAsync(_lifetime.Token);
    }

    internal static async Task ForwardAsync(string invite)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(timeout.Token);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(invite), timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            // The existing instance may be shutting down.
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private async Task ListenAsync(CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellation);
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                var buffer = new char[MaximumLength + 1];
                var count = await reader.ReadBlockAsync(buffer.AsMemory(), timeout.Token);
                var invite = new string(buffer, 0, count);
                if (IsInvite(invite))
                {
                    await windows.JoinAsync(invite);
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                if (!cancellation.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(250, cancellation);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }
        }
    }
}
