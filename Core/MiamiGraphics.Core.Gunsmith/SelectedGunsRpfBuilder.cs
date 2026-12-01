using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Gunsmith;

public static class SelectedGunsRpfBuilder
{
	public sealed record BuildResult(bool Success, string Message, long FinalSize, string Sha256, int GunFilesAdded, int OverlayMagsAdded, int SkippedBroken = 0);

	public const string OutputRpfName = "hunter_guns_selected.rpf";

	public const string SelectedRpfName = "miami_guns_selected.rpf";

	public static BuildResult Build(IReadOnlyDictionary<string, byte[]> gunFilesByName, string overlayMagsDir, string templatePath)
	{
		return BuildToBytes(gunFilesByName, overlayMagsDir, templatePath).result;
	}

	public static (BuildResult result, byte[] bytes) BuildToBytes(IReadOnlyDictionary<string, byte[]> gunFilesByName, string overlayMagsDir, string templatePath, bool addStubs = true)
	{
		if (WeaponsPrimary.Selected(gunFilesByName, overlayMagsDir, templatePath, addStubs, out byte[] built, out (int, int, int) counts) && built != null && built.Length > 0)
		{
			string sha = Convert.ToHexString(SHA256.HashData(built)).ToLowerInvariant();
			return (result: new BuildResult(Success: true, Loc.T("install.selectedRpfBuilt", ("files", counts.Item1 + counts.Item2), ("guns", counts.Item1), ("mags", counts.Item2)), built.LongLength, sha, counts.Item1, counts.Item2, counts.Item3), bytes: built);
		}
		WeaponsCoreShadow.Ticket t = ((File.Exists(templatePath) && Directory.Exists(overlayMagsDir)) ? WeaponsCoreShadow.StartSelected(gunFilesByName, overlayMagsDir, templatePath, addStubs) : null);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			(BuildResult, byte[]) result = BuildToBytesMg(gunFilesByName, overlayMagsDir, templatePath, addStubs);
			WeaponsCoreShadow.FinishBytes(t, result.Item1.Success ? result.Item2 : null, result.Item1.Success ? null : result.Item1.Message, stopwatch.ElapsedMilliseconds);
			return result;
		}
		catch (Exception ex)
		{
			WeaponsCoreShadow.FinishBytes(t, null, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static (BuildResult result, byte[] bytes) BuildToBytesMg(IReadOnlyDictionary<string, byte[]> gunFilesByName, string overlayMagsDir, string templatePath, bool addStubs)
	{
		if (!File.Exists(templatePath))
		{
			return (result: new BuildResult(Success: false, Loc.T("error.templateNotFound", ("file", Path.GetFileName(templatePath))), 0L, string.Empty, 0, 0), bytes: Array.Empty<byte>());
		}
		if (!Directory.Exists(overlayMagsDir))
		{
			return (result: new BuildResult(Success: false, Loc.T("error.overlaymagsDirNotFound"), 0L, string.Empty, 0, 0), bytes: Array.Empty<byte>());
		}
		int num = 0;
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item in gunFilesByName)
		{
			item.Deconstruct(out key, out value);
			string text = key;
			byte[] array = value;
			if (!string.IsNullOrEmpty(text) && array != null && array.Length != 0)
			{
				if (RpfEntrySanity.RejectReason(text, array) != null)
				{
					num++;
				}
				else
				{
					dictionary[text] = array;
				}
			}
		}
		int count = dictionary.Count;
		string path = Path.Combine(overlayMagsDir, "w_sr_mr_mk2_barrel_1.ydr");
		byte[] array2 = (File.Exists(path) ? File.ReadAllBytes(path) : null);
		int num2 = 0;
		if (array2 != null)
		{
			foreach (string item2 in dictionary.Keys.ToList())
			{
				byte[] array3 = dictionary[item2];
				if (array3.Length <= 4096 && OverlayStubCheck.IsBrokenOverlayStub(item2, array3))
				{
					string path2 = Path.Combine(overlayMagsDir, item2);
					dictionary[item2] = (File.Exists(path2) ? File.ReadAllBytes(path2) : array2);
					num2++;
				}
			}
			_ = 0;
		}
		int num3 = 0;
		foreach (string item3 in addStubs ? Directory.EnumerateFiles(overlayMagsDir, "*", SearchOption.AllDirectories) : Enumerable.Empty<string>())
		{
			string fileName = Path.GetFileName(item3);
			if (dictionary.ContainsKey(fileName))
			{
				continue;
			}
			try
			{
				byte[] array4 = File.ReadAllBytes(item3);
				if (RpfEntrySanity.RejectReason(fileName, array4) != null)
				{
					num++;
					continue;
				}
				dictionary[fileName] = array4;
				num3++;
			}
			catch (Exception)
			{
			}
		}
		if (dictionary.Count == 0)
		{
			return (result: new BuildResult(Success: false, Loc.T("error.noFilesForRpfBuild"), 0L, string.Empty, 0, 0), bytes: Array.Empty<byte>());
		}
		string text2 = Path.Combine(Path.GetTempPath(), "MiamiGraphics_GunsSelected_" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".rpf");
		try
		{
			File.Copy(templatePath, text2, overwrite: true);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				IArchiveDirectory root = rageArchiveWrapper.Root;
				foreach (KeyValuePair<string, byte[]> item4 in dictionary)
				{
					item4.Deconstruct(out key, out value);
					string fileName2 = key;
					byte[] data = value;
					AddFile(root, fileName2, data);
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			ArchiveFixer.FixOrThrow(text2, "miami_guns_selected.rpf");
			byte[] array5 = File.ReadAllBytes(text2);
			string sha;
			using (SHA256 sHA = SHA256.Create())
			{
				sha = Convert.ToHexString(sHA.ComputeHash(array5)).ToLowerInvariant();
			}
			return (result: new BuildResult(Success: true, Loc.T("install.selectedRpfBuilt", ("files", dictionary.Count), ("guns", count), ("mags", num3)), array5.LongLength, sha, count, num3, num), bytes: array5);
		}
		catch (Exception ex2)
		{
			return (result: new BuildResult(Success: false, Loc.T("error.buildCrashed", ("reason", ex2.Message)), 0L, string.Empty, count, num3), bytes: Array.Empty<byte>());
		}
		finally
		{
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
		}
	}

	private static void AddFile(IArchiveDirectory dir, string fileName, byte[] data)
	{
		if (IsRsc7Resource(data))
		{
			IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
			archiveResourceFile.Name = fileName;
			using MemoryStream stream = new MemoryStream(data);
			archiveResourceFile.Import(stream);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = fileName;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.UncompressedSize = data.LongLength;
		using MemoryStream stream2 = new MemoryStream(data);
		archiveBinaryFile.Import(stream2);
	}

	private static bool IsRsc7Resource(byte[] data)
	{
		return RpfEntrySanity.IsRsc7(data);
	}
}
