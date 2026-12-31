// <copyright file="IpRangeListSource.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

using System.IO;
using System.Net.Http;
using System.Threading;

/// <summary>
/// Downloads an <see cref="IpRangeList"/> and keeps it up to date. The addresses of the players are only
/// looked up in the downloaded list, they're never sent anywhere.
/// </summary>
/// <param name="downloadAsync">The function which downloads the text of a list from an address.</param>
/// <param name="timeProvider">The time provider.</param>
public class IpRangeListSource(Func<string, Task<string>> downloadAsync, TimeProvider timeProvider)
{
    private const int MaximumListSize = 32 * 1024 * 1024;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromDays(1);

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(10);

    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
        MaxResponseContentBufferSize = MaximumListSize,
    };

    private readonly SemaphoreSlim _lock = new(1);

    private string? _url;

    private IpRangeList? _list;

    private DateTimeOffset _nextDownload;

    /// <summary>
    /// Initializes a new instance of the <see cref="IpRangeListSource"/> class, which downloads over HTTP.
    /// </summary>
    public IpRangeListSource()
        : this(url => HttpClient.GetStringAsync(url), TimeProvider.System)
    {
    }

    /// <summary>
    /// Gets the list. It's downloaded when there is none yet, or when it's older than a day.
    /// </summary>
    /// <param name="url">The address of the list.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The list, or <c>null</c>, if there is no address or it couldn't be downloaded yet.</returns>
    public async ValueTask<IpRangeList?> GetAsync(string? url, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        await this._lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (this._url != url)
            {
                this._url = url;
                this._list = null;
                this._nextDownload = default;
            }

            if (timeProvider.GetUtcNow() < this._nextDownload)
            {
                return this._list;
            }

            try
            {
                var list = IpRangeList.Parse(await downloadAsync(url).ConfigureAwait(false));
                if (list.Count == 0)
                {
                    throw new InvalidDataException("The downloaded list has no IPv4 ranges.");
                }

                this._list = list;
                this._nextDownload = timeProvider.GetUtcNow() + RefreshInterval;
                logger.LogInformation("Loaded {Count} IP ranges from {Url}.", list.Count, url);
            }
            catch (Exception ex)
            {
                this._nextDownload = timeProvider.GetUtcNow() + RetryInterval;
                logger.LogWarning(ex, "Couldn't load the IP ranges from {Url}. The previous ones stay in use, if there are any.", url);
            }

            return this._list;
        }
        finally
        {
            this._lock.Release();
        }
    }
}
