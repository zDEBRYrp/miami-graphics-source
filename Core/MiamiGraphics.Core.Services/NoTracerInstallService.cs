using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class NoTracerInstallService
{
	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int Patched { get; init; }
	}

	private sealed class DlcTarget
	{
		public string DlcRpfPath = "";

		public string UpdateTargetPath = "";

		public byte[] OriginalBytes = Array.Empty<byte>();
	}

	public const string CatNormal = "normal";

	public const string CatVehicle = "vehicle";

	public const string CatMk2Ammo = "mk2ammo";

	public static readonly string[] AllCategories = new string[3] { "normal", "vehicle", "mk2ammo" };

	private static readonly HashSet<string> SniperKeepNames = new HashSet<string>(StringComparer.Ordinal) { "WEAPON_HEAVYSNIPER", "WEAPON_HEAVYSNIPER_MK2", "WEAPON_MARKSMANRIFLE", "WEAPON_MARKSMANRIFLE_MK2", "WEAPON_PRECISIONRIFLE" };

	private static readonly Regex TracerFxRegex = new Regex("<TracerFx>\\s*([^<\\s][^<]*?)\\s*</TracerFx>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex WeaponNameRegex = new Regex("<Name>(WEAPON_[A-Z0-9_]+|VEHICLE_WEAPON_[A-Z0-9_]+)</Name>", RegexOptions.Compiled);

	private static readonly Regex ContentFilenameRegex = new Regex("<filename>([^<]+)</filename>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	private static readonly Regex AnyTracerFxRegex = new Regex("<TracerFx\\s*/>|<TracerFx>\\s*([^<]*?)\\s*</TracerFx>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static string VariantKey(string internalPath)
	{
		char[] array = internalPath.ToCharArray();
		for (int i = 0; i < array.Length; i++)
		{
			if (!char.IsLetterOrDigit(array[i]))
			{
				array[i] = '_';
			}
		}
		return new string(array);
	}

	public static List<string> EnumerateWeaponMetaPaths(string gtaRoot)
	{
		return PatchCustomizationSupport.EnumerateFilesByContent(gtaRoot, (string leaf) => leaf.EndsWith(".meta", StringComparison.OrdinalIgnoreCase), HasNonEmptyTracerFx);
	}

	private static bool HasNonEmptyTracerFx(string text)
	{
		if (text.IndexOf("<TracerFx>", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return false;
		}
		return TracerFxRegex.IsMatch(text);
	}

	private static List<DlcTarget> EnumerateDlcTargets(string gtaRoot, string cacheDir)
	{
		List<DlcTarget> list = new List<DlcTarget>();
		try
		{
			HashSet<string> hashSet = new HashSet<string>(PatchCustomizationSupport.EnumerateInternalPaths(gtaRoot, (string _) => true), StringComparer.OrdinalIgnoreCase);
			foreach (string item in (from p in PatchCustomizationSupport.EnumerateInternalPaths(gtaRoot, (string leaf) => leaf.Equals("content.xml", StringComparison.OrdinalIgnoreCase))
				where p.StartsWith("dlc_patch/", StringComparison.OrdinalIgnoreCase)
				select p).ToList())
			{
				string[] array = item.Split('/');
				if (array.Length < 3)
				{
					continue;
				}
				string text = array[1];
				string text2 = ResolveDlcPackRpf(gtaRoot, text);
				if (text2 == null)
				{
					continue;
				}
				byte[] cleanBytesForExactPath = PatchCustomizationSupport.GetCleanBytesForExactPath(gtaRoot, item);
				if (cleanBytesForExactPath == null)
				{
					continue;
				}
				string input = Utf8NoBom.GetString(cleanBytesForExactPath);
				List<(string, string)> list2 = new List<(string, string)>();
				foreach (Match item2 in ContentFilenameRegex.Matches(input))
				{
					string text3 = item2.Groups[1].Value.Trim();
					if (!text3.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					int num = text3.IndexOf(":/", StringComparison.Ordinal);
					string text4 = ((num >= 0) ? text3.Substring(num + 2) : text3).TrimStart('/');
					if (text4.Length != 0)
					{
						string text5 = "dlc_patch/" + text + "/" + text4;
						bool flag = hashSet.Contains(text5);
						bool flag2 = File.Exists(Path.Combine(cacheDir, VariantKey(text5) + ".added"));
						if (!flag || flag2)
						{
							list2.Add((text4, text5));
						}
					}
				}
				if (list2.Count == 0)
				{
					continue;
				}
				Dictionary<string, byte[]> dictionary = PatchCustomizationSupport.ExtractManyFromArchive(text2, list2.Select(((string rel, string updateTarget) w) => w.rel));
				foreach (var (key, updateTargetPath) in list2)
				{
					if (dictionary.TryGetValue(key, out var value))
					{
						string text6;
						try
						{
							text6 = Utf8NoBom.GetString(value);
						}
						catch
						{
							continue;
						}
						if (HasNonEmptyTracerFx(text6))
						{
							list.Add(new DlcTarget
							{
								DlcRpfPath = text2,
								UpdateTargetPath = updateTargetPath,
								OriginalBytes = value
							});
						}
					}
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static List<string> ListDlcTracerTargets(string gtaRoot, string cacheDir)
	{
		return (from t in EnumerateDlcTargets(gtaRoot, cacheDir)
			select t.UpdateTargetPath + "  <=  " + Path.GetFileName(Path.GetDirectoryName(t.DlcRpfPath)) + "/dlc.rpf").ToList();
	}

	private static string? ResolveDlcPackRpf(string gtaRoot, string dlcName)
	{
		string[] array = new string[2]
		{
			Path.Combine(gtaRoot, "update", "x64", "dlcpacks"),
			Path.Combine(gtaRoot, "x64", "dlcpacks")
		};
		foreach (string text in array)
		{
			if (!Directory.Exists(text))
			{
				continue;
			}
			string text2 = Path.Combine(text, dlcName, "dlc.rpf");
			if (File.Exists(text2))
			{
				return text2;
			}
			try
			{
				foreach (string item in Directory.EnumerateDirectories(text))
				{
					if (string.Equals(Path.GetFileName(item), dlcName, StringComparison.OrdinalIgnoreCase))
					{
						string text3 = Path.Combine(item, "dlc.rpf");
						if (File.Exists(text3))
						{
							return text3;
						}
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static string CategoryForOwner(string? owner)
	{
		if (owner != null && owner.StartsWith("VEHICLE_WEAPON_", StringComparison.Ordinal))
		{
			return "vehicle";
		}
		if (owner != null && owner.StartsWith("WEAPON_", StringComparison.Ordinal))
		{
			return "normal";
		}
		return "mk2ammo";
	}

	private static IEnumerable<(Match M, string? Owner, string Key)> TracerSlots(string text)
	{
		List<(int pos, string val)> names = new List<(int, string)>();
		foreach (Match item in WeaponNameRegex.Matches(text))
		{
			names.Add((item.Index, item.Groups[1].Value));
		}
		Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (Match item2 in AnyTracerFxRegex.Matches(text))
		{
			string text2 = null;
			int num = -1;
			foreach (var item3 in names)
			{
				if (item3.pos < item2.Index && item3.pos > num)
				{
					(num, text2) = item3;
				}
			}
			string text3 = text2 ?? "";
			seen.TryGetValue(text3, out var value);
			seen[text3] = value + 1;
			yield return (M: item2, Owner: text2, Key: text3 + "#" + value);
		}
	}

	internal static string SetTracers(string live, string? original, ISet<string> blankCats, bool keepSnipers, out int changed)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (original != null)
		{
			foreach (var item in TracerSlots(original))
			{
				if (item.M.Groups[1].Success && item.M.Groups[1].Value.Trim().Length > 0)
				{
					dictionary[item.Key] = item.M.Groups[1].Value.Trim();
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder(live.Length);
		int num = 0;
		int num2 = 0;
		foreach (var item2 in TracerSlots(live))
		{
			string text = (item2.M.Groups[1].Success ? item2.M.Groups[1].Value.Trim() : "");
			bool num3 = (!keepSnipers || item2.Owner == null || !SniperKeepNames.Contains(item2.Owner)) && blankCats.Contains(CategoryForOwner(item2.Owner));
			string text2 = null;
			string value;
			if (num3)
			{
				if (text.Length > 0)
				{
					text2 = "<TracerFx />";
				}
			}
			else if (text.Length == 0 && dictionary.TryGetValue(item2.Key, out value))
			{
				text2 = "<TracerFx>" + value + "</TracerFx>";
			}
			if (text2 != null)
			{
				stringBuilder.Append(live, num, item2.M.Index - num).Append(text2);
				num = item2.M.Index + item2.M.Length;
				num2++;
			}
		}
		changed = num2;
		if (num2 == 0)
		{
			return live;
		}
		stringBuilder.Append(live, num, live.Length - num);
		return stringBuilder.ToString();
	}

	private static string BlankTracerFxByCategory(string text, ISet<string> categories, bool keepSnipers, out int replaced)
	{
		List<(int pos, string val)> names = new List<(int, string)>();
		foreach (Match item in WeaponNameRegex.Matches(text))
		{
			names.Add((item.Index, item.Groups[1].Value));
		}
		int rep = 0;
		string result = TracerFxRegex.Replace(text, (Match m) =>
		{
			string text2 = null;
			int num = -1;
			foreach (var item2 in names)
			{
				if (item2.pos < m.Index && item2.pos > num)
				{
					(num, text2) = item2;
				}
			}
			if (keepSnipers && text2 != null && SniperKeepNames.Contains(text2))
			{
				return m.Value;
			}
			if (categories.Contains(CategoryForOwner(text2)))
			{
				rep++;
				return "<TracerFx />";
			}
			return m.Value;
		});
		replaced = rep;
		return result;
	}

	public Result Apply(string gtaRoot, string cacheDir, IReadOnlyCollection<string> categories, bool keepSnipers, Func<string, byte[]?> liveBytesForPath)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		HashSet<string> hashSet = new HashSet<string>(categories ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.noCategorySelected")
			};
		}
		List<string> list = EnumerateWeaponMetaPaths(gtaRoot);
		List<DlcTarget> list2 = EnumerateDlcTargets(gtaRoot, cacheDir);
		if (list.Count == 0 && list2.Count == 0)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.tracerFilesNotFound")
			};
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "notracer_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(cacheDir);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "notracer",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		int num = 0;
		try
		{
			foreach (string item in list)
			{
				byte[] array = liveBytesForPath(item);
				if (array == null)
				{
					continue;
				}
				string path = Path.Combine(cacheDir, VariantKey(item) + ".bin");
				byte[] array2 = null;
				if (File.Exists(path))
				{
					try
					{
						array2 = File.ReadAllBytes(path);
					}
					catch
					{
						array2 = null;
					}
				}
				string live;
				string original;
				try
				{
					live = Utf8NoBom.GetString(array);
					original = Utf8NoBom.GetString(array2 ?? array);
				}
				catch
				{
					continue;
				}
				string s = SetTracers(live, original, hashSet, keepSnipers, out var changed);
				if (changed == 0)
				{
					continue;
				}
				byte[] bytes = Utf8NoBom.GetBytes(s);
				if (ByteEquals(bytes, array))
				{
					continue;
				}
				if (array2 == null)
				{
					try
					{
						File.WriteAllBytes(path, array);
					}
					catch (Exception ex)
					{
						Console.WriteLine("[NoTracer] cache " + item + " failed: " + ex.Message);
					}
				}
				StageReplace(diffManifest, text, text2, item, bytes, ActionType.Replace);
				num++;
			}
			foreach (DlcTarget item2 in list2)
			{
				string text3;
				try
				{
					text3 = Utf8NoBom.GetString(item2.OriginalBytes);
				}
				catch
				{
					continue;
				}
				byte[] array3 = liveBytesForPath(item2.UpdateTargetPath);
				string text4 = text3;
				if (array3 != null)
				{
					try
					{
						text4 = Utf8NoBom.GetString(array3);
					}
					catch
					{
						text4 = text3;
					}
				}
				string text5 = Path.Combine(cacheDir, VariantKey(item2.UpdateTargetPath) + ".added");
				BlankTracerFxByCategory(text3, hashSet, keepSnipers, out var replaced);
				if (replaced > 0)
				{
					byte[] bytes2 = Utf8NoBom.GetBytes(SetTracers(text4, text3, hashSet, keepSnipers, out var _));
					if (array3 != null && ByteEquals(array3, bytes2))
					{
						WriteMarker(text5, item2.UpdateTargetPath);
						continue;
					}
					StageReplace(diffManifest, text, text2, item2.UpdateTargetPath, bytes2, ActionType.Import);
					WriteMarker(text5, item2.UpdateTargetPath);
					num++;
				}
				else if (File.Exists(text5))
				{
					PatchAction patchAction = DropOrRestoreOverride(item2.UpdateTargetPath, array3, text4, text3, item2.OriginalBytes, diffManifest, text, text2);
					if (patchAction != null)
					{
						diffManifest.Actions.Add(patchAction);
					}
					try
					{
						File.Delete(text5);
					}
					catch
					{
					}
					num++;
				}
			}
			if (num == 0)
			{
				return new Result
				{
					Success = true,
					Patched = 0
				};
			}
			return Inject(gtaRoot, text, diffManifest, num);
		}
		catch (Exception ex2)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex2.Message
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public Result Restore(string gtaRoot, string cacheDir, Func<string, byte[]?> liveBytesForPath, Func<string, byte[]?> stockBytesForPath)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "notracer_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "notracer_restore",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		int num = 0;
		try
		{
			List<string> list = EnumerateWeaponMetaPaths(gtaRoot);
			Dictionary<string, string> dictionary = list.ToDictionary(VariantKey, (string p) => p, StringComparer.OrdinalIgnoreCase);
			string[] obj = (Directory.Exists(cacheDir) ? Directory.GetFiles(cacheDir, "*.bin") : Array.Empty<string>());
			string[] array = (Directory.Exists(cacheDir) ? Directory.GetFiles(cacheDir, "*.added") : Array.Empty<string>());
			HashSet<string> noBlank = new HashSet<string>();
			Dictionary<string, byte[]> toRestore = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			string[] array2 = obj;
			foreach (string path in array2)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
				if (dictionary.TryGetValue(fileNameWithoutExtension, out var value))
				{
					byte[] original;
					try
					{
						original = File.ReadAllBytes(path);
					}
					catch
					{
						continue;
					}
					RestoreFrom(value, original);
					toRestore.TryAdd(value, Array.Empty<byte>());
				}
			}
			foreach (string item in list)
			{
				if (!toRestore.ContainsKey(item))
				{
					byte[] array3 = stockBytesForPath(item);
					if (array3 != null)
					{
						RestoreFrom(item, array3);
					}
				}
			}
			foreach (string item2 in (from kv in toRestore
				where kv.Value.Length == 0
				select kv.Key).ToList())
			{
				toRestore.Remove(item2);
			}
			foreach (KeyValuePair<string, byte[]> item3 in toRestore)
			{
				StageReplace(diffManifest, text, text2, item3.Key, item3.Value, ActionType.Replace);
				num++;
			}
			Dictionary<string, byte[]> dictionary2 = null;
			array2 = array;
			foreach (string path2 in array2)
			{
				string text3;
				try
				{
					text3 = File.ReadAllText(path2).Trim();
				}
				catch
				{
					continue;
				}
				if (string.IsNullOrWhiteSpace(text3))
				{
					continue;
				}
				if (dictionary2 == null)
				{
					dictionary2 = EnumerateDlcTargets(gtaRoot, cacheDir).GroupBy((DlcTarget t) => t.UpdateTargetPath, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, DlcTarget> g) => g.Key, (IGrouping<string, DlcTarget> g) => g.First().OriginalBytes, StringComparer.OrdinalIgnoreCase);
				}
				byte[] array4 = liveBytesForPath(text3);
				PatchAction patchAction = new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = text3
				};
				if (array4 != null && dictionary2.TryGetValue(text3, out var value2))
				{
					try
					{
						patchAction = DropOrRestoreOverride(text3, array4, Utf8NoBom.GetString(array4), Utf8NoBom.GetString(value2), value2, diffManifest, text, text2);
					}
					catch
					{
					}
				}
				if (patchAction != null)
				{
					diffManifest.Actions.Add(patchAction);
				}
				num++;
			}
			if (num == 0)
			{
				try
				{
					if (Directory.Exists(cacheDir))
					{
						Directory.Delete(cacheDir, recursive: true);
					}
				}
				catch
				{
				}
				return new Result
				{
					Success = true,
					Patched = 0
				};
			}
			Result result = Inject(gtaRoot, text, diffManifest, num);
			if (result.Success)
			{
				try
				{
					if (Directory.Exists(cacheDir))
					{
						Directory.Delete(cacheDir, recursive: true);
					}
				}
				catch
				{
				}
			}
			return result;
			void RestoreFrom(string internalPath, byte[] array6)
			{
				byte[] array5 = liveBytesForPath(internalPath);
				if (array5 == null)
				{
					toRestore[internalPath] = array6;
				}
				else
				{
					string live;
					string original2;
					try
					{
						live = Utf8NoBom.GetString(array5);
						original2 = Utf8NoBom.GetString(array6);
					}
					catch
					{
						return;
					}
					string s = SetTracers(live, original2, noBlank, keepSnipers: false, out var changed);
					if (changed > 0)
					{
						toRestore[internalPath] = Utf8NoBom.GetBytes(s);
					}
				}
			}
		}
		catch (Exception ex)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex.Message
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static PatchAction? DropOrRestoreOverride(string target, byte[]? cur, string baseText, string origText, byte[] original, DiffManifest manifest, string workDir, string patchFilesDir)
	{
		if (cur == null)
		{
			return new PatchAction
			{
				Type = ActionType.Delete,
				TargetPath = target
			};
		}
		byte[] bytes = Utf8NoBom.GetBytes(SetTracers(baseText, origText, new HashSet<string>(), keepSnipers: false, out var _));
		if (ByteEquals(bytes, original))
		{
			return new PatchAction
			{
				Type = ActionType.Delete,
				TargetPath = target
			};
		}
		StageReplace(manifest, workDir, patchFilesDir, target, bytes, ActionType.Replace);
		return null;
	}

	private static void StageReplace(DiffManifest manifest, string workDir, string patchFilesDir, string internalPath, byte[] bytes, ActionType action)
	{
		string text = Path.Combine(patchFilesDir, RpfDiffEngine.DiskSafePath(internalPath).Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		PatchCustomizationSupport.UpsertPatchAction(manifest, workDir, new PatchWorkspaceFile
		{
			TargetPath = internalPath,
			PhysicalPath = text,
			ActionType = action
		});
	}

	private static void WriteMarker(string markerPath, string targetPath)
	{
		try
		{
			File.WriteAllText(markerPath, targetPath);
		}
		catch
		{
		}
	}

	private static bool ByteEquals(byte[] a, byte[] b)
	{
		if (a.Length != b.Length)
		{
			return false;
		}
		for (int i = 0; i < a.Length; i++)
		{
			if (a[i] != b[i])
			{
				return false;
			}
		}
		return true;
	}

	private static Result Inject(string gtaRoot, string workDir, DiffManifest manifest, int patched)
	{
		PatchCustomizationSupport.RecalculateTotalPatchSize(manifest);
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
		if (!rpfInjectEngine.InjectPatch(workDir))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = (string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchFalseShort") : rpfInjectEngine.LastError)
			};
		}
		return new Result
		{
			Success = true,
			Patched = patched
		};
	}
}
