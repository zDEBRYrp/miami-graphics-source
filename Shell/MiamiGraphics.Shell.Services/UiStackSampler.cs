using System;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Diagnostics.Runtime;

namespace MiamiGraphics.Shell.Services;

internal static class UiStackSampler
{
	private const int MaxFrames = 60;

	private static long _lastTick;

	public static (string Stack, bool Ok) TryCapture(int managedThreadId)
	{
		long tickCount = Environment.TickCount64;
		long num = Interlocked.Exchange(ref _lastTick, tickCount);
		if (num != 0L && tickCount - num < 300000)
		{
			return (Stack: "(stack skipped: sampled recently)", Ok: false);
		}
		try
		{
			using DataTarget dataTarget = DataTarget.AttachToProcess(Environment.ProcessId, suspend: false);
			ClrInfo clrInfo = dataTarget.ClrVersions.FirstOrDefault();
			if (clrInfo == null)
			{
				return (Stack: "(stack unavailable: no CLR found)", Ok: false);
			}
			using ClrRuntime clrRuntime = clrInfo.CreateRuntime();
			ClrThread clrThread = clrRuntime.Threads.FirstOrDefault((ClrThread t) => t.ManagedThreadId == managedThreadId);
			if (clrThread == null)
			{
				return (Stack: "(stack unavailable: UI thread not found)", Ok: false);
			}
			StringBuilder stringBuilder = new StringBuilder();
			int num2 = 0;
			foreach (ClrStackFrame item in clrThread.EnumerateStackTrace())
			{
				string value = item.Method?.Signature ?? item.ToString();
				if (!string.IsNullOrWhiteSpace(value))
				{
					stringBuilder.Append("   at ").AppendLine(value);
					if (++num2 >= 60)
					{
						break;
					}
				}
			}
			return (num2 == 0) ? (Stack: "(stack unavailable: empty)", Ok: false) : (Stack: stringBuilder.ToString(), Ok: true);
		}
		catch (Exception ex)
		{
			return (Stack: $"(stack unavailable: {ex.GetType().Name}: {ex.Message})", Ok: false);
		}
	}
}
