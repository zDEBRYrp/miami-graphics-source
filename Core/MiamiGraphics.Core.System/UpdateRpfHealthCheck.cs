using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.System;

public static class UpdateRpfHealthCheck
{
	private static readonly string[] CriticalNestedRpfs = new string[3] { "x64/patch/data/effects/ptfx.rpf", "x64/patch/data/cdimages/scaleform_minimap.rpf", "x64/data/cdimages/scaleform_generic.rpf" };

	public static HealthCheckReport Run(string updateRpfPath)
	{
		HealthCheckReport healthCheckReport = new HealthCheckReport
		{
			UpdateRpfPath = updateRpfPath
		};
		Stopwatch stopwatch = Stopwatch.StartNew();
		Console.WriteLine();
		Console.WriteLine("================================================================");
		Console.WriteLine("[HealthCheck] Проверка: " + updateRpfPath);
		Console.WriteLine("================================================================");
		if (!File.Exists(updateRpfPath))
		{
			healthCheckReport.Items.Add(new HealthCheckItem
			{
				Name = "update.rpf existence",
				Category = "Level1",
				Status = HealthStatus.Fail,
				Detail = "файл не найден"
			});
			healthCheckReport.OverallOk = false;
			stopwatch.Stop();
			healthCheckReport.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			PrintReport(healthCheckReport);
			return healthCheckReport;
		}
		RunLevel1(updateRpfPath, healthCheckReport);
		if (healthCheckReport.Items.Where((HealthCheckItem i) => i.Category == "Level1").All((HealthCheckItem i) => i.Status != HealthStatus.Fail))
		{
			RunLevel2(updateRpfPath, healthCheckReport);
		}
		else
		{
			Console.WriteLine("[HealthCheck] Уровень 2 пропущен (уровень 1 не прошёл).");
		}
		stopwatch.Stop();
		healthCheckReport.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
		healthCheckReport.OverallOk = healthCheckReport.Items.All((HealthCheckItem i) => i.Status != HealthStatus.Fail);
		PrintReport(healthCheckReport);
		return healthCheckReport;
	}

