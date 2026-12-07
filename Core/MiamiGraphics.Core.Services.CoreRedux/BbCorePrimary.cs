using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Xml;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Billboards;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class BbCorePrimary
{
	private sealed class Progress(IProgress<BillboardProgress> to, int total) : IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress p)
		{
			int done = (int)Math.Round(Math.Clamp(p.Fraction, 0f, 1f) * (float)total);
			string file = (string.IsNullOrEmpty(p.Detail) ? null : p.Detail);
			if (p.Phase == "bb.build")
			{
				to.Report(new BillboardProgress("read", done, total, file));
				to.Report(new BillboardProgress("paint", done, total, file));
			}
			else if (p.Phase == "bb.index")
			{
				to.Report(new BillboardProgress("read", 0, total, null));
			}
		}
	}

	public const string Flag = "bb_build";

	public const string FarFlag = "bb_far";

	public const string Op = "bb.apply";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static string? _rootOverride;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(20.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_bb_primary");

	public static BillboardBuild? TryBuild(BbProject project, BillboardInventory inv, Func<string, string?> imageFile, string gtaRoot, string? updateRpf, BillboardInstallJournal? ownJournal, bool winner, string cacheDir, int threads, IProgress<BillboardProgress>? progress, CancellationToken ct)
	{
		if (!CorePrimary.On("bb_build"))
		{
			return null;
		}
		BillboardPlan billboardPlan = BillboardPlanner.Plan(project, inv);
		if (billboardPlan.Files.Count == 0)
		{
			return null;
		}
		List<(string, string)> list = (from id in BillboardLooks.ImageAssets(project, inv)
			select (Id: id, File: imageFile(id))).ToList();
		if (list.Any(((string Id, string File) a) => a.File == null || !File.Exists(a.File)))
		{
			return null;
		}
		Stopwatch sw = Stopwatch.StartNew();
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Fail("unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), mgCoreLoadResult.Message);
				return null;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "plan.json");
			File.WriteAllText(text2, BbCoreShadow.PlanJson(billboardPlan), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			string text3 = Path.Combine(text, "images");
			Directory.CreateDirectory(text3);
			foreach (var (text4, sourceFileName) in list)
			{
				if (text4.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
				{
					Fail("error", "bb.primary_bad_asset", null);
					return null;
				}
				File.Copy(sourceFileName, Path.Combine(text3, text4), overwrite: true);
			}
			string text5 = Path.Combine(text, "state.json");
			File.WriteAllText(text5, StateJson(ownJournal), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			string text6 = Path.Combine(text, "built");
			string value = Path.Combine(text, "far");
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["plan"] = text2,
				["game"] = Path.GetFullPath(gtaRoot),
				["cache"] = Path.GetFullPath(cacheDir),
				["images"] = text3,
				["keys"] = KeysDir(),
				["dry_run"] = true,
				["base"] = (winner ? "winner" : "at"),
				["threads"] = Math.Max(0, threads),
				["build_cache"] = true,
				["built_out"] = text6,
				["far_out"] = value,
				["state"] = text5,
				["limit"] = 1000000
			};
			if (!string.IsNullOrEmpty(updateRpf))
			{
				dictionary["update"] = Path.GetFullPath(updateRpf);
			}
			int count = billboardPlan.Files.Count;
			Progress progress2 = ((progress == null) ? null : new Progress(progress, count));
			using CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cancellationTokenSource.CancelAfter(Timeout);
			MgCoreResult result;
			try
			{
				result = core.RunAsync("bb.apply", dictionary, progress2, cancellationTokenSource.Token).GetAwaiter().GetResult();
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (OperationCanceledException)
			{
				Fail("error", "bb.timeout", null);
				return null;
			}
			if (!result.Ok)
			{
				ct.ThrowIfCancellationRequested();
				Fail("refused", result.Error?.Key ?? $"core.code_{result.Code}", result.Error?.Message);
				return null;
			}
			var (result2, text7) = Result(result.Result, billboardPlan, list.ToDictionary(((string Id, string File) a) => a.Id, ((string Id, string File) a) => a.File, StringComparer.Ordinal), text6);
			if (text7 != null)
			{
				Fail("error", text7, null);
				return null;
			}
			CorePrimary.Log("bb_build", "bb.apply", "core", null, sw.ElapsedMilliseconds);
			return result2;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex4)
		{
			Fail("error", "bb.primary_exception", ex4.GetType().Name + ": " + ex4.Message);
			return null;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
		void Fail(string result3, string key, string? message)
		{
			CorePrimary.Log("bb_build", "bb.apply", result3, key, sw.ElapsedMilliseconds, null, message);
		}
	}

	internal static string StateJson(BillboardInstallJournal? j)
	{
		return JsonSerializer.Serialize(new
		{
			overlay_files = (j?.OverlayFiles ?? new List<string>()),
			txd_files = (j?.TxdFiles ?? new List<string>()),
			dlc_patches = (j?.DlcPatches ?? new List<BbDlcPatchRecord>()).Select((BbDlcPatchRecord d) => new
			{
				dlc = d.Dlc,
				rel = d.Rel,
				had_original = d.HadOriginal
			}).ToList(),
			overlay_in_dlc = (j?.OverlayInDlc ?? false)
		});
	}

	private static BillboardRoute? RouteOf(string? s)
	{
		return s switch
		{
			"overlay" => (BillboardRoute?)BillboardRoute.Overlay, 
			"txds" => BillboardRoute.Txds, 
			"dlc_patch" => BillboardRoute.DlcPatch, 
			_ => null, 
		};
	}

	private static (BillboardBuild? Build, string? Error) Result(JsonElement e, BillboardPlan plan, IReadOnlyDictionary<string, string> images, string builtDir)
	{
		BillboardBuild billboardBuild = new BillboardBuild();
		BillboardReport report = billboardBuild.Report;
		Dictionary<string, BbPlannedFile> dictionary = plan.Files.GroupBy((BbPlannedFile f) => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, BbPlannedFile> g) => g.Key, (IGrouping<string, BbPlannedFile> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, BbBuiltFile> dictionary2 = new Dictionary<string, BbBuiltFile>(StringComparer.OrdinalIgnoreCase);
		foreach (JsonElement item3 in Arr(e, "built"))
		{
			string text = Str(item3, "name");
			BillboardRoute? billboardRoute = RouteOf(Str(item3, "route"));
			string text2 = Str(item3, "out");
			if (text == null || !billboardRoute.HasValue || text2 == null)
			{
				return (Build: null, Error: "bb.primary_bad_built");
			}
			string path = Path.Combine(builtDir, text2);
			if (!File.Exists(path))
			{
				return (Build: null, Error: "bb.primary_built_missing");
			}
			dictionary2[text] = new BbBuiltFile(text, File.ReadAllBytes(path), billboardRoute.Value, Str(item3, "dlc"), Str(item3, "container"), Str(item3, "path"));
		}
		JsonElement e2 = ((e.TryGetProperty("report", out var value) && value.ValueKind == JsonValueKind.Object) ? value : default(JsonElement));
		if (e2.ValueKind != JsonValueKind.Object)
		{
			return (Build: null, Error: "bb.primary_no_report");
		}
		Strs(e2, "missing", report.Missing);
		Strs(e2, "oversize", report.Oversize);
		Strs(e2, "skipped", report.Skipped);
		Strs(e2, "warnings", report.Warnings);
		if (e2.TryGetProperty("bases", out var value2) && value2.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item4 in value2.EnumerateObject())
			{
				if (item4.Value.ValueKind == JsonValueKind.String)
				{
					report.Bases[item4.Name] = item4.Value.GetString();
				}
			}
		}
		bool flag = CorePrimary.On("bb_far");
		JsonElement e3 = ((e.TryGetProperty("far", out var value3) && value3.ValueKind == JsonValueKind.Object) ? value3 : default(JsonElement));
		Dictionary<string, BbRgba> pictures = null;
		foreach (JsonElement item5 in (e3.ValueKind == JsonValueKind.Object) ? Arr(e3, "files") : Enumerable.Empty<JsonElement>())
		{
			string text3 = Str(item5, "name");
			if (text3 == null || !dictionary.TryGetValue(text3, out var value4))
			{
				return (Build: null, Error: "bb.primary_far_unknown");
			}
			if (((Str(item5, "by") == "core") & flag) && dictionary2.ContainsKey(text3))
			{
				continue;
			}
			string text4 = Str(item5, "out");
			if (text4 == null)
			{
				dictionary2.Remove(text3);
				continue;
			}
			if (!File.Exists(text4))
			{
				return (Build: null, Error: "bb.primary_far_base_missing");
			}
			if (pictures == null)
			{
				pictures = images.ToDictionary((KeyValuePair<string, string> i) => i.Key, (KeyValuePair<string, string> i) => BillboardImages.Load(File.ReadAllBytes(i.Value)), StringComparer.Ordinal);
			}
			byte[] array = File.ReadAllBytes(text4);
			List<string> list = new List<string>();
			byte[] array2;
			try
			{
				array2 = BillboardFarSplit.Apply(array, value4.SourceFile, value4.Quads, (BbPlanQuad pq) =>
				{
					(int W, int H) tuple = BillboardFarSplit.Size(pq.Board);
					int item = tuple.W;
					int item2 = tuple.H;
					BbRgba image = ((pq.Look.Mode == "image" && !string.IsNullOrEmpty(pq.Look.Image.Asset) && pictures.TryGetValue(pq.Look.Image.Asset, out BbRgba value5)) ? value5 : null);
					return BillboardRaster.Picture(pq.Look, image, item, item2, BillboardInventory.Aspect(pq.Board));
				}, list);
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is InvalidOperationException || ex is XmlException || ex is FormatException || ex is IndexOutOfRangeException) ? true : false)
			{
				list.Add(value4.Name + ": дальние квады: " + ex.Message);
				array2 = array;
			}
			report.Warnings.AddRange(list);
			if (array2 != array || dictionary2.ContainsKey(text3))
			{
				dictionary2[text3] = new BbBuiltFile(value4.Name, array2, value4.Route, value4.Dlc, value4.ContainerRel, value4.InnerPath);
			}
		}
		report.Warnings.RemoveAll((string w) => w.Contains("bb.far_not_built", StringComparison.Ordinal));
		foreach (var (text6, bbBuiltFile2) in dictionary2.ToList())
		{
			if (bbBuiltFile2.Bytes.LongLength > 16777215)
			{
				dictionary2.Remove(text6);
				if (!report.Oversize.Contains(text6, StringComparer.OrdinalIgnoreCase))
				{
					report.Oversize.Add(text6);
				}
			}
		}
		foreach (BbBuiltFile item6 in dictionary2.Values.OrderBy((BbBuiltFile o) => o.Name, StringComparer.Ordinal))
		{
			billboardBuild.Files.Add(item6);
		}
		report.Boards = Int(e2, "boards");
		report.Sheets = Int(e2, "sheets");
		report.Glow = Int(e2, "glow");
		report.Frames = Int(e2, "frames");
		report.Files = billboardBuild.Files.Count;
		report.Copies = Enumerable.Count(billboardBuild.Files, (BbBuiltFile x) => x.Route == BillboardRoute.Txds);
		foreach (string item7 in report.Bases.Keys.ToList())
		{
			if (!dictionary2.ContainsKey(item7))
			{
				report.Bases.Remove(item7);
			}
		}
		return (Build: billboardBuild, Error: null);
	}

	private static IEnumerable<JsonElement> Arr(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Enumerable.Empty<JsonElement>();
		}
		return value.EnumerateArray();
	}

	private static string? Str(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static int Int(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return 0;
		}
		return value.GetInt32();
	}

	private static void Strs(JsonElement e, string k, List<string> to)
	{
		foreach (JsonElement item in Arr(e, k))
		{
			if (item.ValueKind == JsonValueKind.String)
			{
				to.Add(item.GetString());
			}
		}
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

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(20.0);
	}
}
