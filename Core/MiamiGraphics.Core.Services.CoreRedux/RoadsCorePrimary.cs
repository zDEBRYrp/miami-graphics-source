using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.Services.Roads;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class RoadsCorePrimary
{
	private sealed class Progress(RoadsPackBuilder.Progress to) : IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress p)
		{
			string text;
			switch (p.Phase)
			{
			case "roads.build":
				text = "textures";
				break;
			case "roads.cache":
			case "roads.cache_copy":
				text = "packs";
				break;
			default:
				text = "inventory";
				break;
			}
			string stage = text;
			to(stage, Math.Clamp(p.Fraction, 0f, 1f), string.IsNullOrEmpty(p.Detail) ? null : p.Detail);
		}
	}

	public const string Flag = "roads_place";

	public const string Op = "roads.build";

	internal static readonly HashSet<string> InputKeys = new HashSet<string>(StringComparer.Ordinal) { "roads.nothing", "io.disk_full" };

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	public static RoadsBuildResult? TryBuild(string gtaRoot, RoadsLook look, bool roadPackInstalled, string? imagesDir, string cacheDir, RoadsPackBuilder.Progress? progress, CancellationToken ct)
	{
		if (!CorePrimary.On("roads_place"))
		{
			return null;
		}
		Stopwatch sw = Stopwatch.StartNew();
		string text = null;
		try
		{
			if (!look.Any && !((look.Base == RoadBase.Game) & roadPackInstalled))
			{
				return null;
			}
			string key = RoadsPackBuilder.Key(RoadsGameIndex.ComputeGameKey(gtaRoot, look.Base), look);
			if ((object)RoadsPackBuilder.TryCached(key) != null)
			{
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				Log("unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), mgCoreLoadResult.Message);
				return null;
			}
			Directory.CreateDirectory(RoadsPackBuilder.BuildRoot);
			text = Path.Combine(RoadsPackBuilder.BuildRoot, "work_core_" + Guid.NewGuid().ToString("N").Substring(0, 8));
			string text2 = Path.Combine(text, "out");
			Directory.CreateDirectory(text2);
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["game"] = Path.GetFullPath(gtaRoot),
				["look"] = look.ToJson(),
				["cache"] = Path.GetFullPath(cacheDir),
				["out"] = text2,
				["keys"] = KeysDir(),
				["road_pack_installed"] = roadPackInstalled,
				["use_cache"] = false
			};
			if (!string.IsNullOrEmpty(imagesDir) && Directory.Exists(imagesDir))
			{
				dictionary["images"] = Path.GetFullPath(imagesDir);
			}
			MgCoreResult result;
			try
			{
				result = core.RunAsync("roads.build", dictionary, (progress == null) ? null : new Progress(progress), ct).GetAwaiter().GetResult();
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			if (!result.Ok)
			{
				ct.ThrowIfCancellationRequested();
				string text3 = result.Error?.Key ?? $"core.code_{result.Code}";
				Log(InputKeys.Contains(text3) ? "input" : "refused", text3, result.Error?.Message);
				return null;
			}
			JsonElement result2 = result.Result;
			List<string> list = new List<string>();
			if (result2.TryGetProperty("packs", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in from p in value.EnumerateArray()
					orderby (p.TryGetProperty("pack", out var value5) && value5.ValueKind == JsonValueKind.Number) ? value5.GetInt32() : 0
					select p)
				{
					if (item.TryGetProperty("path", out var value2))
					{
						string text4 = value2.GetString();
						if (text4 != null)
						{
							list.Add(Path.GetFullPath(text4));
						}
					}
				}
			}
			string root = Path.GetFullPath(text2) + Path.DirectorySeparatorChar;
			int count = list.Count;
			bool flag = ((count > 2 || count == 0) ? true : false);
			if (flag || list.Any((string p) => !p.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(p)))
			{
				Log("error", "roads.primary_bad_packs", $"паков {list.Count}");
				return null;
			}
			int dicts = ((result2.TryGetProperty("dicts", out var value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetInt32() : 0);
			int sheets = ((result2.TryGetProperty("sheets", out var value4) && value4.ValueKind == JsonValueKind.Number) ? value4.GetInt32() : 0);
			RoadsBuildResult result3 = RoadsPackBuilder.Adopt(key, look, list, dicts, sheets);
			Log("core", null, null);
			progress?.Invoke("done", 1.0, null);
			return result3;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex3)
		{
			Log("error", "roads.primary_exception", ex3.GetType().Name + ": " + ex3.Message);
			return null;
		}
		finally
		{
			if (text != null)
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
		}
		void Log(string result4, string? key2, string? message)
		{
			CorePrimary.Log("roads_place", "roads.build", result4, key2, sw.ElapsedMilliseconds, null, message);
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

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null)
	{
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}
}
