// <copyright file="LogThrottle.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Limits how often a repeated finding about a player is logged, and counts the findings in between.
/// It's not thread-safe; the caller has to synchronize the access.
/// </summary>
internal sealed class LogThrottle
{
    private long? _lastEntryTimestamp;

    private int _occurrences;

    /// <summary>
    /// Counts an occurrence and determines whether it should be logged.
    /// </summary>
    /// <param name="timeProvider">The time provider.</param>
    /// <param name="now">The current timestamp of the time provider.</param>
    /// <param name="interval">The minimum time between two log entries.</param>
    /// <param name="occurrences">The number of occurrences since the last log entry, including this one.</param>
    /// <returns><c>True</c>, if the occurrence should be logged; otherwise, <c>false</c>.</returns>
    public bool ShouldLog(TimeProvider timeProvider, long now, TimeSpan interval, out int occurrences)
    {
        occurrences = ++this._occurrences;
        if (this._lastEntryTimestamp is { } lastEntryTimestamp
            && timeProvider.GetElapsedTime(lastEntryTimestamp, now) < interval)
        {
            return false;
        }

        this._lastEntryTimestamp = now;
        this._occurrences = 0;
        return true;
    }
}
