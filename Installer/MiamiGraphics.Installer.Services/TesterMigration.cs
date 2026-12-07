namespace MiamiGraphics.Installer.Services;

internal static class TesterMigration
{
	private const string LegacyInstallDir = "Miami Graphics";

	private const string LegacyDataDir = "MiamiGraphics";

	private const string LegacyUninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MiamiGraphics";

	private const string LegacyMachineKey = "SOFTWARE\\MiamiGraphics";

	private const string LegacyExeName = "Miami Graphics";

	private const string LegacyTaskName = "MiamiGraphicsAgent";

	public static void RunIfNeeded(string newInstallRoot)
	{
	}
}
