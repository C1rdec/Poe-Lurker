//-----------------------------------------------------------------------
// <copyright file="ClientLurker.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PoeLurker.Core.Extensions;
using PoeLurker.Patreon.Events;

/// <summary>
/// Defines a file Watcher for the Client log file.
/// </summary>
public class ClientLurker : IDisposable
{
    #region Fields

    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly string ClientLogFileName = "Client.txt";
    private static readonly string KoreanClientLogFileName = "KakaoClient.txt";
    private static readonly string ClientLogFolderName = "logs";

    private string _lastLine;
    private readonly CancellationTokenSource _tokenSource;
    private Task _watchTask;
    private int _disposed;
    private readonly Process _pathOfExileProcess;
    private string _currentLeague;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientLurker" /> class.
    /// </summary>
    /// <param name="processId">The process identifier.</param>
    public ClientLurker(int processId)
    {
        _pathOfExileProcess = Process.GetProcessById(processId);
        Models.PoeApplicationContext.Poe2 = _pathOfExileProcess.MainWindowTitle.Equals("Path of Exile 2", StringComparison.InvariantCultureIgnoreCase);
        if (_pathOfExileProcess != null)
        {
            _tokenSource = new CancellationTokenSource();

            if (_pathOfExileProcess.ProcessName.EndsWith("_KG"))
            {
                Lurk(KoreanClientLogFileName);
            }
            else
            {
                Lurk(ClientLogFileName);
            }
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the file path.
    /// </summary>
    private string FilePath { get; set; }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when [request admin].
    /// </summary>
    public event EventHandler AdminRequested;

    /// <summary>
    /// Occurs when the player changed the location.
    /// </summary>
    public event EventHandler<AfkEvent> AfkChanged;

    /// <summary>
    /// Occurs when the player changed the location.
    /// </summary>
    public event EventHandler<LocationChangedEvent> LocationChanged;

    /// <summary>
    /// Occurs when the player generate a level.
    /// </summary>
    public event EventHandler<GeneratingLevelEvent> GeneratingLevel;

    /// <summary>
    /// Occurs when the game reports that a loading screen has finished.
    /// </summary>
    public event EventHandler LoadingScreenCompleted;

    /// <summary>
    /// Occurs when a trade is accepted.
    /// </summary>
    public event EventHandler<TradeAcceptedEvent> TradeAccepted;

    /// <summary>
    /// Occurs when the players ask the remaining monsters count[remaining monters].
    /// </summary>
    public event EventHandler<MonstersRemainEvent> RemainingMonsters;

    /// <summary>
    /// Occurs when a player join/leave an area.
    /// </summary>
    public event EventHandler<PlayerJoinedEvent> PlayerJoined;

    /// <summary>
    /// Occurs when [player left].
    /// </summary>
    public event EventHandler<PlayerLeftEvent> PlayerLeft;

    /// <summary>
    /// Creates new offer.
    /// </summary>
    public event EventHandler<TradeEvent> IncomingOffer;

    /// <summary>
    /// Occurs when [outgoing offer].
    /// </summary>
    public event EventHandler<OutgoingTradeEvent> OutgoingOffer;

    /// <summary>
    /// Occurs when [player level up].
    /// </summary>
    public event EventHandler<PlayerLevelUpEvent> PlayerLevelUp;

    /// <summary>
    /// Occurs when [league changed].
    /// </summary>
    public event EventHandler<string> LeagueChanged;

    #endregion

    #region Methods

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    /// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _tokenSource.Cancel();
        _pathOfExileProcess.Dispose();
        _ = DisposeWatcherAsync();
    }

    private async Task DisposeWatcherAsync()
    {
        if (_watchTask != null)
        {
            await _watchTask.ConfigureAwait(false);
        }

        _tokenSource.Dispose();
    }

    /// <summary>
    /// Gets the line.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <returns>
    /// The current line of the stream position.
    /// </returns>
    /// <exception cref="IOException">Error reading from file.</exception>
    private static string GetLine(Stream stream)
    {
        // while we have not yet reached start of file, read bytes backwards until '\n' byte is hit
        var lineLength = 0;
        while (stream.Position > 0)
        {
            stream.Position--;
            var byteFromFile = stream.ReadByte();

            if (byteFromFile < 0)
            {
                // the only way this should happen is if someone truncates the file out from underneath us while we are reading backwards
                throw new IOException("Error reading from file");
            }
            else if (byteFromFile == '\n')
            {
                // we found the new line, break out, fs.Position is one after the '\n' char
                break;
            }

            lineLength++;
            stream.Position--;
        }

        var oldPosition = stream.Position;
        var bytes = new BinaryReader(stream).ReadBytes(lineLength - 1);

        // -1 is the \n
        stream.Position = oldPosition - 1;
        return Encoding.UTF8.GetString(bytes).Replace(System.Environment.NewLine, string.Empty);
    }

    /// <summary>
    /// Reads the last line from ut f8 encoded file.
    /// </summary>
    /// <returns>The last line.</returns>
    /// <exception cref="System.IO.IOException">Error reading from file at " + path.</exception>
    private string GetLastLine()
    {
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length == 0)
        {
            return null;
        }

        stream.Position = stream.Length - 1;

        return GetLine(stream);
    }

    /// <summary>
    /// Gets the new lines.
    /// </summary>
    /// <returns>The all the new lines.</returns>
    private List<string> GetNewLines()
    {
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length == 0)
        {
            return null;
        }

        stream.Position = stream.Length - 1;

