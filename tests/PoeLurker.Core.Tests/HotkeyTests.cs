using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using Winook;
using Xunit;

namespace PoeLurker.Core.Tests;

public sealed class HotkeyTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("PoeLurkerHotkeys-");
    private string SettingsPath => Path.Combine(_folder.FullName, "HotKeys.json");

    [Fact]
    public void NewSettingsAreUnassignedAndSavedBindingSurvivesRestart()
    {
        var service = LoadHotkeys(buildHelper: false);
        var draft = service.CreateDraft();
        Assert.False(draft.BuildView.IsDefined());
        draft.BuildView.KeyCode = KeyCode.F8;
        draft.BuildView.Modifier = Modifiers.Control;
        Assert.False(service.CreateDraft().BuildView.IsDefined());

        service.Save(draft);
        var saved = LoadHotkeys(buildHelper: false).CreateDraft().BuildView;
        Assert.Equal(KeyCode.F8, saved.KeyCode);
        Assert.Equal(Modifiers.Control, saved.Modifier);
    }

    [Theory]
    [InlineData(true, "\"f8\"", "none", KeyCode.F8)]
    [InlineData(false, "\"f8\"", "none", KeyCode.None)]
    [InlineData(true, "\"f9\"", "none", KeyCode.None)]
    [InlineData(true, "\"f9\"", "control", KeyCode.F9)]
    [InlineData(true, "\"delete\"", "none", KeyCode.None)]
    [InlineData(true, "\"escape\"", "none", KeyCode.None)]
    [InlineData(true, "\"lMenu\"", "none", KeyCode.None)]
    [InlineData(true, "999", "none", KeyCode.None)]
    public void LegacyMigrationChecksOptInAndTheCompleteBinding(bool buildHelper, string legacyKey, string modifier, KeyCode expected)
    {
        File.WriteAllText(SettingsPath, $$$"""{"ToggleBuild":{{{legacyKey}}},"Main":{"KeyCode":"f9","Modifier":"{{{modifier}}}"}}""");
        Assert.Equal(expected, LoadHotkeys(buildHelper).CreateDraft().BuildView.KeyCode);

        // Migration writes an authoritative entry even when the original opt-in changes later.
        var migrated = LoadHotkeys(!buildHelper).CreateDraft().BuildView;
        Assert.Equal(expected, migrated.KeyCode);
        Assert.Equal(Modifiers.None, migrated.Modifier);
    }

    [Fact]
    public void MissingLegacyKeyStartsUnassignedAndSavedClearOverridesValidLegacyKey()
    {
        File.WriteAllText(SettingsPath, "{}");
        Assert.False(LoadHotkeys(buildHelper: true).CreateDraft().BuildView.IsDefined());

        File.WriteAllText(SettingsPath, """{"ToggleBuild":"f8"}""");
        var service = LoadHotkeys(buildHelper: true);
        var draft = service.CreateDraft();
        Assert.Equal(KeyCode.F8, draft.BuildView.KeyCode);
        draft.BuildView.KeyCode = KeyCode.None;
        service.Save(draft);

        Assert.False(LoadHotkeys(buildHelper: true).CreateDraft().BuildView.IsDefined());
    }

    [Fact]
    public void PresentBuildViewEntryPreventsLegacyMigrationEvenIfUnassigned()
    {
        File.WriteAllText(SettingsPath, """{"ToggleBuild":"f8","BuildView":null}""");
        Assert.False(LoadHotkeys(buildHelper: true).CreateDraft().BuildView.IsDefined());
    }

    [Fact]
    public void FailedSaveKeepsThePreviousBindingOnDiskAndInMemory()
    {
        File.WriteAllText(SettingsPath, """{"BuildView":{"KeyCode":"f8","Modifier":"control"}}""");
        var service = LoadHotkeys(buildHelper: false);
        var draft = service.CreateDraft();
        draft.BuildView.KeyCode = KeyCode.F9;
        var notifications = 0;
        service.Saved += (_, _) => notifications++;

        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => service.Save(draft));
            Assert.True(error is IOException or UnauthorizedAccessException, $"Expected a file access error, got {error}.");
        }

        Assert.Equal(0, notifications);
        Assert.Equal(KeyCode.F8, service.CreateDraft().BuildView.KeyCode);
        Assert.Equal(KeyCode.F8, LoadHotkeys(buildHelper: false).CreateDraft().BuildView.KeyCode);
        Assert.Single(_folder.GetFiles());

        service.Save(draft);
        Assert.Equal(1, notifications);
        Assert.Equal(KeyCode.F9, service.CreateDraft().BuildView.KeyCode);
    }

    [Fact]
    public void BuildViewAndOtherActionsUseTheSameConflictCheck()
    {
        var draft = LoadHotkeys(buildHelper: false).CreateDraft();
        draft.BuildView.KeyCode = KeyCode.F8;
        draft.BuildView.Modifier = Modifiers.Control;
        draft.Main.KeyCode = KeyCode.F8;
        draft.Main.Modifier = Modifiers.Alt;

        Assert.Same(draft.Main, draft.FindConflict(draft.BuildView, KeyCode.F8, Modifiers.Alt));
        Assert.Same(draft.BuildView, draft.FindConflict(draft.Main, KeyCode.F8, Modifiers.Control));
        Assert.Null(draft.FindConflict(draft.BuildView, KeyCode.F8, Modifiers.Control));
        Assert.Null(draft.FindConflict(draft.Main, KeyCode.F8, Modifiers.Shift));
    }

    [Fact]
    public void ItemInspectorShortcutDefaultsToUnassignedAndUsesTheSharedHotkeySettings()
    {
        File.WriteAllText(SettingsPath, """{"BuildView":{"KeyCode":"f8","Modifier":"control"}}""");
        var service = LoadHotkeys(buildHelper: false);
        var draft = service.CreateDraft();
        Assert.False(draft.ItemInspector.IsDefined());
        Assert.Same(draft.BuildView, draft.FindConflict(draft.ItemInspector, KeyCode.F8, Modifiers.Control));

        draft.ItemInspector.KeyCode = KeyCode.F9;
        draft.ItemInspector.Modifier = Modifiers.Alt;
        Assert.Same(draft.ItemInspector, draft.FindConflict(draft.BuildView, KeyCode.F9, Modifiers.Alt));
        Assert.False(service.CreateDraft().ItemInspector.IsDefined());
        service.Save(draft);

        var saved = LoadHotkeys(buildHelper: false).CreateDraft().ItemInspector;
        Assert.Equal(KeyCode.F9, saved.KeyCode);
        Assert.Equal(Modifiers.Alt, saved.Modifier);
    }

    [Theory]
    [InlineData(KeyCode.LControlKey, Modifiers.None, false)]
    [InlineData(KeyCode.F8, Modifiers.ControlShift, false)]
    [InlineData(KeyCode.Delete, Modifiers.None, false)]
    [InlineData(KeyCode.Delete, Modifiers.Shift, true)]
    [InlineData(KeyCode.F8, Modifiers.Control, true)]
    [InlineData(KeyCode.F9, Modifiers.None, true)]
    public void ValidatesShortcutInput(KeyCode key, Modifiers modifier, bool valid)
    {
        Assert.Equal(valid, Hotkey.GetAssignmentError(key, modifier) == null);
    }

    private HotkeyService LoadHotkeys(bool buildHelper)
    {
        var file = new HotkeySettingsFile(_folder.FullName);
        file.Initialize();
        return new HotkeyService(file, buildHelper);
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
