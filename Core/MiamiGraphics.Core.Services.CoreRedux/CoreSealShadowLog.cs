using System;
using System.IO;
using System.Text;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreSealShadowLog
{
	private const long MaxBytes = 2097152L;

	private static readonly object Gate = new object();

	private static string? _pathOverride;

	public static string FilePath => _pathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "logs", "core-seal-shadow.log");

	internal static void UsePathForTests(string? path)
	{
		_pathOverride = path;
	}

	public static void Write(SealShadowRecord rec)
	{
		try
		{
			Console.WriteLine(rec.ToLogLine());
		}
		catch
		{
		}
		try
		{
			lock (Gate)
			{
				string filePath = FilePath;
				Directory.CreateDirectory(Path.GetDirectoryName(filePath));
				try
				{
					if (File.Exists(filePath) && new FileInfo(filePath).Length > 2097152)
					{
						File.Move(filePath, Path.ChangeExtension(filePath, ".prev.log"), overwrite: true);
					}
				}
				catch
				{
				}
				File.AppendAllText(filePath, rec.ToJson() + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
		}
		catch
		{
		}
	}
}
