using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WeaponsPrimary
{
	private delegate object Step(MgCore core, string keys, string dir, CancellationToken ct);

	public const string MutateFlag = "weapons_mutate";

	public const string SelectedFlag = "weapons_selected";

	public const string WeaponRpfName = "miami_weapon.rpf";

	public const string SelectedRpfName = "miami_guns_selected.rpf";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static string? _rootOverride;

	private static string? _keysOverride;

	private static string? _shrinkCacheOverride;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_weapons_primary");

	internal static string ShrinkCacheDir => _shrinkCacheOverride ?? Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks", "shrunk-core");

	public static bool Mutate(byte[] source, IReadOnlyList<string> remove, IReadOnlyDictionary<string, byte[]> add, IReadOnlyDictionary<string, byte[]>? stubs, bool addMissing, out byte[]? built)
	{
		built = null;
		if (!CorePrimary.On("weapons_mutate") || source == null || source.Length <= 0)
		{
			return false;
		}
		return Run("weapons_mutate", "weapons.mutate", (MgCore core, string keys, string dir, CancellationToken ct) =>
		{
			string text = Path.Combine(dir, "in", "miami_weapon.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.WriteAllBytes(text, source);
			string shrinkCacheDir = ShrinkCacheDir;
			Directory.CreateDirectory(shrinkCacheDir);
			string text2 = Path.Combine(dir, "shrunk", "miami_weapon.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			MgCoreResult result = core.RunAsync("gunsmith.shrink_rpf", new Dictionary<string, object>
			{
				["rpf"] = text,
				["out"] = text2,
				["keys"] = keys,
				["name"] = "miami_weapon.rpf",
				["batch"] = true,
				["cache"] = shrinkCacheDir,
				["target"] = WeaponRpfMutator.ShrinkTarget
			}, null, ct).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				return Fail(result);
			}
			if (Count(result.Result, "unsupported") > 0)
			{
				return ("gunsmith.shrink_unsupported", "ужатие ядра не довело модель до потолка, C# мог бы");
			}
			string source2 = ((Bool(result.Result, "written") && File.Exists(text2)) ? text2 : text);
			List<(string, string)> add2 = WriteFiles(dir, "add", add);
			string text3 = null;
			if (stubs != null && stubs.Count > 0)
			{
				text3 = Path.Combine(dir, "stubs");
				Directory.CreateDirectory(text3);
				foreach (KeyValuePair<string, byte[]> stub in stubs)
				{
					var (text5, array2) = stub;
					if (text5 == null)
					{
						text5 = "";
					}
					string fileName = Path.GetFileName(text5);
					if (fileName.Length != 0 && array2 != null && array2.Length > 0 && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
					{
						File.WriteAllBytes(Path.Combine(text3, fileName), array2);
					}
				}
			}
			string text6 = Path.Combine(dir, "out", "miami_weapon.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(text6));
			MgCoreResult result2 = core.WeaponsMutate(source2, text6, keys, remove, add2, text3, addMissing, ct).GetAwaiter().GetResult();
			return (!result2.Ok) ? Fail(result2) : Sane(text6);
		}, out built);
	}

	public static bool Selected(IReadOnlyDictionary<string, byte[]> guns, string overlayDir, string templatePath, bool addStubs, out byte[]? built, out (int Guns, int Mags, int Skipped) counts)
	{
		built = null;
		counts = default;
		if (!CorePrimary.On("weapons_selected") || !File.Exists(templatePath) || !Directory.Exists(overlayDir))
		{
			return false;
		}
		JsonElement answer = default;
		bool flag = Run("weapons_selected", "weapons.selected", (MgCore core, string keys, string dir, CancellationToken ct) =>
		{
			string text = Path.Combine(dir, "tpl", Path.GetFileName(templatePath));
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(templatePath, text, overwrite: true);
			List<(string, string)> guns2 = WriteFiles(dir, "guns", guns);
			string text2 = Path.Combine(dir, "out", "miami_guns_selected.rpf");
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			MgCoreResult result = core.WeaponsSelected(text, text2, keys, guns2, overlayDir, addStubs, ct).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				return Fail(result);
			}
			answer = result.Result.Clone();
			return Sane(text2);
		}, out built);
		if (flag)
		{
			counts = (Guns: (int)Count(answer, "guns_added"), Mags: (int)Count(answer, "mags_added"), Skipped: (int)Count(answer, "skipped_broken"));
		}
		return flag;
	}

	private static bool Run(string flag, string op, Step step, out byte[]? built)
	{
		built = null;
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				CorePrimary.Log(flag, op, "unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), stopwatch.ElapsedMilliseconds, null, mgCoreLoadResult.Message);
				return false;
			}
			string text2 = KeysDir();
			if (text2 == null)
			{
				CorePrimary.Log(flag, op, "refused", "weapons.no_keys", stopwatch.ElapsedMilliseconds);
				return false;
			}
			Directory.CreateDirectory(text);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			object obj;
			try
			{
				obj = step(core, text2, text, cancellationTokenSource.Token);
			}
			catch (OperationCanceledException)
			{
				CorePrimary.Log(flag, op, "refused", "weapons.timeout", stopwatch.ElapsedMilliseconds);
				return false;
			}
			if (obj is ValueTuple<string, string> tuple)
			{
				CorePrimary.Log(flag, op, "refused", tuple.Item1, stopwatch.ElapsedMilliseconds, null, tuple.Item2);
				return false;
			}
			built = File.ReadAllBytes((string)obj);
			CorePrimary.Log(flag, op, "core", null, stopwatch.ElapsedMilliseconds);
			return true;
		}
		catch (Exception ex2)
		{
			built = null;
			CorePrimary.Log(flag, op, "error", "weapons.primary_exception", stopwatch.ElapsedMilliseconds, null, ex2.GetType().Name + ": " + ex2.Message);
			return false;
		}
		finally
		{
			TryDelete(text);
		}
	}

	private static object Fail(MgCoreResult r)
	{
		return (r.Error?.Key ?? $"core.code_{r.Code}", r.Error?.Message);
	}

	private static object Sane(string rpf)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpf);
		string text = FirstInsane(rageArchiveWrapper.Root, "");
		return (text == null) ? rpf : ((object)("weapons.sanity", text));
	}

	internal static string? FirstInsane(IArchiveDirectory d, string prefix)
	{
		IArchiveFile[] files = d.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = prefix + archiveFile.Name;
			if (RpfEntrySanity.NameIsGarbage(archiveFile.Name))
			{
				return "непечатное имя: " + text;
			}
			if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile) || (!RpfEntrySanity.NameSaysResource(archiveBinaryFile.Name) && !RpfEntrySanity.NameSaysNestedRpf(archiveBinaryFile.Name)))
			{
				continue;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			string text2 = RpfEntrySanity.RejectReason(archiveBinaryFile.Name, memoryStream.ToArray());
			if (text2 != null)
			{
				return text + ": " + text2;
			}
		}
		IArchiveDirectory[] directories = d.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			if (RpfEntrySanity.NameIsGarbage(archiveDirectory.Name))
			{
				return "непечатное имя папки: " + prefix + archiveDirectory.Name;
			}
			string text3 = FirstInsane(archiveDirectory, prefix + archiveDirectory.Name + "/");
			if (text3 != null)
			{
				return text3;
			}
		}
		return null;
	}

	private static List<(string Name, string File)> WriteFiles(string dir, string sub, IReadOnlyDictionary<string, byte[]> files)
	{
		List<(string, string)> list = new List<(string, string)>();
		string text = Path.Combine(dir, sub);
		Directory.CreateDirectory(text);
		int num = 0;
		foreach (var (text3, array2) in files)
		{
			if (!string.IsNullOrEmpty(text3) && array2 != null && array2.Length > 0)
			{
				string text4 = Path.Combine(text, num++.ToString("D4") + ".bin");
				File.WriteAllBytes(text4, array2);
				list.Add((text3, text4));
			}
		}
		return list;
	}

	private static long Count(JsonElement r, string k)
	{
		if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty(k, out var value))
		{
			return 0L;
		}
		long value2;
		return value.ValueKind switch
		{
			JsonValueKind.Number => value.TryGetInt64(out value2) ? value2 : 0, 
			JsonValueKind.Array => value.GetArrayLength(), 
			_ => 0L, 
		};
	}

	private static bool Bool(JsonElement r, string k)
	{
		if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty(k, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static string? KeysDir()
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

	private static void TryDelete(string dir)
	{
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

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, string? keys = null, string? shrinkCache = null)
	{
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keysOverride = keys;
		_shrinkCacheOverride = shrinkCache;
		Timeout = TimeSpan.FromMinutes(5.0);
	}
}
