// <copyright file="IHasClientSerial.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// Interface for objects that expose the serial which the game client sent at the login.
/// </summary>
public interface IHasClientSerial
{
    /// <summary>
    /// Gets the serial of the last login request, or <c>null</c>, if the client didn't send one.
    /// </summary>
    /// <remarks>It comes from the client, so it can be faked.</remarks>
    string? ClientSerial { get; }
}
