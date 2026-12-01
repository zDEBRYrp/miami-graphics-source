namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ModelCoreShadowSwitch
{
	public const string Env = "MG_CORE_MODEL";

	public static string OpEnv(string op)
	{
		return op switch
		{
			"model.glb" => "MG_CORE_MODEL_GLB", 
			"model.cover" => "MG_CORE_MODEL_COVER", 
			"model.scale" => "MG_CORE_MODEL_SCALE", 
			_ => "MG_CORE_MODEL", 
		};
	}

	public static string? DisabledReason(string op)
	{
		if (ShadowEnv.CoreOff)
		{
			return "model.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_MODEL"))
		{
			return "model.switch.env";
		}
		if (ShadowEnv.Off(OpEnv(op)))
		{
			return "model.switch.env_op";
		}
		if (!CoreReduxSettings.ModelShadow)
		{
			return "model.switch.setting";
		}
		return null;
	}
}
