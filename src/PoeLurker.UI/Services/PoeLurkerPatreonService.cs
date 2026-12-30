namespace PoeLurker.UI.Services;

using Lurker.Patreon.Models;
using PoeLurker.Patreon;

public class PoeLurkerPatreonService : LukerProBase
{
    public bool Pledging => _isPledging;

    internal async Task<string> GetSessionAccessTokenAsync(bool signIn = false)
    {
        var file = new PatreonFile();
        file.Initialize();
        if (signIn || file.Entity == null || file.Entity.ExpiredDate <= DateTime.UtcNow)
        {
            if (signIn)
            {
                await CheckPledgeStatus();
            }

            await LoginAsync();
            file = new PatreonFile();
            file.Initialize();
        }

        return file.Entity?.AccessToken;
    }
}
