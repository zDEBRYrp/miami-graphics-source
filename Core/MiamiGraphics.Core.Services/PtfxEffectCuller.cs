using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using RageLib.Resources.GTA5;
using RageLib.Resources.GTA5.PC.Particles;

namespace MiamiGraphics.Core.Services;

public static class PtfxEffectCuller
{
	public enum CullState
	{
		Absent,
		NotCulled,
		Culled
	}

	public sealed record Seed(string TargetPath, byte[] Core, string Sha256, byte[]? ContentXml, string BaseArchive);

	public sealed class BuildResult
	{
		public bool Ok { get; init; } = true;

		public string? Error { get; init; }

		public List<(string TargetPath, byte[] Bytes, bool Import)> Files { get; } = new List<(string, byte[], bool)>();

		public List<string> Changed { get; } = new List<string>();

		public List<string> Skipped { get; } = new List<string>();

		public List<string> NoEntry { get; } = new List<string>();

		public List<string> Covered { get; } = new List<string>();

		public List<string> Broken { get; } = new List<string>();

		public Seed? Seeded { get; set; }
	}

	public const string EditKey = "@ptfxcull";

	public static readonly string[] CoreYptTargets = new string[3] { "x64/patch/data/effects/ptfx.rpf/core.ypt", "x64/patch/data/effects/ptfx_hi.rpf/core.ypt", "x64/patch/data/effects/ptfx_lo.rpf/core.ypt" };

	public const string BaseCorePath = "data/effects/ptfx.rpf/core.ypt";

	private const int OffEventEmittersPointer = 56;

	private const int OffEventEmittersCount = 64;

	private const int OffEventEmittersCap = 66;

	private const int OffDistanceCullingMode = 140;

	private const int OffRenderWhenDistCulled = 141;

	private const int OffUpdateWhenDistCulled = 142;

	private const int OffEmitWhenDistCulled = 143;

	private const int OffDistanceCullingFade = 164;

	private const int OffDistanceCullingCull = 168;

	private const int RuleLength = 960;

	private const long SystemBase = 1342177280L;

	public const string PtfxDeclaredPath = "update:/%PLATFORM%/patch/data/effects/ptfx.rpf";

	private const string PtfxNormPath = "x64/patch/data/effects/ptfx.rpf";

