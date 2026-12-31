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
/// <param name="DeviceId">The scrambled id of the device, or <c>null</c>, if the app couldn't find one out.</param>
/// <remarks>
/// The serial consists of "MC1", the platform ('A' = Android, 'I' = iOS), the <see cref="ClientSigns"/> as two
/// hexadecimal digits and the device id: ten characters of <see cref="DeviceIdCharacters"/>, only zeros if there is
/// none. Other clients send a constant serial.
/// </remarks>
public record ClientReport(string Platform, ClientSigns Signs, string? DeviceId)
{
    private const string Prefix = "MC1";

    private const string NoDeviceId = "0000000000";

    private const string DeviceIdCharacters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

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
    /// Gets a description whether the device is connected over mobile data.
    /// </summary>
    public string MobileData => this.Platform != "Android"
        ? "not checked"
        : this.Signs.HasFlag(ClientSigns.MobileData) ? "yes" : "no";

    /// <summary>
    /// Tries to parse the serial of a client.
    /// </summary>
    /// <param name="clientSerial">The client serial.</param>
    /// <returns>The report, or <c>null</c>, if the serial doesn't contain one.</returns>
    public static ClientReport? TryParse(string? clientSerial)
    {
        if (clientSerial is not { Length: 16 }
            || !clientSerial.StartsWith(Prefix, StringComparison.Ordinal)
            || clientSerial.AsSpan(6).ContainsAnyExcept(DeviceIdCharacters)
            || !byte.TryParse(clientSerial.AsSpan(4, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var signs))
        {
            return null;
        }

        var deviceId = clientSerial[6..] is var id and not NoDeviceId ? id : null;
        return clientSerial[3] switch
        {
            'A' => new ClientReport("Android", (ClientSigns)signs, deviceId),
            'I' => new ClientReport("iOS", (ClientSigns)signs, deviceId),
            _ => null,
        };
    }
}
