using System;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Elevation;

[SupportedOSPlatform("windows")]
public static class BrokerLog
{
	private const long MaxBytes = 524288L;

	private static readonly object Gate = new object();

	private static bool? _usable;

	public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiamiGraphics", "elevated");

	public static string FilePath => Path.Combine(Dir, "broker.log");

	public static void Write(string line)
	{
		try
		{
			lock (Gate)
			{
				bool valueOrDefault = _usable == true;
				if (!_usable.HasValue)
				{
					valueOrDefault = ProtectedFolder.IsProtected(Dir) || ProtectedFolder.TryProtect(Dir, out string _);
					_usable = valueOrDefault;
				}
				if (_usable == true)
				{
					FileInfo fileInfo = new FileInfo(FilePath);
					if (fileInfo.Exists && fileInfo.Length > 524288)
					{
						File.Move(FilePath, FilePath + ".prev", overwrite: true);
					}
					File.AppendAllText(FilePath, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  pid {Environment.ProcessId}  {line}{Environment.NewLine}", Encoding.UTF8);
				}
			}
		}
		catch
		{
		}
	}
}
