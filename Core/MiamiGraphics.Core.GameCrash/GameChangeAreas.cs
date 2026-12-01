using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.GameCrash;

public static class GameChangeAreas
{
	private static readonly (Regex Pattern, string Area)[] Table = new (Regex, string)[13]
	{
		(R("^(?:backup|rollback|hotSwap|factoryReset|launcherUninstall|setGtaPath|clearGtaPath|admin(?:Queue|Restore))"), ""),
		(R("^(?:redux|svoyRedux|coreRedux|graphicsMod)"), "redux"),
		(R("^(?:armor|donorArmor)"), "armor"),
		(R("^(?:minimap|bigMap|pauseMap)"), "minimap"),
		(R("^(?:reticle|crosshair)"), "reticle"),
		(R("^(?:mapping|arena|billboard|casino|place|captZones|matka|climb|zalaz|flag|gasStation|atm)"), "mapping"),
		(R("^(?:gunSound|hitSound|sound|ambient|siren)"), "sounds"),
		(R("^(?:fx|tracer|fire|killFx|hitFx|screenHit|prostrel)"), "effects"),
		(R("^(?:gun|weapon|gunpack|gunsmith)"), "guns"),
		(R("^(?:clothing|hair|tattoo|donorPatch|hnt)"), "clothing"),
		(R("^(?:trees|vegetation|roads|customRoads|timecycle|sky|water|lamp|weather)"), "world"),
		(R("^(?:font|gameFont)"), "fonts"),
		(R("^other"), "other")
	};

	private static readonly Regex RemovalWord = R("(?:Uninstall|Restore|Remove|Clear|Reset|Rollback|Vanilla|Disable|Delete)");

	private static Regex R(string p)
	{
		return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
	}

	public static string Of(string? command)
	{
		if (string.IsNullOrWhiteSpace(command))
		{
			return "";
		}
		(Regex, string)[] table = Table;
		for (int i = 0; i < table.Length; i++)
		{
			var (regex, result) = table[i];
			if (regex.IsMatch(command))
			{
				return result;
			}
		}
		return "other";
	}

	public static bool IsRemoval(string? command)
	{
		if (!string.IsNullOrEmpty(command))
		{
			return RemovalWord.IsMatch(command);
		}
		return false;
	}
}
