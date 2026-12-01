using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class LegitCoreShadow
{
	public sealed record LegitShadowArgs(string Manifest, string Patch, string? Clean, string? Game, string? Keys, string? PsoNames);

	public sealed class Ticket
	{
		internal string Name = "";

		internal string Id = "";

		internal string Dir = "";

		internal Task<CoreOutcome> Core;
	}

	internal sealed class CoreOutcome
	{
		public string? Result;

		public string? Key;

		public string? Detail;

		public long Ms = -1L;

		public JsonElement Report;

		public string Version = "";
	}

	public sealed class Snapshot
	{
		public string Verdict = "";

		public string Title = "";

		public string Text = "";

		public List<string> Reasons = new List<string>();

		public int Danger;

		public int Warning;

		public int Changed;

		public int Added;

		public int Deleted;

		public int Checked;

		public int Unverified;

		public List<string> Findings = new List<string>();

		public static Snapshot Of(LegitReport r)
		{
			return new Snapshot
			{
				Verdict = r.Verdict.ToString(),
				Title = (r.VerdictTitle ?? ""),
				Text = (r.VerdictText ?? ""),
				Reasons = r.VerdictReasons.ToList(),
				Danger = r.DangerCount,
				Warning = r.WarningCount,
				Changed = r.ChangedCount,
				Added = r.AddedCount,
				Deleted = r.DeletedCount,
				Checked = r.CheckedCount,
				Unverified = r.Unverified.Count,
				Findings = r.Findings.Select((LegitFileFinding f) => $"{f.Path}|{f.Change}|{f.Severity}").ToList()
			};
		}

		public static Snapshot OfCore(JsonElement r)
		{
			return new Snapshot
			{
				Verdict = (r.GetProperty("verdict").GetString() ?? ""),
				Title = Render(r.GetProperty("title")),
				Text = Render(r.GetProperty("text")),
				Reasons = r.GetProperty("reasons").EnumerateArray().Select(Render)
					.ToList(),
				Danger = r.GetProperty("danger").GetInt32(),
				Warning = r.GetProperty("warning").GetInt32(),
				Changed = r.GetProperty("changed").GetInt32(),
				Added = r.GetProperty("added").GetInt32(),
				Deleted = r.GetProperty("deleted").GetInt32(),
				Checked = r.GetProperty("checked").GetInt32(),
				Unverified = r.GetProperty("unverified").GetArrayLength(),
				Findings = (from f in r.GetProperty("findings").EnumerateArray()
					select $"{f.GetProperty("path").GetString()}|{f.GetProperty("change").GetString()}|{f.GetProperty("severity").GetString()}").ToList()
			};
		}
	}

	internal const int MaxPending = 2;

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static int _pending;

	private static readonly List<Task> Running = new List<Task>();

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<MgCore, LegitShadowArgs, CancellationToken, Task<MgCoreResult>> _run = (MgCore core, LegitShadowArgs a, CancellationToken ct) => core.LegitRedux(a.Manifest, a.Patch, a.Clean, a.Game, a.Keys, a.PsoNames, ct);

	private static string? _psoDir;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_legit_shadow");

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	public static string? OffReason()
	{
		object obj = LegitCoreShadowSwitch.DisabledReason();
		if (obj == null)
		{
			if (TrippedBy != null)
			{
				return "legit.tripped";
			}
			obj = null;
		}
		return (string?)obj;
	}

	public static Ticket? Start(string name, string id, string manifestJson, string? patchDir, string? cleanRpf, string? gtaRoot, string? keysDir)
	{
		try
		{
			if (OffReason() != null)
			{
				return null;
			}
			if (string.IsNullOrWhiteSpace(keysDir) || !File.Exists(Path.Combine(keysDir, "gtav_ng_key.dat")))
			{
				Write(new LegitShadowRecord
				{
					Name = name,
					Id = id,
					Result = "skipped",
					Key = "legit.no_keys"
				});
				return null;
			}
			if (Interlocked.Increment(ref _pending) > 2)
			{
				Interlocked.Decrement(ref _pending);
				Write(new LegitShadowRecord
				{
					Name = name,
					Id = id,
					Result = "skipped_busy"
				});
				return null;
			}
			Ticket ticket = new Ticket
			{
				Name = name,
				Id = id
			};
			string psoNames;
			try
			{
				psoNames = PsoNamesDir();
				ticket.Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				Directory.CreateDirectory(ticket.Dir);
				File.WriteAllText(Path.Combine(ticket.Dir, "manifest.json"), manifestJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			catch (Exception ex)
			{
				Cleanup(ticket);
				Write(new LegitShadowRecord
				{
					Name = name,
					Id = id,
					Result = "skipped",
					Key = "legit.prepare",
					Detail = ex.GetType().Name + ": " + ex.Message
				});
				return null;
			}
			string text = patchDir;
			if (string.IsNullOrWhiteSpace(text) || !Directory.Exists(text))
			{
				text = Path.Combine(ticket.Dir, "no_patch");
				Directory.CreateDirectory(text);
			}
			LegitShadowArgs args = new LegitShadowArgs(Path.Combine(ticket.Dir, "manifest.json"), text, NullIfMissing(cleanRpf), string.IsNullOrWhiteSpace(gtaRoot) ? null : gtaRoot, keysDir, psoNames);
			ticket.Core = Task.Run(() => RunCoreAsync(args));
			return ticket;
		}
		catch
		{
			return null;
		}
	}

	public static void Finish(Ticket? t, LegitReport mg, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		Snapshot snap;
		try
		{
			snap = Snapshot.Of(mg);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception e = ex2;
			Track(t, t.Core.ContinueWith((Task<CoreOutcome> _) =>
			{
				Cleanup(t);
				Write(new LegitShadowRecord
				{
					Name = t.Name,
					Id = t.Id,
					Result = "error",
					Key = "legit.mg_snapshot",
					Detail = e.GetType().Name
				});
			}, TaskScheduler.Default));
			return;
		}
		Track(t, t.Core.ContinueWith((Task<CoreOutcome> c) =>
		{
			Compare(t, snap, mgMs, c.Result);
		}, TaskScheduler.Default));
	}

	public static void MgFailed(Ticket? t, Exception e, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		Track(t, t.Core.ContinueWith((Task<CoreOutcome> c) =>
		{
			CoreOutcome result = c.Result;
			LegitShadowRecord legitShadowRecord = Base(t, result);
			legitShadowRecord.MgMs = mgMs;
			legitShadowRecord.Result = "mg_failed";
			LegitShadowRecord legitShadowRecord2 = legitShadowRecord;
			if (legitShadowRecord2.Key == null)
			{
				string text = (legitShadowRecord2.Key = "legit.mg_exception");
			}
			legitShadowRecord.Detail = e.GetType().Name + ": " + e.Message;
			Cleanup(t);
			Write(legitShadowRecord);
		}, TaskScheduler.Default));
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static void Track(Ticket t, Task task)
	{
		lock (Gate)
		{
			Running.Add(task);
		}
		task.ContinueWith((Task _) =>
		{
			lock (Gate)
			{
				Running.Remove(task);
			}
		}, TaskScheduler.Default);
	}

	private static async Task<CoreOutcome> RunCoreAsync(LegitShadowArgs a)
	{
		CoreOutcome o = new CoreOutcome();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				o.Result = "core_unavailable";
				o.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				o.Detail = mgCoreLoadResult.Message;
				Trip(o.Key, mgCoreLoadResult.Message);
				return o;
			}
			o.Version = CoreReduxDll.BuildOf(core);
			Stopwatch sw = Stopwatch.StartNew();
			MgCoreResult mgCoreResult;
			using (CancellationTokenSource cts = new CancellationTokenSource(Timeout))
			{
				try
				{
					mgCoreResult = await _run(core, a, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					o.Ms = sw.ElapsedMilliseconds;
					o.Result = "timeout";
					o.Key = "legit.timeout";
					o.Detail = $"{(int)Timeout.TotalSeconds} с";
					return o;
				}
			}
			o.Ms = sw.ElapsedMilliseconds;
			if (!mgCoreResult.Ok)
			{
				o.Result = "core_failed";
				o.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				o.Detail = mgCoreResult.Error?.Message;
				return o;
			}
			o.Report = mgCoreResult.Result;
			return o;
		}
		catch (Exception ex2)
		{
			o.Result = "error";
			o.Key = "legit.core_exception";
			o.Detail = ex2.GetType().Name + ": " + ex2.Message;
			return o;
		}
	}

	private static LegitShadowRecord Base(Ticket t, CoreOutcome o)
	{
		return new LegitShadowRecord
		{
			Name = t.Name,
			Id = t.Id,
			CoreMs = o.Ms,
			CoreVersion = o.Version,
			Key = o.Key,
			Detail = o.Detail
		};
	}

	private static void Compare(Ticket t, Snapshot mg, long mgMs, CoreOutcome o)
	{
		LegitShadowRecord legitShadowRecord = Base(t, o);
		legitShadowRecord.MgMs = mgMs;
		legitShadowRecord.Mg = mg;
		try
		{
			if (o.Result != null)
			{
				legitShadowRecord.Result = o.Result;
				return;
			}
			Snapshot core = Snapshot.OfCore(o.Report);
			legitShadowRecord.Core = core;
			List<string> list = new List<string>();
			if (core.Verdict != mg.Verdict)
			{
				list.Add("verdict");
			}
			if (!core.Reasons.SequenceEqual(mg.Reasons))
			{
				list.Add("reasons");
			}
			if (core.Title != mg.Title)
			{
				list.Add("title");
			}
			if (core.Text != mg.Text)
			{
				list.Add("text");
			}
			(string, int, int)[] array = new (string, int, int)[8]
			{
				("danger", mg.Danger, core.Danger),
				("warning", mg.Warning, core.Warning),
				("changed", mg.Changed, core.Changed),
				("added", mg.Added, core.Added),
				("deleted", mg.Deleted, core.Deleted),
				("checked", mg.Checked, core.Checked),
				("unverified", mg.Unverified, core.Unverified),
				("findings", mg.Findings.Count, core.Findings.Count)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (item, num, num2) = array[i];
				if (num != num2)
				{
					list.Add(item);
				}
			}
			if (!list.Contains("findings") && !mg.Findings.SequenceEqual(core.Findings))
			{
				list.Add("findings");
			}
			legitShadowRecord.Diffs = list;
			legitShadowRecord.Result = ((list.Count == 0) ? "equal" : "diff");
			if (list.Count > 0)
			{
				legitShadowRecord.Detail = string.Join("; ", from d in list
					select FirstDiff(mg, core, d) into x
					where !string.IsNullOrEmpty(x)
					select x);
			}
		}
		catch (Exception ex)
		{
			legitShadowRecord.Result = "error";
			legitShadowRecord.Key = "legit.compare";
			legitShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message;
		}
		finally
		{
			Cleanup(t);
			Write(legitShadowRecord);
		}
	}

	private static string? FirstDiff(Snapshot mg, Snapshot core, string what)
	{
		switch (what)
		{
		case "reasons":
		{
			for (int num = 0; num < Math.Max(mg.Reasons.Count, core.Reasons.Count); num++)
			{
				string text = ((num < mg.Reasons.Count) ? mg.Reasons[num] : "(нет)");
				string text2 = ((num < core.Reasons.Count) ? core.Reasons[num] : "(нет)");
				if (text != text2)
				{
					return $"причина {num + 1}: прежний «{text}», ядро «{text2}»";
				}
			}
			return null;
		}
		case "verdict":
			return "вердикт: прежний " + mg.Verdict + ", ядро " + core.Verdict;
		case "findings":
		{
			IEnumerable<string> values = (from f in mg.Findings.Except(core.Findings).Take(3)
				select "прежний " + f).Concat(from f in core.Findings.Except(mg.Findings).Take(3)
				select "ядро " + f);
			return string.Join("; ", values);
		}
		default:
			return null;
		}
	}

	internal static string PsoNamesDir()
	{
		lock (Gate)
		{
			Assembly assembly = typeof(LegitCheckService).Assembly;
			List<string> list = (from n in assembly.GetManifestResourceNames()
				where n.Contains(".pso.", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
				select n).ToList();
			if (list.Count == 0)
			{
				throw new InvalidOperationException("в сборке нет Resources/pso");
			}
			string dir = _psoDir ?? Path.Combine(Path.GetTempPath(), "mg_pso_names", assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 12));
			if (!Directory.Exists(dir) || !list.All((string n) => File.Exists(Path.Combine(dir, PsoFileName(n)))))
			{
				string text = dir + "." + Guid.NewGuid().ToString("N").Substring(0, 6);
				Directory.CreateDirectory(text);
				foreach (string item in list)
				{
					using Stream stream = assembly.GetManifestResourceStream(item);
					using FileStream destination = File.Create(Path.Combine(text, PsoFileName(item)));
					stream.CopyTo(destination);
				}
				try
				{
					if (Directory.Exists(dir))
					{
						Directory.Delete(dir, recursive: true);
					}
				}
				catch
				{
				}
				Directory.Move(text, dir);
			}
			return _psoDir = dir;
		}
	}

	internal static string PsoFileName(string resource)
	{
		int num = resource.LastIndexOf(".pso.", StringComparison.OrdinalIgnoreCase) + ".pso.".Length;
		return resource.Substring(num, resource.Length - num);
	}

	private static string? NullIfMissing(string? file)
	{
		if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
		{
			return null;
		}
		return file;
	}

	private static void Trip(string key, string? detail)
	{
		bool flag;
		lock (Gate)
		{
			flag = _tripped == null;
			if (flag)
			{
				_tripped = key;
			}
		}
		if (flag)
		{
			try
			{
				Console.WriteLine("[MgCore] legit: тень LegitCheck выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Cleanup(Ticket t)
	{
		try
		{
			if (t.Dir.Length > 0)
			{
				Directory.Delete(t.Dir, recursive: true);
			}
		}
		catch
		{
		}
		Interlocked.Decrement(ref _pending);
	}

	private static void Write(LegitShadowRecord rec)
	{
		CoreShadowJournal.Legit.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, Func<MgCore, LegitShadowArgs, CancellationToken, Task<MgCoreResult>>? run = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_run = run ?? ((Func<MgCore, LegitShadowArgs, CancellationToken, Task<MgCoreResult>>)((MgCore core, LegitShadowArgs a, CancellationToken ct) => core.LegitRedux(a.Manifest, a.Patch, a.Clean, a.Game, a.Keys, a.PsoNames, ct)));
		Timeout = TimeSpan.FromSeconds(60.0);
	}

	public static string Render(JsonElement t)
	{
		switch (t.ValueKind)
		{
		case JsonValueKind.String:
			return t.GetString() ?? "";
		case JsonValueKind.Object:
		{
			if (t.TryGetProperty("key", out var value))
			{
				List<(string, object)> list = new List<(string, object)>();
				if (t.TryGetProperty("args", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item in value2.EnumerateObject())
					{
						list.Add((item.Name, Arg(item.Name, item.Value)));
					}
				}
				return Loc.T(value.GetString() ?? "", list.ToArray());
			}
			if (t.TryGetProperty("cat", out var value3))
			{
				return string.Concat(value3.EnumerateArray().Select(Render));
			}
			JsonElement value5;
			if (t.TryGetProperty("join", out var value4))
			{
				return string.Join(t.TryGetProperty("sep", out value5) ? value5.GetString() : "", value4.EnumerateArray().Select(Render));
			}
			break;
		}
		case JsonValueKind.Undefined:
		case JsonValueKind.Null:
			return "";
		}
		return t.GetRawText();
	}

	private static object? Arg(string name, JsonElement v)
	{
		if (v.ValueKind != JsonValueKind.Number)
		{
			return Render(v);
		}
		if (name == "delta" || !v.TryGetInt64(out var value))
		{
			double num = v.GetDouble();
			if (!(name == "delta"))
			{
				return num;
			}
			return ((num > 0.0) ? "+" : "") + num.ToString(CultureInfo.CurrentCulture);
		}
		return value;
	}
}
