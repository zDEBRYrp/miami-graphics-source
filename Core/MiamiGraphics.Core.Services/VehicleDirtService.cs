using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class VehicleDirtService
{
	public sealed record Built(byte[] Rpf, string Source, int Cleared);

	public sealed record BuildDirtFree(IReadOnlyList<string> Paths, IReadOnlyList<string> Dictionaries)
	{
		public bool Found => Paths.Count > 0;

		public bool Majestic => Dictionaries.Contains("majestic_vehshare.ytd", StringComparer.OrdinalIgnoreCase);

		public static readonly BuildDirtFree None = new BuildDirtFree(Array.Empty<string>(), Array.Empty<string>());
	}

	public const string MergedRpfName = "miami_nodirt.rpf";

	public const string SourceFolder = "vehicles.rpf";

	public const string TxdName = "vehshare.ytd";

	public static readonly IReadOnlyList<string> DirtTextures = new string[2] { "vehicle_genericmud_car", "vehicle_generic_glassdirt" };

	public const string MajesticTxdName = "majestic_vehshare.ytd";

	public static readonly CarLogosService.Overlay MajesticOverlay = new CarLogosService.Overlay("miami_nodirt", "miami_nodirt_mj.rpf");

	private static readonly object DetectLock = new object();

	private static (string Key, BuildDirtFree Res)? _detectMemo;

	private static readonly string[] OwnOverlayPaths = new string[2]
	{
		MajesticOverlay.Folder + "/" + MajesticOverlay.File,
		"car_logos/miami_cars.rpf"
	};

	private const int MaxNestedDepth = 3;

	private const int BlankMaskMax = 8;

	public static Built BuildMajestic(byte[] logosPack)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Built built;
		try
		{
			built = BuildMajesticMg(logosPack);
		}
		catch (Exception mgError)
		{
			TexCoreShadow.NoDirtMajestic(logosPack, null, mgError, stopwatch.ElapsedMilliseconds);
			throw;
		}
		TexCoreShadow.NoDirtMajestic(logosPack, built, null, stopwatch.ElapsedMilliseconds);
		return built;
	}

	private static Built BuildMajesticMg(byte[] logosPack)
	{
		byte[] array = null;
		using (MemoryStream stream = new MemoryStream(logosPack, writable: false))
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "miami_cars.rpf", leaveOpen: true);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile x) => string.Equals(x.Name, "majestic_vehshare.ytd", StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				array = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
			}
		}
		if (array == null || array.Length <= 0)
		{
			throw new InvalidDataException(Loc.T("error.noDirt.noVehshare", ("source", "miami_cars.rpf/majestic_vehshare.ytd")));
		}
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(array);
		int num = ClearDirt(ytdFile);
		if (num == 0)
		{
			throw new InvalidDataException(Loc.T("error.noDirt.noMasks", ("source", "miami_cars.rpf")));
		}
		byte[] fileBytes = ytdFile.Save();
		string text = Path.Combine(Path.GetTempPath(), "mg_nodirt_mj_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			SyntheticArmorRpfBuilder.BuildRoot(text, new List<SyntheticArmorRpfBuilder.FileEntry>
			{
				new SyntheticArmorRpfBuilder.FileEntry
				{
					FileName = "majestic_vehshare.ytd",
					FileBytes = fileBytes,
					IsResource = true
				}
			});
			return new Built(File.ReadAllBytes(text), "miami_cars.rpf", num);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static Built Build(string gtaRoot, Action<string>? log = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Built built;
		try
		{
			built = BuildMg(gtaRoot, log);
		}
		catch (Exception mgError)
		{
			TexCoreShadow.NoDirtGame(gtaRoot, null, mgError, stopwatch.ElapsedMilliseconds);
			throw;
		}
		TexCoreShadow.NoDirtGame(gtaRoot, built, null, stopwatch.ElapsedMilliseconds);
		return built;
	}

	private static Built BuildMg(string gtaRoot, Action<string>? log)
	{
		PedGameFiles pedGameFiles = PedGameFiles.Open(gtaRoot, new string[1] { "vehicles.rpf" }, new string[1] { "x64e.rpf" }, default, log);
		PedGameFiles.Hit hit = pedGameFiles.Find("vehicles.rpf", "vehshare.ytd") ?? throw new InvalidDataException(Loc.T("error.noDirt.noVehshare", ("source", "vehicles.rpf/vehshare.ytd")));
		YtdFile ytdFile = pedGameFiles.LoadYtd("vehicles.rpf", "vehshare.ytd");
		int num = ClearDirt(ytdFile);
		if (num == 0)
		{
			throw new InvalidDataException(Loc.T("error.noDirt.noMasks", ("source", hit.Source)));
		}
		byte[] fileBytes = ytdFile.Save();
		string text = Path.Combine(Path.GetTempPath(), "mg_nodirt_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			SyntheticArmorRpfBuilder.BuildRoot(text, new List<SyntheticArmorRpfBuilder.FileEntry>
			{
				new SyntheticArmorRpfBuilder.FileEntry
				{
					FileName = "vehshare.ytd",
					FileBytes = fileBytes,
					IsResource = true
				}
			});
			return new Built(File.ReadAllBytes(text), hit.Source, num);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static BuildDirtFree DetectInBuild(string updateRpfPath)
	{
		FileInfo fileInfo = new FileInfo(updateRpfPath);
		if (!fileInfo.Exists)
		{
			return BuildDirtFree.None;
		}
		string text = $"{fileInfo.FullName}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
		lock (DetectLock)
		{
			(string, BuildDirtFree)? detectMemo = _detectMemo;
			if (detectMemo.HasValue)
			{
				(string, BuildDirtFree) valueOrDefault = detectMemo.GetValueOrDefault();
				if (string.Equals(valueOrDefault.Item1, text, StringComparison.OrdinalIgnoreCase))
				{
					return valueOrDefault.Item2;
				}
			}
		}
		BuildDirtFree buildDirtFree;
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath))
		{
			buildDirtFree = DetectInBuild(rageArchiveWrapper.Root);
		}
		lock (DetectLock)
		{
			_detectMemo = (text, buildDirtFree);
			return buildDirtFree;
		}
	}

	public static BuildDirtFree DetectInBuild(IArchiveDirectory updateRoot)
	{
		List<string> paths = new List<string>();
		List<string> dicts = new List<string>();
		HashSet<string> registered;
		try
		{
			registered = OverlayModDetector.RegisteredRpfPaths(updateRoot);
		}
		catch
		{
			registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		}
		WalkUpdate(updateRoot, "update:/", 0);
		if (paths.Count != 0)
		{
			return new BuildDirtFree(paths, dicts.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
		}
		return BuildDirtFree.None;
		void ScanDir(IArchiveDirectory dir, string prefix, int nestedDepth)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = archiveFile.Name ?? "";
				if (text.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && text.Contains("vehshare", StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						YtdFile ytdFile = new YtdFile();
						ytdFile.Load(PatchCustomizationSupport.GetRealFileBytes(archiveFile));
						if (IsDirtFree(ytdFile))
						{
							paths.Add(prefix + text);
							dicts.Add(text);
						}
					}
					catch
					{
					}
				}
				else if (nestedDepth < 3 && archiveFile is IArchiveBinaryFile bin && text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					ScanNested(bin, prefix + text, nestedDepth + 1);
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				ScanDir(archiveDirectory, prefix + archiveDirectory.Name + "/", nestedDepth);
			}
		}
		void ScanNested(IArchiveBinaryFile bin, string path, int nestedDepth)
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = OpenNested(bin);
				ScanDir(rageArchiveWrapper.Root, path + "/", nestedDepth);
			}
			catch
			{
			}
		}
		void WalkUpdate(IArchiveDirectory dir, string prefix, int depth)
		{
			if (depth <= 6)
			{
				IArchiveFile[] files = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (archiveFile is IArchiveBinaryFile bin)
					{
						string name = archiveFile.Name;
						if (name != null && name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
						{
							string path = prefix + name;
							string value = OverlayModDetector.NormalizeArchivePath(path);
							if (!OwnOverlayPaths.Contains(value, StringComparer.OrdinalIgnoreCase) && OverlayModDetector.GameLoads(path, registered))
							{
								ScanNested(bin, path, 0);
							}
						}
					}
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					WalkUpdate(archiveDirectory, prefix + archiveDirectory.Name + "/", depth + 1);
				}
			}
		}
	}

	private static RageArchiveWrapper7 OpenNested(IArchiveBinaryFile bin)
	{
		if (bin is RageArchiveBinaryFileWrapper7 rageArchiveBinaryFileWrapper)
		{
			return RageArchiveWrapper7.Open(rageArchiveBinaryFileWrapper.GetStream(), bin.Name);
		}
		MemoryStream memoryStream = new MemoryStream();
		bin.Export(memoryStream);
		memoryStream.Position = 0L;
		return RageArchiveWrapper7.Open(memoryStream, bin.Name);
	}

	public static bool IsDirtFree(YtdFile ytd)
	{
		bool result = false;
		Texture[] array = ytd.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			string text = texture?.Name;
			if (text != null && DirtTextures.Contains(text, StringComparer.OrdinalIgnoreCase))
			{
				if (!IsBlankMask(texture))
				{
					return false;
				}
				if (string.Equals(text, DirtTextures[0], StringComparison.OrdinalIgnoreCase))
				{
					result = true;
				}
			}
		}
		return result;
	}

	internal static bool IsBlankMask(Texture t)
	{
		byte[] array = t.Data?.FullData;
		if (array == null || array.Length <= 0)
		{
			return false;
		}
		if (Array.TrueForAll(array, (byte b) => b == 0))
		{
			return true;
		}
		try
		{
			byte[] pixels = DDSIO.GetPixels(t, 0);
			if (pixels == null || pixels.Length < 4)
			{
				return false;
			}
			for (int num = 0; num + 3 < pixels.Length; num += 4)
			{
				if (pixels[num] > 8 || pixels[num + 1] > 8 || pixels[num + 2] > 8)
				{
					return false;
				}
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static int ClearDirt(YtdFile ytd)
	{
		int num = 0;
		Texture[] array = ytd.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			byte[] array2 = texture?.Data?.FullData;
			if (array2 != null && array2.Length > 0 && DirtTextures.Contains(texture.Name, StringComparer.OrdinalIgnoreCase))
			{
				texture.Data = new TextureData
				{
					FullData = new byte[array2.Length]
				};
				num++;
			}
		}
		return num;
	}
}
