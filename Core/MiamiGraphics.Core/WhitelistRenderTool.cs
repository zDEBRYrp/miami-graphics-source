using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core;

public static class WhitelistRenderTool
{
	private sealed class Wf
	{
		public byte[] Ydr = Array.Empty<byte>();

		public bool Hi;

		public string YdrSrc = "";
	}

	private static readonly string[] Targets = new string[20]
	{
		"w_sg_assaultshotgun", "w_sg_heavyshotgun", "w_pi_revolver", "w_sb_smgmk2", "w_sb_minismg", "w_sb_microsmg", "w_ar_specialcarbinemk2", "w_ar_specialcarbine", "w_ar_carbineriflemk2", "w_ar_carbinerifle",
		"w_ar_heavyrifleh", "w_sr_heavysniper", "w_sr_heavysnipermk2", "w_mg_combatmgmk2", "w_sr_marksmanriflemk2", "w_sr_precisionrifle", "w_mg_combatmg", "w_ar_musket", "w_pi_revolvermk2", "w_ar_assaultriflemk2"
	};

	private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "w_sr_precisionrifle_reh", "w_sr_precisionrifle" } };

	private const string WSUF = "/x64/models/cdimages/weapons.rpf/";

	private static readonly (string Target, string Rel)[] ExplicitPaths = new (string, string)[20]
	{
		("w_sg_assaultshotgun", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sg_assaultshotgun.ydr"),
		("w_sg_heavyshotgun", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sg_heavyshotgun.ydr"),
		("w_pi_revolver", "update/x64/dlcpacks/mpapartment/dlc.rpf/x64/models/cdimages/weapons.rpf/w_pi_revolver.ydr"),
		("w_sb_smgmk2", "update/x64/dlcpacks/mpgunrunning/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sb_smgmk2.ydr"),
		("w_sb_minismg", "update/x64/dlcpacks/mpbiker/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sb_minismg.ydr"),
		("w_sb_microsmg", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sb_microsmg.ydr"),
		("w_ar_specialcarbinemk2", "update/update.rpf/dlc_patch/mpchristmas2017/x64/models/cdimages/weapons.rpf/w_ar_specialcarbinemk2.ydr"),
		("w_ar_specialcarbine", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_ar_specialcarbine.ydr"),
		("w_ar_carbineriflemk2", "update/update.rpf/dlc_patch/mpgunrunning/x64/models/cdimages/weapons.rpf/w_ar_carbineriflemk2.ydr"),
		("w_ar_carbinerifle", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_ar_carbinerifle.ydr"),
		("w_ar_heavyrifleh", "update/update.rpf/dlc_patch/mpsecurity/x64/models/cdimages/weapons.rpf/w_ar_heavyrifleh.ydr"),
		("w_sr_heavysniper", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_sr_heavysniper.ydr"),
		("w_sr_heavysnipermk2", "update/update.rpf/dlc_patch/mpgunrunning/x64/models/cdimages/weapons.rpf/w_sr_heavysnipermk2.ydr"),
		("w_mg_combatmgmk2", "update/update.rpf/dlc_patch/mpgunrunning/x64/models/cdimages/weapons.rpf/w_mg_combatmgmk2.ydr"),
		("w_sr_marksmanriflemk2", "update/update.rpf/dlc_patch/mpchristmas2017/x64/models/cdimages/weapons.rpf/w_sr_marksmanriflemk2.ydr"),
		("w_sr_precisionrifle", "update/update.rpf/dlc_patch/mpsum2/x64/models/cdimages/weapons.rpf/w_sr_precisionrifle_reh.ydr"),
		("w_mg_combatmg", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_mg_combatmg.ydr"),
		("w_ar_musket", "update/x64/dlcpacks/patchday8ng/dlc.rpf/x64/models/cdimages/weapons.rpf/w_ar_musket.ydr"),
		("w_pi_revolvermk2", "update/update.rpf/dlc_patch/mpchristmas2017/x64/models/cdimages/weapons.rpf/w_pi_revolvermk2.ydr"),
		("w_ar_assaultriflemk2", "update/update.rpf/dlc_patch/mpgunrunning/x64/models/cdimages/weapons.rpf/w_ar_assaultriflemk2.ydr")
	};

	private static int _ydrSeen;

	private static int _rpfOpened;

	private static int _rpfFail;

	private static readonly List<string> _ydrSample = new List<string>();

	private static readonly Dictionary<string, Dictionary<string, byte[]>> _ytdPool = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, Dictionary<string, string>> _ytdSrc = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

	private static bool YtdMatches(string ytdBase, string target)
	{
		if (!ytdBase.Equals(target, StringComparison.OrdinalIgnoreCase) && !ytdBase.StartsWith(target + "+", StringComparison.OrdinalIgnoreCase))
		{
			return ytdBase.StartsWith(target + "_", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static async Task RunAsync(string gtaPath, string outDir)
	{
		Directory.CreateDirectory(outDir);
		bool flag = false;
		Dictionary<string, Wf> found = new Dictionary<string, Wf>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		if (outDir.Equals("DEBUG", StringComparison.OrdinalIgnoreCase))
		{
			flag = true;
			outDir = Path.Combine(Path.GetTempPath(), "wl_out");
			Directory.CreateDirectory(outDir);
			list.Add(Path.Combine(gtaPath, "update", "update.rpf"));
		}
		else
		{
			foreach (string item in Directory.EnumerateFiles(gtaPath, "*.rpf"))
			{
				list.Add(item);
			}
			string text = Path.Combine(gtaPath, "update", "update.rpf");
			if (File.Exists(text))
			{
				list.Add(text);
			}
			string path = Path.Combine(gtaPath, "update", "x64", "dlcpacks");
			if (Directory.Exists(path))
			{
				foreach (string item2 in Directory.EnumerateDirectories(path))
				{
					string text2 = Path.Combine(item2, "dlc.rpf");
					if (File.Exists(text2))
					{
						list.Add(text2);
					}
				}
			}
		}
		Console.WriteLine($"[scan] {list.Count} source RPFs, looking for {Targets.Length} weapons...");
		foreach (string item3 in list)
		{
			try
			{
				string text3 = (item3.StartsWith(gtaPath, StringComparison.OrdinalIgnoreCase) ? item3.Substring(gtaPath.Length).TrimStart('\\', '/') : Path.GetFileName(item3));
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(item3);
				ScanDir(rageArchiveWrapper.Root, found, text3.Replace('\\', '/'));
			}
			catch (Exception ex)
			{
				Console.WriteLine("[scan] skip " + Path.GetFileName(item3) + ": " + ex.Message);
			}
			Console.WriteLine($"[scan] {Path.GetFileName(Path.GetDirectoryName(item3) ?? item3)}/{Path.GetFileName(item3)} -> {found.Count}/{Targets.Length}");
		}
		Console.WriteLine($"\n[scan] found {found.Count}/{Targets.Length} models");
		Console.WriteLine($"[diag] .ydr seen: {_ydrSeen} | nested rpf opened: {_rpfOpened} | rpf open-fail: {_rpfFail}");
		Console.WriteLine("[diag] sample .ydr names: " + string.Join(", ", _ydrSample.Take(25)));
		Console.WriteLine("\n========== PER-WEAPON SOURCE PATHS ==========");
		string[] targets = Targets;
		foreach (string text4 in targets)
		{
			Console.WriteLine("\n### " + text4);
			if (found.TryGetValue(text4, out Wf value))
			{
				Console.WriteLine("   .ydr   <- " + value.YdrSrc);
			}
			else
			{
				Console.WriteLine("   .ydr   <- (NOT FOUND)");
			}
			if (_ytdSrc.TryGetValue(text4, out Dictionary<string, string> value2))
			{
				foreach (string item4 in value2.Keys.OrderBy((string k) => k))
				{
					Console.WriteLine("   " + item4 + "  <- " + value2[item4]);
				}
			}
			else
			{
				Console.WriteLine("   (no .ytd collected)");
			}
		}
		Console.WriteLine("\n=============================================\n");
		if (flag)
		{
			return;
		}
		targets = Targets;
		foreach (string text5 in targets)
		{
			if (!found.ContainsKey(text5))
			{
				Console.WriteLine("   MISSING: " + text5);
			}
		}
		string tmp = Path.Combine(Path.GetTempPath(), "wl_render");
		Directory.CreateDirectory(tmp);
		int ok = 0;
		string[] targets2 = Targets;
		foreach (string t in targets2)
		{
			if (!found.TryGetValue(t, out Wf value3))
			{
				continue;
			}
			try
			{
				string text6 = Path.Combine(tmp, t);
				if (Directory.Exists(text6))
				{
					Directory.Delete(text6, recursive: true);
				}
				Directory.CreateDirectory(text6);
				string text7 = Path.Combine(text6, t + ".ydr");
				File.WriteAllBytes(text7, value3.Ydr);
				List<string> ytdPaths = new List<string>();
				if (_ytdPool.TryGetValue(t, out Dictionary<string, byte[]> value4))
				{
					foreach (string item5 in value4.Keys.OrderBy((string k) => k.Contains("+hi", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
					{
						string text8 = Path.Combine(text6, item5);
						File.WriteAllBytes(text8, value4[item5]);
						ytdPaths.Add(text8);
					}
				}
				string glb = Path.Combine(text6, t + ".glb");
				bool flag2 = ((ytdPaths.Count <= 0) ? (await YdrToGltfConverter.ConvertAsync(text7, glb)) : (await YdrToGltfConverter.ConvertAsync(text7, glb, ytdPaths)));
				if (!flag2 || !File.Exists(glb))
				{
					Console.WriteLine("   CONV FAIL: " + t);
					continue;
				}
				string pngPath = Path.Combine(outDir, t + ".png");
				bool flag3 = await GlbToPngRenderer.RenderAsync(glb, pngPath);
				Console.WriteLine((flag3 ? "   OK   " : "   REND FAIL ") + t + $" (ytd={ytdPaths.Count})");
				if (flag3)
				{
					ok++;
				}
			}
			catch (Exception ex2)
			{
				Console.WriteLine("   ERR " + t + ": " + ex2.Message);
			}
		}
		Console.WriteLine($"\n[done] {ok}/{Targets.Length} rendered -> {outDir}");
	}

	public static async Task RunExplicitAsync(string gtaPath, string outDir)
	{
		Directory.CreateDirectory(outDir);
		string tmp = Path.Combine(Path.GetTempPath(), "wl_render");
		Directory.CreateDirectory(tmp);
		int ok = 0;
		(string Target, string Rel)[] explicitPaths = ExplicitPaths;
		for (int i = 0; i < explicitPaths.Length; i++)
		{
			var (target, rel) = explicitPaths[i];
			try
			{
				var (array, list) = ExtractExplicit(gtaPath, rel);
				Console.WriteLine($"[{target}] ydr={array.Length}B  ytd={list.Count}" + (list.Any(((string Name, byte[] Bytes) y) => y.Name.Contains("+hi", StringComparison.OrdinalIgnoreCase)) ? " (+hi)" : ""));
				string text = Path.Combine(tmp, target);
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
				Directory.CreateDirectory(text);
				string text2 = Path.Combine(text, target + ".ydr");
				File.WriteAllBytes(text2, array);
				List<string> list2 = new List<string>();
				foreach (var item3 in list.OrderBy(((string Name, byte[] Bytes) y) => y.Name.Contains("+hi", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
				{
					string item = item3.Item1;
					byte[] item2 = item3.Item2;
					string text3 = Path.Combine(text, item);
					File.WriteAllBytes(text3, item2);
					list2.Add(text3);
				}
				string glb = Path.Combine(text, target + ".glb");
				bool flag = ((list2.Count <= 0) ? (await YdrToGltfConverter.ConvertAsync(text2, glb)) : (await YdrToGltfConverter.ConvertAsync(text2, glb, list2)));
				if (!flag || !File.Exists(glb))
				{
					Console.WriteLine("   CONV FAIL: " + target);
					continue;
				}
				string pngPath = Path.Combine(outDir, target + ".png");
				bool flag2 = await GlbToPngRenderer.RenderAsync(glb, pngPath);
				Console.WriteLine((flag2 ? "   OK   " : "   REND FAIL ") + target);
				if (flag2)
				{
					ok++;
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("   ERR " + target + ": " + ex.Message);
			}
		}
		Console.WriteLine($"\n[done] {ok}/{ExplicitPaths.Length} rendered -> {outDir}");
	}

	public static bool IsKnownVanilla(string internalName)
	{
		return ExplicitPaths.Any(((string Target, string Rel) p) => p.Target.Equals(internalName, StringComparison.OrdinalIgnoreCase));
	}

	public static (string YdrName, byte[] Ydr, List<(string Name, byte[] Bytes)> Ytds) ExtractVanilla(string gtaPath, string internalName)
	{
		(string, string) tuple = ExplicitPaths.FirstOrDefault(((string Target, string Rel) p) => p.Target.Equals(internalName, StringComparison.OrdinalIgnoreCase));
		if (tuple.Item2 == null)
		{
			throw new FileNotFoundException(Loc.T("error.notInStandardGunList", ("name", internalName)));
		}
		EnsureKeysLoaded();
		string text = tuple.Item2.Replace('\\', '/').Split('/')[^1];
		(byte[], List<(string, byte[])>)? tuple2 = null;
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		foreach (string item in Candidates(gtaPath, tuple.Item2, text))
		{
			if (list.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			list.Add(item);
			try
			{
				(byte[], List<(string, byte[])>) tuple3 = ExtractExplicit(gtaPath, item);
				if (tuple3.Item1 != null && tuple3.Item1.Length != 0)
				{
					if (tuple3.Item2.Count > 0)
					{
						return (YdrName: text, Ydr: tuple3.Item1, Ytds: tuple3.Item2);
					}
					(byte[], List<(string, byte[])>) valueOrDefault = tuple2.GetValueOrDefault();
					if (!tuple2.HasValue)
					{
						valueOrDefault = tuple3;
						tuple2 = valueOrDefault;
					}
				}
			}
			catch (Exception ex)
			{
				if (list.Count <= 2)
				{
					string text2 = ex.Message.Replace('\n', ' ');
					list2.Add((text2.Length > 140) ? (text2.Substring(0, 140) + "…") : text2);
				}
			}
		}
		if (tuple2.HasValue)
		{
			return (YdrName: text, Ydr: tuple2.Value.Item1, Ytds: tuple2.Value.Item2);
		}
		throw new FileNotFoundException(Loc.T("error.modelNotFoundAnywhere", ("model", text), ("places", list.Count)) + ((list2.Count > 0) ? (" [" + string.Join("; ", list2) + "]") : ""));
	}

	private static void EnsureKeysLoaded()
	{
		byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
		if (pC_NG_KEYS != null && pC_NG_KEYS.Length > 0)
		{
			byte[] array = pC_NG_KEYS[0];
			if (array != null && array.Length > 0)
			{
				return;
			}
		}
		throw new InvalidOperationException(Loc.T("error.gtaKeysNotLoaded"));
	}

	private static IEnumerable<string> Candidates(string gtaPath, string explicitRel, string ydrName)
	{
		yield return explicitRel;
		string text = PackNameAfter(explicitRel, "update/update.rpf/dlc_patch/");
		if (text != null)
		{
			yield return "update/x64/dlcpacks/" + text + "/dlc.rpf/x64/models/cdimages/weapons.rpf/" + ydrName;
		}
		else
		{
			text = PackNameAfter(explicitRel, "update/x64/dlcpacks/");
			if (text != null)
			{
				yield return "update/update.rpf/dlc_patch/" + text + "/x64/models/cdimages/weapons.rpf/" + ydrName;
			}
		}
		foreach (string item in WeaponDirs(gtaPath))
		{
			yield return item + "/" + ydrName;
		}
	}

	private static string? PackNameAfter(string rel, string prefix)
	{
		if (!rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string text = rel.Substring(prefix.Length);
		int num = text.IndexOf('/');
		if (num > 0)
		{
			return text.Substring(0, num);
		}
		return null;
	}

	private static IEnumerable<string> WeaponDirs(string gtaPath)
	{
		foreach (string item in SubDirNames(Path.Combine(gtaPath, "update", "update.rpf"), "dlc_patch"))
		{
			yield return "update/update.rpf/dlc_patch/" + item + "/x64/models/cdimages/weapons.rpf";
		}
		string path = Path.Combine(gtaPath, "update", "x64", "dlcpacks");
		if (Directory.Exists(path))
		{
			foreach (string item2 in from x in Directory.EnumerateDirectories(path)
				orderby x
				select x)
			{
				if (File.Exists(Path.Combine(item2, "dlc.rpf")))
				{
					yield return "update/x64/dlcpacks/" + Path.GetFileName(item2) + "/dlc.rpf/x64/models/cdimages/weapons.rpf";
				}
			}
		}
		string[] roots;
		try
		{
			roots = Directory.GetFiles(gtaPath, "x64*.rpf");
		}
		catch
		{
			yield break;
		}
		Array.Sort(roots, StringComparer.OrdinalIgnoreCase);
		string[] array = roots;
		foreach (string path2 in array)
		{
			yield return Path.GetFileName(path2) + "/models/cdimages/weapons.rpf";
		}
		array = roots;
		foreach (string f in array)
		{
			foreach (string item3 in SubDirNames(f, "dlcpacks"))
			{
				yield return Path.GetFileName(f) + "/dlcpacks/" + item3 + "/dlc.rpf/x64/models/cdimages/weapons.rpf";
			}
		}
	}

	private static List<string> SubDirNames(string archivePath, string parentDir)
	{
		List<string> list = new List<string>();
		if (!File.Exists(archivePath))
		{
			return list;
		}
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parentDir, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return list;
			}
			IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory2 in directories)
			{
				list.Add(archiveDirectory2.Name);
			}
		}
		catch
		{
		}
		return list;
	}

	private static (byte[] Ydr, List<(string Name, byte[] Bytes)> Ytds) ExtractExplicit(string gtaPath, string rel)
	{
		string[] array = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		int num = -1;
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				num = i;
				break;
			}
		}
		if (num < 0)
		{
			throw new Exception("no .rpf in path: " + rel);
		}
		string text = Path.Combine(gtaPath, Path.Combine(array.Take(num + 1).ToArray()));
		if (!File.Exists(text))
		{
			throw new FileNotFoundException(Loc.T("error.gameFileMissing", ("file", string.Join("/", array.Take(num + 1)))), text);
		}
		List<IDisposable> list = new List<IDisposable>();
		try
		{
			RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text);
			list.Add(rageArchiveWrapper);
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			for (int j = num + 1; j < array.Length - 1; j++)
			{
				string comp = array[j];
				if (comp.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					IArchiveBinaryFile archiveBinaryFile = (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(comp, StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? throw new FileNotFoundException(Loc.T("error.gamePartMissingInside", ("part", comp)));
					Stream stream = archiveBinaryFile.GetStream();
					list.Add(stream);
					RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
					list.Add(rageArchiveWrapper2);
					archiveDirectory = rageArchiveWrapper2.Root;
				}
				else
				{
					archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(comp, StringComparison.OrdinalIgnoreCase)) ?? throw new FileNotFoundException(Loc.T("error.gameFolderMissingInside", ("folder", comp)));
				}
			}
			string ydrName = array[^1];
			IArchiveFile[] files = archiveDirectory.GetFiles();
			byte[] item = ReadAll(files.FirstOrDefault((IArchiveFile f) => f.Name.Equals(ydrName, StringComparison.OrdinalIgnoreCase)) ?? throw new FileNotFoundException(Loc.T("error.gameModelMissing", ("model", ydrName))));
			string weaponBase = ydrName.Substring(0, ydrName.Length - ".ydr".Length);
			List<(string, byte[])> item2 = (from f in files
				where f.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
				where YtdMatches(f.Name.Substring(0, f.Name.Length - ".ytd".Length), weaponBase)
				select (Name: f.Name, ReadAll(f))).ToList();
			return (Ydr: item, Ytds: item2);
		}
		finally
		{
			for (int num2 = list.Count - 1; num2 >= 0; num2--)
			{
				try
				{
					list[num2].Dispose();
				}
				catch
				{
				}
			}
		}
	}

	private static void ScanDir(IArchiveDirectory dir, Dictionary<string, Wf> found, string path)
	{
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return;
		}
		foreach (IArchiveFile item in files)
		{
			string name = item.Name;
			if (name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				_ydrSeen++;
				if (_ydrSample.Count < 25 && !_ydrSample.Contains(name))
				{
					_ydrSample.Add(name);
				}
				bool flag = name.EndsWith("_hi.ydr", StringComparison.OrdinalIgnoreCase);
				string baseName = (flag ? name.Substring(0, name.Length - "_hi.ydr".Length) : name.Substring(0, name.Length - ".ydr".Length));
				string text = Targets.FirstOrDefault((string t) => t.Equals(baseName, StringComparison.OrdinalIgnoreCase));
				if (text == null && Aliases.TryGetValue(baseName, out string value))
				{
					text = value;
				}
				if (text != null && (!found.TryGetValue(text, out Wf value2) || (!flag && value2.Hi)))
				{
					try
					{
						found[text] = new Wf
						{
							Ydr = ReadAll(item),
							Hi = flag,
							YdrSrc = path + "/" + name
						};
					}
					catch (Exception ex)
					{
						Console.WriteLine("   read fail " + name + ": " + ex.Message);
					}
				}
			}
			if (name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				string ytdBase = name.Substring(0, name.Length - ".ytd".Length);
				string[] targets = Targets;
				foreach (string text2 in targets)
				{
					if (!YtdMatches(ytdBase, text2))
					{
						continue;
					}
					if (!_ytdPool.TryGetValue(text2, out Dictionary<string, byte[]> value3))
					{
						value3 = (_ytdPool[text2] = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
					}
					if (!_ytdSrc.TryGetValue(text2, out Dictionary<string, string> value4))
					{
						value4 = (_ytdSrc[text2] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
					}
					if (!value3.ContainsKey(name))
					{
						try
						{
							value3[name] = ReadAll(item);
							value4[name] = path + "/" + name;
						}
						catch
						{
						}
						continue;
					}
					Dictionary<string, string> dictionary3 = value4;
					string key = name;
					dictionary3[key] = dictionary3[key] + "  |dup: " + path + "/" + name;
				}
			}
			if (!name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				_rpfOpened++;
				ScanDir(rageArchiveWrapper.Root, found, path + "/" + name);
			}
			catch
			{
				_rpfFail++;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			ScanDir(archiveDirectory, found, path + "/" + archiveDirectory.Name);
		}
	}

	private static byte[] ReadAll(IArchiveFile f)
	{
		using MemoryStream memoryStream = new MemoryStream();
		f.Export(memoryStream);
		return memoryStream.ToArray();
	}
}
