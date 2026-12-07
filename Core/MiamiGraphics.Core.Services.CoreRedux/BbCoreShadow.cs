using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class BbCoreShadow
{
	internal sealed record Digest(string Sha, uint System, uint Graphics, bool Rsc)
	{
		public static Digest Of(byte[] bytes)
		{
			if (bytes.Length >= 16 && BitConverter.ToUInt32(bytes, 0) == 927159122)
			{
				return new Digest(Hex(SHA256.HashData(ResourceBuilder.Decompress(bytes[16..]))), BitConverter.ToUInt32(bytes, 8), BitConverter.ToUInt32(bytes, 12), Rsc: true);
			}
			return new Digest(Hex(SHA256.HashData(bytes)), 0u, 0u, Rsc: false);
		}
	}

	internal sealed record MgRep(int Boards, int Files, int Copies, int Glow, int Frames, int Missing, int Oversize, int Skipped);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static readonly JsonSerializerOptions Js = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private const string FarTag = "~far~";

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(15.0);

	internal static int Threads { get; set; } = 2;

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_bb_shadow");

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

	public static bool Off
	{
		get
		{
			if (BbCoreShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	private static object LookJson(BbLook l)
	{
		return new
		{
			mode = l.Mode,
			image = new
			{
				asset = l.Image.Asset,
				name = l.Image.Name,
				width = l.Image.Width,
				height = l.Image.Height
			},
			fit = l.Fit,
			background = l.Background,
			colour = l.Colour,
			colour2 = l.Colour2,
			direction = l.Direction,
			brightness = l.Brightness,
			glow = l.Glow
		};
	}

	private static object EntryJson(BbEntry e)
	{
		return new
		{
			sheet = e.Sheet,
			clip = e.Clip,
			map = e.Map,
			arch = e.Arch,
			split = e.Split,
			level = e.Level
		};
	}

	internal static string PlanJson(BillboardPlan plan)
	{
		return JsonSerializer.Serialize(new
		{
			boards = plan.Boards,
			files = plan.Files.Select((BbPlannedFile f) => new
			{
				name = f.Name,
				sourceFile = f.SourceFile,
				at = f.At,
				copyArch = f.CopyArch,
				route = f.Route.ToString().ToLowerInvariant(),
				dlc = f.Dlc,
				containerRel = f.ContainerRel,
				innerPath = f.InnerPath,
				boards = f.Boards,
				sheets = f.Sheets.Select((BbPlannedSheet s) => new
				{
					id = s.Sheet.Id,
					name = s.Sheet.Name,
					hd = s.Hd,
					items = s.Items.Select((BbPlanItem it) => new
					{
						board = it.Board.Id,
						aspect = BillboardInventory.Aspect(it.Board),
						look = LookJson(it.Look),
						entry = EntryJson(it.Entry),
						isFar = it.IsFar,
						index = it.Index
					}).ToList()
				}).ToList(),
				quads = f.Quads.Select((BbPlanQuad q) => new
				{
					board = q.Board.Id,
					index = q.Index,
					level = q.Quad.Level,
					model = q.Quad.Model,
					geo = q.Quad.Geo,
					tex = q.Quad.Tex,
					aspect = BillboardInventory.Aspect(q.Board),
					look = LookJson(q.Look),
					rewrap = (q.Quad.Uvs != null),
					tris = q.Quad.Tris,
					uv = q.Quad.Uv,
					uvs = q.Quad.Uvs,
					lod = q.Quad.Lod
				}).ToList(),
				glow = (from g in f.Glow
					orderby g.Key
					select new
					{
						shader = g.Key,
						value = g.Value
					}).ToList(),
				derust = f.Derust.Select((BbFrameTexture d) => new
				{
					tex = d.Tex,
					rect = d.Rect
				}).ToList()
			}).ToList(),
			copies = plan.Copies.Values.Select((BbCopy c) => new
			{
				arch = c.Arch,
				name = c.Name,
				file = c.File,
				at = c.At,
				ytypAt = c.YtypAt
			}).ToList(),
			types = plan.Types.Select((KeyValuePair<string, List<(uint Arch, uint OldTxd, uint NewTxd)>> t) => new
			{
				ytypAt = t.Key,
				items = t.Value.Select(((uint Arch, uint OldTxd, uint NewTxd) x) => new
				{
					arch = x.Arch,
					oldTxd = x.OldTxd,
					newTxd = x.NewTxd
				}).ToList()
			}).ToList()
		}, Js);
	}

	public static void Build(BbProject project, BillboardInventory inv, Func<string, string?> imageFile, BillboardGameReader reader, BillboardBuild? mg, string? mgError, string? updateRpf, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			BillboardPlan plan = BillboardPlanner.Plan(project, inv);
			if (plan.Files.Count == 0)
			{
				return;
			}
			List<(string Id, string File)> assets = (from id in BillboardLooks.ImageAssets(project, inv)
				select (Id: id, File: imageFile(id))).ToList();
			List<(string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D)> mgFiles = mg?.Files.Select((BbBuiltFile f) => (Name: f.Name, Route: f.Route.ToString().ToLowerInvariant(), Dlc: f.Dlc, ContainerRel: f.ContainerRel, InnerPath: f.InnerPath, D: Digest.Of(f.Bytes))).ToList();
			Dictionary<string, byte[]> mgBytes = mg?.Files.GroupBy((BbBuiltFile f) => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, BbBuiltFile> g) => g.Key, (IGrouping<string, BbBuiltFile> g) => g.First().Bytes, StringComparer.OrdinalIgnoreCase);
			BillboardReport billboardReport = mg?.Report;
			MgRep mgReport = ((billboardReport == null) ? null : new MgRep(billboardReport.Boards, billboardReport.Files, billboardReport.Copies, billboardReport.Glow, billboardReport.Frames, billboardReport.Missing.Count, billboardReport.Oversize.Count, billboardReport.Skipped.Count));
			string game = reader.GtaRoot;
			string baseMode = ((reader.Resolver == null) ? "at" : "winner");
			string planJson = PlanJson(plan);
			if (Interlocked.Increment(ref _pending) > 1)
			{
				Interlocked.Decrement(ref _pending);
				Write(new WorldShadowRecord
				{
					Area = "bb",
					Op = "bb.apply",
					Name = $"files={plan.Files.Count}",
					Result = "skipped",
					Key = "bb.busy",
					MgMs = mgMs
				});
				return;
			}
			Task task = Task.Run(async () =>
			{
				WorldShadowRecord rec = new WorldShadowRecord
				{
					Area = "bb",
					Op = "bb.apply",
					Name = $"dry_run base={baseMode} files={plan.Files.Count} boards={plan.Boards}",
					MgMs = mgMs,
					MgError = mgError
				};
				string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				try
				{
					MgCoreLoadResult mgCoreLoadResult = _load();
					MgCore core = mgCoreLoadResult.Core;
					if (core == null)
					{
						rec.Result = "core_unavailable";
						rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
						rec.Detail = mgCoreLoadResult.Message;
						Trip(rec.Key, mgCoreLoadResult.Message);
					}
					else
					{
						rec.CoreVersion = CoreReduxDll.BuildOf(core);
						Directory.CreateDirectory(dir);
						string text = Path.Combine(dir, "plan.json");
						File.WriteAllText(text, planJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
						string text2 = Path.Combine(dir, "images");
						Directory.CreateDirectory(text2);
						foreach (var (text3, text4) in assets)
						{
							if (text4 != null && File.Exists(text4) && text3.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
							{
								File.Copy(text4, Path.Combine(text2, text3), overwrite: true);
							}
						}
						Dictionary<string, object> dictionary = new Dictionary<string, object>
						{
							["plan"] = text,
							["game"] = game,
							["cache"] = Path.Combine(Root, "cache"),
							["images"] = text2,
							["keys"] = KeysDir(),
							["dry_run"] = true,
							["base"] = baseMode,
							["threads"] = Threads,
							["build_cache"] = false,
							["built_out"] = Path.Combine(dir, "built")
						};
						if (!string.IsNullOrEmpty(updateRpf))
						{
							dictionary["update"] = updateRpf;
						}
						using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
						Stopwatch sw = Stopwatch.StartNew();
						MgCoreResult mgCoreResult;
						try
						{
							mgCoreResult = await core.RunAsync("bb.apply", dictionary, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "bb.timeout";
							return;
						}
						rec.CoreMs = sw.ElapsedMilliseconds;
						if (!mgCoreResult.Ok)
						{
							rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
							rec.Detail = mgCoreResult.Error?.Message;
							rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
							return;
						}
						if (mgError != null || mgFiles == null)
						{
							rec.Result = "mg_failed";
							return;
						}
						List<string> source = Compare(mgFiles, mgReport, mgCoreResult.Result, rec);
						List<string> list = source.Where((string d) => d.StartsWith("~far~", StringComparison.Ordinal)).Select((string d) =>
						{
							int length = "~far~".Length;
							return d.Substring(length, d.Length - length);
						}).ToList();
						List<string> list2 = source.Where((string d) => !d.StartsWith("~far~", StringComparison.Ordinal)).ToList();
						Dictionary<string, string> dictionary2 = ((mgCoreResult.Result.TryGetProperty("built", out var value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray().ToList() : new List<JsonElement>()).Where((JsonElement e) => e.TryGetProperty("out", out var value4) && value4.ValueKind == JsonValueKind.String).GroupBy((JsonElement e) => e.GetProperty("name").GetString(), StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, JsonElement> g) => g.Key, (IGrouping<string, JsonElement> g) => Path.Combine(dir, "built", g.First().GetProperty("out").GetString()), StringComparer.OrdinalIgnoreCase);
						int num = 0;
						foreach (string item in list.ToList())
						{
							string text5 = item.Split(": ", 2)[0];
							if (mgBytes != null && mgBytes.TryGetValue(text5, out var value2) && dictionary2.TryGetValue(text5, out var value3) && File.Exists(value3))
							{
								List<string> list3 = BbFarContent.Diff(value2, File.ReadAllBytes(value3), text5);
								list.Remove(item);
								if (list3.Count == 0)
								{
									num++;
								}
								else
								{
									list2.Add(text5 + ": содержимое - " + string.Join(", ", list3.Take(4)) + ((list3.Count > 4) ? $", … ещё {list3.Count - 4}" : ""));
								}
							}
						}
						if (num > 0)
						{
							rec.Note += $", дальних ядром по содержимому равны {num}";
						}
						WorldShadowRecord worldShadowRecord = rec;
						string result = ((list2.Count > 0) ? "diff" : ((list.Count > 0) ? "far_unverified" : "equal"));
						worldShadowRecord.Result = result;
						if (list2.Count > 0)
						{
							rec.Detail = string.Join("; ", list2.Take(12)) + ((list2.Count > 12) ? $"; … ещё {list2.Count - 12}" : "");
						}
						if (list.Count > 0)
						{
							rec.Detail = ((rec.Detail == null) ? "" : (rec.Detail + "; ")) + "дальние ядром, по содержимому не сравнить: " + string.Join("; ", list);
						}
					}
				}
				catch (Exception ex2)
				{
					rec.Result = "error";
					rec.Key = "bb.exception";
					rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
				}
				finally
				{
					Interlocked.Decrement(ref _pending);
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

	private static List<string> Compare(List<(string Name, string Route, string? Dlc, string? ContainerRel, string? InnerPath, Digest D)> mg, MgRep? mgReport, JsonElement r, WorldShadowRecord rec)
	{
		List<string> diffs = new List<string>();
		List<JsonElement> list = ((r.TryGetProperty("built", out var value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray().ToList() : new List<JsonElement>());
		HashSet<string> farNames = new HashSet<string>(from jsonElement in list.Where(Far)
			select jsonElement.GetProperty("name").GetString(), StringComparer.OrdinalIgnoreCase);
		if (r.TryGetProperty("far", out var value2) && value2.ValueKind == JsonValueKind.Object && value2.TryGetProperty("files", out var value3) && value3.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value3.EnumerateArray())
			{
				if (!item.TryGetProperty("finished", out var value4) || value4.ValueKind != JsonValueKind.True)
				{
					string text = Str(item, "name");
					if (text != null)
					{
						farNames.Add(text);
					}
				}
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (value2.ValueKind == JsonValueKind.Object && value2.TryGetProperty("files", out var value5) && value5.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value5.EnumerateArray())
			{
				if (Str(item2, "by") == "core")
				{
					string text2 = Str(item2, "name");
					if (text2 != null)
					{
						hashSet.Add(text2);
					}
				}
			}
		}
		Dictionary<string, JsonElement> core = list.Where((JsonElement e3) => !Far(e3)).GroupBy((JsonElement jsonElement) => jsonElement.GetProperty("name").GetString(), StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, JsonElement> g) => g.Key, (IGrouping<string, JsonElement> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, (string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D)> mine = mg.Where(((string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D) m) => !farNames.Contains(m.Name)).GroupBy(((string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D) m) => m.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, (string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D)> g) => g.Key, (IGrouping<string, (string Name, string Route, string Dlc, string ContainerRel, string InnerPath, Digest D)> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (string item3 in mine.Keys.Except(core.Keys, StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			diffs.Add("только C# " + item3);
		}
		foreach (string item4 in core.Keys.Except(mine.Keys, StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			diffs.Add("только ядро " + item4);
		}
		foreach (string item5 in mine.Keys.Intersect(core.Keys, StringComparer.OrdinalIgnoreCase).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			(string, string, string, string, string, Digest) tuple = mine[item5];
			JsonElement e = core[item5];
			List<string> list2 = new List<string>();
			string text3 = (e.TryGetProperty("route", out var value6) ? value6.GetString() : null);
			if (!string.Equals(text3?.Replace("_", ""), tuple.Item2, StringComparison.OrdinalIgnoreCase))
			{
				list2.Add("route " + tuple.Item2 + "/" + text3);
			}
			if (tuple.Item2 == "dlcpatch")
			{
				if (!string.Equals(Str(e, "dlc"), tuple.Item3, StringComparison.OrdinalIgnoreCase))
				{
					list2.Add("dlc " + tuple.Item3 + "/" + Str(e, "dlc"));
				}
				if (!string.Equals(Str(e, "container"), tuple.Item4, StringComparison.OrdinalIgnoreCase))
				{
					list2.Add("container " + tuple.Item4 + "/" + Str(e, "container"));
				}
			}
			if (Str(e, "sha256")?.ToLowerInvariant() != tuple.Item6.Sha)
			{
				list2.Add("sha тела");
			}
			if (tuple.Item6.Rsc && e.TryGetProperty("flags", out var value7) && value7.ValueKind == JsonValueKind.Array && value7.GetArrayLength() == 2 && (value7[0].GetUInt32() != tuple.Item6.System || value7[1].GetUInt32() != tuple.Item6.Graphics))
			{
				list2.Add($"flags {tuple.Item6.System:X8},{tuple.Item6.Graphics:X8}/{value7[0].GetUInt32():X8},{value7[1].GetUInt32():X8}");
			}
			if (list2.Count > 0)
			{
				diffs.Add(((hashSet.Contains(item5) && list2.All((string w) => w == "sha тела" || w.StartsWith("flags ", StringComparison.Ordinal))) ? "~far~" : "") + item5 + ": " + string.Join(", ", list2) + " (C#/ядро)");
			}
			else
			{
				num++;
			}
		}
		JsonElement e2 = (r.TryGetProperty("report", out var value8) ? value8 : default(JsonElement));
		if ((object)mgReport != null && e2.ValueKind == JsonValueKind.Object)
		{
			if (Num(e2, "boards") != mgReport.Boards)
			{
				diffs.Add($"report.boards C# {mgReport.Boards}, ядро {Num(e2, "boards")}");
			}
			if (Count(e2, "missing") != mgReport.Missing)
			{
				diffs.Add($"report.missing C# {mgReport.Missing}, ядро {Count(e2, "missing")}");
			}
			if (Count(e2, "oversize") != mgReport.Oversize)
			{
				diffs.Add($"report.oversize C# {mgReport.Oversize}, ядро {Count(e2, "oversize")}");
			}
			rec.Mg = $"files={mg.Count} boards={mgReport.Boards} copies={mgReport.Copies} glow={mgReport.Glow} frames={mgReport.Frames} missing={mgReport.Missing} skipped={mgReport.Skipped}";
			rec.Core = $"built={list.Count} far_unfinished={farNames.Count} boards={Num(e2, "boards")} copies={Num(e2, "copies")} glow={Num(e2, "glow")} frames={Num(e2, "frames")} missing={Count(e2, "missing")} skipped={Count(e2, "skipped")}";
		}
		int value9 = Enumerable.Count(hashSet, (string n) => mine.ContainsKey(n) && core.ContainsKey(n) && !diffs.Any((string d) => d.StartsWith(n + ":", StringComparison.OrdinalIgnoreCase) || d.StartsWith("~far~" + n + ":", StringComparison.OrdinalIgnoreCase)));
		rec.Note = $"сравнено {mine.Keys.Intersect(core.Keys, StringComparer.OrdinalIgnoreCase).Count()}, равны {num}, дальних без квадов {farNames.Count}" + ((hashSet.Count > 0) ? $", дальних ядром {hashSet.Count} (равны {value9})" : "");
		return diffs;
		static long Count(JsonElement e3, string k)
		{
			if (!e3.TryGetProperty(k, out var value10) || value10.ValueKind != JsonValueKind.Array)
			{
				return Num(e3, k);
			}
			return value10.GetArrayLength();
		}
		static bool Far(JsonElement jsonElement)
		{
			if (jsonElement.TryGetProperty("far", out var value10) && value10.ValueKind == JsonValueKind.True)
			{
				if (jsonElement.TryGetProperty("far_finished", out var value11))
				{
					return value11.ValueKind != JsonValueKind.True;
				}
				return true;
			}
			return false;
		}
		static long Num(JsonElement jsonElement, string k)
		{
			if (!jsonElement.TryGetProperty(k, out var value10) || value10.ValueKind != JsonValueKind.Number)
			{
				return -1L;
			}
			return value10.GetInt64();
		}
	}

	private static string? Str(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static string Hex(byte[] b)
	{
		return Convert.ToHexString(b).ToLowerInvariant();
	}

	private static string? KeysDir()
	{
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
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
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
				Console.WriteLine("[MgCore] bb: тень билбордов выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.Bb.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(15.0);
		Threads = 2;
	}
}
