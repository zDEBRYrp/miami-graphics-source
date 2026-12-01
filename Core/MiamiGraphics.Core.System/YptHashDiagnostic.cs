using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.System;

internal static class YptHashDiagnostic
{
	private static readonly string LogFilePath = Path.Combine(WorkDirDefaults.ResultBaseDir, "_DebugLogs", "tracer_hash_log.txt");

	public static void DumpPhysicalFile(string label, string physicalPath)
	{
		try
		{
			if (!File.Exists(physicalPath))
			{
				WriteBoth("[" + label + "] FILE NOT FOUND: " + physicalPath);
				return;
			}
			byte[] bytes = File.ReadAllBytes(physicalPath);
			Dump(label, "disk: " + physicalPath, bytes);
		}
		catch (Exception ex)
		{
			WriteBoth($"[{label}] ERROR: {ex.GetType().Name}: {ex.Message}");
		}
	}

	public static void DumpInsideUpdateRpf(string label, string updateRpfPath, string internalPath)
	{
		try
		{
			if (!File.Exists(updateRpfPath))
			{
				WriteBoth("[" + label + "] UPDATE.RPF NOT FOUND: " + updateRpfPath);
				return;
			}
			string[] parts = internalPath.Replace('\\', '/').TrimStart('/').Split('/');
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			byte[] array = ExtractByPath(rageArchiveWrapper.Root, parts, 0);
			if (array == null)
			{
				WriteBoth("[" + label + "] FILE NOT FOUND IN RPF: " + internalPath);
			}
			else
			{
				Dump(label, "inside update.rpf: " + internalPath, array);
			}
		}
		catch (Exception ex)
		{
			WriteBoth($"[{label}] ERROR: {ex.GetType().Name}: {ex.Message}");
		}
	}

	private static byte[] ExtractByPath(IArchiveDirectory dir, string[] parts, int idx)
	{
		if (idx >= parts.Length)
		{
			return null;
		}
		string current = parts[idx];
		if (idx == parts.Length - 1)
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveFile.Export(memoryStream);
			return memoryStream.ToArray();
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(current, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return ExtractByPath(archiveDirectory, parts, idx + 1);
		}
		if (dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(current, StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile && current.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			using (Stream stream = archiveBinaryFile.GetStream())
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				return ExtractByPath(rageArchiveWrapper.Root, parts, idx + 1);
			}
		}
		return null;
	}

	private static void Dump(string label, string source, byte[] bytes)
	{
		string value = ComputeSha256(bytes);
		string value2 = BytesToHex(bytes, 16);
		uint value3 = ((bytes.Length >= 4) ? BitConverter.ToUInt32(bytes, 0) : 0u);
		string value4 = ((bytes.Length >= 4) ? string.Concat(new ReadOnlySpan<char>((char)bytes[0]), new ReadOnlySpan<char>((char)bytes[1]), new ReadOnlySpan<char>((char)bytes[2]), $" 0x{bytes[3]:X2}") : "<too short>");
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
		handler.AppendLiteral("=== [");
		handler.AppendFormatted(label);
		handler.AppendLiteral("] ===");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
		handler.AppendLiteral("  Source:    ");
		handler.AppendFormatted(source);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("  Size:      ");
		handler.AppendFormatted(bytes.LongLength);
		handler.AppendLiteral(" bytes");
		stringBuilder5.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
		handler.AppendLiteral("  SHA256:    ");
		handler.AppendFormatted(value);
		stringBuilder6.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
		handler.AppendLiteral("  Hex[0-16]: ");
		handler.AppendFormatted(value2);
		stringBuilder7.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder2);
		handler.AppendLiteral("  Magic:     ");
		handler.AppendFormatted(value4);
		handler.AppendLiteral("   (raw uint32: 0x");
		handler.AppendFormatted(value3, "X8");
		handler.AppendLiteral(")");
		stringBuilder8.AppendLine(ref handler);
		string text = stringBuilder.ToString();
		Console.Write(text);
		AppendLog(text);
	}

	private static string ComputeSha256(byte[] bytes)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
	}

	private static string BytesToHex(byte[] bytes, int n)
	{
		int num = Math.Min(n, bytes.Length);
		string[] array = new string[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = bytes[i].ToString("X2");
		}
		return string.Join(" ", array);
	}

	private static void WriteBoth(string line)
	{
		Console.WriteLine(line);
		AppendLog(line + Environment.NewLine);
	}

	private static void AppendLog(string text)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(LogFilePath);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.AppendAllText(LogFilePath, text);
		}
		catch
		{
		}
	}

	public static void Separator(string title)
	{
		string text = Environment.NewLine + "################################################################" + Environment.NewLine + "# " + title + "  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + "################################################################" + Environment.NewLine;
		Console.Write(text);
		AppendLog(text);
	}
}
