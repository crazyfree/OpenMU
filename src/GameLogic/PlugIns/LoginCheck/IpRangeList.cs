// <copyright file="IpRangeList.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

/// <summary>
/// A list of IPv4 address ranges with a fast lookup.
/// </summary>
public class IpRangeList
{
    private readonly uint[] _starts;

    private readonly uint[] _ends;

    private IpRangeList(IReadOnlyCollection<(uint Start, uint End)> ranges)
    {
        this._starts = ranges.Select(r => r.Start).ToArray();
        this._ends = ranges.Select(r => r.End).ToArray();
    }

    /// <summary>
    /// Gets the number of separate ranges.
    /// </summary>
    public int Count => this._starts.Length;

    /// <summary>
    /// Parses a text with one address or network (e.g. "10.0.0.0/8") per line. Other lines, like comments and
    /// IPv6 networks, are ignored.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The parsed list.</returns>
    public static IpRangeList Parse(string text)
    {
        var ranges = new List<(uint Start, uint End)>();
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (TryParseRange(line.Trim(), out var range))
            {
                ranges.Add(range);
            }
        }

        ranges.Sort();
        var merged = new List<(uint Start, uint End)>(ranges.Count);
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return new IpRangeList(merged);
    }

    /// <summary>
    /// Determines whether the list contains the address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns><c>true</c>, if the address is in one of the ranges.</returns>
    public bool Contains(IPAddress address)
    {
        if (!TryGetValue(address, out var value))
        {
            return false;
        }

        var index = Array.BinarySearch(this._starts, value);
        if (index < 0)
        {
            index = ~index - 1;
        }

        return index >= 0 && value <= this._ends[index];
    }

    private static bool TryParseRange(ReadOnlySpan<char> text, out (uint Start, uint End) range)
    {
        range = default;
        var prefixLength = 32;
        if (text.IndexOf('/') is var separator and >= 0)
        {
            if (!int.TryParse(text[(separator + 1)..], out prefixLength) || prefixLength is < 1 or > 32)
            {
                return false;
            }

            text = text[..separator];
        }

        if (!IPAddress.TryParse(text, out var address) || !TryGetValue(address, out var value))
        {
            return false;
        }

        var hostMask = (uint)((1UL << (32 - prefixLength)) - 1);
        range = (value & ~hostMask, value | hostMask);
        return true;
    }

    private static bool TryGetValue(IPAddress address, out uint value)
    {
        value = 0;
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        value = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        return true;
    }
}
