using System;
using System.IO;

namespace MiamiGraphics.Shell.Services;

internal static class PartnerPrefs
{
	private static readonly object Gate = new object();

	private static bool? _hidden;

	private static string FlagPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "partner_off.flag");

	public static bool NovaHidden
	{
		get
		{
			lock (Gate)
			{
				bool? hidden = _hidden;
				if (hidden.HasValue)
				{
					return hidden == true;
				}
				try
				{
					_hidden = File.Exists(FlagPath);
				}
				catch
				{
					_hidden = false;
				}
				return _hidden.Value;
			}
		}
	}

	public static event Action<bool>? Changed;

	public static void SetNovaHidden(bool hidden)
	{
		lock (Gate)
		{
			string flagPath = FlagPath;
			if (hidden)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(flagPath));
				File.WriteAllText(flagPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
			}
			else if (File.Exists(flagPath))
			{
				File.Delete(flagPath);
			}
			_hidden = hidden;
		}
		SessionLog.Info("partner", hidden ? "partner hidden" : "partner shown");
		try
		{
			Changed?.Invoke(hidden);
		}
		catch (Exception ex)
		{
			SessionLog.Warn("partner", "Changed handler failed: " + ex.Message);
		}
	}

	public static string PageScript(bool hidden)
	{
		return "window.__mgNovaHidden=" + (hidden ? "true" : "false") + ";";
	}
}
