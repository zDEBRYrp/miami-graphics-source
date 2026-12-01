using System;
using System.IO;

namespace MiamiGraphics.Core.Injector;

public static class UpdateRpfLimits
{
	public const long MeasuredOkBytes = 2359296000L;

	public const long WarnBytes = 3670016000L;

	public const long FormatLimitBytes = 4294967296L;

	public const long MeasuredDeadBytes = 5379194880L;

	public const long AppendMarginBytes = 16777216L;

	public static bool FitsAppended(long currentLength, long addBytes)
	{
		return currentLength + addBytes + 16777216 <= 4294967296L;
	}

	public static bool IsUpdateRpf(string path)
	{
		return Path.GetFileName(path).Equals("update.rpf", StringComparison.OrdinalIgnoreCase);
	}

	public static string Describe(string updateRpfPath)
	{
		long length;
		try
		{
			FileInfo fileInfo = new FileInfo(updateRpfPath);
			if (!fileInfo.Exists)
			{
				return "";
			}
			length = fileInfo.Length;
		}
		catch
		{
			return "";
		}
		string text = $"update.rpf: {length / 1048576:N0} МБ";
		if (length > 4294967296L)
		{
			return text + " - БОЛЬШЕ 4 ГиБ, ПРЕДЕЛА RPF7: записи за пределом игра читает мусором (ERR_GAMECONFIG_1 / зависание на «Запуск игры»), нужна пересборка без чего-то крупного";
		}
		if (length >= 3670016000u)
		{
			return text + $" - выше порога предупреждения ({3500L:N0} МБ); " + $"предел формата {4096L:N0} МБ";
		}
		return text;
	}
}
