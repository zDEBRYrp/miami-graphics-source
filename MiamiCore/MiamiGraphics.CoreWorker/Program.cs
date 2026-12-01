using System;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using MiamiGraphics.Core.Native;

namespace MiamiGraphics.CoreWorker;

internal static class Program
{
	private const uint SemFailCriticalErrors = 1u;

	private const uint SemNoGpFaultErrorBox = 2u;

	private const uint SemNoOpenFileErrorBox = 32768u;

	[DllImport("kernel32.dll")]
	private static extern uint SetErrorMode(uint mode);

	private static int Main(string[] args)
	{
		string text = null;
		string text2 = null;
		int result = 0;
		bool fake = false;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
			case "--in":
				if (i + 1 < args.Length)
				{
					text = args[++i];
				}
				break;
			case "--out":
				if (i + 1 < args.Length)
				{
					text2 = args[++i];
				}
				break;
			case "--parent":
				if (i + 1 < args.Length)
				{
					int.TryParse(args[++i], out result);
				}
				break;
			case "--fake-core":
				fake = true;
				break;
			}
		}
		if (text == null || text2 == null)
		{
			Console.Error.WriteLine("MiamiCore: исполнитель ядра Miami Graphics запускается только лаунчером");
			return 2;
		}
		SetErrorMode(32771u);
		if (result > 0)
		{
			WatchParent(result);
		}
		using AnonymousPipeClientStream input = new AnonymousPipeClientStream(PipeDirection.In, text);
		using AnonymousPipeClientStream output = new AnonymousPipeClientStream(PipeDirection.Out, text2);
		return new WorkerServer(new MgCoreWire(input, output), fake).Run();
	}

	private static void WatchParent(int pid)
	{
		Process parent;
		try
		{
			parent = Process.GetProcessById(pid);
		}
		catch
		{
			Environment.Exit(3);
			return;
		}
		Thread thread = new Thread(() =>
		{
			try
			{
				parent.WaitForExit();
			}
			catch
			{
			}
			Environment.Exit(3);
		});
		thread.IsBackground = true;
		thread.Name = "MiamiCore parent";
		thread.Start();
	}
}
