// <copyright file="AccountDisconnectResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Shared.Services;

/// <summary>
/// The result of disconnecting a logged-in account from the admin panel.
/// </summary>
public enum AccountDisconnectResult
{
    /// <summary>
    /// The game server of the account accepted the disconnect. It saves the session and then releases the login.
    /// </summary>
    Disconnected,

    /// <summary>
    /// No game server had the account online, so only its stale login at the login server was released.
    /// </summary>
    LoginReleased,
}
