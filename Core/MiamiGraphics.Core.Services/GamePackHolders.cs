using System.Diagnostics;

namespace MiamiGraphics.Core.Services;

public static class GamePackHolders
{
	public static readonly string[] Processes = new string[2] { "GTA5", "GTA5_Enhanced" };

	public static bool GameRunning()
	{
		string[] processes = Processes;
		foreach (string processName in processes)
		{
			try
			{
				Process[] processesByName = Process.GetProcessesByName(processName);
				Process[] array = processesByName;
				for (int j = 0; j < array.Length; j++)
				{
					array[j].Dispose();
				}
				if (processesByName.Length != 0)
				{
					return true;
				}
			}
			catch
			{
			}
		}
		return false;
	}
}
