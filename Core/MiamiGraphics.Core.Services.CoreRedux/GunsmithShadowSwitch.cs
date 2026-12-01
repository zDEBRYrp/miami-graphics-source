namespace MiamiGraphics.Core.Services.CoreRedux;

public static class GunsmithShadowSwitch
{
	public const string Env = "MG_CORE_GUNSMITH";

	public const string MetaEnv = "MG_CORE_GUNSMITH_META";

	public const string ExtrudeEnv = "MG_CORE_GUNSMITH_EXTRUDE";

	public const string ShrinkEnv = "MG_CORE_GUNSMITH_SHRINK";

	public const string ReconcileEnv = "MG_CORE_GUNSMITH_RECONCILE";

	public static string? DisabledReason(string op)
	{
		if (ShadowEnv.CoreOff)
		{
			return "gunsmith.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_GUNSMITH"))
		{
			return "gunsmith.switch.env";
		}
		string envName;
		switch (op)
		{
		case "gunsmith.extrude":
			envName = "MG_CORE_GUNSMITH_EXTRUDE";
			break;
		case "gunsmith.shrink_rpf":
		case "gunsmith.prepare":
			envName = "MG_CORE_GUNSMITH_SHRINK";
			break;
		case "gunsmith.reconcile":
			envName = "MG_CORE_GUNSMITH_RECONCILE";
			break;
		default:
			envName = "MG_CORE_GUNSMITH_META";
			break;
		}
		if (ShadowEnv.Off(envName))
		{
			return "gunsmith.switch.env_sub";
		}
		if (!CoreReduxSettings.GunsmithShadow)
		{
			return "gunsmith.switch.setting";
		}
		return null;
	}
}
