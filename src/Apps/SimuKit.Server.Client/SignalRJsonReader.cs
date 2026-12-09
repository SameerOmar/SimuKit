// -----------------------------------------------------------------------
//  <copyright file="SignalRJsonReader.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net.WebSockets;
using System.Text;

namespace SimuKit.Server.Client;

internal sealed class SignalRJsonReader(ClientWebSocket socket, int maximumMessageBytes = 1_048_576)
{
    private readonly List<byte> _buffer = [];
    private readonly byte[] _receiveBuffer = new byte[8192];

    public async Task<string?> ReadMessageAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            int separator = _buffer.IndexOf(0x1e);
            if (separator >= 0)
            {
                string message = Encoding.UTF8.GetString(_buffer.Take(separator).ToArray());
                _buffer.RemoveRange(0, separator + 1);
                return message;
            }

            ValueWebSocketReceiveResult result = await socket.ReceiveAsync(_receiveBuffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            if (result.MessageType != WebSocketMessageType.Text)
                throw new InvalidDataException("SignalR server sent a non-text protocol message.");
            for (int index = 0; index < result.Count; index++) _buffer.Add(_receiveBuffer[index]);
            if (_buffer.Count > maximumMessageBytes)
                throw new InvalidDataException("SignalR server message exceeded the configured client bound.");
        }
    }
}
