using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public class HntgraphBuilderService
{
	public class BuildRequest
	{
		public List<SelectedGunRecord> SelectedGuns { get; set; } = new List<SelectedGunRecord>();

		public string OutputHntgraphPath { get; set; } = "";
	}

	public class BuildResult
	{
		public bool Success { get; set; }

		public string Message { get; set; } = "";

		public int GunsApplied { get; set; }

		public int GunsSkipped { get; set; }

		public long FinalSize { get; set; }

		public string? Sha256 { get; set; }
	}

	private const string TemplateRpfRelative = "templates\\miami_empty.rpf";

	private const string TemplateOverlaymagsRelative = "templates\\overlaymags";

	public BuildResult Build(BuildRequest req)
	{
		BuildResult buildResult = new BuildResult();
		if (string.IsNullOrWhiteSpace(req.OutputHntgraphPath))
		{
			buildResult.Message = Loc.T("error.hntgraph.outputPathEmpty");
			return buildResult;
		}
		string text = ResolveTemplateRpfPath();
		if (text == null)
		{
			buildResult.Message = Loc.T("error.hntgraph.emptyRpfTemplateMissing");
			return buildResult;
		}
		string text2 = ResolveOverlaymagsPath();
		if (text2 == null)
		{
			buildResult.Message = Loc.T("error.hntgraph.overlaymagsMissing");
			return buildResult;
		}
		try
		{
			string directoryName = Path.GetDirectoryName(req.OutputHntgraphPath);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string text3 = req.OutputHntgraphPath + ".tmp";
			File.Copy(text, text3, overwrite: true);
			using (StreamWriter streamWriter = new StreamWriter(Path.Combine(directoryName ?? ".", "_debug_build.txt")))
			{
				streamWriter.WriteLine("=== build snapshot ===");
				streamWriter.WriteLine("Output: " + req.OutputHntgraphPath);
				streamWriter.WriteLine("Template: " + text);
				streamWriter.WriteLine("Overlaymags source: " + text2);
				streamWriter.WriteLine();
				streamWriter.WriteLine("Columns: source | fileName | createdAs | size | magic(first16)");
				streamWriter.WriteLine();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text3);
				IArchiveDirectory root = rageArchiveWrapper.Root;
				foreach (SelectedGunRecord selectedGun in req.SelectedGuns)
				{
					string text4 = Path.Combine(selectedGun.GunpackDir, "guns", selectedGun.BaseName + ".zip");
					if (!File.Exists(text4))
					{
						Console.ForegroundColor = ConsoleColor.Yellow;
						Console.WriteLine($"[Hntgraph] SKIP: zip не найден для гана {selectedGun.DisplayName} ({text4})");
						Console.ResetColor();
						buildResult.GunsSkipped++;
						continue;
					}
					try
					{
						using FileStream stream = File.OpenRead(text4);
						using ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Read);
						foreach (ZipArchiveEntry entry in zipArchive.Entries)
						{
							using Stream stream2 = entry.Open();
							using MemoryStream memoryStream = new MemoryStream();
							stream2.CopyTo(memoryStream);
							byte[] data = memoryStream.ToArray();
							AddOrReplaceFile(root, entry.Name, data);
							LogAddedFile(streamWriter, "gun:" + selectedGun.DisplayName, entry.Name, data, IsRsc7Resource(data));
						}
						buildResult.GunsApplied++;
						Console.WriteLine($"[Hntgraph] + {selectedGun.DisplayName} ({zipArchive.Entries.Count} файлов)");
					}
					catch (Exception ex)
					{
						Console.ForegroundColor = ConsoleColor.Yellow;
						Console.WriteLine("[Hntgraph] SKIP " + selectedGun.DisplayName + ": " + ex.Message);
						Console.ResetColor();
						buildResult.GunsSkipped++;
					}
				}
				int num = 0;
				foreach (string item in Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories))
				{
					string fileName = Path.GetFileName(item);
					byte[] data2 = File.ReadAllBytes(item);
					AddOrReplaceFile(root, fileName, data2);
					LogAddedFile(streamWriter, "overlaymag", fileName, data2, IsRsc7Resource(data2));
					num++;
				}
				Console.WriteLine($"[Hntgraph] + {num} файлов overlaymags");
				rageArchiveWrapper.Flush();
			}
			string logPath = Path.Combine(directoryName ?? ".", "_debug_hntgraph_after_build.txt");
			VerifyHntgraphAfterBuild(text3, logPath);
			if (File.Exists(req.OutputHntgraphPath))
			{
				File.Delete(req.OutputHntgraphPath);
			}
			File.Move(text3, req.OutputHntgraphPath);
			buildResult.FinalSize = new FileInfo(req.OutputHntgraphPath).Length;
			buildResult.Sha256 = ComputeSha256(req.OutputHntgraphPath);
			buildResult.Success = true;
			buildResult.Message = Loc.T("progress.hntgraph.built", ("gunsApplied", buildResult.GunsApplied), ("v", buildResult.FinalSize / 1024));
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("[Hntgraph] ✓ " + buildResult.Message);
			Console.ResetColor();
		}
		catch (Exception ex2)
		{
			buildResult.Message = Loc.T("error.hntgraph.buildFailed", ("message", ex2.Message));
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Hntgraph] " + buildResult.Message);
			Console.WriteLine(ex2.StackTrace);
			Console.ResetColor();
		}
		return buildResult;
	}

	public static bool IsCoherentWithJournal(string hntgraphPath, HntgraphCustomization journal)
	{
		if (!File.Exists(hntgraphPath))
		{
			return journal.SelectedGuns.Count == 0;
		}
		if (journal.LastBuiltSize == 0L || string.IsNullOrEmpty(journal.LastBuiltSha256))
		{
			return false;
		}
		if (new FileInfo(hntgraphPath).Length != journal.LastBuiltSize)
		{
			return false;
		}
		return string.Equals(ComputeSha256(hntgraphPath), journal.LastBuiltSha256, StringComparison.OrdinalIgnoreCase);
	}

	private static string? ResolveTemplateRpfPath()
	{
		return WalkUpForFile("templates\\miami_empty.rpf") ?? WalkUpForFile("MiamiGraphics.Core\\templates\\miami_empty.rpf");
	}

	private static string? ResolveOverlaymagsPath()
	{
		return WalkUpForDirectory("templates\\overlaymags") ?? WalkUpForDirectory("MiamiGraphics.Core\\templates\\overlaymags");
	}

	private static string? WalkUpForFile(string relativePath)
	{
		string text = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text))
			{
				break;
			}
			string text2 = Path.Combine(text, relativePath);
			if (File.Exists(text2))
			{
				return text2;
			}
			text = Path.GetDirectoryName(text);
		}
		return null;
	}

	private static string? WalkUpForDirectory(string relativePath)
	{
		string text = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text))
			{
				break;
			}
			string text2 = Path.Combine(text, relativePath);
			if (Directory.Exists(text2))
			{
				return text2;
			}
			text = Path.GetDirectoryName(text);
		}
		return null;
	}

	private static void LogAddedFile(StreamWriter log, string source, string fileName, byte[] data, bool isResource)
	{
		int count = Math.Min(16, data.Length);
		string value = string.Join(" ", from i in Enumerable.Range(0, count)
			select data[i].ToString("x2"));
		string value2 = (isResource ? "CreateResourceFile" : "CreateBinaryFile");
		log.WriteLine($"{source,-30} | {fileName,-45} | {value2,-20} | {data.Length,10} | {value}");
	}

	private static void VerifyHntgraphAfterBuild(string hntgraphPath, string logPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(hntgraphPath);
			using StreamWriter streamWriter = new StreamWriter(logPath);
			streamWriter.WriteLine("=== hntgraph.rpf verification ===");
			streamWriter.WriteLine("Path: " + hntgraphPath);
			streamWriter.WriteLine($"Size: {new FileInfo(hntgraphPath).Length} bytes");
			streamWriter.WriteLine();
			streamWriter.WriteLine("Columns: fileName | iface | type | flags | magic(first16)");
			streamWriter.WriteLine();
			IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string name = archiveFile.GetType().Name;
				string value;
				if (archiveFile is IArchiveBinaryFile)
				{
					value = "Binary";
				}
				else
				{
					value = ((archiveFile is IArchiveResourceFile) ? "Resource" : "Unknown");
				}
				string value2 = "-";
				if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
				{
					value2 = $"compressed={archiveBinaryFile.IsCompressed} encrypted={archiveBinaryFile.IsEncrypted} uncompressedSize={archiveBinaryFile.UncompressedSize}";
				}
				string value3 = "?";
				try
				{
					using MemoryStream memoryStream = new MemoryStream();
					archiveFile.Export(memoryStream);
					byte[] b = memoryStream.ToArray();
					int count = Math.Min(16, b.Length);
					value3 = string.Join(" ", from num in Enumerable.Range(0, count)
						select b[num].ToString("x2"));
				}
				catch (Exception ex)
				{
					value3 = "read-err=" + ex.Message;
				}
				streamWriter.WriteLine($"{archiveFile.Name,-45} | {value,-8} | {name,-26} | {value2,-70} | {value3}");
			}
			List<IArchiveDirectory> list = rageArchiveWrapper.Root.GetDirectories().ToList();
			if (list.Count <= 0)
			{
				return;
			}
			streamWriter.WriteLine();
			streamWriter.WriteLine($"!! warning: root has {list.Count} subdirectories (expected 0 for weapons-like rpf)");
			foreach (IArchiveDirectory item in list)
			{
				streamWriter.WriteLine("  - " + item.Name);
			}
		}
		catch (Exception ex2)
		{
			try
			{
				File.WriteAllText(logPath, "ERROR during verify: " + ex2.Message + "\n" + ex2.StackTrace);
			}
			catch
			{
			}
		}
	}

	private static void AddOrReplaceFile(IArchiveDirectory dir, string fileName, byte[] data)
	{
		bool flag = IsRsc7Resource(data);
		IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			dir.DeleteFile(archiveFile);
		}
		if (flag)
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
		if (data.Length < 4)
		{
			return false;
		}
		if (data[0] == 82 && data[1] == 83)
		{
			return data[2] == 67;
		}
		return false;
	}

	private static string ComputeSha256(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = File.OpenRead(path);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}
}
