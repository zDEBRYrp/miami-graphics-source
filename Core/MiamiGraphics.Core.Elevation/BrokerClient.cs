using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;

namespace MiamiGraphics.Core.Elevation;

[SupportedOSPlatform("windows")]
public sealed class BrokerClient : IDisposable
{
	private readonly NamedPipeClientStream _pipe;

	private readonly object _gate = new object();

	public bool IsConnected => _pipe.IsConnected;

	private BrokerClient(NamedPipeClientStream pipe)
	{
		_pipe = pipe;
	}

	public static BrokerClient Connect(string pipeName, int expectedServerPid, TimeSpan timeout)
	{
		NamedPipeClientStream namedPipeClientStream = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
		try
		{
			namedPipeClientStream.Connect((int)Math.Clamp(timeout.TotalMilliseconds, 1.0, 2147483647.0));
			int num = BrokerNative.ServerPid(namedPipeClientStream.SafePipeHandle);
			if (num != expectedServerPid)
			{
				throw new IOException($"канал {pipeName} держит pid {num}, а помощник - pid {expectedServerPid}");
			}
			return new BrokerClient(namedPipeClientStream);
		}
		catch
		{
			namedPipeClientStream.Dispose();
			throw;
		}
	}

	public BrokerResponse Call(BrokerRequest request)
	{
		lock (_gate)
		{
			BrokerProtocol.WriteRequest(_pipe, request);
			return BrokerProtocol.ReadResponse(_pipe);
		}
	}

	public void Dispose()
	{
		_pipe.Dispose();
	}
}
