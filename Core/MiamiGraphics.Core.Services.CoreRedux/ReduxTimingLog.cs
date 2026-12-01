using System;
using System.IO;
using System.Text;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ReduxTimingLog
{
	private const long MaxBytes = 2097152L;

	private static readonly object Gate = new object();

	private static string? _pathOverride;

	public static string FilePath => _pathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "logs", "core-redux-timings.log");

	public static Action<ReduxTimingRecord>? Remote { get; set; }

	internal static void UsePathForTests(string? path)
	{
		_pathOverride = path;
	}

	public static void Write(ReduxTimingRecord record, Action<string>? log = null)
	{
		string text;
		try
		{
			text = record.ToLogLine();
		}
		catch
		{
			return;
		}
		try
		{
			Console.WriteLine(text);
		}
		catch
		{
		}
		try
		{
			log?.Invoke(text);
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
				File.AppendAllText(filePath, record.ToJson() + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
		}
		catch
		{
		}
		try
		{
			Remote?.Invoke(record);
		}
		catch
		{
		}
	}
}
