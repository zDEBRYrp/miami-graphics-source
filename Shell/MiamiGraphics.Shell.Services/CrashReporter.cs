using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using MiamiGraphics.Core.CrashReports;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Shell.Services;

internal static class CrashReporter
{
	public sealed record StateDto(bool Enabled, bool DefaultEnabled, int Queued);

	private static CrashReportQueue? _queue;

	private static HangWatchdog? _dog;

	private static SupabaseClient? _client;

	private static int _uiThreadId;

	private static int _draining;

	private static int _drainScheduled;

	private static volatile string _gpu = "";

	private static volatile string _install = "";

	private static readonly string Session = Guid.NewGuid().ToString("N").Substring(0, 12);

	private static readonly DateTime StartUtc = DateTime.UtcNow;

	private static readonly string AppVersion = ComputeVersion();

	private static readonly bool Elevated = ComputeElevated();

	public static bool Enabled => CrashReportSettings.IsEnabled();

	private static string ComputeVersion()
	{
		try
		{
			Version version = Assembly.GetExecutingAssembly().GetName().Version;
			return ((object)version == null) ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
		}
		catch
		{
			return "0.0.0";
		}
	}

	private static bool ComputeElevated()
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

	public static void Init(Dispatcher ui)
	{
		try
		{
			_uiThreadId = Environment.CurrentManagedThreadId;
			_queue = new CrashReportQueue(Path.Combine(AppIdentity.DataRoot, "crash-reports"));
			_queue.SetEnabledCheck(() => Enabled);
			_dog = new HangWatchdog((Action a) =>
			{
				try
				{
					ui.BeginInvoke(a, DispatcherPriority.Normal);
					return true;
				}
				catch
				{
					return false;
				}
			}, TimeSpan.FromSeconds(2.0), TimeSpan.FromMilliseconds(250.0), OnHang, OnRecovered, () => Debugger.IsAttached || !Enabled);
			_dog.Start();
			Task.Run(async () =>
			{
				try
				{
					_install = CrashReport.HashInstall(DeviceIdService.GetOrCreate());
				}
				catch
				{
				}
				try
				{
					_gpu = GraphicsCapabilities.Detect().GpuName;
				}
				catch
				{
				}
				await Task.Delay(TimeSpan.FromSeconds(20.0));
				while (true)
				{
					try
					{
						if (_queue.Count > 0 && Enabled)
						{
							await DrainAsync(CancellationToken.None);
						}
					}
					catch
					{
					}
					await Task.Delay(TimeSpan.FromMinutes(30.0));
				}
			});
		}
		catch (Exception ex)
		{
			SessionLog.Warn("crash-report", "не запущено: " + ex.Message);
		}
	}

	public static void ReportException(string source, Exception? ex, bool fatal)
	{
		try
		{
			if (_queue != null && ex != null && Enabled)
			{
				Exception ex2 = ((ex is AggregateException ex3 && ex3.InnerExceptions.Count > 0) ? ex3.InnerExceptions[0] : ex);
				CrashReport crashReport = NewReport("exception", source, fatal);
				crashReport.ExceptionType = ex2.GetType().FullName ?? ex2.GetType().Name;
				crashReport.Message = ex2.Message;
				crashReport.Stack = StackOf(ex2);
				Enqueue(crashReport, fatal);
			}
		}
		catch
		{
		}
	}

