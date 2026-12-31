// <copyright file="AttackSpeedCheck.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Evaluates the attack pace of a player with a token bucket.
/// </summary>
internal sealed class AttackSpeedCheck
{
    /// <summary>
    /// A longer time between two attacks is a pause, which isn't part of the average attack interval.
    /// </summary>
    private const double MaxAttackPauseMs = 2000.0;

    /// <summary>
    /// The weight of the latest interval in the moving average, so it covers about the last ten attacks.
    /// </summary>
    private const double AverageIntervalWeight = 0.2;

    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AttackSpeedCheck"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider.</param>
    public AttackSpeedCheck(TimeProvider timeProvider)
    {
        this._timeProvider = timeProvider;
    }

    /// <summary>
    /// Evaluates an attack and returns the severity to record, if any.
    /// </summary>
    /// <param name="player">The attacking player.</param>
    /// <param name="config">The configuration.</param>
    /// <param name="state">The player state.</param>
    /// <param name="skill">The used skill, or <c>null</c> for a regular hit.</param>
    /// <returns>The severity to record, or <see cref="SpeedHackViolationSeverity.None"/>.</returns>
    public SpeedHackViolationSeverity Evaluate(
        Player player,
        SpeedHackDetectConfiguration config,
        SpeedHackState state,
        Skill? skill)
    {
        var attackLimit = AttackSpeedModel.Resolve(config, player, skill);
        var now = this._timeProvider.GetTimestamp();

        var minIntervalMs = attackLimit.IntervalMs;
        bool shouldRecordViolation = false;
        double elapsedMs = 0;
        double remainingTokens = 0;
        double averageMs;
        bool shouldLog;
        int violations;

        lock (state.Lock)
        {
            if (state.LastAttackTokenUpdateTimestamp is null)
            {
                state.LastAttackTokenUpdateTimestamp = now;
                state.AttackTokens = config.MaxAttackTokens - 1.0;
                return SpeedHackViolationSeverity.None;
            }

            elapsedMs = Math.Max(0, this._timeProvider.GetElapsedTime(state.LastAttackTokenUpdateTimestamp.Value, now).TotalMilliseconds);
            state.LastAttackTokenUpdateTimestamp = now;
            averageMs = UpdateAverageInterval(state, elapsedMs);

            var regen = elapsedMs / minIntervalMs;
            state.AttackTokens = Math.Min(config.MaxAttackTokens, state.AttackTokens + regen);

            if (state.AttackTokens >= 1.0)
            {
                state.AttackTokens -= 1.0;
                return SpeedHackViolationSeverity.None;
            }

            remainingTokens = state.AttackTokens;
            shouldRecordViolation = !config.ObserveOnly;
            shouldLog = state.AttackLogThrottle.ShouldLog(this._timeProvider, now, TimeSpan.FromSeconds(config.AlertDebounceSeconds), out violations);
        }

        if (shouldLog)
        {
            player.Logger.LogWarning(
                "Speedhack detected on attack for player {0}: skill {1}, {2:F0}ms since the last attack, {3:F0}ms on average, expected at least {4:F0}ms ({5} {6:F0}), {7:F2} attack tokens left, {8} too fast attack(s) since the last entry.{9}",
                player.Name,
                skill is null ? "melee" : $"{skill.Number} ({skill.Name})",
                elapsedMs,
                averageMs,
                minIntervalMs,
                attackLimit.SpeedSource,
                attackLimit.Speed,
                remainingTokens,
                violations,
                config.ObserveOnly ? " Observe-only, the attack is not blocked." : string.Empty);
        }

        // The attack path has no resync response and no score model, so its violations
        // stay soft and debounced: only sustained violations spread over time can
        // accumulate toward a punishment, never a single burst.
        return shouldRecordViolation ? SpeedHackViolationSeverity.Soft : SpeedHackViolationSeverity.None;
    }

    /// <summary>
    /// Updates the average time between the attacks. A single interval says little, because the
    /// network can deliver two attacks at once which the client sent at the right pace.
    /// </summary>
    /// <param name="state">The player state.</param>
    /// <param name="elapsedMs">The time since the last attack.</param>
    /// <returns>The new average, or the time since the last attack after a pause.</returns>
    private static double UpdateAverageInterval(SpeedHackState state, double elapsedMs)
    {
        if (elapsedMs > MaxAttackPauseMs)
        {
            state.AverageAttackIntervalMs = null;
            return elapsedMs;
        }

        var average = state.AverageAttackIntervalMs is { } previous
            ? previous + ((elapsedMs - previous) * AverageIntervalWeight)
            : elapsedMs;
        state.AverageAttackIntervalMs = average;
        return average;
    }
}
