namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WorldCoreShadowSwitch
{
	public const string Env = "MG_CORE_WORLD";

	public static string OpEnv(string op)
	{
		switch (op)
		{
		case "world.places.set":
			return "MG_CORE_PLACES";
		case "world.props.set":
			return "MG_CORE_PROPS";
		case "world.lamps.set":
			return "MG_CORE_LAMPS";
		case "world.arena.set":
		case "world.arena.restore":
			return "MG_CORE_ARENA";
		case "world.patch_targets":
			return "MG_CORE_PATCH_TARGETS";
		case "world.redux_place.set":
			return "MG_CORE_REDUXPLACE";
		case "world.schedule.set":
			return "MG_CORE_SCHEDULE";
		case "world.climbs.set":
		case "world.climbs.build":
			return "MG_CORE_CLIMBS";
		case "world.zones.green":
		case "world.zones.matka":
			return "MG_CORE_ZONES";
		case "world.gps.files":
			return "MG_CORE_GPS";
		case "world.gps.routes.apply":
		case "world.gps.routes.remove":
		case "world.gps.routes.restore_vanilla":
			return "MG_CORE_GPS_ROUTES";
		case "world.bigmap.remove":
		case "world.bigmap.apply":
			return "MG_CORE_BIGMAP";
		default:
			return "MG_CORE_WORLD";
		}
	}

	public static string? DisabledReason(string op)
	{
		if (ShadowEnv.CoreOff)
		{
			return "world.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_WORLD"))
		{
			return "world.switch.env";
		}
		if (ShadowEnv.Off(OpEnv(op)))
		{
			return "world.switch.env_op";
		}
		if (!CoreReduxSettings.WorldShadow)
		{
			return "world.switch.setting";
		}
		return null;
	}
}
