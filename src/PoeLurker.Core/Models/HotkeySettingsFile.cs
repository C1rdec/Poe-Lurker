using Lurker.AppData;

namespace PoeLurker.Core.Models;

using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed class HotkeySettingsFile(string folderName = "PoeLurker") : AppDataFileBase<HotkeySettings>
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    protected override string FileName => "HotKeys.json";

    protected override string FolderName => folderName;

    public void SaveSettings(HotkeySettings settings)
    {
        // Write beside the destination so a failed write leaves the saved bindings intact.
        var tempFile = Path.Combine(FolderPath, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempFile, JsonSerializer.Serialize(settings, Options));
            File.Move(tempFile, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }
}
