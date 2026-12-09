// -----------------------------------------------------------------------
//  <copyright file="NetworkTransportHelpers.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using SimuKit.Abstractions.Models;

namespace SimuKit.Transport.Network;

internal static class NetworkTransportHelpers
{
    public static Channel<TransportEnvelope> CreateQueue(int capacity) => Channel.CreateBounded<TransportEnvelope>(new BoundedChannelOptions(capacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });

    public static void EnsureNotStarted(CancellationTokenSource? lifetime, int stopped)
    {
        if (lifetime is not null || Volatile.Read(ref stopped) != 0) throw new InvalidOperationException("Network transport can be started only once.");
    }

    public static string FormatAddress(string scheme, IPEndPoint endpoint)
    {
        string host = endpoint.AddressFamily == AddressFamily.InterNetworkV6 ? "[" + endpoint.Address + "]" : endpoint.Address.ToString();
        return scheme + "://" + host + ":" + endpoint.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static async Task IgnoreCancellation(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (SocketException)
        {
        }
    }
}