	private static readonly Regex DataFileItem = new Regex("<Item>\\s*<filename>([^<]+)</filename>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex EnabledRpf = new Regex("<Item>\\s*([^<>\\s]+\\.rpf)\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex StreamingSet = new Regex("<changeSetName>\\s*CCS_TITLE_UPDATE_STREAMING\\s*</changeSetName>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static string MidCore => CoreYptTargets[0];

	public static IReadOnlyList<string> ParseNames(string value)
	{
		return (from s in (value ?? string.Empty).Split(new char[3] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select s.Trim() into s
			where s.Length > 0
			select s).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static byte[] Cull(byte[] coreYpt, IEnumerable<string> names, string workDir, out int patched, out List<string> missing)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "core.src.ypt");
		string text2 = Path.Combine(workDir, "core.cull.ypt");
		File.WriteAllBytes(text, coreYpt);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(text);
		byte[] array = resourceFile_GTA5_pc.SystemData ?? throw new InvalidOperationException("core.ypt: empty system segment");
		patched = 0;
		HashSet<string> found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (EffectRule item in Rules(resourceFile_GTA5_pc))
		{
			string text3 = item.Name?.Value;
			if (text3 != null && hashSet.Contains(text3) && TryOffset(item, array, out var off) && Patchable(array, off))
			{
				array[off + 140] = 4;
				array[off + 141] = 0;
				array[off + 142] = 1;
				array[off + 143] = 0;
				BitConverter.GetBytes(0f).CopyTo(array, off + 164);
				BitConverter.GetBytes(0f).CopyTo(array, off + 168);
				array[off + 64] = 0;
				array[off + 64 + 1] = 0;
				patched++;
				found.Add(text3);
			}
		}
		missing = hashSet.Where((string n) => !found.Contains(n)).ToList();
		CoreYptTexturePatcher.SaveRaw(resourceFile_GTA5_pc, resourceFile_GTA5_pc.GraphicsData, text2);
		return File.ReadAllBytes(text2);
	}

	public static byte[] CullAll(byte[] ypt, string workDir, out int rules, out int patched, out int already)
	{
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "all.src.ypt");
		string text2 = Path.Combine(workDir, "all.cull.ypt");
		File.WriteAllBytes(text, ypt);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(text);
		byte[] array = resourceFile_GTA5_pc.SystemData ?? throw new InvalidOperationException("ypt: empty system segment");
		rules = (patched = (already = 0));
		foreach (EffectRule item in Rules(resourceFile_GTA5_pc))
		{
			rules++;
			if (TryOffset(item, array, out var off))
			{
				if (IsRuleCulled(array, off))
				{
					already++;
				}
				else if (Patchable(array, off))
				{
					array[off + 140] = 4;
					array[off + 141] = 0;
					array[off + 142] = 1;
					array[off + 143] = 0;
					BitConverter.GetBytes(0f).CopyTo(array, off + 164);
					BitConverter.GetBytes(0f).CopyTo(array, off + 168);
					array[off + 64] = 0;
					array[off + 64 + 1] = 0;
					patched++;
				}
			}
		}
		if (patched == 0)
		{
			return ypt;
		}
		CoreYptTexturePatcher.SaveRaw(resourceFile_GTA5_pc, resourceFile_GTA5_pc.GraphicsData, text2);
		return File.ReadAllBytes(text2);
	}

	public static byte[] Restore(byte[] live, IReadOnlyList<byte[]> baselines, IEnumerable<string> names, string workDir, out int restored, out List<string> unrestorable)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Directory.CreateDirectory(workDir);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < baselines.Count; i++)
		{
			string text = Path.Combine(workDir, $"core.base{i}.ypt");
			File.WriteAllBytes(text, baselines[i]);
			ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
			resourceFile_GTA5_pc.Load(text);
			byte[] systemData = resourceFile_GTA5_pc.SystemData;
			if (systemData == null)
			{
				continue;
			}
			foreach (EffectRule item in Rules(resourceFile_GTA5_pc))
			{
				string text2 = item.Name?.Value;
				if (text2 != null && hashSet.Contains(text2) && !dictionary.ContainsKey(text2) && TryOffset(item, systemData, out var off))
				{
					if (IsRuleCulled(systemData, off))
					{
						dictionary[text2] = null;
					}
					else if (Patchable(systemData, off))
					{
						byte[] array = new byte[12];
						Buffer.BlockCopy(systemData, off + 140, array, 0, 4);
						Buffer.BlockCopy(systemData, off + 164, array, 4, 8);
						dictionary[text2] = array;
					}
				}
			}
		}
		string text3 = Path.Combine(workDir, "core.live.ypt");
		string text4 = Path.Combine(workDir, "core.restore.ypt");
		File.WriteAllBytes(text3, live);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc2 = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc2.Load(text3);
		byte[] array2 = resourceFile_GTA5_pc2.SystemData ?? throw new InvalidOperationException("core.ypt: empty system segment");
		restored = 0;
		unrestorable = new List<string>();
		foreach (EffectRule item2 in Rules(resourceFile_GTA5_pc2))
		{
			string text5 = item2.Name?.Value;
			if (text5 == null || !hashSet.Contains(text5) || !TryOffset(item2, array2, out var off2) || !IsRuleCulled(array2, off2))
			{
				continue;
			}
			if (!dictionary.TryGetValue(text5, out var value))
			{
				unrestorable.Add(text5 + ": нет в эталоне");
			}
			else if (value != null)
			{
				int num = LeadingEmitters(array2, off2);
				if (num == 0)
				{
					unrestorable.Add(text5 + ": массив эмиттеров пуст");
					continue;
				}
				BitConverter.GetBytes((ushort)num).CopyTo(array2, off2 + 64);
				Buffer.BlockCopy(value, 0, array2, off2 + 140, 4);
				Buffer.BlockCopy(value, 4, array2, off2 + 164, 8);
				restored++;
			}
		}
		CoreYptTexturePatcher.SaveRaw(resourceFile_GTA5_pc2, resourceFile_GTA5_pc2.GraphicsData, text4);
		return File.ReadAllBytes(text4);
	}

	private static int LeadingEmitters(byte[] sys, int off)
	{
		ulong num = BitConverter.ToUInt64(sys, off + 56);
		int num2 = BitConverter.ToUInt16(sys, off + 66);
		long num3 = (long)(num - 1342177280);
		if (num == 0L || num2 == 0 || num3 < 0 || num3 + 8L * (long)num2 > sys.Length)
		{
			return 0;
		}
		int i;
		for (i = 0; i < num2 && BitConverter.ToUInt64(sys, (int)(num3 + 8L * (long)i)) != 0L; i++)
		{
		}
		for (int j = i; j < num2; j++)
		{
			if (BitConverter.ToUInt64(sys, (int)(num3 + 8L * (long)j)) != 0L)
			{
				return 0;
			}
		}
		return i;
	}

	public static int CountCulled(byte[] coreYpt, IEnumerable<string> names, string workDir)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "core.count.ypt");
		File.WriteAllBytes(text, coreYpt);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(text);
		byte[] sys = resourceFile_GTA5_pc.SystemData ?? throw new InvalidOperationException("core.ypt: empty system segment");
		int num = 0;
		foreach (EffectRule item in Rules(resourceFile_GTA5_pc))
		{
			string text2 = item.Name?.Value;
			if (text2 != null && hashSet.Contains(text2) && TryOffset(item, sys, out var off) && IsRuleCulled(sys, off))
			{
				num++;
			}
		}
		return num;
	}

	public static CullState Inspect(byte[] coreYpt, IEnumerable<string> names, string workDir)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Directory.CreateDirectory(workDir);
		string text = Path.Combine(workDir, "core.chk.ypt");
		File.WriteAllBytes(text, coreYpt);
		ResourceFile_GTA5_pc<ParticleEffectsList> resourceFile_GTA5_pc = new ResourceFile_GTA5_pc<ParticleEffectsList>();
		resourceFile_GTA5_pc.Load(text);
		byte[] sys = resourceFile_GTA5_pc.SystemData ?? throw new InvalidOperationException("core.ypt: empty system segment");
		int num = 0;
		foreach (EffectRule item in Rules(resourceFile_GTA5_pc))
		{
			string text2 = item.Name?.Value;
			if (text2 != null && hashSet.Contains(text2) && TryOffset(item, sys, out var off))
			{
				if (IsRuleCulled(sys, off))
				{
					num++;
				}
				else if (Patchable(sys, off))
				{
					return CullState.NotCulled;
				}
			}
		}
		if (num <= 0)
		{
			return CullState.Absent;
		}
		return CullState.Culled;
	}

	public static bool IsCulled(byte[] coreYpt, IEnumerable<string> names, string workDir)
	{
		try
		{
			return Inspect(coreYpt, names, workDir) == CullState.Culled;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsRuleCulled(byte[] sys, int off)
	{
		if (sys[off + 140] == 4 && BitConverter.ToUInt16(sys, off + 64) == 0)
		{
			return BitConverter.ToSingle(sys, off + 168) == 0f;
		}
		return false;
	}

	private static bool Patchable(byte[] sys, int off)
	{
		float num = BitConverter.ToSingle(sys, off + 168);
		if (!float.IsNaN(num) && num >= 0f)
		{
			return num <= 10000f;
		}
		return false;
	}

	public static string ArchiveOf(string corePath)
	{
		int num = corePath.Replace('\\', '/').LastIndexOf('/');
		if (num <= 0)
		{
			return corePath;
		}
		return corePath.Substring(0, num);
	}

	private static bool IsQualityCore(string target)
	{
		return CoreYptTargets.Contains(target.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
	}

	public static List<string> OverlayCoreTargets(string updateRpf)
	{
		byte[] array = PatchCustomizationSupport.TryExtractLiveFileBytes(updateRpf, "content.xml");
		if (array == null || array.Length <= 0)
		{
			return new List<string>();
		}
		HashSet<string> quality = new HashSet<string>(CoreYptTargets.Select(ArchiveOf), StringComparer.OrdinalIgnoreCase);
		List<string> list = (from c in HitFxGraftService.OverlayCoreCandidates(array, LiveFxWorkspace.PlainEntries(updateRpf))
			where !quality.Contains(c)
			select c + "/core.ypt").ToList();
		if (list.Count == 0)
		{
			return list;
		}
		Dictionary<string, PatchCustomizationSupport.LiveEntry> probe = PatchCustomizationSupport.ProbeLiveEntries(updateRpf, list);
		return list.Where((string c) => probe[c] == PatchCustomizationSupport.LiveEntry.Present).ToList();
	}

	public static (byte[] Bytes, string Archive)? BaseCore(string gtaRoot)
	{
		foreach (string item in new string[1] { "x64d.rpf" }.Concat(from c in Enumerable.Range(97, 23)
			select $"x64{(char)(ushort)c}.rpf").Distinct())
		{
			string text = Path.Combine(gtaRoot, item);
			if (!File.Exists(text) || PatchCustomizationSupport.ProbeLiveEntry(text, "data/effects/ptfx.rpf/core.ypt") != PatchCustomizationSupport.LiveEntry.Present)
			{
				continue;
			}
			try
			{
				byte[] array = PatchCustomizationSupport.ReadLiveFileBytes(text, "data/effects/ptfx.rpf/core.ypt");
				if (array != null && array.Length > 0)
				{
					return (array, item);
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static string NormDeclared(string p)
	{
		return Regex.Replace(p.Trim().Replace('\\', '/'), "^[a-z0-9_]+:/", "", RegexOptions.IgnoreCase).Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase).Trim('/')
			.ToLowerInvariant();
	}

	public static string? WithPtfxDeclared(string xml, out bool changed)
	{
		changed = false;
		bool flag = DataFileItem.Matches(xml).Any((Match m) => NormDeclared(m.Groups[1].Value) == "x64/patch/data/effects/ptfx.rpf");
		bool flag2 = EnabledRpf.Matches(xml).Any((Match m) => NormDeclared(m.Groups[1].Value) == "x64/patch/data/effects/ptfx.rpf");
		if (flag & flag2)
		{
			return xml;
		}
		string text = (xml.Contains("\r\n") ? "\r\n" : "\n");
		string text2 = xml;
		if (!flag2)
		{
			Match match = StreamingSet.Match(text2);
			if (!match.Success)
			{
				return null;
			}
			int startIndex = match.Index + match.Length;
			int num = text2.IndexOf("<filesToEnable", startIndex, StringComparison.OrdinalIgnoreCase);
			int num2 = text2.IndexOf("<changeSetName>", startIndex, StringComparison.OrdinalIgnoreCase);
			if (num < 0 || (num2 >= 0 && num > num2))
			{
				return null;
			}
			int num3 = text2.IndexOf('>', num);
			if (num3 < 0)
			{
				return null;
			}
			string text3 = text + "\t\t\t\t<Item>update:/%PLATFORM%/patch/data/effects/ptfx.rpf</Item>";
			string text6;
			if (text2[num3 - 1] != '/')
			{
				string text4 = text2.Substring(0, num3 + 1);
				string text5 = text2;
				int num4 = num3 + 1;
				text6 = text4 + text3 + text5.Substring(num4, text5.Length - num4);
			}
			else
			{
				string[] array = new string[6]
				{
					text2.Substring(0, num),
					"<filesToEnable>",
					text3,
					text,
					"\t\t\t</filesToEnable>",
					null
				};
				string text5 = text2;
				int num4 = num3 + 1;
				array[5] = text5.Substring(num4, text5.Length - num4);
				text6 = string.Concat(array);
			}
			text2 = text6;
		}
		if (!flag)
		{
			int num5 = text2.IndexOf("<dataFiles>", StringComparison.OrdinalIgnoreCase);
			if (num5 < 0)
			{
				return null;
			}
			string text7 = text + "\t\t<Item>" + text + "\t\t\t<filename>update:/%PLATFORM%/patch/data/effects/ptfx.rpf</filename>" + text + "\t\t\t<fileType>RPF_FILE</fileType>" + text + "\t\t\t<locked value=\"true\"/>" + text + "\t\t\t<disabled value=\"true\"/>" + text + "\t\t\t<persistent value=\"true\"/>" + text + "\t\t\t<overlay value=\"true\"/>" + text + "\t\t</Item>";
			string text8 = text2.Substring(0, num5 + "<dataFiles>".Length);
			string text5 = text2;
			int num4 = num5 + "<dataFiles>".Length;
			text2 = text8 + text7 + text5.Substring(num4, text5.Length - num4);
		}
		changed = true;
		return text2;
	}

	public static string WithoutPtfxDeclared(string xml)
	{
		List<string> removed;
		return ContentXmlRepair.RemoveDeclarations(xml, new string[1] { "x64/patch/data/effects/ptfx.rpf" }, out removed);
	}

	public static BuildResult BuildFiles(string sourceUpdateRpf, IReadOnlyList<(string TargetPath, string Names)> edits, string workDir, Func<(byte[] Bytes, string Archive)?>? baseCore = null)
	{
		BuildResult buildResult = new BuildResult();
		Directory.CreateDirectory(workDir);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<(string, string)> list = new List<(string, string)>();
		foreach (var edit in edits)
		{
			string item = edit.TargetPath;
			string item2 = edit.Names;
			IReadOnlyList<string> readOnlyList = ParseNames(item2);
			if (readOnlyList.Count == 0)
			{
				buildResult.Skipped.Add(item + ": список эффектов пуст");
				continue;
			}
			byte[] array;
			try
			{
				array = PatchCustomizationSupport.ReadLiveFileBytes(sourceUpdateRpf, item);
			}
			catch (Exception ex)
			{
				if (PatchCustomizationSupport.ProbeLiveEntry(sourceUpdateRpf, item) == PatchCustomizationSupport.LiveEntry.NotRpf7)
				{
					buildResult.Broken.Add(item);
					buildResult.Skipped.Add(item + ": архив эффектов не RPF7 - прочитать нельзя");
				}
				else
				{
					buildResult.Skipped.Add(item + ": не удалось прочитать (" + ex.Message + ")");
				}
				continue;
			}
			if (array == null)
			{
				list.Add((item, item2));
				continue;
			}
			hashSet.Add(item);
			string workDir2 = Path.Combine(workDir, "ypt", item.Replace('/', '_'));
			byte[] item3;
			int patched;
			List<string> missing;
			try
			{
				switch (Inspect(array, readOnlyList, workDir2))
				{
				case CullState.Culled:
					buildResult.Skipped.Add(item + ": эффекты уже погашены");
					continue;
				case CullState.Absent:
					buildResult.Skipped.Add(item + ": нечего гасить");
					continue;
				default:
					item3 = Cull(array, readOnlyList, workDir2, out patched, out missing);
					break;
				}
			}
			catch (Exception ex2)
			{
				if (!IsQualityCore(item))
				{
					buildResult.Broken.Add(item);
					buildResult.Skipped.Add(item + ": core.ypt не разобрался (" + ex2.Message + ")");
					continue;
				}
				return new BuildResult
				{
					Ok = false,
					Error = Loc.T("error.optMod.ptfxCullFailed", ("target", item), ("message", ex2.Message))
				};
			}
			if (missing.Count > 0)
			{
				buildResult.Skipped.Add(item + ": нет эффектов " + string.Join(", ", missing));
			}
			if (patched == 0)
			{
				buildResult.Skipped.Add(item + ": нечего гасить");
				continue;
			}
			buildResult.Files.Add((item, item3, false));
			buildResult.Changed.Add($"{item}: погашено эффектов {patched}");
		}
		if (list.Count == 0)
		{
			return buildResult;
		}
		bool flag = hashSet.Any((string t) => !IsQualityCore(t));
		Dictionary<string, PatchCustomizationSupport.LiveEntry> probe = PatchCustomizationSupport.ProbeLiveEntries(sourceUpdateRpf, CoreYptTargets.Select(ArchiveOf).Append(MidCore));
		bool flag2 = hashSet.Contains(MidCore) || Has(MidCore);
		int num = list.FindIndex(((string Target, string Names) m) => string.Equals(m.Target, MidCore, StringComparison.OrdinalIgnoreCase));
		if (!flag && !flag2 && buildResult.Broken.Count == 0 && baseCore != null && num >= 0 && CoreYptTargets.All((string t) => Gone(ArchiveOf(t))))
		{
			Seed seed = TrySeed(sourceUpdateRpf, ParseNames(list[num].Item2), workDir, baseCore, buildResult);
			if ((object)seed != null)
			{
				buildResult.Seeded = seed;
				buildResult.Files.Add((seed.TargetPath, seed.Core, true));
				list.RemoveAll(((string Target, string Names) m) => string.Equals(m.Target, MidCore, StringComparison.OrdinalIgnoreCase));
				flag2 = true;
			}
		}
		foreach (var item5 in list)
		{
			string item4 = item5.Item1;
			if (flag)
			{
				buildResult.Covered.Add(item4);
				buildResult.Skipped.Add(item4 + ": записи нет - игра на любом качестве частиц берёт overlay-ядро сборки");
			}
			else if (((!string.Equals(item4, MidCore, StringComparison.OrdinalIgnoreCase) && IsQualityCore(item4)) & flag2) && Gone(ArchiveOf(item4)))
			{
				buildResult.Covered.Add(item4);
				buildResult.Skipped.Add(item4 + ": архива нет - на этом качестве частиц игра берёт ptfx.rpf");
			}
			else
			{
				buildResult.NoEntry.Add(item4);
				buildResult.Skipped.Add(item4 + ": записи нет в архиве");
			}
		}
		return buildResult;
		bool Gone(string p)
		{
			if (probe.TryGetValue(p, out var value))
			{
				return value == PatchCustomizationSupport.LiveEntry.Absent;
			}
			return false;
		}
		bool Has(string p)
		{
			if (probe.TryGetValue(p, out var value))
			{
				return value == PatchCustomizationSupport.LiveEntry.Present;
			}
			return false;
		}
	}

	private static Seed? TrySeed(string sourceUpdateRpf, IReadOnlyList<string> names, string workDir, Func<(byte[] Bytes, string Archive)?> baseCore, BuildResult r)
	{
		if (names.Count == 0)
		{
			return null;
		}
		(byte[], string)? tuple;
		try
		{
			tuple = baseCore();
		}
		catch
		{
			tuple = null;
		}
		if (tuple.HasValue)
		{
			(byte[], string) valueOrDefault = tuple.GetValueOrDefault();
			string text = null;
			try
			{
				text = UpdateRpfDeclarationCheck.ReadContentXml(sourceUpdateRpf);
			}
			catch
			{
			}
			if (text == null)
			{
				r.Skipped.Add(MidCore + ": content.xml не прочитан - ptfx.rpf не создаю");
				return null;
			}
			string text2 = WithPtfxDeclared(text, out var changed);
			if (text2 == null)
			{
				r.Skipped.Add(MidCore + ": content.xml размечен иначе - ptfx.rpf не создаю");
				return null;
			}
			byte[] array;
			int patched;
			try
			{
				string workDir2 = Path.Combine(workDir, "ypt", "seed");
				if (Inspect(valueOrDefault.Item1, names, workDir2) != CullState.NotCulled)
				{
					r.Skipped.Add(MidCore + ": в ядре базовой игры гасить нечего - ptfx.rpf не создаю");
					return null;
				}
				array = Cull(valueOrDefault.Item1, names, workDir2, out patched, out List<string> _);
			}
			catch (Exception ex)
			{
				r.Skipped.Add(MidCore + ": ядро базовой игры не разобралось (" + ex.Message + ") - ptfx.rpf не создаю");
				return null;
			}
			r.Changed.Add($"{MidCore}: создан ptfx.rpf из ядра базовой игры ({valueOrDefault.Item2}), погашено эффектов {patched}" + (changed ? "; ptfx.rpf объявлен в content.xml" : ""));
			return new Seed(MidCore, array, Convert.ToHexString(SHA256.HashData(array)).ToLowerInvariant(), changed ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text2) : null, valueOrDefault.Item2);
		}
		r.Skipped.Add(MidCore + ": ядра базовой игры нет - ptfx.rpf не создаю");
		return null;
	}

	public static (bool Ok, string? Error, string? PatchDirectory, List<string> Changed, List<string> Skipped) BuildPatch(string sourceUpdateRpf, IReadOnlyList<(string TargetPath, string Names)> edits, string workDir)
	{
		BuildResult buildResult = BuildFiles(sourceUpdateRpf, edits, workDir);
		if (!buildResult.Ok)
		{
			return (Ok: false, Error: buildResult.Error, PatchDirectory: null, Changed: buildResult.Changed, Skipped: buildResult.Skipped);
		}
		if (buildResult.Files.Count == 0)
		{
			return (Ok: true, Error: null, PatchDirectory: null, Changed: buildResult.Changed, Skipped: buildResult.Skipped);
		}
		string text = Path.Combine(workDir, "patch_files");
		Directory.CreateDirectory(text);
		List<PatchAction> list = new List<PatchAction>();
		foreach (var file in buildResult.Files)
		{
			string item = file.TargetPath;
			byte[] item2 = file.Bytes;
			bool item3 = file.Import;
			string path = Path.Combine(text, item.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, item2);
			list.Add(new PatchAction
			{
				Type = ((!item3) ? ActionType.Replace : ActionType.Import),
				TargetPath = item,
				SourcePath = "patch_files/" + item,
				Size = item2.Length,
				Sha256 = Convert.ToHexString(SHA256.HashData(item2)).ToLowerInvariant(),
				IsWholeReplaceNestedRpf = false
			});
		}
		DiffManifest value = new DiffManifest
		{
			ReduxName = "optimization-ptfx",
			ParsedAt = DateTime.UtcNow,
			TotalPatchSize = list.Sum((PatchAction a) => a.Size),
			Actions = list
		};
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), JsonSerializer.Serialize(value, new JsonSerializerOptions
		{
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		}));
		return (Ok: true, Error: null, PatchDirectory: workDir, Changed: buildResult.Changed, Skipped: buildResult.Skipped);
	}

	private static IEnumerable<EffectRule> Rules(ResourceFile_GTA5_pc<ParticleEffectsList> res)
	{
		List<EffectRule> list = res.ResourceData?.EffectRuleDictionary?.EffectRules?.Entries?.data_items;
		if (list == null)
		{
			yield break;
		}
		foreach (EffectRule item in list)
		{
			if (item != null)
			{
				yield return item;
			}
		}
	}

	private static bool TryOffset(EffectRule rule, byte[] sys, out int off)
	{
		long num = rule.Position - 1342177280;
		if (num < 0 || num + 960 > sys.Length)
		{
			off = 0;
			return false;
		}
		off = (int)num;
		return true;
	}
}
