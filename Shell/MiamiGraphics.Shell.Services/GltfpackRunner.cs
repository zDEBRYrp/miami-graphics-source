using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class GltfpackRunner
{
	public bool IsAvailable { get; }

	public string? BinaryPath { get; }

	public GltfpackRunner()
	{
		BinaryPath = Discover();
		IsAvailable = !string.IsNullOrWhiteSpace(BinaryPath) && File.Exists(BinaryPath);
		_ = IsAvailable;
	}

	public async Task<bool> TryCompressAsync(string inputGlb, string outputGlb, CancellationToken ct)
	{
		if (!File.Exists(inputGlb))
		{
			return false;
		}
		if (!IsAvailable)
		{
			File.Copy(inputGlb, outputGlb, overwrite: true);
			return false;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(outputGlb));
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = BinaryPath,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		processStartInfo.ArgumentList.Add("-i");
		processStartInfo.ArgumentList.Add(inputGlb);
		processStartInfo.ArgumentList.Add("-o");
		processStartInfo.ArgumentList.Add(outputGlb);
		processStartInfo.ArgumentList.Add("-c");
		processStartInfo.ArgumentList.Add("-tw");
		processStartInfo.ArgumentList.Add("-kn");
		try
		{
			using Process proc = Process.Start(processStartInfo);
			if (proc == null)
			{
				File.Copy(inputGlb, outputGlb, overwrite: true);
				return false;
			}
			Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
			Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
			using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60.0));
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
			try
			{
				await proc.WaitForExitAsync(linked.Token);
			}
			catch (OperationCanceledException)
			{
				try
				{
					proc.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				File.Copy(inputGlb, outputGlb, overwrite: true);
				return false;
			}
			await stdoutTask;
			await stderrTask;
			if (proc.ExitCode != 0 || !File.Exists(outputGlb))
			{
				File.Copy(inputGlb, outputGlb, overwrite: true);
				return false;
			}
			_ = new FileInfo(inputGlb).Length;
			_ = new FileInfo(outputGlb).Length;
			return true;
		}
		catch (Exception)
		{
			try
			{
				File.Copy(inputGlb, outputGlb, overwrite: true);
			}
			catch
			{
			}
			return false;
		}
	}

	private static string? Discover()
	{
		return null;
	}
}
