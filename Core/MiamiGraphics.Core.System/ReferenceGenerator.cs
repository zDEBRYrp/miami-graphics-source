using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiamiGraphics.Core.System;

public class ReferenceGenerator
{
	public void GenerateServerJson(string gtaPath, string outputPath)
	{
		Console.WriteLine("\n[API Mock] Генерация эталонного JSON начата...");
		string text = Path.Combine(gtaPath, "GTA5.exe");
		string text2 = Path.Combine(gtaPath, "update\\update.rpf");
		string text3 = Path.Combine(gtaPath, "common.rpf");
		if (!File.Exists(text) || !File.Exists(text2))
		{
			Console.WriteLine("[ОШИБКА] Не найдены основные файлы GTA 5 для генерации эталона!");
			return;
		}
		GtaVersionReference value = new GtaVersionReference
		{
			ExeVersion = FileVersionInfo.GetVersionInfo(text).FileVersion,
			UpdateRpf = GetFileInfo(text2),
			CommonRpf = (File.Exists(text3) ? GetFileInfo(text3) : null)
		};
		JsonSerializerOptions options = new JsonSerializerOptions
		{
			WriteIndented = true
		};
		string contents = JsonSerializer.Serialize(value, options);
		File.WriteAllText(outputPath, contents);
		Console.WriteLine("[API Mock] Успех! Файл сохранен: " + outputPath);
	}

	private GtaFileReference GetFileInfo(string filePath)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = File.OpenRead(filePath);
		byte[] array = sHA.ComputeHash(inputStream);
		return new GtaFileReference
		{
			Size = new FileInfo(filePath).Length,
			Sha256 = BitConverter.ToString(array).Replace("-", "").ToLowerInvariant()
		};
	}
}
