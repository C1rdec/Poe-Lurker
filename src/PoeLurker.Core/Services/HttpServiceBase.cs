//-----------------------------------------------------------------------
// <copyright file="HttpServiceBase.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System;
using System.Net.Http;
using System.Threading.Tasks;

/// <summary>
/// Http Service base.
/// </summary>
public abstract class HttpServiceBase
{
    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpServiceBase"/> class.
    /// </summary>
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    protected HttpServiceBase(HttpClient client = null)
    {
        Client = client ?? SharedClient;
    }

    #region Properties

    /// <summary>
    /// Gets or sets the client.
    /// </summary>
    protected HttpClient Client { get; }

    #endregion

    #endregion

    #region Methods

    /// <summary>
    /// Creates the authorize URL.
    /// </summary>
    /// <param name="url">The URL.</param>
    /// <returns>The text.</returns>
    protected Task<string> GetText(string url, CancellationToken token = default)
        => Client.GetStringAsync(url, token);

    /// <summary>
    /// Gets the content.
    /// </summary>
    /// <param name="url">The URL.</param>
    /// <returns>The byte­[].</returns>
    protected Task<byte[]> GetContent(string url, CancellationToken token = default)
        => Client.GetByteArrayAsync(url, token);

    #endregion
}
