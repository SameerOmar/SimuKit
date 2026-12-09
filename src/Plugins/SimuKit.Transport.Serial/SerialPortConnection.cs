// -----------------------------------------------------------------------
//  <copyright file="SerialPortConnection.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.IO.Ports;

namespace SimuKit.Transport.Serial;

internal interface ISerialPortConnection : IAsyncDisposable
{
    string PortName
    {
        get;
    }
    bool IsOpen
    {
        get;
    }
    ValueTask OpenAsync(CancellationToken cancellationToken);
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);
    ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken);
    ValueTask CloseAsync();
}

internal interface ISerialPortConnectionFactory
{
    ISerialPortConnection Create(string portName, SerialPortConfiguration configuration);
}

internal sealed class SerialPortConnectionFactory : ISerialPortConnectionFactory
{
    public ISerialPortConnection Create(string portName, SerialPortConfiguration configuration)
    {
        return new SerialPortConnection(portName, configuration);
    }
}

internal sealed class SerialPortConnection : ISerialPortConnection
{
    private readonly SerialPort _port;
    private int _disposed;

    public SerialPortConnection(string portName, SerialPortConfiguration configuration)
    {
        PortName = portName;
        _port = new SerialPort(portName, configuration.BaudRate, configuration.Parity, configuration.DataBits, configuration.StopBits)
        {
            Handshake = configuration.Handshake,
            DtrEnable = configuration.DtrEnable,
            ReadTimeout = configuration.ReadTimeoutMilliseconds == 0 ? SerialPort.InfiniteTimeout : configuration.ReadTimeoutMilliseconds,
            WriteTimeout = configuration.WriteTimeoutMilliseconds == 0 ? SerialPort.InfiniteTimeout : configuration.WriteTimeoutMilliseconds,
            ReadBufferSize = configuration.ReadBufferSize
        };
        if (configuration.RtsEnable is { } rts)
        {
            _port.RtsEnable = rts;
        }
    }

    public string PortName
    {
        get;
    }
    public bool IsOpen => _port.IsOpen;
    public ValueTask OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _port.Open();
        return ValueTask.CompletedTask;
    }
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        return _port.BaseStream.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        return _port.BaseStream.WriteAsync(buffer, cancellationToken);
    }

    public ValueTask CloseAsync()
    {
        if (_port.IsOpen)
        {
            _port.Close();
        }

        return ValueTask.CompletedTask;
    }
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _port.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
