using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MiamiGraphics.Core.System.Disk;

public sealed class PdhDiskSensor : IDiskSensor, IDisposable
{
	private struct PdhFmtCounterValue
	{
		public uint CStatus;

		public double DoubleValue;
	}

	private struct PdhFmtCounterValueItem
	{
		public nint Name;

		public PdhFmtCounterValue Value;
	}

	private nint _query;

	private nint _idle;

	private nint _queue;

	private nint _latency;

	private const uint PdhFmtDouble = 512u;

	private const uint PdhFmtNoCap100 = 32768u;

	private const uint PdhMoreData = 2147485650u;

	public string Kind => "pdh";

	public bool TryOpen()
	{
		if (_query != IntPtr.Zero)
		{
			return true;
		}
		if (!OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			if (PdhOpenQueryW(null, IntPtr.Zero, out var query) != 0)
			{
				return false;
			}
			if (PdhAddEnglishCounterW(query, "\\PhysicalDisk(*)\\% Idle Time", IntPtr.Zero, out var counter) != 0 || PdhAddEnglishCounterW(query, "\\PhysicalDisk(*)\\Avg. Disk Queue Length", IntPtr.Zero, out var counter2) != 0 || PdhAddEnglishCounterW(query, "\\PhysicalDisk(*)\\Avg. Disk sec/Transfer", IntPtr.Zero, out var counter3) != 0)
			{
				PdhCloseQuery(query);
				return false;
			}
			_query = query;
			_idle = counter;
			_queue = counter2;
			_latency = counter3;
			PdhCollectQueryData(_query);
			return true;
		}
		catch (Exception ex) when ((ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException) ? true : false)
		{
			return false;
		}
	}

	public IReadOnlyDictionary<string, DiskSample>? Read()
	{
		if (_query == IntPtr.Zero)
		{
			return null;
		}
		if (PdhCollectQueryData(_query) != 0)
		{
			throw new InvalidOperationException("PdhCollectQueryData");
		}
		Dictionary<string, double> dictionary = ReadArray(_idle);
		if (dictionary == null || dictionary.Count == 0)
		{
			return null;
		}
		Dictionary<string, double> dictionary2 = ReadArray(_queue);
		Dictionary<string, double> dictionary3 = ReadArray(_latency);
		Dictionary<string, DiskSample> dictionary4 = new Dictionary<string, DiskSample>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text2, num2) in dictionary)
		{
			if (!string.Equals(text2, "_Total", StringComparison.OrdinalIgnoreCase))
			{
				double busyPercent = Math.Clamp(100.0 - num2, 0.0, 100.0);
				double queueLength = ((dictionary2 != null && dictionary2.TryGetValue(text2, out var value)) ? Math.Max(0.0, value) : 0.0);
				double latencyMs = ((dictionary3 != null && dictionary3.TryGetValue(text2, out var value2)) ? (Math.Max(0.0, value2) * 1000.0) : 0.0);
				dictionary4[text2] = new DiskSample(busyPercent, queueLength, latencyMs);
			}
		}
		if (dictionary4.Count <= 0)
		{
			return null;
		}
		return dictionary4;
	}

	private static Dictionary<string, double>? ReadArray(nint counter)
	{
		uint bufferSize = 0u;
		if (PdhGetFormattedCounterArrayW(counter, 33280u, ref bufferSize, out var _, IntPtr.Zero) != 2147485650u || bufferSize == 0)
		{
			return null;
		}
		nint num = Marshal.AllocHGlobal((int)bufferSize);
		try
		{
			if (PdhGetFormattedCounterArrayW(counter, 33280u, ref bufferSize, out var itemCount2, num) != 0)
			{
				return null;
			}
			Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			int num2 = Marshal.SizeOf<PdhFmtCounterValueItem>();
			for (int i = 0; i < itemCount2; i++)
			{
				PdhFmtCounterValueItem pdhFmtCounterValueItem = Marshal.PtrToStructure<PdhFmtCounterValueItem>(num + i * num2);
				if (pdhFmtCounterValueItem.Value.CStatus <= 1)
				{
					string text = Marshal.PtrToStringUni(pdhFmtCounterValueItem.Name);
					if (!string.IsNullOrEmpty(text) && double.IsFinite(pdhFmtCounterValueItem.Value.DoubleValue))
					{
						dictionary[text] = pdhFmtCounterValueItem.Value.DoubleValue;
					}
				}
			}
			return dictionary;
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}

	public void Dispose()
	{
		nint query = _query;
		_query = IntPtr.Zero;
		if (query != IntPtr.Zero)
		{
			try
			{
				PdhCloseQuery(query);
			}
			catch
			{
			}
		}
	}

	[DllImport("pdh.dll", CharSet = CharSet.Unicode)]
	private static extern uint PdhOpenQueryW(string? dataSource, nint userData, out nint query);

	[DllImport("pdh.dll", CharSet = CharSet.Unicode)]
	private static extern uint PdhAddEnglishCounterW(nint query, string fullCounterPath, nint userData, out nint counter);

	[DllImport("pdh.dll")]
	private static extern uint PdhCollectQueryData(nint query);

	[DllImport("pdh.dll", CharSet = CharSet.Unicode)]
	private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, out uint itemCount, nint itemBuffer);

	[DllImport("pdh.dll")]
	private static extern uint PdhCloseQuery(nint query);
}
