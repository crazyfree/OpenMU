// <copyright file="ClientSigns.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

/// <summary>
/// What a client noticed about the device it runs on. The values are part of the client serial, see <see cref="ClientReport"/>.
/// </summary>
[Flags]
public enum ClientSigns : byte
{
    /// <summary>
    /// Nothing was noticed.
    /// </summary>
    None = 0,

    /// <summary>
    /// The device names itself like an emulator.
    /// </summary>
    EmulatorDevice = 0x01,

    /// <summary>
    /// The device has a processor of a computer.
    /// </summary>
    ComputerProcessor = 0x02,

    /// <summary>
    /// The device has files of an emulator.
    /// </summary>
    EmulatorFiles = 0x04,

    /// <summary>
    /// A VPN is active on the device.
    /// </summary>
    ActiveVpn = 0x08,

    /// <summary>
    /// The device is connected over mobile data (e.g. 4G or 5G).
    /// </summary>
    MobileData = 0x10,
}
