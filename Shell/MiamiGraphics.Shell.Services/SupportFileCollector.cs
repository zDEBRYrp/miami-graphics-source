using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Shell.Services;

internal static class SupportFileCollector
{
	public sealed record Request(string Id, string Path, string? By, DateTimeOffset? CreatedAt);

	public sealed record Found(string Id, int Files, long Bytes, string Error);

	public sealed record Result(byte[] Zip, IReadOnlyList<Found> Found, int Files, long Bytes);

	private sealed class Job
	{
		public required ZipArchive Zip;

		public long Budget = 103809024L;

		public readonly List<string> Report = new List<string>();

		public readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	public const long MaxBytes = 103809024L;

	private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30.0);

	public static Result Build(string? gtaRoot, IReadOnlyList<Request> requests, Action<string>? onStage = null)
	{
		onStage?.Invoke("requested");
		List<Found> list = new List<Found>();
		int num = 0;
		long num2 = 0L;
		using MemoryStream memoryStream = new MemoryStream();
		using (ZipArchive zipArchive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
		{
			Job job = new Job
			{
				Zip = zipArchive
			};
			job.Report.Add($"Файлы по запросу поддержки. Собрано: {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
			job.Report.Add("Папка GTA V: " + (gtaRoot ?? "не найдена"));
			job.Report.Add($"Потолок архива: {99L} МБ. Файлы лежат в files/<путь от папки игры>.");
			foreach (Request request in requests)
			{
				job.Report.Add("");
				List<string> report = job.Report;
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(22, 3);
				defaultInterpolatedStringHandler.AppendLiteral("=== ");
				defaultInterpolatedStringHandler.AppendFormatted(request.Path);
				defaultInterpolatedStringHandler.AppendLiteral("   (запросил ");
				defaultInterpolatedStringHandler.AppendFormatted(request.By ?? "?");
				DateTimeOffset? createdAt = request.CreatedAt;
				string value;
				if (createdAt.HasValue)
				{
					DateTimeOffset valueOrDefault = createdAt.GetValueOrDefault();
					value = $", {valueOrDefault.ToLocalTime():dd.MM HH:mm}";
				}
				else
				{
					value = "";
				}
				defaultInterpolatedStringHandler.AppendFormatted(value);
				defaultInterpolatedStringHandler.AppendLiteral(") ===");
				report.Add(defaultInterpolatedStringHandler.ToStringAndClear());
				int count = job.Names.Count;
				long budget = job.Budget;
				string text;
				try
				{
					text = Take(job, gtaRoot, request.Path);
				}
				catch (Exception ex)
				{
					text = "сбой: " + ex.Message;
				}
				int num3 = job.Names.Count - count;
				long num4 = budget - job.Budget;
				if (text.Length > 0)
				{
					job.Report.Add("  ОШИБКА: " + text);
				}
				job.Report.Add($"  взято файлов: {num3}, {num4:N0} б");
				list.Add(new Found(request.Id, num3, num4, text));
				num += num3;
				num2 += num4;
				SessionLog.Info("support", $"файлы по запросу: «{request.Path}» - {num3} файл., {num4 / 1024:N0} КБ" + ((text.Length > 0) ? ("; " + text) : ""));
			}
			using StreamWriter streamWriter = new StreamWriter(zipArchive.CreateEntry("_ЗАПРОСЫ.txt", CompressionLevel.Optimal).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			streamWriter.Write(string.Join("\r\n", job.Report));
		}
		return new Result(memoryStream.ToArray(), list, num, num2);
	}

	internal static string[]? Segments(string path)
	{
		string text = (path ?? "").Trim().Replace('\\', '/');
		if (text.Length == 0 || text.Length > 400)
		{
			return null;
		}
		string[] array = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return null;
		}
		string[] array2 = array;
		foreach (string text2 in array2)
		{
			if (text2 == "." || text2 == ".." || text2.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || text2.Contains(':'))
			{
				return null;
			}
		}
		return array;
	}

	private static string Take(Job job, string? gtaRoot, string path)
	{
		if (string.IsNullOrEmpty(gtaRoot) || !Directory.Exists(gtaRoot))
		{
			return "папка GTA V не найдена";
		}
		string[] array = Segments(path);
		if (array == null)
		{
			return "путь не из папки игры";
		}
		string text = Path.GetFullPath(gtaRoot).TrimEnd('\\') + "\\";
		string text2 = text.TrimEnd('\\');
		for (int i = 0; i < array.Length; i++)
		{
			string text3 = Path.Combine(text2, array[i]);
			string text4 = string.Join('/', array.Take(i + 1));
			if (Directory.Exists(text3))
			{
				if ((new DirectoryInfo(text3).Attributes & FileAttributes.ReparsePoint) != 0)
				{
					return "«" + text4 + "» - ссылка на другую папку, не беру";
				}
				text2 = text3;
				continue;
			}
			if (File.Exists(text3))
			{
				if ((new FileInfo(text3).Attributes & FileAttributes.ReparsePoint) != 0)
				{
					return "«" + text4 + "» - ссылка, не беру";
				}
				if (!Path.GetFullPath(text3).StartsWith(text, StringComparison.OrdinalIgnoreCase))
				{
					return "путь не из папки игры";
				}
				if (i == array.Length - 1)
				{
					return TakeDiskFile(job, text3, text4);
				}
				if (text3.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					return TakeFromArchive(job, text3, text4, string.Join('/', array.Skip(i + 1)));
				}
				return "«" + text4 + "» - файл, а не папка";
			}
			return "нет «" + text4 + "»";
		}
		return TakeDiskDir(job, text2, string.Join('/', array));
	}

	private static string TakeDiskFile(Job job, string full, string rel)
	{
		long length = new FileInfo(full).Length;
		if (length > job.Budget)
		{
			return $"«{rel}» {length / 1048576:N0} МБ - больше, чем осталось в архиве ({job.Budget / 1048576:N0} МБ)";
		}
		string text = "files/" + rel;
		if (!job.Names.Add(text))
		{
			return "";
		}
		using FileStream fileStream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		ZipArchiveEntry zipArchiveEntry = job.Zip.CreateEntry(text, Level(rel));
		zipArchiveEntry.LastWriteTime = File.GetLastWriteTime(full);
		string value;
		using (Stream stream = zipArchiveEntry.Open())
		{
			using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			byte[] array = new byte[1048576];
			int count;
			while ((count = fileStream.Read(array, 0, array.Length)) > 0)
			{
				stream.Write(array, 0, count);
				incrementalHash.AppendData(array, 0, count);
			}
			value = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
		}
		job.Budget -= length;
		job.Report.Add($"  {rel}  {length:N0} б  {File.GetLastWriteTime(full):dd.MM.yyyy HH:mm}  sha256 {value}");
		return "";
	}

	private static string TakeDiskDir(Job job, string dir, string rel)
	{
		List<string> list = new List<string>();
		List<(string Full, string Rel)> files = new List<(string, string)>();
		Walk(new DirectoryInfo(dir), rel);
		if (files.Count == 0)
		{
			return "папка пустая";
		}
		int num = 0;
		foreach (var item3 in files)
		{
			string item = item3.Full;
			string item2 = item3.Rel;
			long length = new FileInfo(item).Length;
			if (length > job.Budget)
			{
				num++;
				job.Report.Add($"  {item2}  {length:N0} б  НЕ ВЗЯТ: не влез в {99L} МБ");
			}
			else
			{
				string text = TakeDiskFile(job, item, item2);
				if (text.Length > 0)
				{
					list.Add(text);
				}
			}
		}
		if (num > 0)
		{
			list.Add($"не влезли в {99L} МБ: {num} из {files.Count} файлов");
		}
		return string.Join("; ", list);
		void Walk(DirectoryInfo d, string r)
		{
			foreach (FileInfo item4 in d.EnumerateFiles().OrderBy((FileInfo f) => f.Name, StringComparer.OrdinalIgnoreCase))
			{
				if ((item4.Attributes & FileAttributes.ReparsePoint) == 0)
				{
					files.Add((item4.FullName, r + "/" + item4.Name));
				}
			}
			foreach (DirectoryInfo item5 in d.EnumerateDirectories().OrderBy((DirectoryInfo s) => s.Name, StringComparer.OrdinalIgnoreCase))
			{
				if ((item5.Attributes & FileAttributes.ReparsePoint) == 0)
				{
					Walk(item5, r + "/" + item5.Name);
				}
			}
		}
	}

	private static string TakeFromArchive(Job job, string rpf, string relRpf, string inner)
	{
		MgCoreLoadResult mgCoreLoadResult = CoreReduxDll.Load();
		MgCore core = mgCoreLoadResult.Core;
		if (core == null)
		{
			return "ядро не загрузилось, запись архива не взята: " + mgCoreLoadResult;
		}
		string value = null;
		try
		{
			value = GunSoundKeys.FindKeysDir();
		}
		catch
		{
		}
		UpdateRpfMutex.WaitedLock result = UpdateRpfMutex.TryAcquireWaitingAsync("probe:support-files", LockWait).GetAwaiter().GetResult();
		if (result.Lock == null)
		{
			return "update.rpf занят операцией «" + (result.BusyHolder ?? "?") + "», попробуй собрать лог ещё раз";
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_support_files_" + Guid.NewGuid().ToString("N"));
		try
		{
			MgCoreResult result2 = core.RunAsync("rpf.ls", new Dictionary<string, object>
			{
				["rpf"] = rpf,
				["keys"] = value,
				["nested"] = true,
				["with_archives"] = true,
				["limit"] = 500000
			}).GetAwaiter().GetResult();
			if (!result2.Ok)
			{
				return $"архив «{relRpf}» не прочитан: {result2.Error}";
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (result2.Result.TryGetProperty("archives", out var value2))
			{
				foreach (JsonElement item2 in value2.EnumerateArray())
				{
					if (item2.TryGetProperty("path", out var value3))
					{
						string text2 = value3.GetString();
						if (text2 != null && text2.Length > 0)
						{
							hashSet.Add(text2);
						}
					}
				}
			}
			List<(string, long)> list = new List<(string, long)>();
			string text3 = inner.TrimEnd('/');
			bool flag = hashSet.Contains(text3);
			foreach (JsonElement item3 in result2.Result.GetProperty("files").EnumerateArray())
			{
				string text4 = item3.GetProperty("path").GetString() ?? "";
				long item;
				if (item3.TryGetProperty("out_len", out var value4) && value4.TryGetInt64(out var value5))
				{
					item = value5;
				}
				else
				{
					item = ((item3.TryGetProperty("len", out var value6) && value6.TryGetInt64(out var value7)) ? value7 : 0);
				}
				if (string.Equals(text4, text3, StringComparison.OrdinalIgnoreCase) || (!flag && text4.StartsWith(text3 + "/", StringComparison.OrdinalIgnoreCase) && !hashSet.Contains(text4)))
				{
					list.Add((text4, item));
				}
			}
			if (list.Count == 0)
			{
				return $"в «{relRpf}» нет «{inner}»";
			}
			List<string> list2 = new List<string>();
			int num = 0;
			long num2 = 0L;
			foreach (var (text5, num3) in list)
			{
				if (num2 + num3 > job.Budget)
				{
					num++;
					job.Report.Add($"  {relRpf}/{text5}  ~{num3:N0} б  НЕ ВЗЯТ: не влез в {99L} МБ");
				}
				else
				{
					num2 += num3;
					list2.Add(text5);
				}
			}
			List<string> list3 = new List<string>();
			if (list2.Count > 0)
			{
				MgCoreResult result3 = core.RunAsync("rpf.read_many", new Dictionary<string, object>
				{
					["rpf"] = rpf,
					["keys"] = value,
					["entries"] = list2,
					["out"] = text,
					["strict"] = false
				}).GetAwaiter().GetResult();
				if (!result3.Ok)
				{
					return $"записи «{relRpf}» не прочитаны: {result3.Error}";
				}
				foreach (JsonElement item4 in result3.Result.GetProperty("rows").EnumerateArray())
				{
					string text6 = item4.GetProperty("entry").GetString() ?? "";
					string text7 = relRpf + "/" + text6;
					if (item4.TryGetProperty("out", out var value8) && value8.ValueKind == JsonValueKind.String && File.Exists(value8.GetString()))
					{
						string text8 = AddExtracted(job, value8.GetString(), text7, item4.TryGetProperty("sha256", out var value9) ? value9.GetString() : null, packed: false);
						if (text8.Length > 0)
						{
							list3.Add(text8);
						}
						continue;
					}
					string text9 = (item4.TryGetProperty("error", out var value10) ? value10.ToString() : "не прочитана");
					job.Report.Add("  " + text7 + "  не читается как у игры: " + text9);
					string text10 = Path.Combine(text, "_packed", Guid.NewGuid().ToString("N"));
					MgCoreResult result4 = core.RunAsync("rpf.read", new Dictionary<string, object>
					{
						["rpf"] = rpf,
						["entry"] = text6,
						["out"] = text10,
						["keys"] = value,
						["packed"] = true
					}).GetAwaiter().GetResult();
					if (result4.Ok && File.Exists(text10))
					{
						string text11 = AddExtracted(job, text10, text7 + ".packed", null, packed: true);
						if (text11.Length > 0)
						{
							list3.Add(text11);
						}
					}
					else
					{
						list3.Add($"«{text6}» не читается ни как у игры, ни как лежит: {result4.Error}");
					}
				}
			}
			if (num > 0)
			{
				list3.Add($"не влезли в {99L} МБ: {num} из {list.Count} записей");
			}
			return string.Join("; ", list3);
		}
		finally
		{
			result.Lock.Dispose();
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static string AddExtracted(Job job, string file, string rel, string? sha, bool packed)
	{
		long length = new FileInfo(file).Length;
		if (length > job.Budget)
		{
			job.Report.Add($"  {rel}  {length:N0} б  НЕ ВЗЯТ: не влез в {99L} МБ");
			return "«" + rel + "» не влез";
		}
		string text = "files/" + rel;
		if (!job.Names.Add(text))
		{
			return "";
		}
		ZipArchiveEntry zipArchiveEntry = job.Zip.CreateEntry(text, Level(rel));
		using (FileStream fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			using Stream stream = zipArchiveEntry.Open();
			if (sha == null)
			{
				using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				byte[] array = new byte[1048576];
				int count;
				while ((count = fileStream.Read(array, 0, array.Length)) > 0)
				{
					stream.Write(array, 0, count);
					incrementalHash.AppendData(array, 0, count);
				}
				sha = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
			}
			else
			{
				fileStream.CopyTo(stream);
			}
		}
		job.Budget -= length;
		job.Report.Add($"  {rel}  {length:N0} б{(packed ? "  (как лежит в архиве)" : "")}  sha256 {sha}");
		return "";
	}

	private static CompressionLevel Level(string rel)
	{
		string text = Path.GetExtension(rel).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5)
				{
					char c = text[1];
					if (c != 'j')
					{
						if (c == 'm' && text == ".meta")
						{
							goto IL_010f;
						}
					}
					else if (text == ".json")
					{
						goto IL_010f;
					}
				}
			}
			else
			{
				char c = text[1];
				if ((uint)c <= 105u)
				{
					if (c != 'c')
					{
						if (c != 'd')
						{
							if (c == 'i' && text == ".ini")
							{
								goto IL_010f;
							}
						}
						else if (text == ".dat")
						{
							goto IL_010f;
						}
					}
					else if (text == ".cfg")
					{
						goto IL_010f;
					}
				}
				else if ((uint)c <= 116u)
				{
					if (c != 'l')
					{
						if (c == 't' && text == ".txt")
						{
							goto IL_010f;
						}
					}
					else if (text == ".log")
					{
						goto IL_010f;
					}
				}
				else if (c != 'x')
				{
					if (c == 'y' && text == ".ymt")
					{
						goto IL_010f;
					}
				}
				else if (text == ".xml")
				{
					goto IL_010f;
				}
			}
		}
		bool flag = false;
		goto IL_0115;
		IL_0115:
		if (!flag)
		{
			return CompressionLevel.Fastest;
		}
		return CompressionLevel.Optimal;
		IL_010f:
		flag = true;
		goto IL_0115;
	}
}
