// <copyright file="ClientListenerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.ConnectServer.Tests;

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.PlugIns;

/// <summary>
/// Tests for the <see cref="ClientListener"/>.
/// </summary>
[TestFixture]
internal class ClientListenerTest
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Tests that a disconnected client is released. Its timer, which checks for a timeout,
    /// would otherwise keep it and its connection alive forever.
    /// </summary>
    [Test]
    public async Task DisconnectedClientIsReleasedAsync()
    {
        var port = GetFreePort();
        var settings = new Mock<IConnectServerSettings>();
        settings.Setup(s => s.ClientListenerPort).Returns(port);
        settings.Setup(s => s.Timeout).Returns(TimeSpan.FromMinutes(1));
        settings.Setup(s => s.MaximumReceiveSize).Returns(50);
        settings.Setup(s => s.ListenerBacklog).Returns(10);
        var listener = new ClientListener(new TestConnectServer(settings.Object), NullLoggerFactory.Instance);
        listener.StartListener();
        try
        {
            var reference = await ConnectAndDisconnectAsync(listener, port).ConfigureAwait(false);

            await WaitUntilAsync(() => IsCollected(reference), "The disconnected client is still reachable.").ConfigureAwait(false);
        }
        finally
        {
            listener.StopListener();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> ConnectAndDisconnectAsync(ClientListener listener, int port)
    {
        using var tcpClient = new TcpClient();
        await tcpClient.ConnectAsync(IPAddress.Loopback, port).ConfigureAwait(false);
        await WaitUntilAsync(() => listener.Clients.Count == 1, "The client was not accepted.").ConfigureAwait(false);
        var reference = GetClientReference(listener);
        tcpClient.Close();
        await WaitUntilAsync(() => listener.Clients.Count == 0, "The client was not removed.").ConfigureAwait(false);
        return reference;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference GetClientReference(ClientListener listener) => new(listener.Clients.Single());

    [MethodImpl(MethodImplOptions.NoInlining)]
    [SuppressMessage("Major Code Smell", "S1215:\"GC.Collect\" should not be called", Justification = "Forcing a collection is what this test is for.")]
    private static bool IsCollected(WeakReference reference)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return !reference.IsAlive;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string failureMessage)
    {
        var deadline = DateTime.UtcNow.Add(Timeout);
        while (!condition())
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), failureMessage);
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    private static int GetFreePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    private sealed class TestConnectServer(IConnectServerSettings settings) : global::MUnique.OpenMU.ConnectServer.IConnectServer
    {
        public ConcurrentDictionary<ushort, byte[]> ConnectInfos { get; } = new();

        public ServerList ServerList { get; } = new(default);

        public IConnectServerSettings Settings { get; } = settings;

        public ClientVersion ClientVersion => default;
    }
}
