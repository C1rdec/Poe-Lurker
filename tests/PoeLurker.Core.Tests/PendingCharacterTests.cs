using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Events;
using Xunit;

namespace PoeLurker.Core.Tests;

public class PendingCharacterTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewCharacterPreferencesSurviveRestartAndAreConsumedOnSelection(bool manualSelection)
    {
        var folder = Directory.CreateTempSubdirectory();
        var bank = new TemporaryPlayerBank(folder.FullName);
        try
        {
            Assert.Equal(Path.Combine(folder.FullName, "Players.json"), bank.Path);
            using (var service = new PlayerService(null, bank))
            {
                service.Add(new Player { Name = "Existing", BuildPath = "existing.xml" });
                service.ClearPlayer();
                Assert.Null(service.ActivePlayer);
                service.SettingsPlayer.BuildPath = "pending.xml";
                service.SettingsPlayer.SkillTreeIndex = 2;
                service.SettingsPlayer.BuildWeaponClass = "Staves";
                service.SettingsPlayer.BuildWeaponElement = "Cold";
                service.SettingsPlayer.StandaloneWeaponClass = "Wands";
                service.SettingsPlayer.StandaloneWeaponElement = "Chaos";
                service.SettingsPlayer.AdditionalFilter = "Show";
                Assert.False(service.SettingsPlayer.HideExaltedOrbs);
                Assert.False(service.SettingsPlayer.HideSupportGems);
                service.SettingsPlayer.SelectedBaseFilter = "4 - Very Strict";
                service.SettingsPlayer.HideExaltedOrbs = true;
                service.SettingsPlayer.HideSupportGems = true;
                service.SettingsPlayer.HideLowValueUniques = true;
                service.SettingsPlayer.MinimumUniqueExaltedValue = 12;
                service.SettingsPlayer.BuildAttributeSelection = ["Dex"];
                service.Save();
            }

            using (var service = new PlayerService(null, new TemporaryPlayerBank(folder.FullName)))
            {
                Assert.True(service.IsCleared);
                Assert.Null(service.ActivePlayer);
                Assert.Single(service.Players);
                Assert.Equal("pending.xml", service.SettingsPlayer.BuildPath);
                Assert.Equal(2, service.SettingsPlayer.SkillTreeIndex);
                Assert.Equal("Cold", service.SettingsPlayer.BuildWeaponElement);
                Assert.Equal("Chaos", service.SettingsPlayer.StandaloneWeaponElement);
                Assert.Equal("Show", service.SettingsPlayer.AdditionalFilter);
                Assert.True(service.SettingsPlayer.HideExaltedOrbs);
                Assert.True(service.SettingsPlayer.HideSupportGems);
                Assert.True(service.SettingsPlayer.HideLowValueUniques);
                Assert.Equal(12, service.SettingsPlayer.MinimumUniqueExaltedValue);
                if (manualSelection)
                {
                    service.ChangePlayer(service.FirstPlayer);
                    Assert.Equal("existing.xml", service.ActivePlayer.BuildPath);
                    Assert.Null(service.ActivePlayer.BuildWeaponElement);
                    Assert.Null(service.ActivePlayer.StandaloneWeaponElement);
                    Assert.Null(service.ActivePlayer.AdditionalFilter);
                    Assert.False(service.ActivePlayer.HideExaltedOrbs);
                    Assert.False(service.ActivePlayer.HideSupportGems);
                    Assert.False(service.ActivePlayer.HideLowValueUniques);
                    Assert.Null(service.ActivePlayer.MinimumUniqueExaltedValue);
                }
                else
                {
                    var levelUp = PlayerLevelUpEvent.TryParse("2026/12/22 12:00:00 123 456 [INFO Client 1234] : NewCharacter (Ranger) is now level 2");
                    Assert.NotNull(levelUp);
                    service.Lurker_PlayerLevelUp(null, levelUp);
                    Assert.Equal("NewCharacter", service.ActivePlayer.Name);
                    Assert.Equal(2, service.ActivePlayer.GetCurrentLevel());
                    Assert.Equal("pending.xml", service.ActivePlayer.BuildPath);
                    Assert.Equal(2, service.ActivePlayer.SkillTreeIndex);
                    Assert.Equal("Staves", service.ActivePlayer.BuildWeaponClass);
                    Assert.Equal("Cold", service.ActivePlayer.BuildWeaponElement);
                    Assert.Equal("Wands", service.ActivePlayer.StandaloneWeaponClass);
                    Assert.Equal("Chaos", service.ActivePlayer.StandaloneWeaponElement);
                    Assert.Equal("Show", service.ActivePlayer.AdditionalFilter);
                    Assert.Equal("4 - Very Strict", service.ActivePlayer.SelectedBaseFilter);
                    Assert.True(service.ActivePlayer.HideExaltedOrbs);
                    Assert.True(service.ActivePlayer.HideSupportGems);
                    Assert.True(service.ActivePlayer.HideLowValueUniques);
                    Assert.Equal(12, service.ActivePlayer.MinimumUniqueExaltedValue);
                    Assert.Equal("Dex", Assert.Single(service.ActivePlayer.BuildAttributeSelection));
                    Assert.Equal("existing.xml", service.Players.Last().BuildPath);
                }

                Assert.False(service.IsCleared);
            }

            var restoredBank = new TemporaryPlayerBank(folder.FullName);
            restoredBank.Initialize();
            Assert.Null(restoredBank.Entity.PendingPlayer);
            Assert.Equal(manualSelection ? "Existing" : "NewCharacter", restoredBank.Entity.Players[0].Name);
        }
        finally
        {
            File.Delete(System.IO.Path.Combine(folder.FullName, "Players.json"));
            folder.Delete();
        }
    }

    private sealed class TemporaryPlayerBank(string directory) : PlayerBankFile
    {
        protected override string FolderName => directory;

        public string Path => FilePath;
    }
}
