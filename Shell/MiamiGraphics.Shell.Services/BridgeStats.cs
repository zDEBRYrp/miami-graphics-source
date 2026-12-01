using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace MiamiGraphics.Shell.Services;

public static class BridgeStats
{
	public sealed class Row
	{
		public string Command { get; init; } = "";

		public int Calls { get; set; }

		public long RequestChars { get; set; }

		public long MaxRequestChars { get; set; }

		public long ResponseChars { get; set; }

		public long MaxResponseChars { get; set; }

		public double HandlerMs { get; set; }

		public double MaxHandlerMs { get; set; }

		public double SerializeMs { get; set; }

		public double MaxSerializeMs { get; set; }
	}

	private static readonly object _gate = new object();

	private static readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>(StringComparer.Ordinal);

	public static void Record(string command, int requestChars, int responseChars, long startedAt, long serializeAt)
	{
		long timestamp = Stopwatch.GetTimestamp();
		double num = ((startedAt > 0 && serializeAt >= startedAt) ? Stopwatch.GetElapsedTime(startedAt, serializeAt).TotalMilliseconds : 0.0);
		double num2 = ((serializeAt > 0) ? Stopwatch.GetElapsedTime(serializeAt, timestamp).TotalMilliseconds : 0.0);
		lock (_gate)
		{
			if (!_rows.TryGetValue(command, out Row value))
			{
				Dictionary<string, Row> rows = _rows;
				Row row = new Row
				{
					Command = command
				};
				value = row;
				rows[command] = row;
			}
			value.Calls++;
			value.RequestChars += requestChars;
			value.MaxRequestChars = Math.Max(value.MaxRequestChars, requestChars);
			value.ResponseChars += responseChars;
			value.MaxResponseChars = Math.Max(value.MaxResponseChars, responseChars);
			value.HandlerMs += num;
			value.MaxHandlerMs = Math.Max(value.MaxHandlerMs, num);
			value.SerializeMs += num2;
			value.MaxSerializeMs = Math.Max(value.MaxSerializeMs, num2);
		}
	}

	public static List<Row> Snapshot()
	{
		lock (_gate)
		{
			return (from r in _rows.Values
				select new Row
				{
					Command = r.Command,
					Calls = r.Calls,
					RequestChars = r.RequestChars,
					MaxRequestChars = r.MaxRequestChars,
					ResponseChars = r.ResponseChars,
					MaxResponseChars = r.MaxResponseChars,
					HandlerMs = Math.Round(r.HandlerMs, 2),
					MaxHandlerMs = Math.Round(r.MaxHandlerMs, 2),
					SerializeMs = Math.Round(r.SerializeMs, 2),
					MaxSerializeMs = Math.Round(r.MaxSerializeMs, 2)
				} into r
				orderby Math.Max(r.MaxResponseChars, r.MaxRequestChars) descending
				select r).ToList();
		}
	}

	public static void Reset()
	{
		lock (_gate)
		{
			_rows.Clear();
		}
	}
}
