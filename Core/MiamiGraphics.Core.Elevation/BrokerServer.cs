using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Elevation;

[SupportedOSPlatform("windows")]
public sealed class BrokerServer
{
	public enum ExitReason
	{
		SessionEnded,
		ParentExited,
		ConnectTimeout,
		CallerRejected,
		BadArguments,
		Failed
	}

	private readonly string _pipeName;

	private readonly int _parentPid;

	private readonly string? _expectedClientImage;

	private readonly BrokerOps _ops;

	private readonly Action<string> _log;

	public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30.0);

	public BrokerServer(string pipeName, int parentPid, string? expectedClientImage, BrokerOps ops, Action<string>? log = null)
	{
		_pipeName = pipeName;
		_parentPid = parentPid;
		_expectedClientImage = expectedClientImage;
		_ops = ops;
		_log = log ?? ((Action<string>)((string _) =>
		{
		}));
	}

	public static bool TryParseArgs(string[] args, out int parentPid, out string pipeName)
	{
		parentPid = 0;
		pipeName = "";
		foreach (string text in args)
		{
			if (text.StartsWith("--parent=", StringComparison.Ordinal))
			{
				int.TryParse(text.AsSpan("--parent=".Length), NumberStyles.None, CultureInfo.InvariantCulture, out parentPid);
			}
			else if (text.StartsWith("--pipe=", StringComparison.Ordinal))
			{
				pipeName = text.Substring("--pipe=".Length);
			}
		}
		if (parentPid > 0 && BrokerProtocol.IsValidPipeName(pipeName))
		{
			return pipeName.StartsWith("MiamiGraphics.Elevated." + parentPid.ToString(CultureInfo.InvariantCulture) + ".", StringComparison.Ordinal);
		}
		return false;
	}

	public ExitReason Run(CancellationToken cancel = default(CancellationToken))
	{
		Process processById;
		try
		{
			processById = Process.GetProcessById(_parentPid);
		}
		catch (ArgumentException)
		{
			_log($"окна pid {_parentPid} уже нет - выходим");
			return ExitReason.ParentExited;
		}
		using (processById)
		{
			try
			{
				using Process process = Process.GetCurrentProcess();
				if (processById.StartTime > process.StartTime)
				{
					_log($"pid {_parentPid} моложе помощника - не окно, которое нас запустило");
					return ExitReason.CallerRejected;
				}
			}
			catch (Exception ex2)
			{
				_log("время старта окна не прочитать: " + ex2.Message);
				return ExitReason.CallerRejected;
			}
			CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
			try
			{
				ManualResetEventSlim parentGone = new ManualResetEventSlim();
				try
				{
					processById.WaitForExitAsync(stop.Token).ContinueWith((Task t) =>
					{
						if (t.IsCompletedSuccessfully)
						{
							parentGone.Set();
							stop.Cancel();
						}
					}, TaskScheduler.Default);
					NamedPipeServerStream pipe;
					try
					{
						pipe = CreatePipe();
					}
					catch (Exception ex3)
					{
						_log("канал не создан: " + ex3.Message);
						return ExitReason.Failed;
					}
					using (pipe)
					{
						try
						{
							if (!pipe.WaitForConnectionAsync(stop.Token).Wait(ConnectTimeout))
							{
								_log("окно не подключилось за " + ConnectTimeout.TotalSeconds + " с - выходим");
								return ExitReason.ConnectTimeout;
							}
						}
						catch (AggregateException) when (parentGone.IsSet)
						{
							return ExitReason.ParentExited;
						}
						catch (AggregateException ex5) when (ex5.InnerException is OperationCanceledException)
						{
							return ExitReason.SessionEnded;
						}
						if (!VerifyClient(pipe, out string why))
						{
							_log("собеседник отклонён: " + why);
							try
							{
								pipe.Disconnect();
							}
							catch
							{
							}
							return ExitReason.CallerRejected;
						}
						_log($"окно pid {_parentPid} подключено, операции: {string.Join(", ", _ops.Names)}");
						using (stop.Token.Register(() =>
						{
							try
							{
								pipe.Dispose();
							}
							catch
							{
							}
						}))
						{
							return Serve(pipe, parentGone);
						}
					}
				}
				finally
				{
					if (parentGone != null)
					{
						((IDisposable)parentGone).Dispose();
					}
				}
			}
			finally
			{
				if (stop != null)
				{
					((IDisposable)stop).Dispose();
				}
			}
		}
	}

	private ExitReason Serve(NamedPipeServerStream pipe, ManualResetEventSlim parentGone)
	{
		while (true)
		{
			BrokerRequest brokerRequest;
			try
			{
				brokerRequest = BrokerProtocol.ReadRequest(pipe);
			}
			catch (Exception ex) when ((ex is IOException || ex is ObjectDisposedException) ? true : false)
			{
				return parentGone.IsSet ? ExitReason.ParentExited : ExitReason.SessionEnded;
			}
			catch (Exception ex2)
			{
				_log("негодный кадр от окна: " + ex2.Message);
				return ExitReason.Failed;
			}
			if ((object)brokerRequest == null)
			{
				break;
			}
			BrokerResponse brokerResponse = _ops.Execute(brokerRequest);
			Action<string> log = _log;
			string text = BrokerProtocol.Describe(brokerRequest);
			string? text2;
			if (brokerResponse.Ok)
			{
				text2 = "ок";
			}
			else
			{
				text2 = (brokerResponse.Rejected ? ("отказ: " + brokerResponse.Detail) : "ошибка");
			}
			log(text + " -> " + text2);
			try
			{
				BrokerProtocol.WriteResponse(pipe, brokerResponse);
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is ObjectDisposedException) ? true : false)
			{
				return parentGone.IsSet ? ExitReason.ParentExited : ExitReason.SessionEnded;
			}
		}
		if (!parentGone.IsSet)
		{
			return ExitReason.SessionEnded;
		}
		return ExitReason.ParentExited;
	}

	private NamedPipeServerStream CreatePipe()
	{
		SecurityIdentifier securityIdentifier = BrokerNative.ProcessUser(_parentPid) ?? WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("SID пользователя не прочитан");
		PipeSecurity pipeSecurity = new PipeSecurity();
		pipeSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		pipeSecurity.AddAccessRule(new PipeAccessRule(securityIdentifier, PipeAccessRights.ReadWrite, AccessControlType.Allow));
		pipeSecurity.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
		SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
		if ((object)user != null && !user.Equals(securityIdentifier))
		{
			pipeSecurity.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
		}
		return NamedPipeServerStreamAcl.Create(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, pipeSecurity);
	}

	private bool VerifyClient(NamedPipeServerStream pipe, out string why)
	{
		int num;
		try
		{
			num = BrokerNative.ClientPid(pipe.SafePipeHandle);
		}
		catch (Exception ex)
		{
			why = "pid собеседника не прочитан: " + ex.Message;
			return false;
		}
		if (num != _parentPid)
		{
			why = $"pid {num}, а ждали окно {_parentPid}";
			return false;
		}
		if (_expectedClientImage != null)
		{
			string text = BrokerNative.ImagePath(num);
			if (text == null)
			{
				why = "путь exe собеседника не прочитан";
				return false;
			}
			if (!SameFile(text, _expectedClientImage))
			{
				why = "exe собеседника " + text + ", а ждали " + _expectedClientImage;
				return false;
			}
		}
		why = "";
		return true;
	}

	internal static bool SameFile(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}
}
