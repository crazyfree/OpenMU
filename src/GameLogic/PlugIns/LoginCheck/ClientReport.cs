// <copyright file="ClientReport.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

using System.Globalization;

/// <summary>
/// The report about its device which our mobile app sends as client serial at the login.
/// </summary>
/// <param name="Platform">The platform of the app.</param>
/// <param name="Signs">The signs which the app noticed. Only the Android app looks for them.</param>
/// <remarks>
/// The serial consists of "MC1", the platform ('A' = Android, 'I' = iOS), the <see cref="ClientSigns"/> as two
/// hexadecimal digits and ten zeros which are reserved. Other clients send a constant serial.
/// </remarks>
public record ClientReport(string Platform, ClientSigns Signs)
{
    private const string Prefix = "MC1";

    private const string Reserved = "0000000000";

    private const ClientSigns EmulatorSigns = ClientSigns.EmulatorDevice | ClientSigns.ComputerProcessor | ClientSigns.EmulatorFiles;

    /// <summary>
    /// Gets a description of the emulator signs.
    /// </summary>
    public string Emulator => this.Platform != "Android"
        ? "not checked"
        : (this.Signs & EmulatorSigns) is var signs and not ClientSigns.None ? $"yes ({signs})" : "no";

    /// <summary>
    /// Gets a description of the VPN state of the device.
    /// </summary>
    public string Vpn => this.Platform != "Android"
        ? "not checked"
        : this.Signs.HasFlag(ClientSigns.ActiveVpn) ? "yes" : "no";

    /// <summary>
    /// Tries to parse the serial of a client.
    /// </summary>
    /// <param name="clientSerial">The client serial.</param>
    /// <returns>The report, or <c>null</c>, if the serial doesn't contain one.</returns>
    public static ClientReport? TryParse(string? clientSerial)
    {
        if (clientSerial is not { Length: 16 }
            || !clientSerial.StartsWith(Prefix, StringComparison.Ordinal)
            || !clientSerial.EndsWith(Reserved, StringComparison.Ordinal)
            || !byte.TryParse(clientSerial.AsSpan(4, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var signs))
        {
            return null;
        }

        return clientSerial[3] switch
        {
            'A' => new ClientReport("Android", (ClientSigns)signs),
            'I' => new ClientReport("iOS", (ClientSigns)signs),
            _ => null,
        };
    }
}
