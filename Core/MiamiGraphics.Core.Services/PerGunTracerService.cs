using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class PerGunTracerService
{
	public sealed class GunSetting
	{
		public string? EffectRule { get; init; }

		public float? ChanceSp { get; init; }

		public float? ChanceMp { get; init; }

		public bool IsEmpty
		{
			get
			{
				if (string.IsNullOrWhiteSpace(EffectRule) && !ChanceSp.HasValue)
				{
					return !ChanceMp.HasValue;
				}
				return false;
			}
		}
	}

	public sealed class GunState
	{
		public string WeaponName { get; init; } = "";

		public string EffectRule { get; init; } = "";

		public float? ChanceSp { get; init; }

		public float? ChanceMp { get; init; }

		public string SourcePath { get; init; } = "";

		public bool FromDlcPack { get; init; }

		public bool Assignable { get; init; }
	}

	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int Patched { get; init; }

		public IReadOnlyList<string> NotFound { get; init; } = Array.Empty<string>();
	}

	private sealed class DlcTarget
	{
		public string DlcRpfPath = "";

		public string UpdateTargetPath = "";

		public byte[] OriginalBytes = Array.Empty<byte>();
	}

	public const float VanillaChanceSp = 0.15f;

	public const float VanillaChanceMp = 0.75f;

	private static readonly Regex TracerFxRegex = new Regex("<TracerFx\\s*/>|<TracerFx>\\s*([^<]*?)\\s*</TracerFx>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ChanceSpRegex = new Regex("<TracerFxChanceSP\\s+value\\s*=\\s*\"([^\"]*)\"\\s*/>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ChanceMpRegex = new Regex("<TracerFxChanceMP\\s+value\\s*=\\s*\"([^\"]*)\"\\s*/>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex WeaponNameRegex = new Regex("<Name>(WEAPON_[A-Z0-9_]+|VEHICLE_WEAPON_[A-Z0-9_]+)</Name>", RegexOptions.Compiled);

	private static readonly Regex ContentFilenameRegex = new Regex("<filename>([^<]+)</filename>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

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
		return PatchCustomizationSupport.EnumerateFilesByContent(gtaRoot, (string leaf) => leaf.EndsWith(".meta", StringComparison.OrdinalIgnoreCase), HasTracerFxTag);
	}

	private static bool HasTracerFxTag(string text)
	{
		if (text.IndexOf("<TracerFx", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return TracerFxRegex.IsMatch(text);
		}
		return false;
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
						if (HasTracerFxTag(text6))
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

	public static List<GunState> Scan(string gtaRoot, string cacheDir, Func<string, byte[]?> liveBytesForPath)
	{
		Dictionary<string, GunState> byWeapon = new Dictionary<string, GunState>(StringComparer.Ordinal);
		foreach (string item in EnumerateWeaponMetaPaths(gtaRoot))
		{
			byte[] array = liveBytesForPath(item);
			if (array != null)
			{
				string text;
				try
				{
					text = Utf8NoBom.GetString(array);
				}
				catch
				{
					continue;
				}
				Absorb(text, item, fromDlc: false);
			}
		}
		foreach (DlcTarget item2 in EnumerateDlcTargets(gtaRoot, cacheDir))
		{
			string text2;
			try
			{
				text2 = Utf8NoBom.GetString(item2.OriginalBytes);
			}
			catch
			{
				continue;
			}
			Absorb(text2, item2.UpdateTargetPath, fromDlc: true);
		}
		return byWeapon.Values.OrderBy((GunState g) => g.WeaponName, StringComparer.Ordinal).ToList();
		void Absorb(string text3, string sourcePath, bool fromDlc)
		{
			foreach (var (text4, text5, chanceSp, chanceMp) in ParseOwners(text3))
			{
				if (!((byWeapon.TryGetValue(text4, out GunState value) && !value.FromDlcPack) & fromDlc))
				{
					byWeapon[text4] = new GunState
					{
						WeaponName = text4,
						EffectRule = (text5 ?? ""),
						ChanceSp = chanceSp,
						ChanceMp = chanceMp,
						SourcePath = sourcePath,
						FromDlcPack = fromDlc,
						Assignable = (text5 != null)
					};
				}
			}
		}
	}

	private static IEnumerable<(string owner, string? fx, float? sp, float? mp)> ParseOwners(string text)
	{
		List<(int, string)> list = new List<(int, string)>();
		foreach (Match item in WeaponNameRegex.Matches(text))
		{
			list.Add((item.Index, item.Groups[1].Value));
		}
		if (list.Count == 0)
		{
			yield break;
		}
		Dictionary<string, string?> fxOf = new Dictionary<string, string>(StringComparer.Ordinal);
		Dictionary<string, float?> spOf = new Dictionary<string, float?>(StringComparer.Ordinal);
		Dictionary<string, float?> mpOf = new Dictionary<string, float?>(StringComparer.Ordinal);
		List<string> order = new List<string>();
		foreach (Match item2 in TracerFxRegex.Matches(text))
		{
			string text2 = OwnerAt(list, item2.Index);
			if (text2 != null)
			{
				Note(text2);
				fxOf[text2] = (item2.Groups[1].Success ? item2.Groups[1].Value : "");
			}
		}
		foreach (Match item3 in ChanceSpRegex.Matches(text))
		{
			string text3 = OwnerAt(list, item3.Index);
			if (text3 != null && fxOf.ContainsKey(text3))
			{
				spOf[text3] = ParseFloat(item3.Groups[1].Value);
			}
		}
		foreach (Match item4 in ChanceMpRegex.Matches(text))
		{
			string text4 = OwnerAt(list, item4.Index);
			if (text4 != null && fxOf.ContainsKey(text4))
			{
				mpOf[text4] = ParseFloat(item4.Groups[1].Value);
			}
		}
		foreach (string item5 in order)
		{
			yield return (owner: item5, fx: fxOf[item5], sp: spOf[item5], mp: mpOf[item5]);
		}
		void Note(string owner)
		{
			if (!fxOf.ContainsKey(owner))
			{
				fxOf[owner] = null;
				spOf[owner] = null;
				mpOf[owner] = null;
				order.Add(owner);
			}
		}
	}

	private static string? OwnerAt(List<(int pos, string val)> names, int at)
	{
		string result = null;
		int num = -1;
		foreach (var name in names)
		{
			if (name.pos < at && name.pos > num)
			{
				(num, result) = name;
			}
		}
		return result;
	}

	private static float? ParseFloat(string s)
	{
		if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	private static string Fmt(float v)
	{
		return v.ToString("0.000000", CultureInfo.InvariantCulture);
	}

	internal static string ApplySettings(string text, IReadOnlyDictionary<string, GunSetting> assignments, out int replaced, ISet<string>? touched = null)
	{
		List<(int pos, string val)> names = new List<(int, string)>();
		foreach (Match item in WeaponNameRegex.Matches(text))
		{
			names.Add((item.Index, item.Groups[1].Value));
		}
		int rep = 0;
		if (names.Count == 0)
		{
			replaced = 0;
			return text;
		}
		string input = TracerFxRegex.Replace(text, (Match m) =>
		{
			string text2 = OwnerAt(names, m.Index);
			if (text2 == null || !assignments.TryGetValue(text2, out GunSetting value))
			{
				return m.Value;
			}
			if (string.IsNullOrWhiteSpace(value.EffectRule))
			{
				return m.Value;
			}
			touched?.Add(text2);
			rep++;
			return "<TracerFx>" + value.EffectRule + "</TracerFx>";
		});
		names.Clear();
		foreach (Match item2 in WeaponNameRegex.Matches(input))
		{
			names.Add((item2.Index, item2.Groups[1].Value));
		}
		input = ChanceSpRegex.Replace(input, (Match m) =>
		{
			string text2 = OwnerAt(names, m.Index);
			if (text2 == null || !assignments.TryGetValue(text2, out GunSetting value) || !value.ChanceSp.HasValue)
			{
				return m.Value;
			}
			touched?.Add(text2);
			rep++;
			return "<TracerFxChanceSP value=\"" + Fmt(value.ChanceSp.Value) + "\" />";
		});
		names.Clear();
		foreach (Match item3 in WeaponNameRegex.Matches(input))
		{
			names.Add((item3.Index, item3.Groups[1].Value));
		}
		input = ChanceMpRegex.Replace(input, (Match m) =>
		{
			string text2 = OwnerAt(names, m.Index);
			if (text2 == null || !assignments.TryGetValue(text2, out GunSetting value) || !value.ChanceMp.HasValue)
			{
				return m.Value;
			}
			touched?.Add(text2);
			rep++;
			return "<TracerFxChanceMP value=\"" + Fmt(value.ChanceMp.Value) + "\" />";
		});
		replaced = rep;
		return input;
	}

	public Result Apply(string gtaRoot, string cacheDir, IReadOnlyDictionary<string, GunSetting> assignments, Func<string, byte[]?> liveBytesForPath)
	{
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "pergun_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		DiffManifest manifest = new DiffManifest
		{
			ReduxName = "pergun_tracer",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		try
		{
			Result result = StageApply(gtaRoot, cacheDir, assignments, liveBytesForPath, manifest, text, text2);
			if (!result.Success || result.Patched == 0)
			{
				return result;
			}
			Result result2 = Inject(gtaRoot, text, manifest, result.Patched);
			return result2.Success ? new Result
			{
				Success = true,
				Patched = result.Patched,
				NotFound = result.NotFound
			} : result2;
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

	public Result StageApply(string gtaRoot, string cacheDir, IReadOnlyDictionary<string, GunSetting> assignments, Func<string, byte[]?> liveBytesForPath, DiffManifest manifest, string workDir, string patchFilesDir)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		Dictionary<string, GunSetting> dictionary = (assignments ?? new Dictionary<string, GunSetting>()).Where((KeyValuePair<string, GunSetting> kv) => kv.Value != null && !kv.Value.IsEmpty).ToDictionary((KeyValuePair<string, GunSetting> kv) => kv.Key, (KeyValuePair<string, GunSetting> kv) => kv.Value, StringComparer.Ordinal);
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
		Directory.CreateDirectory(patchFilesDir);
		Directory.CreateDirectory(cacheDir);
		HashSet<string> touched = new HashSet<string>(StringComparer.Ordinal);
		int num = 0;
		foreach (string item in list)
		{
			byte[] array = liveBytesForPath(item);
			if (array == null)
			{
				continue;
			}
			string path = Path.Combine(cacheDir, VariantKey(item) + ".bin");
			byte[] bytes = array;
			if (File.Exists(path))
			{
				try
				{
					bytes = File.ReadAllBytes(path);
				}
				catch
				{
					bytes = array;
				}
			}
			string text;
			try
			{
				text = Utf8NoBom.GetString(bytes);
			}
			catch
			{
				continue;
			}
			byte[] bytes2 = Utf8NoBom.GetBytes(ApplySettings(text, dictionary, out var _, touched));
			if (ByteEquals(bytes2, array))
			{
				continue;
			}
			if (!File.Exists(path))
			{
				try
				{
					File.WriteAllBytes(path, bytes);
				}
				catch (Exception ex)
				{
					Console.WriteLine("[PerGunTracer] кеш " + item + " не записан: " + ex.Message);
				}
			}
			StageReplace(manifest, workDir, patchFilesDir, item, bytes2, ActionType.Replace);
			num++;
		}
		foreach (DlcTarget item2 in list2)
		{
			string text2;
			try
			{
				text2 = Utf8NoBom.GetString(item2.OriginalBytes);
			}
			catch
			{
				continue;
			}
			byte[] bytes3 = Utf8NoBom.GetBytes(ApplySettings(text2, dictionary, out var replaced2, touched));
			string text3 = Path.Combine(cacheDir, VariantKey(item2.UpdateTargetPath) + ".added");
			if (replaced2 > 0 && !ByteEquals(bytes3, item2.OriginalBytes))
			{
				byte[] array2 = liveBytesForPath(item2.UpdateTargetPath);
				if (array2 != null && ByteEquals(array2, bytes3))
				{
					WriteMarker(text3, item2.UpdateTargetPath);
					continue;
				}
				StageReplace(manifest, workDir, patchFilesDir, item2.UpdateTargetPath, bytes3, ActionType.Import);
				WriteMarker(text3, item2.UpdateTargetPath);
				num++;
			}
			else if (File.Exists(text3))
			{
				manifest.Actions.Add(new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = item2.UpdateTargetPath
				});
				try
				{
					File.Delete(text3);
				}
				catch
				{
				}
				num++;
			}
		}
		List<string> notFound = dictionary.Keys.Where((string k) => !touched.Contains(k)).OrderBy((string k) => k, StringComparer.Ordinal).ToList();
		return new Result
		{
			Success = true,
			Patched = num,
			NotFound = notFound
		};
	}

	public Result Restore(string gtaRoot, string cacheDir, Func<string, byte[]?> liveBytesForPath, Func<string, byte[]?> stockBytesForPath)
	{
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "pergun_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		DiffManifest manifest = new DiffManifest
		{
			ReduxName = "pergun_tracer_restore",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		try
		{
			Result result = StageRestore(gtaRoot, cacheDir, liveBytesForPath, stockBytesForPath, manifest, text, text2);
			if (!result.Success)
			{
				return result;
			}
			if (result.Patched == 0)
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
				return result;
			}
			Result result2 = Inject(gtaRoot, text, manifest, result.Patched);
			if (result2.Success)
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
			return result2;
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

	public Result StageRestore(string gtaRoot, string cacheDir, Func<string, byte[]?> liveBytesForPath, Func<string, byte[]?> stockBytesForPath, DiffManifest manifest, string workDir, string patchFilesDir)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		Directory.CreateDirectory(patchFilesDir);
		int num = 0;
		List<string> list = EnumerateWeaponMetaPaths(gtaRoot);
		Dictionary<string, string> dictionary = list.ToDictionary(VariantKey, (string p) => p, StringComparer.OrdinalIgnoreCase);
		string[] obj = (Directory.Exists(cacheDir) ? Directory.GetFiles(cacheDir, "*.bin") : Array.Empty<string>());
		string[] array = (Directory.Exists(cacheDir) ? Directory.GetFiles(cacheDir, "*.added") : Array.Empty<string>());
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string[] array2 = obj;
		foreach (string path in array2)
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
			if (dictionary.TryGetValue(fileNameWithoutExtension, out var value))
			{
				try
				{
					dictionary2[value] = File.ReadAllBytes(path);
				}
				catch
				{
				}
			}
		}
		foreach (string item in list)
		{
			if (!dictionary2.ContainsKey(item))
			{
				byte[] array3 = liveBytesForPath(item);
				byte[] array4 = stockBytesForPath(item);
				if (array3 != null && array4 != null && !ByteEquals(array4, array3))
				{
					dictionary2[item] = array4;
				}
			}
		}
		foreach (KeyValuePair<string, byte[]> item2 in dictionary2)
		{
			StageReplace(manifest, workDir, patchFilesDir, item2.Key, item2.Value, ActionType.Replace);
			num++;
		}
		array2 = array;
		foreach (string path2 in array2)
		{
			string text;
			try
			{
				text = File.ReadAllText(path2).Trim();
			}
			catch
			{
				continue;
			}
			if (!string.IsNullOrWhiteSpace(text))
			{
				manifest.Actions.Add(new PatchAction
				{
					Type = ActionType.Delete,
					TargetPath = text
				});
				num++;
			}
		}
		return new Result
		{
			Success = true,
			Patched = num
		};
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
