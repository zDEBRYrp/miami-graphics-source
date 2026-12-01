using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using ImageMagick.Configuration;

namespace MiamiGraphics.Core.System;

public static class MagickSecurity
{
	internal const string AllowedCoders = "PNG,PNG8,PNG24,PNG32,PNG48,PNG64,PNG00,JPEG,JPG,JPE,PJPEG,GIF,GIF87,WEBP,BMP,BMP2,BMP3,DDS,DXT1,DXT3,DXT5,BGR,BGRA,BGRO,RGB,RGBA,RGBO,GRAY,GRAYA,XC,CANVAS,GRADIENT,RADIAL-GRADIENT";

	private const long MaxWidth = 32768L;

	private const long MaxHeight = 32768L;

	private const long MaxAreaPixels = 268435456L;

	private const long MaxMemoryBytes = 8589934592L;

	private const long MaxDiskBytes = 17179869184L;

	private const long MaxListLength = 4096L;

	private const long MaxProfileBytes = 16777216L;

	private const long MaxThreads = 2L;

	private const string DeniedModules = "MSL,MVG,PS,PS2,PS3,EPT,PDF,XPS,PCL,SVG,TXT,URL,LABEL,CAPTION,PANGO,EPHEMERAL,SHOW,X";

	private const string PolicyXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<policymap>\n  <policy domain=\"delegate\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"filter\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"path\" rights=\"none\" pattern=\"@*\" />\n  <policy domain=\"module\" rights=\"none\" pattern=\"{MSL,MVG,PS,PS2,PS3,EPT,PDF,XPS,PCL,SVG,TXT,URL,LABEL,CAPTION,PANGO,EPHEMERAL,SHOW,X}\" />\n  <policy domain=\"coder\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"coder\" rights=\"read | write\" pattern=\"{PNG,PNG8,PNG24,PNG32,PNG48,PNG64,PNG00,JPEG,JPG,JPE,PJPEG,GIF,GIF87,WEBP,BMP,BMP2,BMP3,DDS,DXT1,DXT3,DXT5,BGR,BGRA,BGRO,RGB,RGBA,RGBO,GRAY,GRAYA,XC,CANVAS,GRADIENT,RADIAL-GRADIENT}\" />\n</policymap>\n";

	private const string EmptyDelegatesXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<delegatemap>\n</delegatemap>\n";

	private static int _started;

	public static bool PolicyApplied { get; private set; }

	public static bool LimitsApplied { get; private set; }

	[ModuleInitializer]
	internal static void OnModuleLoad()
	{
		EnsureInitialized();
	}

	public static void EnsureInitialized()
	{
		if (Interlocked.Exchange(ref _started, 1) != 0)
		{
			return;
		}
		ApplyPolicy();
		ApplyLimits();
		if (!PolicyApplied)
		{
			return;
		}
		try
		{
			Task.Run((Action)SelfCheck);
		}
		catch
		{
		}
	}

	private static void SelfCheck()
	{
		try
		{
			using (new MagickImage(Encoding.ASCII.GetBytes("viewbox 0 0 1 1\n"), new MagickReadSettings
			{
				Format = MagickFormat.Mvg
			}))
			{
			}
			PolicyApplied = false;
			Log("ВНИМАНИЕ: проверка политики - MVG прочитался, запрет кодеров НЕ действует (policy.xml переопределён из другой папки поиска?)");
		}
		catch (MagickPolicyErrorException)
		{
			Log("проверка политики: запрет кодеров действует");
		}
		catch (Exception ex2)
		{
			Log("проверка политики: " + ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	private static void ApplyPolicy()
	{
		try
		{
			IConfigurationFiles configurationFiles = ConfigurationFiles.Default;
			configurationFiles.Policy.Data = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<policymap>\n  <policy domain=\"delegate\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"filter\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"path\" rights=\"none\" pattern=\"@*\" />\n  <policy domain=\"module\" rights=\"none\" pattern=\"{MSL,MVG,PS,PS2,PS3,EPT,PDF,XPS,PCL,SVG,TXT,URL,LABEL,CAPTION,PANGO,EPHEMERAL,SHOW,X}\" />\n  <policy domain=\"coder\" rights=\"none\" pattern=\"*\" />\n  <policy domain=\"coder\" rights=\"read | write\" pattern=\"{PNG,PNG8,PNG24,PNG32,PNG48,PNG64,PNG00,JPEG,JPG,JPE,PJPEG,GIF,GIF87,WEBP,BMP,BMP2,BMP3,DDS,DXT1,DXT3,DXT5,BGR,BGRA,BGRO,RGB,RGBA,RGBO,GRAY,GRAYA,XC,CANVAS,GRADIENT,RADIAL-GRADIENT}\" />\n</policymap>\n";
			configurationFiles.Delegates.Data = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<delegatemap>\n</delegatemap>\n";
			string text = ConfigDirectory();
			if (text != null)
			{
				try
				{
					MagickNET.Initialize(configurationFiles, text);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
					Log($"папка {text} не записалась ({ex.Message}) - пишу во временную");
					text = null;
				}
			}
			if (text == null)
			{
				MagickNET.Initialize(configurationFiles);
			}
			PolicyApplied = true;
			Log($"политика применена (кодеры: {"PNG,PNG8,PNG24,PNG32,PNG48,PNG64,PNG00,JPEG,JPG,JPE,PJPEG,GIF,GIF87,WEBP,BMP,BMP2,BMP3,DDS,DXT1,DXT3,DXT5,BGR,BGRA,BGRO,RGB,RGBA,RGBO,GRAY,GRAYA,XC,CANVAS,GRADIENT,RADIAL-GRADIENT"}; делегаты запрещены; папка: {text ?? "temp"})");
		}
		catch (Exception ex2)
		{
			Log("политику применить не вышло - " + ex2.GetType().Name + ": " + ex2.Message);
		}
	}

	private static void ApplyLimits()
	{
		try
		{
			ResourceLimits.Width = 32768uL;
			ResourceLimits.Height = 32768uL;
			if (ResourceLimits.Area > 268435456)
			{
				ResourceLimits.Area = 268435456uL;
			}
			if (ResourceLimits.Memory > 8589934592L)
			{
				ResourceLimits.Memory = 8589934592uL;
			}
			if (ResourceLimits.Disk > 17179869184L)
			{
				ResourceLimits.Disk = 17179869184uL;
			}
			if (ResourceLimits.ListLength > 4096)
			{
				ResourceLimits.ListLength = 4096uL;
			}
			if (ResourceLimits.MaxProfileSize > 16777216)
			{
				ResourceLimits.MaxProfileSize = 16777216uL;
			}
			if (ResourceLimits.Thread > 2)
			{
				ResourceLimits.Thread = 2uL;
			}
			LimitsApplied = true;
		}
		catch (Exception ex)
		{
			Log("потолки ResourceLimits не выставлены - " + ex.GetType().Name + ": " + ex.Message);
		}
	}

	private static string? ConfigDirectory()
	{
		try
		{
			string text = Path.Combine(AppContext.BaseDirectory, "magick-config");
			Directory.CreateDirectory(text);
			string path = Path.Combine(text, ".probe");
			File.WriteAllText(path, "");
			File.Delete(path);
			return text;
		}
		catch
		{
			return null;
		}
	}

	private static void Log(string message)
	{
		FeatureLog.Write("magick", message);
	}
}
