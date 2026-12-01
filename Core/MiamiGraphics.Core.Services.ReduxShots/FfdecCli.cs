using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.ReduxShots;

public sealed class FfdecCli
{
	private static readonly string[] JvmOpts = new string[4] { "-Xms32m", "-Xmx2g", "-XX:+UseSerialGC", "-XX:TieredStopAtLevel=1" };

	public string Java { get; }

	public string Jar { get; }

	public FfdecCli(string java, string jar)
	{
		Java = java;
		Jar = jar;
	}

	public string Run(params string[] args)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(AnsiPath.ForExe(Java))
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		string[] jvmOpts = JvmOpts;
		foreach (string item in jvmOpts)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		processStartInfo.ArgumentList.Add("-jar");
		processStartInfo.ArgumentList.Add(AnsiPath.ForArg(Jar));
		jvmOpts = args;
		foreach (string arg in jvmOpts)
		{
			processStartInfo.ArgumentList.Add(AnsiPath.ForArg(arg));
		}
		JavaLaunch.Apply(processStartInfo);
		using Process process = Process.Start(processStartInfo) ?? throw new InvalidOperationException("FFDec не запустился");
		JavaLaunch.Started(processStartInfo, process, "/_/MiamiGraphics.Core/Services/ReduxShots/FfdecCli.cs", "Run");
		Task<string> task = process.StandardError.ReadToEndAsync();
		string text = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		string result = task.Result;
		if (process.ExitCode != 0)
		{
			throw new InvalidOperationException($"FFDec {string.Join(' ', args.Take(2))}: код {process.ExitCode}\n{Tail(text)}\n{Tail(result)}");
		}
		return text;
	}

	private static string Tail(string s)
	{
		if (s.Length > 600)
		{
			int length = s.Length;
			int num = length - 600;
			return s.Substring(num, length - num);
		}
		return s;
	}
}
