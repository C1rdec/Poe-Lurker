//-----------------------------------------------------------------------
// <copyright file="GithubService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using PoeLurker.Core.Models;

/// <summary>
/// Represents the Github Service.
/// </summary>
/// <seealso cref="PoeLurker.Core.Services.HttpServiceBase" />
public class GithubService : HttpServiceBase
{
    private const string DataUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/main/assets/Data/";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly object _cacheLock = new();
    private Task<List<Gem>> _gemsTask;
    private Task<List<UniqueItem>> _itemsTask;
    private IReadOnlyList<WikiItem> _searchIndex = [];

    public GithubService(HttpClient client) : base(client)
    {
    }

    public Task<List<Gem>> Gems()
    {
        lock (_cacheLock)
        {
            if (_gemsTask == null || _gemsTask.IsFaulted || _gemsTask.IsCanceled)
            {
                _gemsTask = LoadAsync<Gem>("GemInfo.json");
            }

            return _gemsTask;
        }
    }

    public Task<List<UniqueItem>> Uniques()
    {
        lock (_cacheLock)
        {
            if (_itemsTask == null || _itemsTask.IsFaulted || _itemsTask.IsCanceled)
            {
                _itemsTask = LoadAsync<UniqueItem>("UniqueInfo.json");
            }

            return _itemsTask;
        }
    }

    public async Task LoadSearchIndexAsync(CancellationToken token)
    {
        var gems = Gems();
        var uniques = Uniques();
        await Task.WhenAll(gems, uniques).WaitAsync(token);
        _searchIndex = (await gems).Concat<WikiItem>(await uniques).ToArray();
    }

    public IEnumerable<WikiItem> Search(string value)
        => string.IsNullOrEmpty(value)
            ? []
            : _searchIndex.Where(item => item.Name?.Contains(value, StringComparison.OrdinalIgnoreCase) == true).Take(10);

    private async Task<List<T>> LoadAsync<T>(string file)
        => JsonSerializer.Deserialize<List<T>>(await GetText(DataUrl + file).ConfigureAwait(false), Options) ?? [];
}
