using System;
using System.IO;

namespace MiamiGraphics.Core.System;

public static class WorkDirDefaults
{
	public static string ResultBaseDir { get; } = ResolveResultBaseDir();

	private static string ResolveResultBaseDir()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "workdir");
		try
		{
			Directory.CreateDirectory(text);
		}
		catch
		{
		}
		return text;
	}
}