	private static string StackOf(Exception ex)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		Exception ex2 = ex;
		while (ex2 != null && num < 4)
		{
			if (num > 0)
			{
				stringBuilder.Append("--- inner: ").Append(ex2.GetType().FullName).AppendLine(" ---");
			}
			stringBuilder.AppendLine(ex2.StackTrace ?? "   (no stack)");
			ex2 = ex2.InnerException;
			num++;
		}
		return stringBuilder.ToString();
	}

	public static void ReportJs(JsonElement? payload)
	{
		try
		{
			if (_queue == null || !payload.HasValue)
			{
				return;
			}
			JsonElement p = payload.GetValueOrDefault();
			if (p.ValueKind == JsonValueKind.Object && Enabled)
			{
				string text = S("source", 30);
				CrashReport crashReport = NewReport("js", string.IsNullOrEmpty(text) ? "js-error" : text, fatal: false);
				string text2 = S("type", 200);
				crashReport.ExceptionType = ((text2 != null && text2.Length > 0) ? text2 : "Error");
				crashReport.Message = S("message", 4000);
				crashReport.Stack = S("stack", 40000);
				string text3 = S("screen", 80);
				if (text3.Length > 0)
				{
					crashReport.Context = "ui screen: " + text3 + "\n" + crashReport.Context;
				}
				Enqueue(crashReport, fatal: false);
			}
			string S(string n, int max)
			{
				if (!p.TryGetProperty(n, out var value) || value.ValueKind != JsonValueKind.String)
				{
					return "";
				}
				string text4 = value.GetString() ?? "";
				if (text4.Length > max)
				{
					return text4.Substring(0, max);
				}
				return text4;
			}
		}
		catch
		{
		}
	}

	public static void SetScreen(string? screen)
	{
		string text = (screen ?? "").Trim();
		CrashBreadcrumbs.Screen = ((text.Length <= 80) ? text : text.Substring(0, 80));
	}

	private static void OnHang(TimeSpan elapsed)
	{
		try
		{
			if (_queue != null && Enabled)
			{
				(string Stack, bool Ok) tuple = UiStackSampler.TryCapture(_uiThreadId);
				string item = tuple.Stack;
				bool item2 = tuple.Ok;
				IReadOnlyList<string> readOnlyList = CrashBreadcrumbs.InFlightNames();
				CrashReport crashReport = NewReport("hang", "watchdog", fatal: false);
				crashReport.ExceptionType = "UiHang";
				crashReport.HangMs = (int)Math.Min(elapsed.TotalMilliseconds, 2147483647.0);
				crashReport.Message = $"UI thread not responding for {crashReport.HangMs} ms";
				string stack = (item2 ? item : string.Join("\n", readOnlyList.Select((string n) => "at bridge:" + n)));
				crashReport.Fingerprint = CrashFingerprint.Compute("hang", crashReport.ExceptionType, stack);
				crashReport.Stack = item;
				SessionLog.Warn("crash", $"UI-поток не отвечает {crashReport.HangMs} мс, команды в работе: {((readOnlyList.Count == 0) ? "-" : string.Join(", ", readOnlyList))}");
				Enqueue(crashReport, fatal: false);
			}
		}
		catch
		{
		}
	}

	private static void OnRecovered(TimeSpan total)
	{
		SessionLog.Info("crash", $"UI-поток ожил, не отвечал {total.TotalMilliseconds:0} мс");
	}

	private static CrashReport NewReport(string kind, string source, bool fatal)
	{
		return new CrashReport
		{
			Kind = kind,
			Source = source,
			Fatal = fatal,
			CreatedUtc = DateTime.UtcNow,
			Version = AppVersion,
			Branch = "public",
			Os = $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}",
			Gpu = _gpu,
			Lang = CultureInfo.InstalledUICulture.Name,
			Elevated = Elevated,
			UptimeSec = (int)Math.Min((DateTime.UtcNow - StartUtc).TotalSeconds, 2147483647.0),
			Session = Session,
			Install = _install,
			Context = CrashBreadcrumbs.Snapshot(),
			LogTail = SessionLog.Tail(12288)
		};
	}

	private static void Enqueue(CrashReport raw, bool fatal)
	{
		CrashReportQueue queue = _queue;
		if (queue == null)
		{
			return;
		}
		CrashReport crashReport = raw.Sanitize();
		CrashEnqueueResult crashEnqueueResult = queue.TryEnqueue(crashReport);
		SessionLog.Info("crash-report", $"{crashReport.Kind}/{crashReport.Source} {crashReport.Fingerprint}: {crashEnqueueResult}");
		if (crashEnqueueResult != CrashEnqueueResult.Queued)
		{
			return;
		}
		if (fatal)
		{
			try
			{
				Task.Run(() => DrainAsync(new CancellationTokenSource(TimeSpan.FromSeconds(3.0)).Token)).Wait(TimeSpan.FromSeconds(3.5));
				return;
			}
			catch
			{
				return;
			}
		}
		ScheduleDrain();
	}

	private static void ScheduleDrain()
	{
		if (Interlocked.Exchange(ref _drainScheduled, 1) == 1)
		{
			return;
		}
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(5.0));
				await DrainAsync(CancellationToken.None);
			}
			catch
			{
			}
			finally
			{
				Interlocked.Exchange(ref _drainScheduled, 0);
			}
		});
	}

	private static async Task DrainAsync(CancellationToken ct)
	{
		CrashReportQueue queue = _queue;
		if (queue == null || queue.Count == 0 || !Enabled || Interlocked.Exchange(ref _draining, 1) == 1)
		{
			return;
		}
		try
		{
			if (_client == null)
			{
				_client = new SupabaseClient();
			}
			int num = await queue.DrainAsync(async (string json, CancellationToken t) => CrashSendOutcomes.FromHttpStatus(await _client.SendCrashReportAsync(json, t)), ct);
			if (num > 0)
			{
				SessionLog.Info("crash-report", $"отправлено отчётов: {num}");
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			SessionLog.Info("crash-report", "отправка: " + ex2.Message);
		}
		finally
		{
			Interlocked.Exchange(ref _draining, 0);
		}
	}

	public static StateDto GetState()
	{
		return new StateDto(Enabled, DefaultEnabled: true, _queue?.Count ?? 0);
	}

	public static StateDto SetEnabled(bool enabled)
	{
		CrashReportSettings.Set(enabled);
		if (!enabled)
		{
			try
			{
				_queue?.Clear();
			}
			catch
			{
			}
		}
		else
		{
			ScheduleDrain();
		}
		SessionLog.Info("crash-report", enabled ? "отправка отчётов включена" : "отправка отчётов выключена, очередь очищена");
		return GetState();
	}
}
