using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Admin;

public static class AdminFileLock
{
	public static async Task<IDisposable> AcquireAsync(string name, CancellationToken ct)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "admin", "locks");
		Directory.CreateDirectory(text);
		string path = Path.Combine(text, name + ".lock");
		while (true)
		{
			try
			{
				return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1);
			}
			catch (IOException)
			{
				await Task.Delay(250, ct);
			}
		}
	}
}