	private static void RunLevel1(string updateRpfPath, HealthCheckReport report)
	{
		IArchive archive = null;
		try
		{
			archive = RageArchiveWrapper7.OpenRead(updateRpfPath);
			if (archive?.Root == null)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = "root archive",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = "Root == null после Open"
				});
				return;
			}
			int value = archive.Root.GetFiles().Count();
			int value2 = archive.Root.GetDirectories().Count();
			report.Items.Add(new HealthCheckItem
			{
				Name = "root archive",
				Category = "Level1",
				Status = HealthStatus.Ok,
				Detail = $"files={value}, dirs={value2}"
			});
			IArchiveFile archiveFile = archive.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = "не найден в корне update.rpf"
				});
				return;
			}
			if (!(archiveFile is IArchiveBinaryFile binFile))
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = "не является IArchiveBinaryFile"
				});
				return;
			}
			byte[] decodedFileBytes;
			try
			{
				decodedFileBytes = GetDecodedFileBytes(binFile);
			}
			catch (Exception ex)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = "Export/Decode упал: " + ex.GetType().Name + ": " + ex.Message
				});
				return;
			}
			if (decodedFileBytes.Length == 0)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = "0 байт"
				});
				return;
			}
			string text = DecodeXmlText(decodedFileBytes);
			if (string.IsNullOrWhiteSpace(text))
			{
				string value3 = FormatHexDump(decodedFileBytes, 32);
				string value4 = SaveRawDump(decodedFileBytes);
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = $"не удалось декодировать ({decodedFileBytes.Length} байт). Первые 32: {value3}. Raw dump: {value4}"
				});
				return;
			}
			try
			{
				int value5 = XDocument.Parse(text).Descendants("Item").Count();
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Ok,
					Detail = $"{decodedFileBytes.Length} байт, {value5} <Item>"
				});
			}
			catch (Exception ex2)
			{
				string value6 = FormatHexDump(decodedFileBytes, 32);
				string value7 = SaveRawDump(decodedFileBytes);
				report.Items.Add(new HealthCheckItem
				{
					Name = "content.xml",
					Category = "Level1",
					Status = HealthStatus.Fail,
					Detail = $"XDocument.Parse упал: {ex2.GetType().Name}: {ex2.Message}. Первые 32: {value6}. Raw dump: {value7}"
				});
			}
		}
		catch (Exception ex3)
		{
			report.Items.Add(new HealthCheckItem
			{
				Name = "root archive",
				Category = "Level1",
				Status = HealthStatus.Fail,
				Detail = ex3.GetType().Name + ": " + ex3.Message
			});
		}
		finally
		{
			try
			{
				archive?.Dispose();
			}
			catch
			{
			}
		}
	}

	private static void RunLevel2(string updateRpfPath, HealthCheckReport report)
	{
		IArchive archive = null;
		try
		{
			archive = RageArchiveWrapper7.OpenRead(updateRpfPath);
			if (archive?.Root != null)
			{
				string[] criticalNestedRpfs = CriticalNestedRpfs;
				foreach (string internalPath in criticalNestedRpfs)
				{
					CheckNestedRpf(archive.Root, internalPath, report);
				}
			}
		}
		catch (Exception ex)
		{
			report.Items.Add(new HealthCheckItem
			{
				Name = "Level2 root reopen",
				Category = "Level2",
				Status = HealthStatus.Fail,
				Detail = ex.GetType().Name + ": " + ex.Message
			});
		}
		finally
		{
			try
			{
				archive?.Dispose();
			}
			catch
			{
			}
		}
	}

	private static void CheckNestedRpf(IArchiveDirectory root, string internalPath, HealthCheckReport report)
	{
		string[] parts = internalPath.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = internalPath,
					Category = "Level2",
					Status = HealthStatus.Skip,
					Detail = "каталог не найден: " + parts[i]
				});
				return;
			}
		}
		if (!(archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			report.Items.Add(new HealthCheckItem
			{
				Name = internalPath,
				Category = "Level2",
				Status = HealthStatus.Skip,
				Detail = "not present in update.rpf"
			});
			return;
		}
		try
		{
			using Stream stream = archiveBinaryFile.GetStream();
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
			if (rageArchiveWrapper?.Root == null)
			{
				report.Items.Add(new HealthCheckItem
				{
					Name = internalPath,
					Category = "Level2",
					Status = HealthStatus.Fail,
					Detail = "Open вернул null Root"
				});
				return;
			}
			int value = rageArchiveWrapper.Root.GetFiles().Count();
			int value2 = rageArchiveWrapper.Root.GetDirectories().Count();
			report.Items.Add(new HealthCheckItem
			{
				Name = internalPath,
				Category = "Level2",
				Status = HealthStatus.Ok,
				Detail = $"files={value}, dirs={value2}"
			});
		}
		catch (Exception ex)
		{
			report.Items.Add(new HealthCheckItem
			{
				Name = internalPath,
				Category = "Level2",
				Status = HealthStatus.Fail,
				Detail = ex.GetType().Name + ": " + ex.Message
			});
		}
	}

	private static void PrintReport(HealthCheckReport report)
	{
		Console.WriteLine();
		Console.WriteLine("----------------------------------------------------------------");
		foreach (HealthCheckItem item in report.Items)
		{
			Console.ForegroundColor = item.Status switch
			{
				HealthStatus.Ok => ConsoleColor.Green, 
				HealthStatus.Fail => ConsoleColor.Red, 
				HealthStatus.Skip => ConsoleColor.DarkGray, 
				_ => ConsoleColor.Gray, 
			};
			string value = item.Status.ToString().ToUpperInvariant();
			Console.WriteLine($"  [{value,-4}] [{item.Category}] {item.Name}: {item.Detail}");
			Console.ResetColor();
		}
		Console.WriteLine("----------------------------------------------------------------");
		Console.ForegroundColor = (report.OverallOk ? ConsoleColor.Green : ConsoleColor.Red);
		Console.WriteLine($"[HealthCheck] ИТОГ: {(report.OverallOk ? "OK" : "FAIL")}  |  Время: {report.ElapsedMilliseconds} мс");
		Console.ResetColor();
		Console.WriteLine();
	}

	private static string DecodeXmlText(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return "";
		}
		try
		{
			using MemoryStream stream = new MemoryStream(bytes);
			using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
			string text = streamReader.ReadToEnd();
			if (LooksLikeXml(text))
			{
				return text;
			}
		}
		catch
		{
		}
		try
		{
			string text2 = Encoding.UTF8.GetString(bytes);
			if (LooksLikeXml(text2))
			{
				return text2;
			}
		}
		catch
		{
		}
		try
		{
			string text3 = Encoding.Unicode.GetString(bytes);
			if (LooksLikeXml(text3))
			{
				return text3;
			}
		}
		catch
		{
		}
		return "";
	}

	private static bool LooksLikeXml(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		return text.TrimStart('\ufeff', '\0', ' ', '\t', '\r', '\n').StartsWith("<");
	}

	private static string FormatHexDump(byte[] bytes, int count)
	{
		int num = Math.Min(count, bytes.Length);
		string[] array = new string[num];
		char[] array2 = new char[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = bytes[i].ToString("X2");
			array2[i] = (char)((bytes[i] >= 32 && bytes[i] < 127) ? bytes[i] : 46);
		}
		return $"hex=[{string.Join(" ", array)}] ascii=\"{new string(array2)}\"";
	}

	private static string SaveRawDump(byte[] bytes)
	{
		try
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "_DebugLogs");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "content_xml_dump.bin");
			File.WriteAllBytes(text2, bytes);
			return text2;
		}
		catch (Exception ex)
		{
			return "<save failed: " + ex.Message + ">";
		}
	}

	private static byte[] GetDecodedFileBytes(IArchiveBinaryFile binFile)
	{
		byte[] array;
		using (MemoryStream memoryStream = new MemoryStream())
		{
			binFile.Export(memoryStream);
			array = memoryStream.ToArray();
		}
		if (binFile.IsEncrypted)
		{
			uint num = (uint)((int)GTA5Hash.CalculateHash(binFile.Name) + (int)binFile.UncompressedSize + 61) % 101u;
			byte[] array2 = GTA5Constants.PC_NG_KEYS[num];
			if (array2 != null && array2.Length != 0)
			{
				array = GTA5Crypto.Decrypt(array, array2);
			}
		}
		if (binFile.IsCompressed)
		{
			using (DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
			{
				using MemoryStream memoryStream2 = new MemoryStream();
				deflateStream.CopyTo(memoryStream2);
				return memoryStream2.ToArray();
			}
		}
		return array;
	}
}
