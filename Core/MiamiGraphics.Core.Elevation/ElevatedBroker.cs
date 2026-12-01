using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Principal;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Elevation;

[SupportedOSPlatform("windows")]
public sealed class ElevatedBroker
{
	private const int ErrorCancelled = 1223;

	private readonly Func<bool> _isElevated;

	private readonly BrokerOps _ops;

	private readonly Func<string, int, int> _launchHelper;

	private readonly object _gate = new object();

	private BrokerClient? _client;

	public static ElevatedBroker Shared { get; } = new ElevatedBroker(IsProcessElevated, BrokerOps.Default, LaunchSelfElevated);

	public static Action<string>? Log { get; set; }

	public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(20.0);

	public ElevatedBroker(Func<bool> isElevated, BrokerOps ops, Func<string, int, int> launchHelper)
	{
		_isElevated = isElevated;
		_ops = ops;
		_launchHelper = launchHelper;
	}

	public BrokerResponse Invoke(string op, string arg)
	{
		BrokerRequest brokerRequest = new BrokerRequest(op, arg);
		if (_isElevated())
		{
			return _ops.Execute(brokerRequest);
		}
		lock (_gate)
		{
			if (_client == null || !_client.IsConnected)
			{
				_client?.Dispose();
				_client = null;
				BrokerClient brokerClient = StartHelper(out BrokerResponse error);
				if (brokerClient == null)
				{
					return error;
				}
				_client = brokerClient;
			}
			try
			{
				return _client.Call(brokerRequest);
			}
			catch (Exception ex)
			{
				Log?.Invoke("помощник: обрыв на " + BrokerProtocol.Describe(brokerRequest) + ": " + ex.Message);
				_client.Dispose();
				_client = null;
				return new BrokerResponse(Ok: false, Loc.T("elevation.helperLost", ("reason", ex.Message)));
			}
		}
	}

	private BrokerClient? StartHelper(out BrokerResponse? error)
	{
		error = null;
		int processId = Environment.ProcessId;
		string text = BrokerProtocol.NewPipeName(processId);
		int num;
		try
		{
			num = _launchHelper(text, processId);
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			Log?.Invoke("помощник: человек отказал в UAC");
			error = new BrokerResponse(Ok: false, Loc.T("elevation.declined"));
			return null;
		}
		catch (Exception ex2)
		{
			Log?.Invoke("помощник не запустился: " + ex2.Message);
			error = new BrokerResponse(Ok: false, Loc.T("elevation.helperFailed", ("reason", ex2.Message)));
			return null;
		}
		try
		{
			BrokerClient result = BrokerClient.Connect(text, num, ConnectTimeout);
			Log?.Invoke($"помощник pid {num} подключён");
			return result;
		}
		catch (Exception ex3)
		{
			Log?.Invoke($"к помощнику pid {num} не подключиться: {ex3.Message}");
			error = new BrokerResponse(Ok: false, Loc.T("elevation.helperFailed", ("reason", ex3.Message)));
			return null;
		}
	}

	public static bool IsProcessElevated()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	private static int LaunchSelfElevated(string pipeName, int parentPid)
	{
		string processPath = Environment.ProcessPath;
		if (string.IsNullOrEmpty(processPath) || !File.Exists(processPath))
		{
			throw new FileNotFoundException("exe лаунчера не найден", processPath);
		}
		using Process process = Process.Start(new ProcessStartInfo(processPath)
		{
			UseShellExecute = true,
			Verb = "runas",
			Arguments = $"{"--elevated-broker"} {"--parent="}{parentPid} {"--pipe="}{pipeName}",
			WorkingDirectory = (Path.GetDirectoryName(processPath) ?? "")
		}) ?? throw new InvalidOperationException("Process.Start вернул null");
		return process.Id;
	}
}
