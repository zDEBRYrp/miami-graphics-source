using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.Services.OwnDlc;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WorldCoreShadow
{
	public sealed class Dry
	{
		internal string Op = "";

		internal string Name = "";

		internal Task<(MgCoreResult? R, string? Error)> Run = Task.FromResult<(MgCoreResult, string)>((null, "not_started"));

		internal readonly CancellationTokenSource Cts = new CancellationTokenSource();

		internal long CoreMs = -1L;

		internal string CoreVersion = "";

		internal int Finished;

		internal bool Detached;

		internal bool Cancelled;
	}

	internal sealed class SkipShadow : Exception
	{
		public SkipShadow(string key)
			: base(key)
		{
		}
	}

	internal sealed record Cmp(string? Mg, string? Core, string? Diff, string? Note = null, string? Known = null);

	internal sealed class Live
	{
		public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public HashSet<string>? Entries { get; set; }
	}

	internal const long MaxPartsCopy = 1610612736L;

	internal const long MaxLiveFile = 16777216L;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Dry> Pending = new List<Dry>();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _rootOverride;

	private static string? _keysOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal const string KnownArenaPlatform = "mg.arena_restore_platform";

	private static readonly ConditionalWeakTable<MappingReduxPlaceArchive.Want, string> DlcRpfOf = new ConditionalWeakTable<MappingReduxPlaceArchive.Want, string>();

	internal static TimeSpan SettleBudget { get; set; } = TimeSpan.FromSeconds(60.0);

	internal static TimeSpan HardTimeout { get; set; } = TimeSpan.FromMinutes(3.0);

	internal static TimeSpan InlineWait { get; set; } = TimeSpan.FromSeconds(20.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_world_shadow");

	internal static string IndexDir => Path.Combine(Root, "index");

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

	internal static bool SettleWaitsForTests { get; set; }

	private static string? OffReason(string op)
	{
		string text = WorldCoreShadowSwitch.DisabledReason(op);
		if (text == null)
		{
			if (TrippedBy == null)
			{
				return null;
			}
			text = "world.tripped";
		}
		return text;
	}

	internal static Dry? Begin(string op, string name, Func<string, Func<MgCore, CancellationToken, Task<MgCoreResult>>> prepare, bool detached = false)
	{
		try
		{
			if (OffReason(op) != null)
			{
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				string key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				Write(new WorldShadowRecord
				{
					Op = op,
					Name = name,
					Result = "core_unavailable",
					Key = key,
					Detail = mgCoreLoadResult.Message
				});
				Trip(key, mgCoreLoadResult.Message);
				return null;
			}
			Dry d = new Dry
			{
				Op = op,
				Name = name,
				CoreVersion = CoreReduxDll.BuildOf(core),
				Detached = detached
			};
			d.Cts.CancelAfter(HardTimeout);
			d.Run = Task.Run(async () =>
			{
				string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				try
				{
					await Slots.WaitAsync(d.Cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					return ((MgCoreResult, string))(null, "timeout");
				}
				try
				{
					Directory.CreateDirectory(dir);
					Func<MgCore, CancellationToken, Task<MgCoreResult>> func = prepare(dir);
					Stopwatch sw = Stopwatch.StartNew();
					try
					{
						MgCoreResult item = await func(core, d.Cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						d.CoreMs = sw.ElapsedMilliseconds;
						return ((MgCoreResult, string))(item, null);
					}
					catch (OperationCanceledException)
					{
						d.CoreMs = sw.ElapsedMilliseconds;
						return ((MgCoreResult, string))(null, "timeout");
					}
				}
				catch (SkipShadow skipShadow)
				{
					return ((MgCoreResult, string))(null, "skipped:" + skipShadow.Message);
				}
				catch (Exception ex3)
				{
					return ((MgCoreResult, string))(null, "error:" + ex3.GetType().Name + ": " + ex3.Message);
				}
				finally
				{
					Slots.Release();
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
				}
			});
			if (!detached)
			{
				lock (Gate)
				{
					Pending.Add(d);
				}
				d.Run.ContinueWith((Task<(MgCoreResult? R, string? Error)> _) =>
				{
					lock (Gate)
					{
						Pending.Remove(d);
					}
				}, TaskScheduler.Default);
			}
			return d;
		}
		catch
		{
			return null;
		}
	}

	public static void Settle(TimeSpan? budget = null)
	{
		try
		{
			if (SettleWaitsForTests)
			{
				WaitDryForTests();
			}
			Dry[] array;
			lock (Gate)
			{
				array = Pending.ToArray();
			}
			Dry[] array2 = array;
			foreach (Dry dry in array2)
			{
				if (!dry.Run.IsCompleted)
				{
					dry.Cancelled = true;
					try
					{
						dry.Cts.Cancel();
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	internal static void WaitDryForTests(TimeSpan? budget = null)
	{
		Dry[] source;
		lock (Gate)
		{
			source = Pending.ToArray();
		}
		Task.WaitAll(((IEnumerable<Dry>)source).Select((Func<Dry, Task>)((Dry d) => d.Run)).ToArray(), budget ?? SettleBudget);
	}

	internal static void Finish(Dry? d, long mgMs, string? mgError, Func<JsonElement, Live?, Cmp> compare, string? liveRpf = null)
	{
		if (d == null || Interlocked.Exchange(ref d.Finished, 1) == 1)
		{
			return;
		}
		try
		{
			Live live = null;
			if (liveRpf != null && mgError == null && d.Run.IsCompletedSuccessfully)
			{
				MgCoreResult item = d.Run.Result.R;
				if (item != null && item.Ok)
				{
					live = ReadLive(liveRpf, item.Result);
				}
			}
			Task task = Task.Run(async () =>
			{
				WorldShadowRecord rec = new WorldShadowRecord
				{
					Op = d.Op,
					Name = d.Name,
					MgMs = mgMs,
					MgError = mgError,
					CoreVersion = d.CoreVersion
				};
				try
				{
					(MgCoreResult, string) tuple = await d.Run.ConfigureAwait(continueOnCapturedContext: false);
					MgCoreResult item2 = tuple.Item1;
					string item3 = tuple.Item2;
					rec.CoreMs = d.CoreMs;
					if (d.Cancelled)
					{
						rec.Result = "timeout";
						rec.Key = "world.shadow_late";
						rec.Detail = "тень не успела до записи C#";
					}
					else if (item2 == null)
					{
						if (item3 != null && item3.StartsWith("skipped:", StringComparison.Ordinal))
						{
							rec.Result = "skipped";
							string text = item3;
							rec.Key = text.Substring(8, text.Length - 8);
						}
						else
						{
							rec.Result = ((item3 == "timeout") ? "timeout" : "error");
							WorldShadowRecord worldShadowRecord = rec;
							string key = ((!(item3 == "timeout")) ? "world.exception" : (d.Cancelled ? "world.settle_timeout" : "world.timeout"));
							worldShadowRecord.Key = key;
							rec.Detail = ((item3 == "timeout") ? null : item3);
						}
					}
					else if (!item2.Ok)
					{
						rec.Key = item2.Error?.Key ?? $"core.code_{item2.Code}";
						rec.Detail = item2.Error?.Message;
						rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
					}
					else if (mgError != null)
					{
						rec.Result = "mg_failed";
					}
					else
					{
						Cmp cmp = compare(item2.Result, live);
						rec.Mg = cmp.Mg;
						rec.Core = cmp.Core;
						rec.Note = cmp.Note;
						WorldShadowRecord worldShadowRecord2 = rec;
						string result = ((cmp.Diff == null) ? "equal" : ((cmp.Known != null) ? "mg_known_bug" : "diff"));
						worldShadowRecord2.Result = result;
						if (cmp.Diff != null && cmp.Known != null)
						{
							rec.Key = cmp.Known;
						}
						rec.Detail = cmp.Diff;
					}
				}
				catch (Exception ex)
				{
					rec.Result = "error";
					rec.Key = "world.exception";
					rec.Detail = ex.GetType().Name + ": " + ex.Message;
				}
				finally
				{
					Write(rec);
				}
			});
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
		catch
		{
		}
	}

	private static Live? ReadLive(string updateRpf, JsonElement result)
	{
		try
		{
			if (!result.TryGetProperty("plan", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return null;
			}
			List<string> list = new List<string>();
			bool flag = false;
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text = Str(item, "path") ?? "";
				if (Str(item, "op") == "delete")
				{
					flag |= !text.Contains(".rpf/", StringComparison.OrdinalIgnoreCase);
				}
				else if (!Bool(item, "resource") && !text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && Long(item, "bytes") <= 16777216)
				{
					list.Add(text);
				}
			}
			Live live = new Live();
			if (list.Count > 0)
			{
				foreach (KeyValuePair<string, byte[]> item2 in PatchCustomizationSupport.ExtractManyFromArchive(updateRpf, list))
				{
					live.Files[item2.Key] = item2.Value;
				}
			}
			if (flag)
			{
				live.Entries = LiveArenaInstaller.PlainEntries(updateRpf);
			}
			return live;
		}
		catch
		{
			return null;
		}
	}

	internal static (List<string> Diffs, string Summary) PlanCheck(JsonElement result, Live? live)
	{
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		if (!result.TryGetProperty("plan", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return (Diffs: list, Summary: "plan=none");
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			string text = Str(item, "path") ?? "";
			if (Str(item, "op") == "delete")
			{
				if (text.Contains(".rpf/", StringComparison.OrdinalIgnoreCase))
				{
					num6++;
					continue;
				}
				num5++;
				HashSet<string> hashSet = live?.Entries;
				if (hashSet != null && hashSet.Contains(text.Replace('\\', '/').ToLowerInvariant()))
				{
					list.Add(text + ": у ядра снят, у MG лежит");
				}
			}
			else if (Bool(item, "resource"))
			{
				num4++;
			}
			else if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				num3++;
			}
			else if (text.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
			{
				num2++;
			}
			else if (Long(item, "bytes") <= 16777216 && live != null)
			{
				num++;
				if (!live.Files.TryGetValue(text, out byte[] value2))
				{
					list.Add(text + ": у MG нет файла");
				}
				else if (Sha(value2) != (Str(item, "sha256") ?? ""))
				{
					list.Add($"{text}: sha256 MG {Sha(value2).Substring(0, 12)} / ядро {(Str(item, "sha256") ?? "").Substring(0, Math.Min(12, (Str(item, "sha256") ?? "").Length))}");
				}
			}
		}
		return (Diffs: list, Summary: $"plan: files={num} xml={num2} rpf={num3} res={num4} del={num5}" + ((num6 > 0) ? $" nested_del={num6}" : ""));
	}

	internal static string? PlanText(JsonElement result, string path)
	{
		string result2 = null;
		if (result.TryGetProperty("plan", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (Str(item, "op") == "put" && string.Equals(Str(item, "path"), path, StringComparison.OrdinalIgnoreCase))
				{
					result2 = Str(item, "text");
				}
			}
		}
		return result2;
	}

	internal static string? PlanSha(JsonElement result, string path)
	{
		string result2 = null;
		if (result.TryGetProperty("plan", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (Str(item, "op") == "put" && string.Equals(Str(item, "path")?.Replace('\\', '/'), path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
				{
					result2 = Str(item, "sha256");
				}
			}
		}
		return result2;
	}

	internal static string DecodeXml(byte[] b)
	{
		return Encoding.UTF8.GetString(b).TrimStart('\ufeff');
	}

	internal static List<string> ContentDigest(string xml, Func<string, bool>? keep = null)
	{
		XDocument xDocument = XDocument.Parse(xml);
		List<string> list = new List<string>();
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string text = (((string?)item.Element("filename")) ?? "").Trim();
			if (keep == null || keep(text))
			{
				IOrderedEnumerable<string> values = (from e in item.Elements()
					where e.Name.LocalName != "filename"
					select e.Name.LocalName + "=" + (((string?)e.Attribute("value")) ?? e.Value.Trim())).OrderBy((string x) => x, StringComparer.Ordinal);
				list.Add("data " + text + " | " + string.Join(",", values));
			}
		}
		foreach (XElement item2 in xDocument.Root?.Element("contentChangeSets")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string value = (((string?)item2.Element("changeSetName")) ?? "").Trim();
			foreach (XElement item3 in from e in item2.Elements()
				where e.Name.LocalName.StartsWith("files", StringComparison.Ordinal)
				select e)
			{
				foreach (XElement item4 in item3.Elements("Item"))
				{
					string text2 = item4.Value.Trim();
					if (keep == null || keep(text2))
					{
						list.Add($"set {value}.{item3.Name.LocalName} {text2}");
					}
				}
			}
		}
		return list;
	}

	internal static List<string> DlcListDigest(string xml)
	{
		return XDocument.Parse(xml).Root?.Descendants("Item").Select((XElement e) => e.Value.Trim()).ToList() ?? new List<string>();
	}

	internal static string? ListDiff(string what, IReadOnlyList<string> mg, IReadOnlyList<string> core)
	{
		for (int i = 0; i < Math.Max(mg.Count, core.Count); i++)
		{
			string text = ((i < mg.Count) ? mg[i] : "(нет)");
			string text2 = ((i < core.Count) ? core[i] : "(нет)");
			if (text != text2)
			{
				return $"{what} #{i} (MG {mg.Count}, ядро {core.Count}): MG «{Cut(text)}» / ядро «{Cut(text2)}»";
			}
		}
		return null;
	}

	private static string Cut(string s)
	{
		if (s.Length <= 160)
		{
			return s;
		}
		return s.Substring(0, 160) + "…";
	}

	public static Dry? PropsBegin(string gtaRoot, string updateRpf, IReadOnlyList<MappingPropSwapInstall.Swap> swaps, string storeDir)
	{
		List<Dictionary<string, object>> list = swaps.Select((MappingPropSwapInstall.Swap s) => new Dictionary<string, object>
		{
			["ymap"] = s.Ymap,
			["arch"] = s.Arch,
			["copy"] = s.Copy,
			["at"] = new float[3]
			{
				s.At.X,
				s.At.Y,
				s.At.Z
			}
		}).ToList();
		return Begin("world.props.set", $"swaps={swaps.Count}", (string dir) => (MgCore core, CancellationToken ct) => core.RunAsync("world.props.set", new Dictionary<string, object>
		{
			["game"] = gtaRoot,
			["update"] = updateRpf,
			["keys"] = KeysDir(),
			["cache"] = IndexDir,
			["store"] = storeDir,
			["journal"] = Path.Combine(dir, "journal"),
			["work"] = Path.Combine(dir, "work"),
			["swaps"] = list,
			["dry_run"] = true
		}, null, ct));
	}

	public static void PropsFinish(Dry? d, MappingPropSwapInstall.Plan? plan, string? mgError, long mgMs)
	{
		if (d == null)
		{
			return;
		}
		Finish(d, mgMs, (plan == null) ? (mgError ?? "plan_null") : null, (JsonElement r, Live? _) =>
		{
			string text = $"swapped={plan.Swapped} missing={plan.Missing} restored={plan.Restored}";
			string text2 = $"swapped={Long(r, "swapped")} missing={Long(r, "missing")} restored={Long(r, "restored")}";
			List<string> list = StateLines(plan.State.Files.Select((MappingPropSwapInstall.PatchedFile f) => (Path: f.Path, Original: f.Original, Ours: f.Ours)), plan.State.Archives.Select((MappingPropSwapInstall.CreatedArchive a) => (Path: a.Path, Probe: a.Probe, ProbeHash: a.ProbeHash)));
			List<string> list2 = StateLines(Prop(r, "state"));
			string text3 = ((text != text2) ? ("MG " + text + " / ядро " + text2) : ListDiff("state", list, list2));
			var (list3, value) = PlanCheck(r, null);
			return new Cmp($"{text} state={list.Count}", $"{text2} state={list2.Count} {value}", text3 ?? ((list3.Count > 0) ? string.Join("; ", list3) : null), "state");
		});
	}

	internal static List<string> StateLines(IEnumerable<(string Path, string Original, string Ours)> files, IEnumerable<(string Path, string Probe, string ProbeHash)> archives)
	{
		List<string> list = files.Select(((string Path, string Original, string Ours) f) => $"F {Norm(f.Path)} {f.Original.ToLowerInvariant()} {f.Ours.ToLowerInvariant()}").Concat(archives.Select(((string Path, string Probe, string ProbeHash) a) => $"A {Norm(a.Path)} {Norm(a.Probe)} {a.ProbeHash.ToLowerInvariant()}")).ToList();
		list.Sort(StringComparer.Ordinal);
		return list;
	}

	internal static List<string> StateLines(JsonElement? state)
	{
		List<(string, string, string)> list = new List<(string, string, string)>();
		List<(string, string, string)> list2 = new List<(string, string, string)>();
		if (state.HasValue)
		{
			JsonElement valueOrDefault = state.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				JsonElement? jsonElement = Prop(valueOrDefault, "Files");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
					if (valueOrDefault2.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item in valueOrDefault2.EnumerateArray())
						{
							list.Add((Str(item, "Path") ?? "", Str(item, "Original") ?? "", Str(item, "Ours") ?? ""));
						}
					}
				}
				jsonElement = Prop(valueOrDefault, "Archives");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault3 = jsonElement.GetValueOrDefault();
					if (valueOrDefault3.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item2 in valueOrDefault3.EnumerateArray())
						{
							list2.Add((Str(item2, "Path") ?? "", Str(item2, "Probe") ?? "", Str(item2, "ProbeHash") ?? ""));
						}
					}
				}
			}
		}
		return StateLines(list, list2);
	}

	public static Dry? LampsBegin(string gtaRoot, string updateRpf, IReadOnlyDictionary<(string Model, int Index), MappingLodLights.Look> looks, MappingDistantLights.Target? distant, string storeLod, string storeDistant)
	{
		List<Dictionary<string, object>> list = looks.Select((KeyValuePair<(string Model, int Index), MappingLodLights.Look> kv) => new Dictionary<string, object>
		{
			["model"] = kv.Key.Model,
			["index"] = kv.Key.Index,
			["r"] = kv.Value.R,
			["g"] = kv.Value.G,
			["b"] = kv.Value.B,
			["i"] = kv.Value.I,
			["falloff"] = kv.Value.Falloff,
			["exponent"] = kv.Value.Exponent,
			["cone_in"] = kv.Value.ConeIn,
			["cone_out"] = kv.Value.ConeOut,
			["corona"] = kv.Value.Corona,
			["hours"] = kv.Value.Hours
		}).ToList();
		object dist = (((object)distant == null) ? null : new Dictionary<string, object>
		{
			["r"] = distant.R,
			["g"] = distant.G,
			["b"] = distant.B,
			["has_color"] = distant.HasColor,
			["brightness"] = distant.Brightness
		});
		return Begin("world.lamps.set", $"looks={looks.Count}" + (((object)distant == null) ? "" : " distant"), (string dir) => (MgCore core, CancellationToken ct) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["update"] = updateRpf,
				["keys"] = KeysDir(),
				["store_lod"] = storeLod,
				["store_distant"] = storeDistant,
				["journal"] = Path.Combine(dir, "journal"),
				["work"] = Path.Combine(dir, "work"),
				["looks"] = list,
				["dry_run"] = true
			};
			if (dist != null)
			{
				dictionary["distant"] = dist;
			}
			return core.RunAsync("world.lamps.set", dictionary, null, ct);
		});
	}

	public static void LampsFinish(Dry? d, MappingLodLightsInstall.Result? lod, MappingDistantLights.Result? distant, long mgMs, string? updateRpf)
	{
		if (d == null)
		{
			return;
		}
		string mgError = ((lod == null && distant == null) ? "lamps: C# не правил" : null);
		Finish(d, mgMs, mgError, (JsonElement r, Live? live) =>
		{
			List<string> list = new List<string>();
			string text = "";
			string text2 = "";
			if (lod != null)
			{
				text += $"lights={lod.Lights} files={lod.Files} restored={lod.Restored} archives={lod.State.Archives.Count}";
				text2 += $"lights={Long(r, "lights")} files={Long(r, "files")} restored={Long(r, "restored")} archives={Long(r, "archives_created")}";
				if ($"{lod.Lights}/{lod.Files}/{lod.Restored}" != $"{Long(r, "lights")}/{Long(r, "files")}/{Long(r, "restored")}")
				{
					list.Add("LOD-огни: MG " + text + " / ядро " + text2);
				}
				List<string> list2 = StateLines(lod.State.Files.Select((MappingLodLightsInstall.PatchedFile f) => (Path: f.Path, Original: f.Original, Ours: f.Ours)), lod.State.Archives.Select((MappingLodLightsInstall.CreatedArchive a) => (Path: a.Path, Probe: a.Probe, ProbeHash: a.ProbeHash)));
				List<string> list3 = StateLines(Prop(r, "lod_state"));
				string text3 = ListDiff("lod_state", list2, list3);
				if (text3 != null)
				{
					list.Add(text3);
				}
				text += $" lod_state={list2.Count}";
				text2 += $" lod_state={list3.Count}";
			}
			else
			{
				list.Add("LOD-огни: у MG шаг упал");
			}
			if (distant != null)
			{
				text += $" distant_changed={distant.Changed} distant_restored={distant.Restored}";
				text2 += $" distant_changed={Long(r, "distant_changed")} distant_restored={Long(r, "distant_restored")}";
				if ($"{distant.Changed}/{distant.Restored}" != $"{Long(r, "distant_changed")}/{Long(r, "distant_restored")}")
				{
					list.Add($"точки вдали: строк MG {distant.Changed}/{distant.Restored}, ядро {Long(r, "distant_changed")}/{Long(r, "distant_restored")}");
				}
				List<string> mg = distant.State.Lines.Select((MappingDistantLights.PatchedLine l) => $"{l.Key}#{l.Nth} {l.Original} -> {l.Ours}").ToList();
				List<string> core = DistantLines(Prop(r, "distant_state"));
				string text4 = ListDiff("distant_state", mg, core);
				if (text4 != null)
				{
					list.Add(text4);
				}
			}
			else
			{
				list.Add("точки вдали: у MG шаг упал");
			}
			var (collection, text5) = PlanCheck(r, live);
			list.AddRange(collection);
			return new Cmp(text.Trim(), (text2 + " " + text5).Trim(), (list.Count == 0) ? null : string.Join("; ", list), "state");
		}, updateRpf);
	}

	internal static List<string> DistantLines(JsonElement? state)
	{
		List<string> list = new List<string>();
		if (state.HasValue)
		{
			JsonElement valueOrDefault = state.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				JsonElement? jsonElement = Prop(valueOrDefault, "Lines");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
					if (valueOrDefault2.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item in valueOrDefault2.EnumerateArray())
						{
							list.Add($"{Str(item, "Key")}#{Long(item, "Nth")} {Str(item, "Original")} -> {Str(item, "Ours")}");
						}
					}
				}
			}
		}
		return list;
	}

	public static void NoteDlcRpf(MappingReduxPlaceArchive.Want want, string dlcRpf)
	{
		try
		{
			DlcRpfOf.AddOrUpdate(want, dlcRpf);
		}
		catch
		{
		}
	}

	public static void ReduxPlace(string updateRpf, IReadOnlyList<MappingReduxPlaceArchive.Want> wants, IReadOnlyList<string> owns, MappingReduxPlaceArchive.Plan? plan, string? mgError, long mgMs)
	{
		try
		{
			if (OffReason("world.redux_place.set") != null)
			{
				return;
			}
			string name = "wants=" + string.Join(",", wants.Select((MappingReduxPlaceArchive.Want w) => w.Loc));
			List<Dictionary<string, object?>> list = new List<Dictionary<string, object>>();
			foreach (MappingReduxPlaceArchive.Want want in wants)
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["loc"] = want.Loc,
					["archives"] = want.Archives,
					["scan"] = want.Scan
				};
				if (want.Why == null)
				{
					MappingLocation mappingLocation = MappingLocations.ById(want.Loc);
					if (mappingLocation == null)
					{
						Write(new WorldShadowRecord
						{
							Op = "world.redux_place.set",
							Name = name,
							Result = "skipped",
							Key = "world.shadow_no_rule",
							Detail = want.Loc,
							MgMs = mgMs
						});
						return;
					}
					dictionary["mapping"] = new Dictionary<string, object>
					{
						["signature"] = mappingLocation.Signature.ToString(),
						["core"] = mappingLocation.Core,
						["others"] = (from o in MappingLocations.Others(mappingLocation)
							select new Dictionary<string, object>
							{
								["id"] = o.Id,
								["signature"] = o.Signature.ToString()
							}).ToList()
					};
				}
				else
				{
					if (!DlcRpfOf.TryGetValue(want, out string value))
					{
						Write(new WorldShadowRecord
						{
							Op = "world.redux_place.set",
							Name = name,
							Result = "skipped",
							Key = "world.shadow_no_rule",
							Detail = want.Loc,
							MgMs = mgMs
						});
						return;
					}
					dictionary["dlc_rpf"] = value;
				}
				list.Add(dictionary);
			}
			string game = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(updateRpf))) ?? "";
			Dry dry = Begin("world.redux_place.set", name, (string dir) => (MgCore core, CancellationToken ct) => core.RunAsync("world.redux_place.set", new Dictionary<string, object>
			{
				["game"] = game,
				["update"] = updateRpf,
				["keys"] = KeysDir(),
				["journal"] = Path.Combine(dir, "journal"),
				["owns"] = owns,
				["wants"] = list,
				["dry_run"] = true
			}, null, ct));
			if (dry == null)
			{
				return;
			}
			Finish(dry, mgMs, (plan == null) ? (mgError ?? "plan_null") : null, (JsonElement r, Live? _) =>
			{
				List<string> list2 = plan.Disable.Select(((string Path, string Loc) x) => Norm(x.Path) + "@" + x.Loc).ToList();
				List<string> list3 = plan.Enable.Select(((string Path, string Loc) x) => Norm(x.Path) + "@" + x.Loc).ToList();
				List<string> list4 = PathLocs(Prop(r, "disable"));
				List<string> list5 = PathLocs(Prop(r, "enable"));
				List<string> list6 = plan.Notes.ToList();
				JsonElement? jsonElement = Prop(r, "notes");
				List<string> list7;
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Array)
					{
						list7 = (from x in valueOrDefault.EnumerateArray()
							select x.GetString() ?? "").ToList();
						goto IL_0103;
					}
				}
				list7 = new List<string>();
				goto IL_0103;
				IL_0103:
				List<string> list8 = list7;
				string diff = ListDiff("disable", list2, list4) ?? ListDiff("enable", list3, list5) ?? ListDiff("notes", list6, list8);
				return new Cmp($"disable={list2.Count} enable={list3.Count} notes={list6.Count}", $"disable={list4.Count} enable={list5.Count} notes={list8.Count}", diff, "plan");
			});
		}
		catch
		{
		}
	}

	private static List<string> PathLocs(JsonElement? a)
	{
		List<string> list = new List<string>();
		if (a.HasValue)
		{
			JsonElement valueOrDefault = a.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in valueOrDefault.EnumerateArray())
				{
					list.Add(Norm(Str(item, "path") ?? "") + "@" + Str(item, "loc"));
				}
			}
		}
		return list;
	}

	public static Dry? PlacesBegin(string gtaRoot, string updateRpf, IReadOnlyList<OwnDlcPart> parts, IReadOnlyCollection<string> keep, bool intoRpf, string? sealedDir)
	{
		List<OwnDlcPart> snapshot = parts.ToList();
		List<string> keepList = keep.ToList();
		return Begin("world.places.set", (intoRpf ? "ragemp" : "majestic") + " parts=" + string.Join(",", snapshot.Select((OwnDlcPart p) => Path.GetFileNameWithoutExtension(p.File))), (string dir) =>
		{
			long num = 0L;
			List<Dictionary<string, object?>> items = new List<Dictionary<string, object>>();
			foreach (OwnDlcPart item in snapshot)
			{
				string text;
				if (item.SealedPath != null && !item.IsRange)
				{
					text = item.SealedPath;
				}
				else if (item.SealedPath != null)
				{
					num += item.SealedLength;
					if (num > 1610612736)
					{
						throw new SkipShadow("world.shadow_parts_too_big");
					}
					text = Path.Combine(dir, "parts", item.File);
					Directory.CreateDirectory(Path.GetDirectoryName(text));
					using FileStream fileStream = File.OpenRead(item.SealedPath);
					fileStream.Position = item.SealedOffset;
					using FileStream dst = File.Create(text);
					CopyN(fileStream, dst, item.SealedLength);
				}
				else
				{
					string text2 = ((sealedDir == null) ? null : Path.Combine(sealedDir, item.File));
					if (text2 != null && File.Exists(text2) && new FileInfo(text2).Length == item.Sealed.LongLength && FileSha(text2) == Sha(item.Sealed))
					{
						text = text2;
					}
					else
					{
						num += item.Sealed.LongLength;
						if (num > 1610612736)
						{
							throw new SkipShadow("world.shadow_parts_too_big");
						}
						text = Path.Combine(dir, "parts", item.File);
						Directory.CreateDirectory(Path.GetDirectoryName(text));
						File.WriteAllBytes(text, item.Sealed);
					}
				}
				items.Add(new Dictionary<string, object>
				{
					["file"] = item.File,
					["archive"] = text,
					["ytyps"] = item.Ytyps.ToList()
				});
			}
			return (MgCore core, CancellationToken ct) => core.RunAsync("world.places.set", new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["update"] = updateRpf,
				["work"] = Path.Combine(dir, "work"),
				["journal"] = Path.Combine(dir, "journal"),
				["keys"] = KeysDir(),
				["parts"] = items,
				["keep"] = keepList,
				["mode"] = (intoRpf ? "ragemp" : "majestic"),
				["fit_only"] = false,
				["dry_run"] = true
			}, null, ct);
		});
	}

	public static void PlacesFinish(Dry? d, OwnDlcPack pack, IReadOnlyList<OwnDlcPart> packParts, IReadOnlyList<string> mirrorFiles, string? mgError, long mgMs, string updateRpf)
	{
		if (d == null)
		{
			return;
		}
		Finish(d, mgMs, mgError, (JsonElement r, Live? live) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			string text = Str(r, "pack_content");
			string text2 = Str(r, "pack_setup2");
			if (packParts.Count > 0)
			{
				string text3 = DecodeXml(OwnDlcWriter.ContentXml(pack, packParts));
				string text4 = DecodeXml(OwnDlcWriter.Setup2Xml(pack));
				if (text == null)
				{
					list.Add("пак: у ядра нет pack_content");
				}
				else if (text.TrimStart('\ufeff') != text3)
				{
					list.Add("пак: content.xml " + TextDiff(text3, text.TrimStart('\ufeff')));
				}
				if (text2 == null)
				{
					list.Add("пак: у ядра нет pack_setup2");
				}
				else if (text2.TrimStart('\ufeff') != text4)
				{
					list.Add("пак: setup2.xml " + TextDiff(text4, text2.TrimStart('\ufeff')));
				}
			}
			else if (!string.IsNullOrEmpty(text))
			{
				list.Add("пак: MG снимает пак, ядро собирает");
			}
			JsonElement? jsonElement = Prop(r, "mirrored");
			object obj;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					obj = valueOrDefault.EnumerateArray().Select((JsonElement x) =>
					{
						object obj2;
						if (x.ValueKind != JsonValueKind.String)
						{
							obj2 = Str(x, "file");
							if (obj2 == null)
							{
								return x.ToString();
							}
						}
						else
						{
							obj2 = x.GetString() ?? "";
						}
						return (string)obj2;
					}).Select(Norm)
						.ToList();
					goto IL_0181;
				}
			}
			obj = null;
			goto IL_0181;
			IL_0181:
			List<string> list3 = (List<string>)obj;
			List<string> list4 = mirrorFiles.Select(Norm).ToList();
			if (list3 != null)
			{
				string text5 = ListDiff("mirrored", list4, list3);
				if (text5 != null)
				{
					list.Add(text5);
				}
			}
			else if (Long(r, "mirrored") != list4.Count)
			{
				list.Add($"mirrored: MG {list4.Count}, ядро {Long(r, "mirrored")}");
			}
			JsonElement? jsonElement2 = Prop(r, "skipped");
			if (jsonElement2.HasValue)
			{
				JsonElement valueOrDefault2 = jsonElement2.GetValueOrDefault();
				if (valueOrDefault2.ValueKind == JsonValueKind.Array && valueOrDefault2.GetArrayLength() > 0)
				{
					list.Add("skipped у ядра: " + valueOrDefault2);
				}
			}
			string text6 = PlanText(r, "common/data/dlclist.xml");
			if (text6 != null)
			{
				if (live != null && live.Files.TryGetValue("common/data/dlclist.xml", out byte[] value))
				{
					string text7 = ListDiff("dlclist.xml", DlcListDigest(DecodeXml(value)), DlcListDigest(text6));
					if (text7 != null)
					{
						list.Add(text7);
					}
				}
				else
				{
					list2.Add("dlclist.xml не прочитан");
				}
			}
			string text8 = PlanText(r, "content.xml");
			if (text8 != null)
			{
				if (live != null && live.Files.TryGetValue("content.xml", out byte[] value2))
				{
					string text9 = ListDiff("content.xml", ContentDigest(DecodeXml(value2), Ours), ContentDigest(text8.TrimStart('\ufeff'), Ours));
					if (text9 != null)
					{
						list.Add(text9);
					}
				}
				else
				{
					list2.Add("content.xml не прочитан");
				}
			}
			var (collection, value3) = PlanCheck(r, live);
			list.AddRange(collection);
			string mg = $"pack_parts={packParts.Count} mirrored={list4.Count}";
			string core = $"pack_parts={Long(r, "pack_parts")} mirrored={((long?)list3?.Count) ?? Long(r, "mirrored")} pack_written={Bool(r, "pack_written")} update_written={Bool(r, "update_written")} {value3}";
			return new Cmp(mg, core, (list.Count == 0) ? null : string.Join("; ", list), (list2.Count == 0) ? "pack_xml+update" : string.Join(",", list2));
		}, updateRpf);
		static bool Ours(string f)
		{
			if (!f.Contains("miami_mapping/", StringComparison.OrdinalIgnoreCase))
			{
				return f.Contains("miami_billboards/", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	private static string TextDiff(string mg, string core)
	{
		int i;
		for (i = 0; i < mg.Length && i < core.Length && mg[i] == core[i]; i++)
		{
		}
		return $"с символа {i}: MG «{At(mg)}» / ядро «{At(core)}»";
		string At(string s)
		{
			if (i < s.Length)
			{
				return Cut(s.Substring(i, Math.Min(60, s.Length - i)));
			}
			return "(конец)";
		}
	}

	public static Dry? ArenaSetBegin(string gtaRoot, string updateRpf, IReadOnlyList<(string Path, string Archive, bool Sanitize)> donors, LiveArenaInstaller.Removed? previous)
	{
		List<Dictionary<string, object>> list = donors.Select(((string Path, string Archive, bool Sanitize) x) => new Dictionary<string, object>
		{
			["path"] = x.Path,
			["archive"] = x.Archive,
			["sanitize"] = x.Sanitize
		}).ToList();
		string prevJson = ((previous == null) ? null : JsonSerializer.Serialize(new
		{
			Removed = previous,
			Files = Array.Empty<string>()
		}));
		return Begin("world.arena.set", (donors.Count == 0) ? "vanilla" : ($"donors={donors.Count}" + ((previous == null) ? "" : " previous")), (string dir) =>
		{
			string store = Path.Combine(dir, "store");
			Directory.CreateDirectory(store);
			if (prevJson != null)
			{
				File.WriteAllText(Path.Combine(store, "arena.json"), prevJson);
			}
			return (MgCore core, CancellationToken ct) => core.RunAsync("world.arena.set", new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["update"] = updateRpf,
				["keys"] = KeysDir(),
				["store"] = store,
				["journal"] = Path.Combine(dir, "journal"),
				["donors"] = list,
				["dry_run"] = true
			}, null, ct);
		});
	}

	public static void ArenaSetFinish(Dry? d, IReadOnlyList<string>? live, LiveArenaInstaller.Plan? plan, IReadOnlyList<KeyValuePair<string, byte[]>>? packs, string? mgError, long mgMs)
	{
		if (d == null)
		{
			return;
		}
		Finish(d, mgMs, (plan == null) ? (mgError ?? "plan_null") : mgError, (JsonElement r, Live? _) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = (live ?? Array.Empty<string>()).Select(Norm).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			List<string> list3 = Strings(Prop(r, "live")).Select(Norm).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			string text = ListDiff("live", list2, list3);
			if (text != null)
			{
				list.Add(text);
			}
			List<string> list4 = plan.Files.Select((KeyValuePair<string, byte[]> f) => Norm(f.Key)).ToList();
			List<string> list5 = Strings(Prop(r, "files")).Select(Norm).ToList();
			string text2 = ListDiff("files", list4, list5);
			if (text2 != null)
			{
				list.Add(text2);
			}
			string text3 = RemovedDiff(plan.Removed, Prop(r, "removed"));
			if (text3 != null)
			{
				list.Add(text3);
			}
			JsonElement? jsonElement = Prop(r, "sanitized");
			int num;
			if (jsonElement.HasValue)
			{
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Array)
				{
					num = valueOrDefault.GetArrayLength();
					goto IL_01c0;
				}
			}
			num = 0;
			goto IL_01c0;
			IL_01c0:
			int value = num;
			int num2 = 0;
			foreach (KeyValuePair<string, byte[]> item in packs ?? Array.Empty<KeyValuePair<string, byte[]>>())
			{
				string text4 = PlanSha(r, item.Key);
				if (text4 == null)
				{
					list.Add(item.Key + ": у ядра нет в плане");
				}
				else if (text4 != Sha(item.Value))
				{
					list.Add($"{item.Key}: sha256 MG {Sha(item.Value).Substring(0, 12)} ({item.Value.Length} б) / ядро {text4.Substring(0, Math.Min(12, text4.Length))}");
				}
				else
				{
					num2++;
				}
			}
			string text5 = PlanText(r, "content.xml");
			if (text5 != null)
			{
				string text6 = ListDiff("content.xml", ContentDigest(DecodeXml(plan.ContentXml)), ContentDigest(text5.TrimStart('\ufeff')));
				if (text6 != null)
				{
					list.Add(text6);
				}
			}
			else
			{
				list.Add("content.xml: у ядра нет в плане");
			}
			return new Cmp($"live={list2.Count} files={list4.Count} removed={plan.Removed.DataItems.Count}/{plan.Removed.Enable.Count}", $"live={list3.Count} files={list5.Count} removed={Long(r, "removed_items")}/{Long(r, "removed_enable")} sanitized={value} same_sha={num2}", (list.Count == 0) ? null : string.Join("; ", list), "plan+content_xml");
		});
	}

	public static Dry? ArenaRestoreBegin(string gtaRoot, string updateRpf, LiveArenaInstaller.Removed metaRemoved)
	{
		string prevJson = JsonSerializer.Serialize(new
		{
			Removed = metaRemoved,
			Files = Array.Empty<string>()
		});
		return Begin("world.arena.restore", $"removed={metaRemoved.DataItems.Count}/{metaRemoved.Enable.Count}", (string dir) =>
		{
			string store = Path.Combine(dir, "store");
			Directory.CreateDirectory(store);
			File.WriteAllText(Path.Combine(store, "arena.json"), prevJson);
			return (MgCore core, CancellationToken ct) => core.RunAsync("world.arena.restore", new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["update"] = updateRpf,
				["keys"] = KeysDir(),
				["store"] = store,
				["journal"] = Path.Combine(dir, "journal"),
				["dry_run"] = true
			}, null, ct);
		});
	}

	public static void ArenaRestoreFinish(Dry? d, LiveArenaInstaller.Removed? removed, byte[]? before, byte[]? restored, string? mgError, long mgMs)
	{
		if (d == null)
		{
			return;
		}
		Finish(d, mgMs, (removed == null || restored == null) ? (mgError ?? "plan_null") : mgError, (JsonElement r, Live? _) =>
		{
			List<string> list = Diffs((string text) => true);
			string known = ((list.Count > 0 && Diffs((string x) => !x.Contains("%PLATFORM%", StringComparison.OrdinalIgnoreCase)).Count == 0) ? "mg.arena_restore_platform" : null);
			return new Cmp($"removed={removed.DataItems.Count}/{removed.Enable.Count}", $"removed={Long(r, "removed_items")}/{Long(r, "removed_enable")} written={Bool(r, "written")}", (list.Count == 0) ? null : string.Join("; ", list), "removed+content_xml", known);
			List<string> Diffs(Func<string, bool> keep)
			{
				List<string> list2 = new List<string>();
				string text = RemovedDiff(removed, Prop(r, "removed"), keep);
				if (text != null)
				{
					list2.Add(text);
				}
				string text2 = PlanText(r, "content.xml");
				List<string> mg = ContentDigest(DecodeXml(restored)).Where(keep).ToList();
				object obj;
				if (text2 != null)
				{
					obj = ContentDigest(text2.TrimStart('\ufeff'));
				}
				else
				{
					obj = ((before != null) ? ContentDigest(DecodeXml(before)) : null);
				}
				List<string> list3 = ((obj != null) ? ((IEnumerable<string>)obj).Where(keep).ToList() : null);
				if (list3 == null)
				{
					list2.Add("content.xml: сравнить не с чем");
				}
				else
				{
					string text3 = ListDiff("content.xml", mg, list3);
					if (text3 != null)
					{
						list2.Add(text3);
					}
				}
				return list2;
			}
		});
	}

	private static string? RemovedDiff(LiveArenaInstaller.Removed mg, JsonElement? core, Func<string, bool>? keep = null)
	{
		if (keep == null)
		{
			keep = (string _) => true;
		}
		List<string> mg2 = mg.DataItems.Where(keep).ToList();
		List<string> mg3 = mg.Enable.Select((LiveArenaInstaller.EnableItem e) => e.ChangeSet + ":" + e.File).Where(keep).ToList();
		List<string> source = new List<string>();
		List<string> list = new List<string>();
		if (core.HasValue)
		{
			JsonElement valueOrDefault = core.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				source = Strings(Prop(valueOrDefault, "DataItems"));
				JsonElement? jsonElement = Prop(valueOrDefault, "Enable");
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
					if (valueOrDefault2.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item in valueOrDefault2.EnumerateArray())
						{
							list.Add(Str(item, "ChangeSet") + ":" + Str(item, "File"));
						}
					}
				}
			}
		}
		return ListDiff("removed.DataItems", mg2, source.Where(keep).ToList()) ?? ListDiff("removed.Enable", mg3, list.Where(keep).ToList());
	}

	public static void PatchTargets(string dlcRpf, string? mgDlc, IReadOnlyList<string> mgRpfs, long mgMs)
	{
		try
		{
			Dry? d = Begin("world.patch_targets", Path.GetFileName(Path.GetDirectoryName(dlcRpf) ?? dlcRpf), (string _) => (MgCore core, CancellationToken ct) => core.RunAsync("world.patch_targets", new Dictionary<string, object>
			{
				["dlc_rpf"] = dlcRpf,
				["keys"] = KeysDir()
			}, null, ct), detached: true);
			List<string> mine = mgRpfs.ToList();
			Finish(d, mgMs, null, (JsonElement r, Live? _) =>
			{
				string text = Str(r, "dlc");
				List<string> list = Strings(Prop(r, "rpfs"));
				List<string> mg = mine.Select(Norm).ToList();
				List<string> core = list.Select(Norm).ToList();
				string diff = ((!string.Equals(mgDlc ?? "", text ?? "", StringComparison.OrdinalIgnoreCase)) ? ("dlc: MG " + (mgDlc ?? "null") + " / ядро " + (text ?? "null")) : ListDiff("rpfs", mg, core));
				JsonElement? jsonElement = Prop(r, "broken");
				string text2;
				if (jsonElement.HasValue)
				{
					JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Array && valueOrDefault.GetArrayLength() > 0)
					{
						text2 = " broken=" + valueOrDefault.GetArrayLength();
						goto IL_0127;
					}
				}
				text2 = "";
				goto IL_0127;
				IL_0127:
				string value = text2;
				return new Cmp($"dlc={mgDlc} rpfs={mine.Count}", $"dlc={text} rpfs={list.Count}{value}", diff, "list");
			});
		}
		catch
		{
		}
	}

	private static string Norm(string p)
	{
		return p.Trim().Replace('\\', '/').Trim('/')
			.ToLowerInvariant();
	}

	internal static JsonElement? Prop(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		if (e.TryGetProperty(name, out var value))
		{
			return value;
		}
		foreach (JsonProperty item in e.EnumerateObject())
		{
			if (string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				return item.Value;
			}
		}
		return null;
	}

	internal static string? Str(JsonElement e, string name)
	{
		JsonElement? jsonElement = Prop(e, name);
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			string result;
			switch (valueOrDefault.ValueKind)
			{
			case JsonValueKind.String:
				result = valueOrDefault.GetString();
				break;
			case JsonValueKind.Undefined:
			case JsonValueKind.Null:
				result = null;
				break;
			default:
				result = valueOrDefault.ToString();
				break;
			}
			return result;
		}
		return null;
	}

	internal static long Long(JsonElement e, string name)
	{
		JsonElement? jsonElement = Prop(e, name);
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Number && valueOrDefault.TryGetInt64(out var value))
			{
				return value;
			}
		}
		jsonElement = Prop(e, name);
		int num;
		if (jsonElement.HasValue)
		{
			JsonElement valueOrDefault2 = jsonElement.GetValueOrDefault();
			if (valueOrDefault2.ValueKind == JsonValueKind.Array)
			{
				num = valueOrDefault2.GetArrayLength();
				goto IL_005b;
			}
		}
		num = -1;
		goto IL_005b;
		IL_005b:
		return num;
	}

	internal static bool Bool(JsonElement e, string name)
	{
		JsonElement? jsonElement = Prop(e, name);
		if (jsonElement.HasValue)
		{
			return jsonElement.GetValueOrDefault().ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static List<string> Strings(JsonElement? a)
	{
		if (a.HasValue)
		{
			JsonElement valueOrDefault = a.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Array)
			{
				return (from x in valueOrDefault.EnumerateArray()
					select (x.ValueKind != JsonValueKind.String) ? x.ToString() : (x.GetString() ?? "")).ToList();
			}
		}
		return new List<string>();
	}

	private static void CopyN(Stream src, Stream dst, long n)
	{
		byte[] array = new byte[1048576];
		while (n > 0)
		{
			int num = src.Read(array, 0, (int)Math.Min(array.Length, n));
			if (num > 0)
			{
				dst.Write(array, 0, num);
				n -= num;
				continue;
			}
			break;
		}
	}

	private static string FileSha(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
	}

	internal static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	internal static string? KeysDir()
	{
		if (_keysOverride != null)
		{
			return _keysOverride;
		}
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	public static Task DrainAsync()
	{
		Task[] tasks;
		lock (Gate)
		{
			tasks = Running.ToArray().Concat(((IEnumerable<Dry>)Pending).Select((Func<Dry, Task>)((Dry d) => d.Run))).ToArray();
		}
		return Task.WhenAll(tasks);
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
				Console.WriteLine("[MgCore] world: тень мира выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.World.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, string? keys = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		_rootOverride = root;
		_keysOverride = keys;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		SettleBudget = TimeSpan.FromSeconds(60.0);
		HardTimeout = TimeSpan.FromMinutes(3.0);
		InlineWait = TimeSpan.FromSeconds(20.0);
		SettleWaitsForTests = false;
	}
}