        var newLines = new List<string>();
        var currentNewLine = GetLine(stream);
        while (_lastLine != currentNewLine)
        {
            newLines.Add(currentNewLine);
            currentNewLine = GetLine(stream);
        }

        return newLines;
    }

    /// <summary>
    /// Lurks this instance.
    /// </summary>
    private void Lurk(string clientFileName)
    {
        var path = string.Empty;
        try
        {
            path = _pathOfExileProcess.GetMainModuleFileName();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            AdminRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        FilePath = Path.Combine(Path.GetDirectoryName(path), ClientLogFolderName, clientFileName);
        _lastLine = GetLastLine();
        _watchTask = LurkLastLineAsync(_tokenSource.Token);
    }

    private async Task LurkLastLineAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await Task.Delay(500, token).ConfigureAwait(false);
                var lines = GetNewLines();
                if (!lines.Any())
                {
                    continue;
                }

                _lastLine = lines.First();
                // The file is read backwards, but loading events must be published in chronological order.
                lines.Reverse();
                foreach (var line in lines)
                {
                    token.ThrowIfCancellationRequested();
                    OnFileChanged(line);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Stopped watching the game log.");
        }
    }

    internal static bool IsLoadingScreenCompleted(string line)
    {
        var headerEnd = line?.IndexOf(']') ?? -1;
        if (headerEnd < 0)
        {
            return false;
        }

        const string prefix = "[LOADING SCREEN] (";
        const string durationMarker = ") Duration = ";
        const string suffix = " seconds";
        var message = line.AsSpan(headerEnd + 1).Trim();
        var durationStart = message.LastIndexOf(durationMarker, StringComparison.Ordinal);
        if (!message.StartsWith(prefix, StringComparison.Ordinal) || durationStart <= prefix.Length
            || !message.EndsWith(suffix, StringComparison.Ordinal)
            || durationStart + durationMarker.Length >= message.Length - suffix.Length)
        {
            return false;
        }

        var duration = message[(durationStart + durationMarker.Length)..^suffix.Length];
        return double.TryParse(duration, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            && double.IsFinite(seconds) && seconds >= 0;
    }

    /// <summary>
    /// Called when [file changed].
    /// </summary>
    /// <param name="newline">The newline.</param>
    private void OnFileChanged(string newline)
    {
        if (string.IsNullOrEmpty(newline))
        {
            return;
        }

        try
        {
            // TradeEvent need to be parse before whisper
            var tradeEvent = TradeEvent.TryParse(newline);
            if (tradeEvent != null)
            {
                HandleLeague(tradeEvent);
                IncomingOffer?.Invoke(this, tradeEvent);
                return;
            }

            var outgoingTradeEvent = OutgoingTradeEvent.TryParse(newline);
            if (outgoingTradeEvent != null)
            {
                HandleLeague(outgoingTradeEvent);
                OutgoingOffer?.Invoke(this, outgoingTradeEvent);
                return;
            }

            var levelUpEvent = PlayerLevelUpEvent.TryParse(newline);
            if (levelUpEvent != null)
            {
                PlayerLevelUp?.Invoke(this, levelUpEvent);
                return;
            }

            var generatingLevelEvent = GeneratingLevelEvent.TryParse(newline);
            if (generatingLevelEvent != null)
            {                
                GeneratingLevel?.Invoke(this, generatingLevelEvent);
                return;
            }

            if (IsLoadingScreenCompleted(newline))
            {
                LoadingScreenCompleted?.Invoke(this, EventArgs.Empty);
                return;
            }

            var locationEvent = LocationChangedEvent.TryParse(newline);
            if (locationEvent != null)
            {
                Models.PoeApplicationContext.Location = locationEvent.Location;
                LocationChanged?.Invoke(this, locationEvent);
                return;
            }

            var afkEvent = AfkEvent.TryParse(newline);
            if (afkEvent != null)
            {
                if (Models.PoeApplicationContext.IsAfk != afkEvent.AfkEnable)
                {
                    Models.PoeApplicationContext.IsAfk = afkEvent.AfkEnable;
                }

                AfkChanged?.Invoke(this, afkEvent);
                return;
            }

            var tradeAcceptedEvent = TradeAcceptedEvent.TryParse(newline);
            if (tradeAcceptedEvent != null)
            {
                TradeAccepted?.Invoke(this, tradeAcceptedEvent);
                return;
            }

            var monsterEvent = MonstersRemainEvent.TryParse(newline);
            if (monsterEvent != null)
            {
                RemainingMonsters?.Invoke(this, monsterEvent);
                return;
            }

            var playerJoinEvent = PlayerJoinedEvent.TryParse(newline);
            if (playerJoinEvent != null)
            {
                PlayerJoined?.Invoke(this, playerJoinEvent);
                return;
            }

            var playerLeftEvent = PlayerLeftEvent.TryParse(newline);
            if (playerLeftEvent != null)
            {
                PlayerLeft?.Invoke(this, playerLeftEvent);
                return;
            }

            Logger.Trace($"Not parsed: {newline}");
        }
        catch (Exception ex)
        {
            var lineError = $"Line in error: {newline}";
            var exception = new Exception(lineError, ex);
            Logger.Error(exception, exception.Message);
        }
    }

    private void HandleLeague(TradeEvent tradeEvent)
    {
        if (_currentLeague != tradeEvent.LeagueName)
        {
            _currentLeague = tradeEvent.LeagueName;
            LeagueChanged?.Invoke(this, _currentLeague);
        }
    }

    #endregion
}
