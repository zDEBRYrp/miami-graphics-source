using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System;

public sealed class LocalFolderBackupSource : IBackupSource
{
	private readonly string _root;

	public LocalFolderBackupSource(string root)
	{
		_root = root ?? throw new ArgumentNullException("root");
	}

	public Task<Stream> GetCleanUpdateRpfAsync(string exeVersion, IProgress<int>? progress, CancellationToken ct)
	{
		string text = Path.Combine(_root, "update.rpf");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("Clean update.rpf not found: " + text);
		}
		progress?.Report(0);
		FileStream result = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
		progress?.Report(100);
		return Task.FromResult((Stream)result);
	}

	public Task<Stream> GetCleanDlcRpfAsync(IProgress<int>? progress, CancellationToken ct)
	{
		string text = Path.Combine(_root, "dlc.rpf");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("Clean dlc.rpf not found: " + text);
		}
		progress?.Report(0);
		FileStream result = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
		progress?.Report(100);
		return Task.FromResult((Stream)result);
	}
}
