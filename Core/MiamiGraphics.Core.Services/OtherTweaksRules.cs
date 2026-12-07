using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.AmbientSounds;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services;

internal static class OtherTweaksRules
{
	private enum BuryKind : byte
	{
		ZoneActivation,
		ZonePositioning,
		Rule,
		Emitter
	}

	private readonly record struct BuryField(uint Name, BuryKind Kind, int Offset);

	internal readonly record struct ExplShake(uint Name, float Power)
	{
		public bool Shakes
		{
			get
			{
				if (Name != 0)
				{
					return Power > 0f;
				}
				return false;
			}
		}
	}

	private readonly record struct PsoExplTag(string Name, int NameAt, int ShakeAt);

	private sealed record WeatherFx(HashSet<string> Rain, HashSet<string> Other, List<(string Type, string Tag, string Value)> Refs)
	{
		public bool IsRain(string? value)
		{
			string text = value?.Trim();
			if (string.IsNullOrEmpty(text) || text == "-")
			{
				return false;
			}
			if (Rain.Contains(text) || VanillaRainFx.Contains(text))
			{
				return true;
			}
			if (!Other.Contains(text))
			{
				return text.Contains("RAIN", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		public bool HasType(string name)
		{
			return Refs.Any(((string Type, string Tag, string Value) r) => string.Equals(r.Type, name, StringComparison.OrdinalIgnoreCase));
		}
	}

	public const string PedDamageYtdPath = "x64/textures/peddamagedecals.ytd";

	public const string DecalsDatPath = "common/data/effects/decals.dat";

	internal static readonly string[] PedDamageTextures = new string[11]
	{
		"pd_blood_mist_splatter", "pd_blushing", "pd_bullet_armour", "pd_cs_flushes", "pd_dirt_sheet", "pd_herpes", "pd_herpes_n", "pd_scars_bruise_damage", "pd_scars_bruise_damage_n", "pd_soak_splat",
		"pd_wound_sheet"
	};

	private static readonly string[] PedBloodTextures = new string[3] { "pd_soak_splat", "pd_wound_sheet", "pd_blood_mist_splatter" };

	internal static readonly IReadOnlySet<int> BloodDecalIds = new HashSet<int>
	{
		1010, 1015, 1017, 1110, 2040, 2140, 3060, 3100, 13100, 9001,
		9006, 9051, 9056
	};

	internal const string NoBloodMark = "#mg_noblood ";

	private const int BlankChannelMax = 4;

	internal static readonly (uint Sound, short Volume)[] CollisionSounds = new (uint, short)[431]
	{
		(736933u, -600),
		(2552691u, 0),
		(8924836u, 0),
		(17476249u, 0),
		(23914162u, -400),
		(37906681u, -1200),
		(44476064u, 0),
		(55688745u, -600),
		(87725161u, 0),
		(102693323u, 0),
		(103620884u, 0),
		(115371565u, 0),
		(119718513u, 0),
		(130395668u, -600),
		(150907161u, -400),
		(151815864u, -400),
		(152542086u, 0),
		(163396022u, -500),
		(181978173u, -1000),
		(192303092u, -600),
		(196635386u, -300),
		(199544794u, 0),
		(207118096u, 0),
		(209386632u, 0),
		(219302412u, 0),
		(223673323u, -500),
		(245248109u, -300),
		(245514802u, 0),
		(246406544u, -500),
		(284586084u, 0),
		(294856934u, -700),
		(300130636u, -300),
		(316513706u, 0),
		(319957393u, -2500),
		(338577116u, 0),
		(345617989u, 0),
		(352695096u, -500),
		(357903519u, -700),
		(361259929u, 0),
		(378138260u, 0),
		(387740229u, -600),
		(388643589u, 0),
		(413351766u, 0),
		(458150633u, -400),
		(460859509u, -300),
		(484957177u, 0),
		(518018188u, -500),
		(539470240u, 0),
		(555729200u, 0),
		(564376606u, 0),
		(566549476u, -300),
		(598961255u, 0),
		(608898035u, 0),
		(616377268u, 0),
		(637338192u, 0),
		(664112361u, -700),
		(694455320u, 0),
		(695677091u, -300),
		(706009601u, -500),
		(716644975u, 0),
		(732040810u, 0),
		(775156894u, 0),
		(778077561u, -700),
		(780366390u, 0),
		(785321094u, 0),
		(787821811u, 0),
		(793566229u, 0),
		(795760657u, 0),
		(802157944u, 0),
		(804792058u, -400),
		(811624613u, -500),
		(814897397u, 0),
		(828785535u, -500),
		(833148774u, 0),
		(836988860u, -200),
		(845471548u, 0),
		(845731935u, -600),
		(850550060u, 0),
		(875181341u, 0),
		(888388612u, -700),
		(889416830u, 0),
		(892150590u, -1200),
		(908117422u, -500),
		(918767253u, 0),
		(925696470u, 0),
		(926477848u, -350),
		(931155503u, 0),
		(932289862u, 0),
		(935454093u, 0),
		(954515624u, 0),
		(971246610u, 0),
		(974229181u, -1000),
		(981525498u, -400),
		(1002202858u, -1000),
		(1002491127u, -300),
		(1014863864u, 0),
		(1024485886u, 0),
		(1028085437u, 0),
		(1032548098u, 0),
		(1042470822u, -600),
		(1044456778u, 0),
		(1048663159u, 0),
		(1048957245u, 0),
		(1052635574u, -200),
		(1060401066u, 0),
		(1067262005u, 0),
		(1076716232u, 0),
		(1081496967u, 0),
		(1089605755u, 0),
		(1091913917u, 0),
		(1101609945u, 0),
		(1134116759u, 0),
		(1135557505u, 0),
		(1141892710u, -500),
		(1153660717u, -600),
		(1155367879u, 0),
		(1161526728u, 0),
		(1166062504u, 0),
		(1173585353u, 0),
		(1175249504u, 0),
		(1182874123u, -400),
		(1187251850u, 0),
		(1194149157u, 0),
		(1194281500u, 0),
		(1197766102u, -700),
		(1205347707u, 0),
		(1213279309u, -500),
		(1214434301u, -300),
		(1222491629u, -200),
		(1223885768u, 0),
		(1225582531u, 0),
		(1234591314u, 0),
		(1253910509u, -200),
		(1255853349u, 0),
		(1257053740u, 0),
		(1285933403u, 0),
		(1290289568u, 0),
		(1307536588u, 0),
		(1319387189u, 0),
		(1321833580u, -200),
		(1334378989u, 0),
		(1353382543u, 0),
		(1369508654u, -600),
		(1383862180u, 0),
		(1385812574u, -400),
		(1389323337u, -900),
		(1393084760u, -1000),
		(1412931735u, 0),
		(1413648664u, 0),
		(1419421922u, 0),
		(1420722768u, -1600),
		(1440646137u, 0),
		(1441178864u, -400),
		(1454612716u, -600),
		(1464744610u, 0),
		(1467200957u, -600),
		(1471225481u, -700),
		(1474477165u, -400),
		(1492856634u, -300),
		(1504449923u, 0),
		(1504667354u, -2200),
		(1505377132u, 0),
		(1514465654u, -300),
		(1531135870u, 0),
		(1540038025u, 0),
		(1561720950u, 0),
		(1563227317u, 0),
		(1565438713u, -300),
		(1567886407u, 0),
		(1570088458u, 0),
		(1581947961u, -200),
		(1601319923u, 0),
		(1601445843u, -300),
		(1602842386u, -300),
		(1604303156u, 0),
		(1655959549u, -600),
		(1659803815u, -100),
		(1676507885u, 0),
		(1676876594u, 0),
		(1682320038u, -500),
		(1685812541u, 0),
		(1698637171u, 0),
		(1721325438u, 0),
		(1732205015u, 0),
		(1750670644u, -300),
		(1767798824u, -200),
		(1792080433u, 0),
		(1798952375u, -800),
		(1805251445u, 0),
		(1815121384u, -500),
		(1822542381u, 0),
		(1844234041u, 0),
		(1846112202u, 0),
		(1853518869u, 0),
		(1866329448u, 0),
		(1871801950u, -200),
		(1877997495u, 0),
		(1885117129u, 0),
		(1889770879u, 300),
		(1914789059u, -300),
		(1942726047u, -100),
		(1955171331u, 0),
		(1965026551u, 0),
		(1966264302u, -300),
		(1970739857u, -300),
		(1983283771u, 0),
		(1996942573u, 0),
		(2035029038u, -300),
		(2037651675u, 0),
		(2039398909u, 0),
		(2051398847u, 0),
		(2058121087u, 0),
		(2066315802u, 0),
		(2067178893u, 0),
		(2073905522u, 0),
		(2084220102u, 0),
		(2090473391u, -600),
		(2094183457u, 0),
		(2094378482u, 0),
		(2094716836u, 0),
		(2095100751u, 0),
		(2099812227u, 0),
		(2138482463u, 0),
		(2150697575u, 0),
		(2154938112u, -500),
		(2171680476u, -700),
		(2178576121u, 0),
		(2180794759u, -400),
		(2183736907u, -300),
		(2189617321u, 0),
		(2223726397u, -1200),
		(2227151834u, 0),
		(2229870937u, -900),
		(2230300822u, 0),
		(2242593459u, 0),
		(2255720324u, 0),
		(2263365063u, -400),
		(2267631752u, -300),
		(2276951796u, 0),
		(2279055862u, -500),
		(2295451532u, -100),
		(2301119732u, 0),
		(2312080968u, 0),
		(2319506604u, 0),
		(2347985540u, 0),
		(2348785188u, 0),
		(2351787632u, 0),
		(2354894064u, 0),
		(2362496425u, -300),
		(2366348070u, 0),
		(2374237473u, 0),
		(2377792086u, -1400),
		(2380885159u, -500),
		(2382628836u, 0),
		(2392324854u, -600),
		(2407340317u, 0),
		(2413708774u, -500),
		(2422159525u, 0),
		(2438948589u, 0),
		(2452076647u, -500),
		(2495041549u, 0),
		(2496387047u, 0),
		(2498233457u, -300),
		(2507567229u, 0),
		(2509236618u, 0),
		(2530798282u, -300),
		(2551346505u, 0),
		(2593406419u, -800),
		(2614800313u, 0),
		(2625209015u, 0),
		(2625379089u, -300),
		(2649902038u, -300),
		(2661140303u, -200),
		(2668836194u, 0),
		(2686310670u, 0),
		(2695436154u, -500),
		(2719833748u, 0),
		(2725866638u, 0),
		(2742348894u, 0),
		(2742508610u, 0),
		(2744469446u, 0),
		(2750545033u, 0),
		(2757844392u, 0),
		(2797098121u, 0),
		(2812977011u, 0),
		(2817552799u, 0),
		(2827217111u, 0),
		(2831609449u, -500),
		(2838351670u, -400),
		(2845232371u, 0),
		(2849772156u, 0),
		(2853182400u, -500),
		(2856052350u, 0),
		(2882585906u, 0),
		(2886830809u, -600),
		(2894056055u, 0),
		(2897545244u, -800),
		(2898517428u, 0),
		(2902045877u, -600),
		(2904621137u, -500),
		(2933907334u, 0),
		(2944114894u, 0),
		(2945911752u, 0),
		(2951549821u, 0),
		(2953496562u, 0),
		(2974144688u, -600),
		(3013019398u, -300),
		(3021721102u, -1600),
		(3023645896u, 0),
		(3030778987u, 0),
		(3042343958u, 500),
		(3056903769u, 0),
		(3076607626u, 0),
		(3093647273u, 0),
		(3111527700u, -400),
		(3112564486u, -600),
		(3120510211u, 0),
		(3120596059u, 0),
		(3128025906u, 0),
		(3135410862u, -500),
		(3142173025u, -400),
		(3167252624u, 0),
		(3184251336u, -500),
		(3188795903u, -400),
		(3189634349u, 0),
		(3190025679u, 0),
		(3191314385u, 0),
		(3193224112u, 0),
		(3195303105u, 0),
		(3206334465u, 0),
		(3215131125u, 0),
		(3221039377u, -200),
		(3229209755u, 0),
		(3244859888u, 0),
		(3257720587u, 0),
		(3259420276u, -400),
		(3263892434u, -300),
		(3271280941u, -600),
		(3275302724u, 0),
		(3306349294u, -500),
		(3322773948u, 0),
		(3333484567u, -1200),
		(3343050121u, 0),
		(3349708957u, -500),
		(3360806179u, 0),
		(3375196996u, -800),
		(3379929785u, 0),
		(3381753917u, 0),
		(3388496819u, 0),
		(3404284518u, 0),
		(3422986099u, 0),
		(3434849962u, -600),
		(3449442438u, 0),
		(3450124082u, -350),
		(3451269183u, -200),
		(3482669593u, -500),
		(3503405018u, 0),
		(3518714300u, 0),
		(3533368255u, -500),
		(3543260130u, 0),
		(3553855538u, 0),
		(3556781510u, 0),
		(3570681199u, -600),
		(3576797127u, -400),
		(3588872193u, 0),
		(3589459169u, -500),
		(3596221974u, 0),
		(3603229358u, -700),
		(3604383844u, -700),
		(3608442439u, -400),
		(3613375224u, 0),
		(3624022933u, -200),
		(3625977625u, -100),
		(3638882352u, 0),
		(3660878251u, 0),
		(3684318874u, -300),
		(3691881153u, -1200),
		(3694159256u, -500),
		(3702501437u, 400),
		(3712067053u, -100),
		(3718275812u, 0),
		(3766555541u, -500),
		(3768939300u, 0),
		(3770047404u, 0),
		(3777235297u, -400),
		(3812097168u, -400),
		(3826493665u, 0),
		(3870703594u, 0),
		(3876691267u, -300),
		(3877168295u, 400),
		(3902132877u, 0),
		(3908127197u, 0),
		(3931067652u, 0),
		(3953561727u, 0),
		(3963209884u, 0),
		(3984534245u, 0),
		(3990961407u, 0),
		(4000437630u, 0),
		(4011678561u, -300),
		(4019080500u, -800),
		(4036768970u, 0),
		(4060721631u, 0),
		(4084294559u, 0),
		(4085213798u, 0),
		(4088176037u, 0),
		(4096157503u, 0),
		(4096748151u, 0),
		(4104401012u, 0),
		(4105168173u, -300),
		(4108783560u, -600),
		(4118789796u, 0),
		(4120840616u, 0),
		(4123394800u, -700),
		(4125128688u, -100),
		(4158452077u, 0),
		(4163780140u, -100),
		(4167941050u, -300),
		(4176585606u, 0),
		(4176649531u, -2900),
		(4177283423u, 0),
		(4188950675u, 0),
		(4201811210u, -1000),
		(4205237477u, 0),
		(4215940246u, 0),
		(4221276330u, 0),
		(4242827372u, -600),
		(4245554786u, 0),
		(4250297986u, -300),
		(4258790007u, 0),
		(4264011693u, -100),
		(4275760654u, -400)
	};

	private static readonly Dictionary<uint, short> CollisionSoundVanilla = CollisionSounds.ToDictionary(((uint Sound, short Volume) s) => s.Sound, ((uint Sound, short Volume) s) => s.Volume);

	private const int CollisionSoundQuietDelta = -450;

	private const int WheelFxCols = 42;

	private const string WheelDrySection = "VEHFX_INFO_START";

	private static readonly int[] WheelNumOff = new int[8] { 11, 12, 16, 17, 22, 23, 24, 25 };

	private static readonly int[] WheelFxOff = new int[10] { 13, 14, 15, 18, 19, 20, 21, 26, 27, 28 };

	private static readonly HashSet<string> WheelHardSurfaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"CONCRETE", "CONCRETE_DUSTY", "TARMAC", "TARMAC_BRITTLE", "STONE", "BRICK", "MARBLE", "PAVING", "SANDSTONE", "SANDSTONE_BRITTLE",
		"METAL", "WOOD", "WOOD_DUSTY", "WOOD_SPLINTER", "CERAMIC", "PLASTIC", "PLASTIC_HOLLOW", "RUBBER", "LINOLEUM", "PLASTER_BRITTLE",
		"CARDBOARD", "GLASS", "GLASS_BULLETPROOF", "CAR_METAL", "CAR_PLASTIC", "CAR_GLASS"
	};

	private static readonly int[] WheelFxColumns = (from c in WheelNumOff.Concat(WheelFxOff)
		orderby c
		select c).ToArray();

	private static readonly Regex LightningOn = new Regex("(<Lightning\\s+value\\s*=\\s*)([\"'])\\s*(?:true|1)\\s*\\2", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex LightningAny = new Regex("(<Lightning\\s+value\\s*=\\s*)([\"'])[^\"']*\\2", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex WeatherItem = new Regex("<Item\\b[^>]*>.*?</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex ItemName = new Regex("<Name>\\s*([^<]*?)\\s*</Name>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const uint WeatherThunderCategory = 1377523001u;

	private static readonly uint[] ThunderSoundCategories = new uint[1] { 1377523001u };

	public const int DayKey = 5;

	public const int NightKey = 0;

	public const double DayHour = 12.0;

	public const double NightHour = 0.0;

	public const string CloudKeyframesPath = "common/data/cloudkeyframes.xml";

	private static readonly Regex TcRow = new Regex("^(?<pre>\\s*<(?<var>[a-z0-9_]+)>)(?<vals>[^<]*)(?<post></\\k<var>>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex NumToken = new Regex("[-+]?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?", RegexOptions.CultureInvariant);

	private static readonly Regex KeyEntryData = new Regex("(<keyEntryData\\b[^>]*>)([^<]*)(</keyEntryData>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex TimeCycleFilename = new Regex("<TimeCycleFilename\\b[^>]*>\\s*([^<]*?)\\s*</TimeCycleFilename>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex XmlComment = new Regex("<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	public static readonly string[] NightZeroVars = new string[1] { "sky_sun_hdr" };

	public static readonly IReadOnlyList<(string Id, int Alpha)> WaterLevels = new (string, int)[3]
	{
		("light", 16),
		("clear", 8),
		("crystal", 3)
	};

	public const string WaterDefaultLevel = "clear";

	private static readonly Regex WaterAlphaAttr = new Regex("(<a[1-4]\\s+value\\s*=\\s*)([\"'])\\s*([^\"']*?)\\s*\\2", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex WaterQuadKey = new Regex("<(minX|maxX|minY|maxY|z)\\s+value\\s*=\\s*[\"']\\s*([^\"']*?)\\s*[\"']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const uint WeatherWindCategory = 3506430202u;

	public const uint WeatherWindFoliageCategory = 480273725u;

	public const uint PedsWindCategory = 3149982308u;

	private const short MutedVolume = -10000;

	private const int MutedThreshold = -6000;

	public const uint AmbienceCategory = 2390610912u;

	public const uint RadioPositionedCategory = 1387934676u;

	public const uint RadioDjPositionedCategory = 4153757302u;

	public const uint CollisionsCategory = 2521102148u;

	public const uint WaterOceanCategory = 3756642183u;

	private static readonly uint[] AmbienceCategories = new uint[4] { 2390610912u, 1387934676u, 4153757302u, 3756642183u };

	private static readonly uint[] WindCategories = new uint[3] { 3506430202u, 480273725u, 3149982308u };

	private static readonly uint[] CollisionCategories = new uint[1] { 2521102148u };

	public static readonly IReadOnlyList<(string Id, short Volume)> CollisionLevels = new (string, short)[3]
	{
		("quiet", -1200),
		("quieter", -1800),
		("off", -10000)
	};

	private const int CollisionsQuietThreshold = -900;

	public const uint AmbienceMusicCategory = 4061751802u;

	private const uint RootCategory = 1155669136u;

	internal static readonly uint[] MusicLoopRules = new uint[20]
	{
		12876703u, 397941774u, 580370505u, 629504213u, 811960976u, 948815204u, 1246891969u, 1306634246u, 1514807369u, 1548468922u,
		1588465165u, 1966325249u, 1988492698u, 2404009940u, 2843069695u, 3101282016u, 3405546136u, 3430024347u, 3814148952u, 4060062106u
	};

	public const float BuriedZ = -10000f;

	private const float BuriedBelow = -5000f;

	private const string SnowShader = "PS_snow";

	private static readonly byte[] SnowBlendLiteral = new byte[4] { 174, 71, 97, 63 };

	private static readonly byte[] SnowStub40 = Convert.FromBase64String("RFhCQw09LZFDX04LGpFMOaeZOkYBAAAAvAIAAAUAAAA0AAAA/AAAAGwBAACgAQAAQAIAAFJERUbAAAAAAAAAAAAAAAACAAAAHAAAAAAE//8AgQAAmAAAAFwAAAADAAAAAAAAAAAAAAAAAAAABwAAAAEAAAABAAAAewAAAAIAAAAFAAAABAAAAP////8HAAAAAQAAAA0AAABHQnVmZmVyVGV4dHVyZVNhbXBsZXIwR2xvYmFsX3MAR0J1ZmZlclRleHR1cmVTYW1wbGVyMEdsb2JhbABNaWNyb3NvZnQgKFIpIEhMU0wgU2hhZGVyIENvbXBpbGVyIDEwLjEASVNHTmgAAAADAAAACAAAAFAAAAAAAAAAAQAAAAMAAAAAAAAADwAAAFwAAAAAAAAAAAAAAAMAAAABAAAADwMAAFwAAAABAAAAAAAAAAMAAAACAAAADwAAAFNWX1Bvc2l0aW9uAFRFWENPT1JEAKurq09TR04sAAAAAQAAAAgAAAAgAAAAAAAAAAAAAAADAAAAAAAAAA8AAABTVl9UYXJnZXQAq6tTSERSmAAAAEAAAAAmAAAAWgAAAwBgEAAHAAAAWBgABABwEAAHAAAAVVUAAGIQAAMyEBAAAQAAAGUAAAPyIBAAAAAAAGgAAAIBAAAARQAACfIAEAAAAAAARhAQAAEAAABGfhAABwAAAABgEAAHAAAANgAABnIgEAAAAAAARgIQgIEAAAAAAAAANgAABYIgEAAAAAAAAUAAAAAAgD8+AAABU1RBVHQAAAAEAAAAAQAAAAAAAAACAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==");

	private static readonly byte[] SnowStubMs224 = Convert.FromBase64String("RFhCQ7p42ZFOGLSmqD+AwDZ9CNkBAAAAkAMAAAUAAAA0AAAAQAEAANQBAAAIAgAAFAMAAFJERUYEAQAAAQAAAIgAAAACAAAAHAAAAAEE//8AgQAA3AAAAFwAAAACAAAABQAAAAYAAAAAAAAABwAAAAEAAAANAAAAeQAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAQAAAAEAAABHQnVmZmVyVGV4dHVyZVNhbXBsZXIwR2xvYmFsAG1pc2NfZ2xvYmFscwCrq3kAAAABAAAAoAAAAPAAAAAAAAAAAAAAALgAAADgAAAAEAAAAAIAAADMAAAAAAAAAGdsb2JhbFNjcmVlblNpemUAq6urAQADAAEABAAAAAAAAAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOjAAAAAQAAAAIAAAAaAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAdAAAAAAAAAAAAAAAAwAAAAEAAAAPAwAAdAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAfQAAAAAAAAAKAAAAAQAAAAMAAAABAQAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAU1ZfU2FtcGxlSW5kZXgAT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFIEAQAAQQAAAEEAAABqCAABWQAABEaOIAACAAAADwAAAFggAAQAcBAABwAAAFVVAABiEAADMhAQAAEAAABjCAAEEhAQAAMAAAAKAAAAZQAAA/IgEAAAAAAAaAAAAgEAAAA4AAAIMgAQAAAAAABGEBAAAQAAAEaAIAACAAAADgAAABsAAAUyABAAAAAAAEYAEAAAAAAANgAACMIAEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAAuAAAJcgAQAAAAAABGDhAAAAAAAEZ+EAAHAAAAChAQAAMAAAA2AAAGciAQAAAAAABGAhCAgQAAAAAAAAA2AAAFgiAQAAAAAAABQAAAAACAPz4AAAFTVEFUdAAAAAcAAAABAAAAAAAAAAMAAAABAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAACAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAA");

	private static readonly byte[] SnowStubMs240 = Convert.FromBase64String("RFhCQ82XN8oN9AWDm78ZSUA773wBAAAAkAMAAAUAAAA0AAAAQAEAANQBAAAIAgAAFAMAAFJERUYEAQAAAQAAAIgAAAACAAAAHAAAAAEE//8AgQAA3AAAAFwAAAACAAAABQAAAAYAAAAAAAAABwAAAAEAAAANAAAAeQAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAQAAAAEAAABHQnVmZmVyVGV4dHVyZVNhbXBsZXIwR2xvYmFsAG1pc2NfZ2xvYmFscwCrq3kAAAABAAAAoAAAAAABAAAAAAAAAAAAALgAAADwAAAAEAAAAAIAAADMAAAAAAAAAGdsb2JhbFNjcmVlblNpemUAq6urAQADAAEABAAAAAAAAAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOjAAAAAQAAAAIAAAAaAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAdAAAAAAAAAAAAAAAAwAAAAEAAAAPAwAAdAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAfQAAAAAAAAAKAAAAAQAAAAMAAAABAQAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAU1ZfU2FtcGxlSW5kZXgAT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFIEAQAAQQAAAEEAAABqCAABWQAABEaOIAACAAAAEAAAAFggAAQAcBAABwAAAFVVAABiEAADMhAQAAEAAABjCAAEEhAQAAMAAAAKAAAAZQAAA/IgEAAAAAAAaAAAAgEAAAA4AAAIMgAQAAAAAABGEBAAAQAAAEaAIAACAAAADwAAABsAAAUyABAAAAAAAEYAEAAAAAAANgAACMIAEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAAuAAAJcgAQAAAAAABGDhAAAAAAAEZ+EAAHAAAAChAQAAMAAAA2AAAGciAQAAAAAABGAhCAgQAAAAAAAAA2AAAFgiAQAAAAAAABQAAAAACAPz4AAAFTVEFUdAAAAAcAAAABAAAAAAAAAAMAAAABAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAACAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAA");

	private static readonly byte[] SnowStubMs0224 = Convert.FromBase64String("RFhCQwDcftuoMLSwA6LnI0ivfA8BAAAAXAMAAAUAAAA0AAAAQAEAALABAADkAQAA4AIAAFJERUYEAQAAAQAAAIgAAAACAAAAHAAAAAEE//8AgQAA3AAAAFwAAAACAAAABQAAAAYAAAAAAAAABwAAAAEAAAANAAAAeQAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAQAAAAEAAABHQnVmZmVyVGV4dHVyZVNhbXBsZXIwR2xvYmFsAG1pc2NfZ2xvYmFscwCrq3kAAAABAAAAoAAAAPAAAAAAAAAAAAAAALgAAADgAAAAEAAAAAIAAADMAAAAAAAAAGdsb2JhbFNjcmVlblNpemUAq6urAQADAAEABAAAAAAAAAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAwAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFL0AAAAQQAAAD0AAABqCAABWQAABEaOIAACAAAADwAAAFggAAQAcBAABwAAAFVVAABiEAADMhAQAAEAAABlAAAD8iAQAAAAAABoAAACAQAAADgAAAgyABAAAAAAAEYQEAABAAAARoAgAAIAAAAOAAAAGwAABTIAEAAAAAAARgAQAAAAAAA2AAAIwgAQAAAAAAACQAAAAAAAAAAAAAAAAAAAAAAAAC4AAAlyABAAAAAAAEYOEAAAAAAARn4QAAcAAAABQAAAAAAAADYAAAZyIBAAAAAAAEYCEICBAAAAAAAAADYAAAWCIBAAAAAAAAFAAAAAAIA/PgAAAVNUQVR0AAAABwAAAAEAAAAAAAAAAgAAAAEAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");

	private static readonly byte[] SnowStubMs0240 = Convert.FromBase64String("RFhCQ3KQ2wFUaiuV51u9fZz+nWoBAAAAXAMAAAUAAAA0AAAAQAEAALABAADkAQAA4AIAAFJERUYEAQAAAQAAAIgAAAACAAAAHAAAAAEE//8AgQAA3AAAAFwAAAACAAAABQAAAAYAAAAAAAAABwAAAAEAAAANAAAAeQAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAQAAAAEAAABHQnVmZmVyVGV4dHVyZVNhbXBsZXIwR2xvYmFsAG1pc2NfZ2xvYmFscwCrq3kAAAABAAAAoAAAAAABAAAAAAAAAAAAALgAAADwAAAAEAAAAAIAAADMAAAAAAAAAGdsb2JhbFNjcmVlblNpemUAq6urAQADAAEABAAAAAAAAAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAwAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFL0AAAAQQAAAD0AAABqCAABWQAABEaOIAACAAAAEAAAAFggAAQAcBAABwAAAFVVAABiEAADMhAQAAEAAABlAAAD8iAQAAAAAABoAAACAQAAADgAAAgyABAAAAAAAEYQEAABAAAARoAgAAIAAAAPAAAAGwAABTIAEAAAAAAARgAQAAAAAAA2AAAIwgAQAAAAAAACQAAAAAAAAAAAAAAAAAAAAAAAAC4AAAlyABAAAAAAAEYOEAAAAAAARn4QAAcAAAABQAAAAAAAADYAAAZyIBAAAAAAAEYCEICBAAAAAAAAADYAAAWCIBAAAAAAAAFAAAAAAIA/PgAAAVNUQVR0AAAABwAAAAEAAAAAAAAAAgAAAAEAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");

	private static readonly HashSet<string> VanillaSnowPs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fdd65766ebfbefc056a017d1ba747cd4bfbcad7522b2fd5b2c0fe7b3a567f408", "bf25cc1bafc0609a6035d6d70f17a1bf4c38a7e9d99731b6b64c7573dacd5e61", "5614b67504b20637f330b886600b8f5dbb3f7e823000e3093ed3fc5441e927b8", "8c54be97ec91305d37aa451b06917491b517988c4ce07a2210b0c7ef00083c23", "4c816d60fb7eecceb6dd024dc9de01a4154c0f3b96ff4cc370848f8ab7c8b58c", "0babf02d8dedcf868ae3f9cb5f8a5d52ed33f4825ba4aea641cc30a4a6c785cc", "e9b21e28366998b1d956b0870e542404230345a94dbe7c22a2e92ef001edfa23", "92184dd4a18810b8da11340f60500c20a43e497660dd78e51394d5269ff95013", "65b4c8693b6c80933958789fc7ecd55a8f1d5dd45566f10ff23595089b706c84" };

	public const string FastGateModel = "prop_lrggate_02_ld";

	public const string FastGateTuning = "CustomDoorRange";

	public const string VanillaDoorTuningSha = "f052c5f3f36b869faa6381fa6fc91c1831c237ef0ab68b54e9379cd7db60e76d";

	public const string ExplosionYmtPath = "x64/data/metadata/explosion.ymt";

	private const uint ExplosionTagDataHash = 2541591167u;

	private static readonly IReadOnlyDictionary<uint, string> ExplShakeNames = new string[7] { "GRENADE_EXPLOSION_SHAKE", "GAMEPLAY_EXPLOSION_SHAKE", "SMALL_EXPLOSION_SHAKE", "MEDIUM_EXPLOSION_SHAKE", "LARGE_EXPLOSION_SHAKE", "EXPLOSION_SHAKE", "JOLT_SHAKE" }.ToDictionary((string n) => JenkHash.GenHash(n.ToLowerInvariant()), (string n) => n);

	private static readonly Regex XmlShakeValue = new Regex("(<camShake\\s+value\\s*=\\s*\")([^\"]*)(\")", RegexOptions.CultureInvariant);

	private static readonly Regex XmlShakeNameFull = new Regex("<camShakeName\\s*>[^<]*</camShakeName\\s*>", RegexOptions.CultureInvariant);

	private static readonly Regex XmlShakeNameAny = new Regex("<camShakeName\\s*/>|<camShakeName\\s*>[^<]*</camShakeName\\s*>", RegexOptions.CultureInvariant);

	private static readonly Regex XmlItem = new Regex("<Item\\s*>.*?</Item\\s*>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex XmlTagName = new Regex("<name\\s*>([^<]*)</name\\s*>", RegexOptions.CultureInvariant);

	private const string DropTag = "DropSettingName";

	private const string MistTag = "MistSettingName";

	private const string GroundTag = "GroundSettingName";

	private static readonly string[] RainFxTags = new string[3] { "DropSettingName", "MistSettingName", "GroundSettingName" };

	private static readonly string[] GroundFxTags = new string[1] { "GroundSettingName" };

	private static readonly HashSet<string> VanillaRainFx = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "RAINSTORM_DROP", "RAINSTORM_MIST", "RAINSTORM_GROUND", "THUNDER_DROP", "THUNDER_MIST", "THUNDER_GROUND" };

	private static readonly Regex FxTagRx = new Regex("(<(DropSettingName|MistSettingName|GroundSettingName)\\s*>)([^<]*)(</\\2\\s*>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex GpuFxItemRx = new Regex("<Item\\b[^>]*>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex DriveTypeRx = new Regex("<driveType>\\s*([^<]*?)\\s*</driveType>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public const uint WeatherRainCategory = 973848687u;

	public const uint WeatherRainHeavyCategory = 646232623u;

	public const uint WeatherRainPropsCategory = 633103322u;

	private static readonly uint[] RainSoundCategories = new uint[3] { 973848687u, 646232623u, 633103322u };

	public static readonly Func<string, byte[], byte[], bool> ThunderVanillaExcept = WeatherVanillaExcept(lightning: false, RainFxTags);

	public static readonly Func<string, byte[], byte[], bool> NoPuddlesVanillaExcept = WeatherVanillaExcept(lightning: true, new string[2] { "DropSettingName", "MistSettingName" });

	private const string PuddlePassShader = "PS_puddleMaskAndPassCombined";

	private const string PuddleTestShader = "PS_puddleTest";

	private static readonly byte[] PuddlePass40 = Convert.FromBase64String("RFhCQ7WP4l6pHFZul4kQ3a3dyj8BAAAA4AEAAAUAAAA0AAAAgAAAAPAAAAAkAQAAZAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAAE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFI4AAAAQAAAAA4AAABlAAAD8iAQAAAAAAA2AAAI8iAQAAAAAAACQAAAAAAAAAAAAAAAAAAAAAAAAD4AAAFTVEFUdAAAAAIAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");

	private static readonly byte[] PuddlePass41 = Convert.FromBase64String("RFhCQyblRyc6aI8qCCGzRz0oj0UBAAAA5AEAAAUAAAA0AAAAgAAAAPAAAAAkAQAAaAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAEE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFI8AAAAQQAAAA8AAABqCAABZQAAA/IgEAAAAAAANgAACPIgEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAA+AAABU1RBVHQAAAACAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==");

	private static readonly byte[] PuddlePass41Ms = Convert.FromBase64String("RFhCQ+r2KgL1pgtzRPGgaXme+CYBAAAACAIAAAUAAAA0AAAAgAAAABQBAABIAQAAjAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAEE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOjAAAAAQAAAAIAAAAaAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAdAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAdAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAfQAAAAAAAAAKAAAAAQAAAAMAAAABAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAU1ZfU2FtcGxlSW5kZXgAT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFI8AAAAQQAAAA8AAABqCAABZQAAA/IgEAAAAAAANgAACPIgEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAA+AAABU1RBVHQAAAACAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==");

	private static readonly byte[] PuddleTest40 = Convert.FromBase64String("RFhCQ6D30Rv0oJqN6GUWwvvsKrEBAAAA7AEAAAUAAAA0AAAAgAAAAPAAAAAkAQAAcAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAAE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFJEAAAAQAAAABEAAABlAAAD8iAQAAAAAAANAAQDAUAAAP////82AAAI8iAQAAAAAAACQAAAAAAAAAAAAAAAAAAAAAAAAD4AAAFTVEFUdAAAAAMAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");

	private static readonly byte[] PuddleTest41 = Convert.FromBase64String("RFhCQ7Mxp9SoV2RKNNsHg++MR2sBAAAA8AEAAAUAAAA0AAAAgAAAAPAAAAAkAQAAdAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAEE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOaAAAAAMAAAAIAAAAUAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAXAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAXAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAq6urT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFJIAAAAQQAAABIAAABqCAABZQAAA/IgEAAAAAAADQAEAwFAAAD/////NgAACPIgEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAA+AAABU1RBVHQAAAADAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==");

	private static readonly byte[] PuddleTest41Ms = Convert.FromBase64String("RFhCQxAETo8pDmR9+ap2Nr9GR4wBAAAAFAIAAAUAAAA0AAAAgAAAABQBAABIAQAAmAEAAFJERUZEAAAAAAAAAAAAAAAAAAAAHAAAAAEE//8AgQAAHAAAAE1pY3Jvc29mdCAoUikgSExTTCBTaGFkZXIgQ29tcGlsZXIgMTAuMQBJU0dOjAAAAAQAAAAIAAAAaAAAAAAAAAABAAAAAwAAAAAAAAAPAAAAdAAAAAAAAAAAAAAAAwAAAAEAAAAPAAAAdAAAAAEAAAAAAAAAAwAAAAIAAAAPAAAAfQAAAAAAAAAKAAAAAQAAAAMAAAABAAAAU1ZfUG9zaXRpb24AVEVYQ09PUkQAU1ZfU2FtcGxlSW5kZXgAT1NHTiwAAAABAAAACAAAACAAAAAAAAAAAAAAAAMAAAAAAAAADwAAAFNWX1RhcmdldACrq1NIRFJIAAAAQQAAABIAAABqCAABZQAAA/IgEAAAAAAADQAEAwFAAAD/////NgAACPIgEAAAAAAAAkAAAAAAAAAAAAAAAAAAAAAAAAA+AAABU1RBVHQAAAADAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==");

	private static readonly HashSet<string> VanillaPuddlePs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"16358bf0d1f3270807d7ab03e45675c1922e74ecb4f812ad0af64a2c88f16ff9", "3eac96e457077186040eaccc04cc94d9edf4abaa8000ce52c66c0902464c201d", "a7b0fbc4124df989d28e8a079e62cf9b85cc9952b5b236147c2baa29d884533c", "09e29328e35deefb49b611db54374796dd5b081c0dbb91415a5b347eed315e8f", "dfcb05126ac1f2f16140300e67cc972d224789e33252b58fc55d62c190f782ef", "8d0b3ac7fb73944257f32e85c5b78672bce12be853b011f736ac3e46d6a6df27", "fa01ab94c2b31a31e297cef57f72c9ef90a291bbaa63c6250098a5e0563fb54e", "e0099d01bc9479d00f50f46be5fe8244da352b7eafe5c0c67c39fa869b0202ec", "2add2f6dd7ec3f08321b1a6ec7d205139e4bf794bf00eff282b36eec49aab351", "3b02cce8e5b48a4bafac33df370edf6581ed144abe3824f38889b1c34bdacae0",
		"b54913a347ae2a4e4a7fb1d2c8bc6a27734424177049123c42b9373f41ca6612", "52900d6f2b057a364e64f2b6c756a02add46be7ae7fcda8d24da6eb2e7df629a", "75543017ca4b7273cd3e3b533067187cbb5b5b15430f74e595eaff83f13b9c09", "78b3ff201ad21da3780d8cd1bb3f6af1d2f8fb0a25ff55fcdae49f37b4a47495", "cf88e54397053d85948129ae0f833956602e8bc406bb0131c222cd3427d154e9", "b347651dfd419001e1a3be6ab30f7422c3bcd8688fb804212b027ee6ac61ade9", "1c4a46a1342c75f9de2f4248277e7ee811278b1528b118808b0be75650b99d64"
	};

	public static readonly string[] RainSkyWeathers = new string[4] { "w_rain", "w_thunder", "w_clearing", "w_rainhalloween" };

	internal static readonly uint[] SilenceCategories = new uint[27]
	{
		1578688043u, 3506430202u, 480273725u, 973848687u, 646232623u, 633103322u, 1377523001u, 2390610912u, 2993238467u, 1516192474u,
		64198481u, 2111673525u, 2253040313u, 4061751802u, 833202197u, 3601034378u, 4118533336u, 605434024u, 1491434978u, 1822293160u,
		3756642183u, 951624891u, 3149982308u, 1387934676u, 4153757302u, 2745068879u, 1203937907u
	};

	internal static readonly uint[] SilenceExtraSounds = new uint[10] { 2354421657u, 2362965188u, 3231670845u, 4004741039u, 42808969u, 169296843u, 853380009u, 1429617036u, 2698427119u, 1315151412u };

	private static readonly object SilenceGate = new object();

	private static readonly List<(string Sha, HashSet<uint> Targets)> SilenceCache = new List<(string, HashSet<uint>)>();

	public static readonly string[] StockModsPaths = (from i in Enumerable.Range(1, 4)
		select $"common/data/timecycle/timecycle_mods_{i}.xml").ToArray();

	public static readonly IReadOnlySet<string> StockPlaceMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"AP1_01_B_IntRefRange", "AP1_01_C_NoFog", "Bank_HLWD", "buggy_shack", "cashdepot", "cashdepotEMERGENCY", "casino_brightroom", "casino_hotel", "Casino_Lightsoff", "casino_main_floor_heist",
		"casino_mainfloor", "casino_mainWhiteFloor", "casino_managementlobby", "casino_managementOff", "casino_managersoffice", "CasinoBathrooms", "cBank_back", "cBank_front", "Christmas3_GargReveal", "Christmas_COOK_MCS1_BlkOut",
		"DLC_Casino_Garage", "DLC_Island_main_hanger", "DLC_Island_main_hanger_office", "DLC_Island_Office", "DLC_Island_Storerooms", "DLC_Island_Storerooms2", "dlc_island_vault", "DLC_Island_vault_01", "DLC_mp2023_01_Avenger", "DLC_mp2023_01_Carrier_Bridge",
		"DLC_mp2023_01_import_warehouse", "DLC_mp2023_01_LSA4", "DLC_mp2023_01_Zac_Fac_Dark", "DLC_mp2023_01_Zac_Fac_Sphere", "DLC_mp2023_01_Zacundo_Fac_Cor", "DLC_mp2023_01_Zacundo_Fac_Lab", "DLC_mp2023_01_Zacundo_Facility", "DLC_mp2023_02_Casino_Podium", "DLC_mp2023_02_casino_rob", "DLC_mp2023_02_Casino_Storage",
		"DLC_mp2023_02_Chicken_Warehouse", "DLC_mp2023_02_Garage", "DLC_mp2023_02_Garage_b1", "DLC_mp2023_02_Garage_b3", "DLC_mp2023_02_Garage_b4", "DLC_mp2023_02_Garage_b5", "DLC_mp2023_02_maze_rob", "DLC_mp2023_02_Maze_Shad", "DLC_mp2023_02_Race_AO", "DLC_mp2023_02_Salvage_Office",
		"DLC_mp2023_02_Salvage_sphere", "DLC_mp2023_02_SalvageYard", "DLC_mp2023_counterfeit", "DLC_mp2023_CS_Garage", "DLC_mp2024_01_BountyHunter_01", "DLC_mp2024_01_BountyHunter_02", "DLC_mp2024_01_BountyHunter_cell", "DLC_mp2024_02_Garage", "DLC_mp2024_02_Gen_Office", "DLC_mp2024_02_Hacker",
		"DLC_mp2025_01_Apt_Low", "DLC_mp2025_01_Carwash", "DLC_mp2025_01_Gen_Office", "DLC_MP2025_01_LSIA_INTRO_CS", "DLC_MP2025_01_LSIA_INTRO_CS_PLN", "DLC_mp2025_02_MANSION", "DLC_mp2025_02_MANSION_arcade", "DLC_mp2025_02_MANSION_ARMORY", "DLC_mp2025_02_MANSION_BAR", "DLC_mp2025_02_MANSION_Big_Garag",
		"DLC_mp2025_02_MANSION_Blend_01", "DLC_mp2025_02_MANSION_Garage", "DLC_mp2025_02_MANSION_LOWER", "DLC_mp2025_02_MANSION_LOWER_02", "DLC_mp2025_02_MANSION_Stairs_01", "DLC_mp2025_02_MANSION_Stairs_02", "DLC_mp2025_02_MANSION_Stairs_03", "DLC_mp2025_02_MANSION_Swim_Pool", "DLC_mp2025_02_MANSION_Vault", "DLC_mp2025_02_XM25_AVI6_RESCUE",
		"DLC_mp2025_02_XM25_MANSION_INT", "DLC_MP2025_XM26_AVI6", "DLC_mp2026_01_ART_WORKSHOP", "DLC_mp2026_01_ART_WORKSHOP_CS", "DLC_mp2026_01_Atrium_main", "DLC_mp2026_01_Atrium_Secure_GaL", "DLC_mp2026_01_BASEMENT", "DLC_mp2026_01_LASER_ROOM", "DLC_mp2026_01_Loading_Bay", "DLC_mp2026_01_VAULT_ROOM",
		"DLC_mpChristmas3_LSDTRUCK", "DLC_mpChristmas3_Warehouse", "DLC_mpChristmas3_WarehouseOffic", "DLC_MpSecurity_FIX_SET_MCS1", "DLC_MpSecurity_Garage", "DLC_MpSecurity_office_Bedroom", "DLC_MpSecurity_office_main_floor", "DLC_MpSecurity_office_Stairs", "DLC_MpSecurity_office_WorkSpace", "DLC_MpSecurity_Penthouse_Party",
		"DLC_MpSecurity_Stu_Wardrobe", "DLC_MpSecurity_Studio_Foyer", "DLC_MpSecurity_Studio_Hall01", "DLC_MpSecurity_Studio_Hall02", "DLC_MpSecurity_Studio_Lounge", "DLC_MpSecurity_Studio_Lounge_sm", "DLC_MpSecurity_Studio_MixingRM", "DLC_MpSecurity_Studio_MonitorEx", "DLC_MpSecurity_Studio_RecRM01", "DLC_MpSecurity_Studio_RecRM02",
		"DLC_MpSecurity_Studio_RecRM03", "DLC_mpSum2_Basement_Entity1", "DLC_mpSum2_Basement_Entity2", "DLC_mpSum2_Basement_Entity3", "DLC_mpSum2_Basement_Entity4", "DLC_mpSum2_Basement_Entity5", "DLC_mpSum2_ULP_01", "DLC_Xmas_2022_cargo_plane_2", "DLC_Xmas_2022_cargo_plane_2A", "DLC_Xmas_2022_lab_exit",
		"Facebook_NEW", "facebook_serveroom", "FIB_5", "FIB_6", "FIB_A", "FIB_B", "FIB_interview", "FinaleBankexit", "FinaleBankMid", "fireDEPT",
		"FORdoron_delete", "Garage", "gen_bank", "grdlc_int_02", "grdlc_int_02_trailer_cave", "gunclub", "gunclubrange", "gunshop", "gunstore", "H4_Hanger_for_CU",
		"h4_sub_commandroom", "h4_sub_commandroom_BloomRedux", "h4_sub_main", "h4_sub_vehiclebay", "hangar_lightsmod", "Hanger_INTmods", "heist_boat", "heist_boat_engineRoom", "Hicksbar", "HicksbarNEW",
		"ImpExp_Interior_01", "impexp_interior_01_lift", "int_01_blackbox", "int_amb_mult_large", "int_arena_01", "int_arena_Mod", "int_arena_Mod_garage", "int_arena_VIP", "int_Barber1", "int_carmod_small",
		"int_carrier_control", "int_carrier_control_2", "int_carrier_hanger", "int_carrier_rear", "int_carrier_stair", "int_carshowroom", "int_chopshop", "int_ClothesHi", "int_clotheslow_large", "int_cluckinfactory_none",
		"int_cluckinfactory_small", "int_ControlTower_none", "int_ControlTower_small", "int_dockcontrol_small", "int_Farmhouse_none", "int_Farmhouse_small", "int_FranklinAunt_small", "INT_garage", "int_GasStation", "int_hanger_none",
		"int_hanger_small", "int_Hospital2_DM", "int_Hospital_Blue", "int_Hospital_BlueB", "int_hospital_dark", "int_Hospital_DM", "int_hospital_small", "int_lesters", "int_Lost_none", "int_Lost_small",
		"INT_mall", "int_methlab_small", "int_motelroom", "INT_NO_fogALPHA", "INT_NoAmbientmult_art", "INT_NoAmbientmult_both", "int_office_Lobby", "int_office_LobbyHall", "INT_posh_hairdresser", "INT_smshop",
		"INT_smshop_indoor_bloom", "INT_smshop_inMOD", "INT_smshop_outdoor_bloom", "int_tattoo", "int_tattoo_B", "jewelry_entrance", "jewelry_entrance_INT", "jewelry_entrance_INT_fog", "lab_none", "lab_none_dark",
		"lab_none_dark_fog", "lab_none_dark_OVR", "lab_none_exit", "lab_none_exit_OVR", "MichaelsDarkroom", "MichaelsDirectional", "MichaelsNODirectional", "micheals_lightsOFF", "morgue_dark", "morgue_dark_ovr",
		"Mp_apart_mid", "mp_arc_planning_entity_ambient", "MP_Arcade_Derelict", "MP_Arcade_Hipster", "MP_Arcade_Planning_Pre", "MP_Arcade_Planning_Room", "MP_Arcade_Retro", "MP_Arena_theme_atlantis", "MP_Arena_theme_evening", "MP_Arena_theme_hell",
		"MP_Arena_theme_midday", "MP_Arena_theme_morning", "MP_Arena_theme_night", "MP_Arena_theme_saccharine", "MP_Arena_theme_sandstorm", "MP_Arena_theme_scifi_night", "MP_Arena_theme_storm", "MP_Arena_theme_toxic", "MP_Arena_VIP", "mp_battle_int01",
		"mp_battle_int01_dancefloor", "mp_battle_int01_dancefloor_OFF", "mp_battle_int01_entry", "mp_battle_int01_garage", "mp_battle_int01_office", "mp_battle_int02", "mp_battle_int03", "mp_battle_int03_tint1", "mp_battle_int03_tint2", "mp_battle_int03_tint3",
		"mp_battle_int03_tint4", "mp_battle_int03_tint5", "mp_battle_int03_tint6", "mp_battle_int03_tint7", "mp_battle_int03_tint8", "mp_battle_int03_tint9", "mp_bkr_int01_garage", "mp_bkr_int01_small_rooms", "mp_bkr_int01_transition", "mp_bkr_int02_garage",
		"mp_bkr_int02_hangout", "mp_bkr_int02_small_rooms", "mp_bkr_ware01", "mp_bkr_ware02_dry", "mp_bkr_ware02_standard", "mp_bkr_ware02_upgrade", "mp_bkr_ware03_basic", "mp_bkr_ware03_upgrade", "mp_bkr_ware04", "mp_bkr_ware05",
		"MP_casino_apartment_bar", "MP_casino_apartment_barPARTY", "MP_casino_apartment_barPARTY_0", "MP_casino_apartment_barPARTY_01", "MP_casino_apartment_barPARTY_2", "MP_casino_apartment_Bath", "MP_casino_apartment_changing", "MP_casino_apartment_colour0", "MP_casino_apartment_colour1", "MP_casino_apartment_colour2",
		"MP_casino_apartment_exec", "MP_casino_apartment_lobby", "MP_casino_apartment_lounge", "MP_casino_apartment_MBed", "MP_casino_apartment_office", "MP_casino_apartment_spa", "MP_casino_BACK_BakSideRMs", "MP_casino_BACK_Changing", "MP_casino_BACK_coridor", "MP_casino_BACK_Laundry",
		"MP_casino_BACK_Lobby", "MP_casino_BACK_office", "MP_casino_BACK_Security", "mp_casino_back_staff_entrance", "mp_casino_back_vault_rm", "MP_casino_BACK_Waste", "mp_casino_vault_corridor", "mp_casino_vault_main", "mp_casino_vault_storage", "mp_casino_vault_vault",
		"mp_exec_office_01", "mp_exec_office_02", "mp_exec_office_03", "mp_exec_office_03_blue", "mp_exec_office_03C", "mp_exec_office_04", "mp_exec_office_05", "mp_exec_office_06", "mp_exec_warehouse_01", "MP_Garage_L",
		"mp_gr_int01_black", "mp_gr_int01_grey", "mp_gr_int01_white", "MP_H_01_Bathroom", "MP_H_01_Bedroom", "MP_H_01_New", "MP_H_01_New_Bathroom", "MP_H_01_New_Bedroom", "MP_H_01_New_Study", "MP_H_01_Study",
		"MP_H_02", "mp_h_05", "MP_H_06", "mp_h_07", "mp_h_08", "mp_heist3_lift_shaft", "Mp_Heist3_Loading_MainRoom", "Mp_Heist3_Loading_SecurityRoom", "Mp_Heist3_Loading_Stairs", "Mp_Heist3_Utility_Room",
		"MP_Heist4_Artificial_Amb_Mul", "MP_Heist_Tuner_Meet", "MP_Heist_Tuner_MethLab", "MP_Heist_Tuner_Sandbox", "MP_Heist_Tuner_SmShop_Americana", "MP_Heist_Tuner_SmShop_Dark", "MP_Heist_Tuner_SmShop_Default", "MP_Heist_Tuner_SmShop_Gamer", "MP_Heist_Tuner_SmShop_Grey", "MP_Heist_Tuner_SmShop_JapTunner",
		"MP_Heist_Tuner_SmShop_Light", "MP_Heist_Tuner_SmShop_Nostalgia", "MP_Heist_Tuner_SmShop_WildStyle", "mp_imx_intwaremed", "mp_imx_intwaremed_office", "mp_imx_mod_int_01", "mp_lad_day", "mp_lad_judgment", "mp_lad_night", "MP_lowgarage",
		"MP_MedGarage", "mp_nightshark_shield_fp", "mp_smg_int01_han", "mp_smg_int01_han_blue", "mp_smg_int01_han_red", "mp_smg_int01_han_yellow", "Mp_Stilts", "Mp_Stilts2", "Mp_Stilts2_bath", "Mp_Stilts_gym",
		"Mp_Stilts_gym2", "MP_Studio_Lo", "MP_Sum2_ULP_Rooftop_Cascade", "MP_Sum2_Warehouse_No_Ambient", "mp_x17dlc_base", "mp_x17dlc_base_dark", "mp_x17dlc_base_darkest", "mp_x17dlc_facility", "mp_x17dlc_facility2", "mp_x17dlc_facility_conference",
		"mp_x17dlc_in_sub", "mp_x17dlc_int_01", "mp_x17dlc_int_01_tint1", "mp_x17dlc_int_01_tint2", "mp_x17dlc_int_01_tint3", "mp_x17dlc_int_01_tint4", "mp_x17dlc_int_01_tint5", "mp_x17dlc_int_01_tint6", "mp_x17dlc_int_01_tint7", "mp_x17dlc_int_01_tint8",
		"mp_x17dlc_int_01_tint9", "mp_x17dlc_int_02", "mp_x17dlc_int_02_tint1", "mp_x17dlc_int_02_tint2", "mp_x17dlc_int_02_tint3", "mp_x17dlc_int_02_tint4", "mp_x17dlc_int_02_tint5", "mp_x17dlc_int_02_tint6", "mp_x17dlc_int_02_tint7", "mp_x17dlc_int_02_tint8",
		"mp_x17dlc_int_02_tint9", "mp_x17dlc_int_silo", "mp_x17dlc_int_silo_escape", "mp_x17dlc_lab", "mp_x17dlc_lab_loading_bay", "MP_Xmas2022_Garage", "MP_Xmas2022_Garage_01", "MP_Xmas2022_Garage_02", "MP_Xmas2022_Pharma_Lab", "MP_Xmas2022_Pharma_Lab_Stairs",
		"MP_Xmas2022_Pharma_Lab_Stairs_B", "MPApart_H_01", "MPApart_H_01_gym", "MPApartHigh", "MPApartHigh_palnning", "nervousRON_fog", "NEW_abattoir", "new_bank", "NEW_jewel", "NEW_jewel_EXIT",
		"NEW_lesters", "new_MP_Garage_L", "NEW_ornate_bank", "NEW_ornate_bank_entrance", "NEW_ornate_bank_office", "NEW_ornate_bank_safe", "NEW_shrinksOffice", "NEW_station_unfinished", "NEW_trevorstrailer", "NewMicheal",
		"NewMicheal_night", "NewMicheal_upstairs", "NewMichealgirly", "NewMichealstoilet", "NewMichealupstairs", "NoAmbientmult_interior", "PoliceStation", "PoliceStationDark", "powerstation", "refit",
		"SAWMILL", "SheriffStation", "Shop247", "Shop247_none", "StadLobby", "stc_coroners", "stc_deviant_bedroom", "stc_deviant_lounge", "stc_franklinsHouse", "stc_trevors",
		"traffic_skycam", "Trevors_room", "v_abattoir", "V_Abattoir_Cold", "v_bahama", "v_cashdepot", "V_CIA_Facility", "v_dark", "V_FIB_IT3", "V_FIB_IT3_alt",
		"V_FIB_IT3_alt5", "V_FIB_stairs", "v_foundry", "v_janitor", "v_jewel2", "v_michael", "v_michael_lounge", "V_Office_smoke", "V_Office_smoke_Fire", "v_recycle",
		"V_recycle_dark", "V_recycle_light", "V_recycle_mainroom", "v_rockclub", "V_Solomons", "v_strpchangerm", "v_sweat", "v_sweat_entrance", "v_sweat_NoDirLight", "v_torture",
		"vehicle_subint", "vespucci_garage", "warehouse", "yacht_DLC", "carMOD_underpass", "carpark", "carpark_dt1_02", "carpark_dt1_03", "Carpark_MP_exit", "ch2_tunnel_whitelight",
		"CS1_railwayB_tunnel", "CS3_rail_tunnel", "dlc_casino_carpark", "DLC_mp2026_01_Sewer_int", "DLC_mp2026_01_Sewer_int_Dark", "hillstunnel", "id1_11_tunnel", "int_tunnel_none_dark", "KT_underpass", "metro",
		"METRO_platform", "METRO_Tunnels", "METRO_Tunnels_entrance", "mineshaft", "MP_Arcade_Tunnel", "MP_Casino_Tunnel", "MP_Casino_Tunnel_Transition", "Mp_Heist3_Loading_Tunnel", "New_sewers", "NEW_tunnels",
		"NEW_tunnels_ditch", "new_tunnels_entrance", "NEW_tunnels_hole", "NEW_yellowtunnels", "plaza_carpark", "Tunnel", "tunnel_entrance", "tunnel_entrance_INT", "TUNNEL_green", "Tunnel_green1",
		"TUNNEL_green_ext", "tunnel_id1_11", "TUNNEL_orange", "TUNNEL_orange_exterior", "TUNNEL_white", "TUNNEL_yellow", "TUNNEL_yellow_ext", "v_metro", "V_Metro2", "V_Metro_station",
		"venice_canal_tunnel", "yell_tunnel_nodirect", "CUSTOM_streetlight", "INT_streetlighting", "LightPollutionHills", "LightPollutionHills_mp2025_02", "lightpolution", "militarybase_nightlight", "NO_coronas", "NO_streetAmbient",
		"paleto_nightlight", "powerplant_nightlight", "prison_nightlight", "sandyshore_nightlight", "services_nightlight", "StreetLighting", "StreetLightingJunction", "StreetLightingtraffic", "whitenightlighting", "Bikers",
		"BikersSPLASH", "buildingTOP", "canyon_mission", "cinema", "cinema_001", "cops", "CopsSPLASH", "DLC_mp2023_02_cargoship_bridge", "DLC_mp2025_02_MANSION_cinema", "DLC_mp2025_02_XM25_AVI5_EXT",
		"epsilion", "ext_int_extlight_large", "Forest", "FrankilinsHOUSEhills", "frankilnsAUNTS_new", "frankilnsAUNTS_SUNdir", "graveyard_shootout", "h4_beachparty", "h4_beachparty_day", "IMpExt_Interior_02",
		"IMpExt_Interior_02_stair_cage", "int_clean_extlight_large", "int_clean_extlight_none", "int_clean_extlight_small", "int_extlght_sm_cntrst", "int_extlight_large", "int_extlight_large_fog", "int_extlight_none", "int_extlight_none_dark", "int_extlight_none_dark_fog",
		"int_extlight_none_fog", "int_extlight_small", "int_extlight_small_clipped", "int_extlight_small_fog", "INT_trailer_cinema", "Lunar_NewYear_LapOfHonor", "Lunar_NewYear_Spectacle", "Lunar_NewYear_TheBigBash", "MP_casino_apartment_cinema", "MP_Heist4_Docks_Ext",
		"MP_Heist4_Island_Mansion_Ext", "Mpheist4_Mansion_exterior", "Paleto", "prologue", "prologue_ext_art_amb", "prologue_shootout", "ranch", "ship_lighting", "ufo", "V_Office_smoke_ext",
		"Vagos", "vagos_extlight_small", "VAGOS_new_garage", "VAGOS_new_hangout", "VagosSPLASH", "CH3_06_water", "gallery_refmod", "gorge_reflection_gpu", "gorge_reflectionoffset", "gorge_reflectionoffset2",
		"INT_nowaterREF", "interior_WATER_lighting", "MP_Heist_Tuner_Meet_High_Ref", "MP_Heist_Tuner_Meet_Low_Ref", "MP_Heist_Tuner_Sandbox_Low_Ref", "mp_x17dlc_in_sub_no_reflection", "overwater", "PERSHING_water_reflect", "poolsidewaterreflection2", "prologue_reflection_opt",
		"reducewaterREF", "reflection_correct_ambient", "resvoire_reflection", "SALTONSEA", "subBASE_water_ref", "WATER _lab_cooling", "WATER_CH2_06_01_03", "WATER_CH2_06_02", "WATER_CH2_06_04", "WATER_cove",
		"WATER_hills", "WATER_ID2_21", "WATER_lab", "WATER_militaryPOOP", "WATER_muddy", "WATER_port", "WATER_REF_malibu", "WATER_refmap_hollywoodlake", "WATER_refmap_off", "WATER_refmap_poolside",
		"WATER_resevoir", "WATER_river", "WATER_salton", "WATER_salton_bottom", "WATER_shore", "WATER_silty", "WATER_silverlake"
	};

	private static readonly Regex ModBlock = new Regex("<modifier\\b(?<attrs>[^>]*?)/>|<modifier\\b(?<attrs>[^>]*)>(?<body>.*?)</modifier\\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex ModNameAttr = new Regex("\\bname\\s*=\\s*(?:\"(?<n>[^\"]*)\"|'(?<n>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ModRoot = new Regex("<timecycle_modifier_data\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ModVar = new Regex("<[A-Za-z_]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool? NoBloodEffect(string path, byte[] bytes)
	{
		if (!IsPedDamageYtd(path))
		{
			if (!IsDecalsDat(path))
			{
				return null;
			}
			return DecalsWithoutBlood(bytes);
		}
		return PedBloodBlank(bytes);
	}

	public static byte[] NoBloodPatch(string path, byte[] live, byte[]? _)
	{
		if (!IsPedDamageYtd(path))
		{
			if (!IsDecalsDat(path))
			{
				throw new InvalidOperationException("noblood: unknown file " + path);
			}
			return DecalsCommentBlood(live);
		}
		return BlankPedDamageYtd(live);
	}

	public static byte[]? NoBloodUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (!IsDecalsDat(path))
		{
			return null;
		}
		return DecalsRestoreBlood(live, reference);
	}

	private static bool IsPedDamageYtd(string path)
	{
		return string.Equals(Norm(path), "x64/textures/peddamagedecals.ytd", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsDecalsDat(string path)
	{
		return string.Equals(Norm(path), "common/data/effects/decals.dat", StringComparison.OrdinalIgnoreCase);
	}

	private static string Norm(string path)
	{
		return path.Replace('\\', '/').Trim('/');
	}

	private static List<Texture>? YtdTextures(byte[] bytes)
	{
		if (bytes.Length < 16)
		{
			return null;
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(bytes);
			return ytdFile.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToList();
		}
		catch
		{
			return null;
		}
	}

	internal static bool? PedBloodBlank(byte[] bytes)
	{
		List<Texture> list = YtdTextures(bytes);
		if (list == null)
		{
			return null;
		}
		string[] pedBloodTextures = PedBloodTextures;
		foreach (string name in pedBloodTextures)
		{
			Texture texture = list.FirstOrDefault((Texture x) => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
			if (texture == null)
			{
				continue;
			}
			byte[] pixels;
			try
			{
				pixels = DDSIO.GetPixels(texture, 0);
			}
			catch
			{
				return null;
			}
			if (pixels == null || pixels.Length == 0)
			{
				return null;
			}
			for (int num = 0; num < pixels.Length; num++)
			{
				if (pixels[num] > 4)
				{
					return false;
				}
			}
		}
		return true;
	}

	internal static byte[] BlankPedDamageYtd(byte[] live)
	{
		Dictionary<string, Texture> donors = (from t in YtdTextures(live) ?? new List<Texture>()
			where !string.IsNullOrEmpty(t.Name)
			group t by t.Name.ToLowerInvariant()).ToDictionary((IGrouping<string, Texture> g) => g.Key, (IGrouping<string, Texture> g) => g.First());
		return PedTextureEncoder.BuildYtd((from n in PedDamageTextures.Concat(donors.Keys).Distinct(StringComparer.Ordinal).OrderBy((string n) => n, StringComparer.Ordinal)
			select BlankTexture(n, donors.GetValueOrDefault(n))).ToList());
	}

	private static Texture BlankTexture(string name, Texture? donor)
	{
		return new Texture
		{
			Name = name,
			NameHash = JenkHash.GenHash(name),
			Width = 4,
			Height = 4,
			Depth = 1,
			Levels = 1,
			Format = TextureFormat.D3DFMT_DXT5,
			Stride = 4,
			Data = new TextureData
			{
				FullData = new byte[16]
			},
			VFT = (donor?.VFT ?? 1080137320),
			Unknown_4h = (donor?.Unknown_4h ?? 1),
			Unknown_30h = (donor?.Unknown_30h ?? 1),
			Unknown_32h = (donor?.Unknown_32h ?? 128),
			UsageData = (donor?.UsageData ?? 537047060),
			ExtraFlags = (donor?.ExtraFlags ?? 0)
		};
	}

	private static List<string> RawLines(string text)
	{
		List<string> list = new List<string>();
		int num = 0;
		while (num < text.Length)
		{
			int num2 = text.IndexOf('\n', num);
			int num3 = ((num2 < 0) ? text.Length : (num2 + 1));
			int num4 = num;
			list.Add(text.Substring(num4, num3 - num4));
			num = num3;
		}
		return list;
	}

	private static string Body(string rawLine)
	{
		return rawLine.TrimEnd('\r', '\n');
	}

	private static int? DecalId(string rawLine)
	{
		string text = Body(rawLine).TrimStart();
		if (text.Length == 0 || text[0] == '#')
		{
			return null;
		}
		int num = text.IndexOfAny(new char[2] { ' ', '\t' });
		if (!int.TryParse((num < 0) ? text : text.Substring(0, num), NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	private static bool LooksLikeDecals(string text)
	{
		return text.Contains("DECAL_DEF_START", StringComparison.OrdinalIgnoreCase);
	}

	internal static bool? DecalsWithoutBlood(byte[] bytes)
	{
		string text = Encoding.Latin1.GetString(bytes);
		if (!LooksLikeDecals(text))
		{
			return null;
		}
		return !RawLines(text).Any((string l) =>
		{
			int? num = DecalId(l);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				return BloodDecalIds.Contains(valueOrDefault);
			}
			return false;
		});
	}

	internal static byte[] DecalsCommentBlood(byte[] live)
	{
		string text = Encoding.Latin1.GetString(live);
		if (!LooksLikeDecals(text))
		{
			throw new InvalidOperationException("decals.dat: no DECAL_DEF_START");
		}
		StringBuilder stringBuilder = new StringBuilder(text.Length + 512);
		using (List<string>.Enumerator enumerator = RawLines(text).GetEnumerator())
		{
			string value;
			for (; enumerator.MoveNext(); stringBuilder.Append(value))
			{
				string current = enumerator.Current;
				int? num = DecalId(current);
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					if (BloodDecalIds.Contains(valueOrDefault))
					{
						value = "#mg_noblood " + current;
						continue;
					}
				}
				value = current;
			}
		}
		return Encoding.Latin1.GetBytes(stringBuilder.ToString());
	}

	internal static byte[]? DecalsRestoreBlood(byte[] live, byte[]? reference)
	{
		string text = Encoding.Latin1.GetString(live);
		if (!LooksLikeDecals(text))
		{
			return null;
		}
		List<string> list = RawLines(text);
		if (list.Any((string l) => l.StartsWith("#mg_noblood ", StringComparison.Ordinal)))
		{
			return Encoding.Latin1.GetBytes(string.Concat(list.Select((string l) =>
			{
				if (!l.StartsWith("#mg_noblood ", StringComparison.Ordinal))
				{
					return l;
				}
				int length = "#mg_noblood ".Length;
				return l.Substring(length, l.Length - length);
			})));
		}
		if (reference == null)
		{
			return null;
		}
		string text2 = Encoding.Latin1.GetString(reference);
		if (!LooksLikeDecals(text2))
		{
			return null;
		}
		HashSet<int> have = (from id in list.Select(DecalId)
			where id.HasValue
			select id.Value).ToHashSet();
		string nl = (text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
		List<string> list2 = (from l in RawLines(text2).Where((string l) =>
			{
				int? num2 = DecalId(l);
				if (num2.HasValue)
				{
					int valueOrDefault = num2.GetValueOrDefault();
					if (BloodDecalIds.Contains(valueOrDefault))
					{
						return !have.Contains(valueOrDefault);
					}
				}
				return false;
			})
			select Body(l) + nl).ToList();
		if (list2.Count == 0)
		{
			return live;
		}
		int num = list.FindIndex((string l) => Body(l).Trim().Equals("DECAL_DEF_END", StringComparison.OrdinalIgnoreCase));
		if (num < 0)
		{
			return null;
		}
		list.InsertRange(num, list2);
		return Encoding.Latin1.GetBytes(string.Concat(list));
	}

	public static bool IsSoundsDat54(string path)
	{
		return path.Replace('\\', '/').EndsWith("/sounds.dat54.rel", StringComparison.OrdinalIgnoreCase);
	}

	private static int CollisionSoundDelta(string? level)
	{
		if (!(level == "quieter"))
		{
			if (level == "off")
			{
				return -10000;
			}
			return -600;
		}
		return -1200;
	}

	internal static Dictionary<uint, short>? CollisionSoundVolumes(byte[] bytes)
	{
		try
		{
			if (bytes.Length < 16 || BitConverter.ToUInt32(bytes, 0) != 54)
			{
				return null;
			}
			int num = BitConverter.ToInt32(bytes, 4);
			int num2 = 8 + num;
			num2 += 4;
			int num3 = BitConverter.ToInt32(bytes, num2);
			num2 += 4;
			num2 += 4 * num3;
			for (int i = 0; i < num3; i++)
			{
				for (; bytes[num2] != 0; num2++)
				{
				}
				num2++;
			}
			int num4 = BitConverter.ToInt32(bytes, num2);
			num2 += 4;
			Dictionary<uint, short> dictionary = new Dictionary<uint, short>();
			int num5 = 0;
			while (num5 < num4)
			{
				uint key = BitConverter.ToUInt32(bytes, num2);
				if (CollisionSoundVanilla.ContainsKey(key))
				{
					int num6 = 8 + BitConverter.ToInt32(bytes, num2 + 4) + 1;
					uint num7 = BitConverter.ToUInt32(bytes, num6);
					short value = 0;
					if ((num7 & 0xFF) != 170 && (num7 & 4) != 0)
					{
						value = BitConverter.ToInt16(bytes, num6 + 4 + (((num7 & 1) != 0) ? 4 : 0) + (((num7 & 2) != 0) ? 2 : 0));
					}
					dictionary[key] = value;
				}
				num5++;
				num2 += 12;
			}
			return dictionary;
		}
		catch
		{
			return null;
		}
	}

	public static bool? CollisionSoundsEffect(byte[] bytes)
	{
		Dictionary<uint, short> dictionary = CollisionSoundVolumes(bytes);
		if (dictionary == null || dictionary.Count <= 0)
		{
			return null;
		}
		return Enumerable.Count(dictionary, (KeyValuePair<uint, short> kv) => kv.Value <= CollisionSoundVanilla[kv.Key] + -450) * 10 >= dictionary.Count * 9;
	}

	public static byte[] CollisionSoundsPatchFrom(string path, byte[] live, byte[]? reference, string? level)
	{
		int num = CollisionSoundDelta(level);
		bool flag = num <= -6000;
		Dictionary<uint, short> dictionary = null;
		if (reference != null)
		{
			dictionary = CollisionSoundVolumes(reference);
		}
		RelFile relFile = LoadRel(live);
		int num2 = 0;
		RelData[] relDatas = relFile.RelDatas;
		foreach (RelSound item in ((relDatas != null) ? relDatas.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
		{
			uint key = item.NameHash;
			if (item.Header != null && CollisionSoundVanilla.ContainsKey(key))
			{
				int num3 = ((dictionary != null && dictionary.TryGetValue(key, out var value)) ? value : HeaderVolume(item.Header));
				int num4 = (flag ? (-10000) : Math.Clamp(num3 + num, -10000, 32767));
				SetHeaderVolume(item.Header, (short)num4);
				num2++;
			}
		}
		if (num2 == 0)
		{
			throw FormatUnknown(path);
		}
		return relFile.Save();
	}

	public static byte[]? CollisionSoundsUnpatch(byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		Dictionary<uint, RelSoundHeader> dictionary = new Dictionary<uint, RelSoundHeader>();
		try
		{
			RelData[] relDatas = LoadRel(reference).RelDatas;
			foreach (RelSound item in ((relDatas != null) ? relDatas.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
			{
				if (item.Header != null && CollisionSoundVanilla.ContainsKey(item.NameHash))
				{
					dictionary[item.NameHash] = item.Header;
				}
			}
		}
		catch
		{
			return null;
		}
		RelFile relFile = LoadRel(live);
		RelData[] relDatas2 = relFile.RelDatas;
		foreach (RelSound item2 in ((relDatas2 != null) ? relDatas2.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
		{
			if (item2.Header == null || !dictionary.TryGetValue(item2.NameHash, out var value))
			{
				continue;
			}
			uint value2 = value.Flags.Value;
			if ((value2 & 0xFF) != 170 && (value2 & 4) != 0)
			{
				SetHeaderVolume(item2.Header, value.Volume);
				continue;
			}
			uint num = item2.Header.Flags.Value & 0xFFFFFFFBu;
			if ((value2 & 0xFF) == 170 && (num & 0xFF) == 0)
			{
				num = (num & 0xFFFFFF00u) | 0xAA;
			}
			item2.Header.Flags = new FlagsUint(num);
			item2.Header.Volume = 0;
		}
		return relFile.Save();
	}

	private static int HeaderVolume(RelSoundHeader h)
	{
		if ((h.Flags.Value & 0xFF) == 170 || (h.Flags.Value & 4) == 0)
		{
			return 0;
		}
		return h.Volume;
	}

	private static void SetHeaderVolume(RelSoundHeader h, short volume)
	{
		uint value = h.Flags.Value;
		value = (((value & 0xFF) != 170) ? (value | 4) : ((value & 0xFFFFFF00u) | 4));
		h.Flags = new FlagsUint(value);
		h.Volume = volume;
	}

	private static string Leaf(string path)
	{
		int num = path.Replace('\\', '/').LastIndexOf('/') + 1;
		return path.Substring(num, path.Length - num);
	}

	private static InvalidDataException FormatUnknown(string path)
	{
		return new InvalidDataException(Loc.T("errors.otherTweaks.formatUnknown", ("file", Leaf(path))));
	}

	private static string WheelBody(string line)
	{
		int num = line.IndexOf('#');
		if (num < 0)
		{
			return line;
		}
		return line.Substring(0, num);
	}

	private static bool WheelSectionStart(string s)
	{
		if (s.StartsWith("VEHFX_INFO", StringComparison.OrdinalIgnoreCase))
		{
			return s.EndsWith("_START", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool WheelSectionEnd(string s)
	{
		if (s.StartsWith("VEHFX_INFO", StringComparison.OrdinalIgnoreCase))
		{
			return s.EndsWith("_END", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static IEnumerable<(string Section, int Line, string[] Parts, int[] Tokens, int Count)> WheelRows(string[] lines)
	{
		string section = null;
		for (int i = 0; i < lines.Length; i++)
		{
			string text = WheelBody(lines[i]);
			string text2 = text.Trim();
			if (text2.Length == 0)
			{
				continue;
			}
			if (WheelSectionStart(text2))
			{
				section = text2.ToUpperInvariant();
			}
			else if (WheelSectionEnd(text2))
			{
				section = null;
			}
			else
			{
				if (section == null)
				{
					continue;
				}
				string[] array = Regex.Split(text, "(\\s+)");
				List<int> list = new List<int>();
				for (int j = 0; j < array.Length; j++)
				{
					if (array[j].Length > 0 && !string.IsNullOrWhiteSpace(array[j]))
					{
						list.Add(j);
					}
				}
				yield return (Section: section, Line: i, Parts: array, Tokens: list.Take(42).ToArray(), Count: list.Count);
			}
		}
	}

	private static string WheelLine(string original, string[] parts)
	{
		string text = string.Concat(parts);
		int num = original.IndexOf('#');
		string text2;
		if (num < 0)
		{
			text2 = "";
		}
		else
		{
			int num2 = num;
			text2 = original.Substring(num2, original.Length - num2);
		}
		return text + text2;
	}

	public static bool? WheelSmokeEffect(string path, byte[] bytes)
	{
		int num = 0;
		bool flag = false;
		foreach (var item in WheelRows(Encoding.Latin1.GetString(bytes).Split('\n')))
		{
			(string Section, int Line, string[] Parts, int[] Tokens, int Count) r = item;
			if (r.Section != "VEHFX_INFO_START")
			{
				continue;
			}
			if (r.Count < 42)
			{
				flag = true;
				continue;
			}
			num++;
			if (T(26) != "-" || T(27) != "-" || T(28) != "-")
			{
				return false;
			}
			if (!WheelHardSurfaces.Contains(T(0)) || (!(T(13) != "-") && !(T(14) != "-") && !(T(15) != "-")))
			{
				continue;
			}
			return false;
			string T(int c)
			{
				return r.Parts[r.Tokens[c]];
			}
		}
		if (num <= 0 || flag)
		{
			return null;
		}
		return true;
	}

	public static byte[] WheelSmokePatch(string path, byte[] live, byte[]? payload)
	{
		string[] array = Encoding.Latin1.GetString(live).Split('\n');
		int num = 0;
		foreach (var item in WheelRows(array).ToList())
		{
			if (item.Count < 42)
			{
				if (item.Section == "VEHFX_INFO_START")
				{
					throw FormatUnknown(path);
				}
				continue;
			}
			int[] wheelNumOff = WheelNumOff;
			foreach (int num2 in wheelNumOff)
			{
				item.Parts[item.Tokens[num2]] = "-1.0";
			}
			wheelNumOff = WheelFxOff;
			foreach (int num3 in wheelNumOff)
			{
				item.Parts[item.Tokens[num3]] = "-";
			}
			array[item.Line] = WheelLine(array[item.Line], item.Parts);
			num++;
		}
		if (num == 0)
		{
			throw FormatUnknown(path);
		}
		return Encoding.Latin1.GetBytes(string.Join('\n', array));
	}

	public static byte[]? WheelSmokeUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		Dictionary<string, string[]> dictionary = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var r in WheelRows(Encoding.Latin1.GetString(reference).Split('\n')))
		{
			if (r.Count >= 42)
			{
				dictionary.TryAdd(r.Section + "|" + r.Parts[r.Tokens[0]], r.Tokens.Select((int t) => r.Parts[t]).ToArray());
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		string[] array = Encoding.Latin1.GetString(live).Split('\n');
		foreach (var item in WheelRows(array).ToList())
		{
			if (item.Count >= 42 && dictionary.TryGetValue(item.Section + "|" + item.Parts[item.Tokens[0]], out var value))
			{
				int[] wheelFxColumns = WheelFxColumns;
				foreach (int num2 in wheelFxColumns)
				{
					item.Parts[item.Tokens[num2]] = value[num2];
				}
				array[item.Line] = WheelLine(array[item.Line], item.Parts);
			}
		}
		return Encoding.Latin1.GetBytes(string.Join('\n', array));
	}

	private static (int Start, int End)? WeatherTypes(string d)
	{
		int num = d.IndexOf("<WeatherTypes", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		int num2 = d.IndexOf("</WeatherTypes>", num, StringComparison.Ordinal);
		if (num2 <= num)
		{
			return null;
		}
		return (num, num2);
	}

	private static Encoding TextEncoding(byte[] b)
	{
		if (b.Length < 2 || b[0] != byte.MaxValue || b[1] != 254)
		{
			if (b.Length < 2 || b[0] != 254 || b[1] != byte.MaxValue)
			{
				return Encoding.Latin1;
			}
			return Encoding.BigEndianUnicode;
		}
		return Encoding.Unicode;
	}

	private static string XmlText(byte[] b)
	{
		string text;
		if (b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191)
		{
			text = Encoding.UTF8.GetString(b, 3, b.Length - 3);
		}
		else if (b.Length >= 2 && b[0] == byte.MaxValue && b[1] == 254)
		{
			text = Encoding.Unicode.GetString(b, 2, b.Length - 2);
		}
		else
		{
			text = ((b.Length >= 2 && b[0] == 254 && b[1] == byte.MaxValue) ? Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2) : Encoding.UTF8.GetString(b));
		}
		return text.TrimStart('\ufeff', ' ', '\t', '\r', '\n');
	}

	private static Dictionary<string, bool>? WeatherLightning(byte[] bytes)
	{
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		try
		{
			List<XElement> list = XDocument.Parse(XmlText(bytes)).Root?.Elements("WeatherTypes").ToList();
			if (list == null || list.Count <= 0)
			{
				return null;
			}
			foreach (XElement item in list.SelectMany((XElement w) => w.Elements("Item")))
			{
				string text = item.Element("Name")?.Value.Trim();
				if (!string.IsNullOrEmpty(text))
				{
					XElement xElement = item.Element("Lightning");
					dictionary[text] = On(xElement?.Attribute("value")?.Value ?? xElement?.Value);
				}
			}
			return dictionary;
		}
		catch (XmlException)
		{
			string text2 = TextEncoding(bytes).GetString(bytes);
			(int, int)? tuple = WeatherTypes(text2);
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault = tuple.GetValueOrDefault();
				Regex weatherItem = WeatherItem;
				var (num, _) = valueOrDefault;
				foreach (Match item2 in weatherItem.Matches(text2.Substring(num, valueOrDefault.Item2 - num)))
				{
					Match match2 = ItemName.Match(item2.Value);
					if (match2.Success)
					{
						dictionary[match2.Groups[1].Value] = LightningOn.IsMatch(item2.Value);
					}
				}
				return dictionary;
			}
			return null;
		}
		static bool On(string? v)
		{
			if (v != null)
			{
				if (!v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
				{
					return v.Trim() == "1";
				}
				return true;
			}
			return false;
		}
	}

	public static bool? ThunderEffect(string path, byte[] bytes)
	{
		if (IsAudioCategories(path))
		{
			return ThunderSoundMuted(bytes);
		}
		Dictionary<string, bool> dictionary = WeatherLightning(bytes);
		if (dictionary == null)
		{
			return null;
		}
		if (string.Equals(path, "common/data/levels/gta5/weather.xml", StringComparison.OrdinalIgnoreCase) && !dictionary.ContainsKey("THUNDER"))
		{
			return null;
		}
		return !dictionary.Values.Any((bool on) => on);
	}

	public static byte[] ThunderPatch(string path, byte[] live, byte[]? payload)
	{
		if (IsAudioCategories(path))
		{
			return MuteTrees(path, live, 1377523001u, ThunderSoundCategories);
		}
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		(int, int) tuple = WeatherTypes(text) ?? throw FormatUnknown(path);
		Regex lightningOn = LightningOn;
		int item = tuple.Item1;
		string text2 = lightningOn.Replace(text.Substring(item, tuple.Item2 - item), (Match m) => m.Groups[1].Value + m.Groups[2].Value + "false" + m.Groups[2].Value);
		string text3 = text.Substring(0, tuple.Item1);
		string text4 = text;
		item = tuple.Item2;
		return encoding.GetBytes(text3 + text2 + text4.Substring(item, text4.Length - item));
	}

	public static byte[]? ThunderUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (IsAudioCategories(path))
		{
			return RestoreTrees(live, reference, ThunderSoundCategories);
		}
		if (reference != null)
		{
			Dictionary<string, bool> refMap = WeatherLightning(reference);
			if (refMap != null)
			{
				Encoding encoding = TextEncoding(live);
				string text = encoding.GetString(live);
				(int, int)? tuple = WeatherTypes(text);
				if (tuple.HasValue)
				{
					(int, int) valueOrDefault = tuple.GetValueOrDefault();
					Regex weatherItem = WeatherItem;
					int item = valueOrDefault.Item1;
					string text2 = weatherItem.Replace(text.Substring(item, valueOrDefault.Item2 - item), (Match m) =>
					{
						Match match = ItemName.Match(m.Value);
						bool value;
						return (!match.Success || !refMap.TryGetValue(match.Groups[1].Value, out value) || !value) ? m.Value : LightningAny.Replace(m.Value, (Match x) => x.Groups[1].Value + x.Groups[2].Value + "true" + x.Groups[2].Value, 1);
					});
					string text3 = text.Substring(0, valueOrDefault.Item1);
					string text4 = text;
					item = valueOrDefault.Item2;
					return encoding.GetBytes(text3 + text2 + text4.Substring(item, text4.Length - item));
				}
				return null;
			}
		}
		return null;
	}

	private static bool? ThunderSoundMuted(byte[] bytes)
	{
		List<Dat22Category> list;
		try
		{
			list = Categories(bytes);
		}
		catch
		{
			return null;
		}
		if (!list.Any((Dat22Category c) => (uint)c.NameHash == 1377523001))
		{
			return null;
		}
		return AllMuted(list, Subtree(list, ThunderSoundCategories));
	}

	public static bool ThunderAnyVanillaExcept(string path, byte[] live, byte[] vanilla)
	{
		if (!IsAudioCategories(path))
		{
			return ThunderVanillaExcept(path, live, vanilla);
		}
		return CategoriesVanillaExcept("thunder")(path, live, vanilla);
	}

	public static IReadOnlyList<string> WeatherFiles(byte[]? contentXml)
	{
		List<string> list = new List<string>();
		if (contentXml == null)
		{
			return list;
		}
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse(XmlText(contentXml));
		}
		catch (XmlException)
		{
			return list;
		}
		HashSet<string> hashSet = (from e in xDocument.Descendants("filesToEnable").SelectMany((XElement e) => e.Elements("Item"))
			select e.Value.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			if (!string.Equals(item.Element("fileType")?.Value.Trim(), "WEATHER_FILE", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = item.Element("filename")?.Value.Trim();
			if (!string.IsNullOrEmpty(text) && hashSet.Contains(text) && text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text;
				int length = "update:/".Length;
				string text3 = text2.Substring(length, text2.Length - length).Replace('\\', '/').Trim('/');
				if (text3.Length != 0 && !text3.Contains(".rpf/", StringComparison.OrdinalIgnoreCase) && !string.Equals(text3, "common/data/levels/gta5/weather.xml", StringComparison.OrdinalIgnoreCase) && !list.Contains(text3, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text3);
				}
			}
		}
		return list;
	}

	public static string WithoutLightning(string text)
	{
		return LightningAny.Replace(text, "$1$2*$2");
	}

	private static bool IsCloudKeyframes(string path)
	{
		return Leaf(path).Equals("cloudkeyframes.xml", StringComparison.OrdinalIgnoreCase);
	}

	private static List<Match>? TcValues(string vals)
	{
		List<Match> list = NumToken.Matches(vals.Replace('>', ' ')).Cast<Match>().ToList();
		if (list.Count != 13)
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(NumToken.Replace(vals, " ").Replace('>', ' ')))
		{
			return null;
		}
		return list;
	}

	private static bool SameNumbers(IEnumerable<string> tokens)
	{
		double? num = null;
		foreach (string token in tokens)
		{
			if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return false;
			}
			if (!num.HasValue)
			{
				num = result;
			}
			else if (result != num)
			{
				return false;
			}
		}
		return true;
	}

	private static IEnumerable<(int Line, Match Row, List<Match> Vals)> TcRows(string[] lines)
	{
		for (int i = 0; i < lines.Length; i++)
		{
			string input = lines[i].TrimEnd('\r');
			Match match = TcRow.Match(input);
			if (match.Success)
			{
				List<Match> list = TcValues(match.Groups["vals"].Value);
				if (list != null)
				{
					yield return (Line: i, Row: match, Vals: list);
				}
			}
		}
	}

	private static IEnumerable<(Match Block, List<Match> Nums)> CloudBlocks(string text)
	{
		foreach (Match item in KeyEntryData.Matches(text))
		{
			List<Match> list = NumToken.Matches(item.Groups[2].Value).Cast<Match>().ToList();
			if (list.Count >= 5 && list.Count % 5 == 0)
			{
				yield return (Block: item, Nums: list);
			}
		}
	}

	private static bool CloudBlockFlat(List<Match> nums)
	{
		int c;
		for (c = 1; c < 5; c++)
		{
			if (!SameNumbers(from r in Enumerable.Range(0, nums.Count / 5)
				select nums[r * 5 + c].Value))
			{
				return false;
			}
		}
		return true;
	}

	public static bool? DayNightEffect(string path, byte[] bytes)
	{
		string text = TextEncoding(bytes).GetString(bytes);
		int num = 0;
		if (IsCloudKeyframes(path))
		{
			foreach (var item3 in CloudBlocks(text))
			{
				List<Match> item = item3.Nums;
				num++;
				if (!CloudBlockFlat(item))
				{
					return false;
				}
			}
			if (num <= 0)
			{
				return null;
			}
			return true;
		}
		foreach (var item4 in TcRows(text.Split('\n')))
		{
			List<Match> item2 = item4.Vals;
			num++;
			if (!SameNumbers(item2.Select((Match v) => v.Value)))
			{
				return false;
			}
		}
		if (num <= 0)
		{
			return null;
		}
		return true;
	}

	private static string[] CloudValuesAt(List<Match> nums, double hour)
	{
		int num = nums.Count / 5;
		for (int i = 0; i < num; i++)
		{
			if (Math.Abs(T(i) - hour) < 1E-06)
			{
				return Row(i);
			}
		}
		if (hour <= T(0))
		{
			return Row(0);
		}
		if (hour >= T(num - 1))
		{
			return Row(num - 1);
		}
		for (int r = 0; r + 1 < num; r++)
		{
			double num2 = T(r);
			double num3 = T(r + 1);
			if (!(hour < num2) && !(hour > num3) && !(num3 <= num2))
			{
				double f = (hour - num2) / (num3 - num2);
				return (from c in Enumerable.Range(1, 4)
					select (V(r, c) * (1.0 - f) + V(r + 1, c) * f).ToString("0.000000", CultureInfo.InvariantCulture)).ToArray();
			}
		}
		return Row(0);
		string[] Row(int num4)
		{
			return (from c in Enumerable.Range(1, 4)
				select nums[num4 * 5 + c].Value).ToArray();
		}
		double T(int num4)
		{
			return double.Parse(nums[num4 * 5].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
		}
		double V(int num4, int c)
		{
			return double.Parse(nums[num4 * 5 + c].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
		}
	}

	public static Func<string, byte[], byte[]?, byte[]> DayNightPatch(int key, double hour, IReadOnlyCollection<string>? zero = null)
	{
		return (string path, byte[] live, byte[]? _) =>
		{
			Encoding encoding = TextEncoding(live);
			string text = encoding.GetString(live);
			if (IsCloudKeyframes(path))
			{
				string text2 = KeyEntryData.Replace(text, (Match b) =>
				{
					List<Match> list = NumToken.Matches(b.Groups[2].Value).Cast<Match>().ToList();
					if (list.Count < 5 || list.Count % 5 != 0 || CloudBlockFlat(list))
					{
						return b.Value;
					}
					string[] at = CloudValuesAt(list, hour);
					int i = 0;
					string text7 = NumToken.Replace(b.Groups[2].Value, (Match m) =>
					{
						int num3 = i++ % 5;
						return (num3 != 0) ? at[num3 - 1] : m.Value;
					});
					return b.Groups[1].Value + text7 + b.Groups[3].Value;
				});
				if (!(text2 == text))
				{
					return encoding.GetBytes(text2);
				}
				return live;
			}
			string[] array = text.Split('\n');
			int num = 0;
			foreach (var item4 in TcRows(array).ToList())
			{
				int item = item4.Line;
				Match item2 = item4.Row;
				List<Match> item3 = item4.Vals;
				bool flag = zero != null && zero.Contains(item2.Groups["var"].Value, StringComparer.OrdinalIgnoreCase);
				if (!SameNumbers(item3.Select((Match v) => v.Value)) || (flag && double.Parse(item3[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture) != 0.0))
				{
					string value = item2.Groups["vals"].Value;
					string text3 = value.Substring(0, item3[0].Index);
					string text4 = value;
					int num2 = item3[12].Index + item3[12].Length;
					string text5 = text4.Substring(num2, text4.Length - num2);
					string element = (flag ? "0.0000" : item3[key].Value);
					string text6 = (array[item].EndsWith('\r') ? "\r" : "");
					array[item] = item2.Groups["pre"].Value + text3 + string.Join(" ", Enumerable.Repeat(element, 13)) + text5 + item2.Groups["post"].Value + text6;
					num++;
				}
			}
			return (num != 0) ? encoding.GetBytes(string.Join('\n', array)) : live;
		};
	}

	public static IReadOnlyList<string> TimecycleFiles(Func<string, byte[]?> read)
	{
		List<string> res = new List<string>();
		List<string> list = new List<string>();
		list.Add("common/data/levels/gta5/weather.xml");
		list.AddRange(WeatherFiles(read("content.xml")));
		foreach (string item in list)
		{
			byte[] array;
			try
			{
				array = read(item);
			}
			catch
			{
				array = null;
			}
			if (array == null)
			{
				continue;
			}
			string input = XmlComment.Replace(XmlText(array), "");
			foreach (Match item2 in TimeCycleFilename.Matches(input))
			{
				string text = item2.Groups[1].Value.Trim();
				if (text.StartsWith("common:/", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = text;
					int length = "common:/".Length;
					Add("common/" + text2.Substring(length, text2.Length - length));
				}
				else if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = text;
					int length = "update:/".Length;
					Add(text2.Substring(length, text2.Length - length));
				}
			}
		}
		string[] array2 = new string[3] { "w_blizzard", "w_snow", "w_snowlight" };
		foreach (string text3 in array2)
		{
			Add("common/data/timecycle/" + text3 + ".xml");
		}
		return res;
		void Add(string p)
		{
			p = p.Replace('\\', '/').Trim('/').ToLowerInvariant();
			if (p.Length != 0 && p.EndsWith(".xml", StringComparison.Ordinal) && !p.Contains(".rpf/", StringComparison.Ordinal) && !res.Contains(p, StringComparer.OrdinalIgnoreCase))
			{
				res.Add(p);
			}
		}
	}

	private static (int Start, int End)? WaterQuads(string d)
	{
		int num = d.IndexOf("<WaterQuads", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return null;
		}
		int num2 = d.IndexOf("</WaterQuads>", num, StringComparison.OrdinalIgnoreCase);
		if (num2 <= num)
		{
			return null;
		}
		return (num, num2);
	}

	private static int? WaterMaxAlpha(byte[] bytes)
	{
		string text = TextEncoding(bytes).GetString(bytes);
		(int, int)? tuple = WaterQuads(text);
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			int? num = null;
			Regex waterAlphaAttr = WaterAlphaAttr;
			var (num2, _) = valueOrDefault;
			{
				foreach (Match item in waterAlphaAttr.Matches(text.Substring(num2, valueOrDefault.Item2 - num2)))
				{
					if (!float.TryParse(item.Groups[3].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
					{
						return null;
					}
					int num3 = (int)Math.Round(result);
					if (!num.HasValue || num3 > num)
					{
						num = num3;
					}
				}
				return num;
			}
		}
		return null;
	}

	public static string? WaterLevelOf(string path, byte[] bytes)
	{
		int? num = WaterMaxAlpha(bytes);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			string result = null;
			{
				foreach (var (text, num2) in WaterLevels)
				{
					if (valueOrDefault <= num2)
					{
						result = text;
					}
				}
				return result;
			}
		}
		return null;
	}

	public static bool? WaterEffect(string path, byte[] bytes)
	{
		int? num = WaterMaxAlpha(bytes);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			return valueOrDefault <= WaterLevels[0].Alpha;
		}
		return null;
	}

	public static byte[] WaterPatch(string path, byte[] live, string? level)
	{
		if (level == null)
		{
			level = "clear";
		}
		int alpha = WaterLevels.Where(((string Id, int Alpha) l) => string.Equals(l.Id, level, StringComparison.OrdinalIgnoreCase)).Select((Func<(string, int), int?>)(((string Id, int Alpha) l) => l.Alpha)).FirstOrDefault() ?? throw FormatUnknown(path);
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		(int, int) tuple = WaterQuads(text) ?? throw FormatUnknown(path);
		int n = 0;
		Regex waterAlphaAttr = WaterAlphaAttr;
		int item = tuple.Item1;
		string text2 = waterAlphaAttr.Replace(text.Substring(item, tuple.Item2 - item), (Match m) =>
		{
			n++;
			return m.Groups[1].Value + m.Groups[2].Value + alpha.ToString(CultureInfo.InvariantCulture) + m.Groups[2].Value;
		});
		if (n == 0)
		{
			throw FormatUnknown(path);
		}
		string text3 = text.Substring(0, tuple.Item1);
		string text4 = text;
		item = tuple.Item2;
		return encoding.GetBytes(text3 + text2 + text4.Substring(item, text4.Length - item));
	}

	public static byte[]? WaterUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		string text = TextEncoding(reference).GetString(reference);
		(int, int)? tuple = WaterQuads(text);
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			Dictionary<string, string[]> refAlpha = new Dictionary<string, string[]>(StringComparer.Ordinal);
			Regex weatherItem = WeatherItem;
			int num;
			(num, _) = valueOrDefault;
			foreach (Match item in weatherItem.Matches(text.Substring(num, valueOrDefault.Item2 - num)))
			{
				string[] array = (from x in WaterAlphaAttr.Matches(item.Value)
					select x.Groups[3].Value).ToArray();
				if (array.Length != 0)
				{
					refAlpha.TryAdd(Key(item.Value), array);
				}
			}
			if (refAlpha.Count == 0)
			{
				return null;
			}
			Encoding encoding = TextEncoding(live);
			string text2 = encoding.GetString(live);
			tuple = WaterQuads(text2);
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault2 = tuple.GetValueOrDefault();
				Regex weatherItem2 = WeatherItem;
				num = valueOrDefault2.Item1;
				string text3 = weatherItem2.Replace(text2.Substring(num, valueOrDefault2.Item2 - num), (Match m) =>
				{
					if (!refAlpha.TryGetValue(Key(m.Value), out string[] src))
					{
						return m.Value;
					}
					int i = 0;
					return WaterAlphaAttr.Replace(m.Value, (Match x) =>
					{
						string text6 = src[Math.Min(i++, src.Length - 1)];
						return x.Groups[1].Value + x.Groups[2].Value + text6 + x.Groups[2].Value;
					});
				});
				string text4 = text2.Substring(0, valueOrDefault2.Item1);
				string text5 = text2;
				num = valueOrDefault2.Item2;
				return encoding.GetBytes(text4 + text3 + text5.Substring(num, text5.Length - num));
			}
			return null;
		}
		return null;
		static string Key(string item)
		{
			return string.Join("|", from m in WaterQuadKey.Matches(item)
				select m.Groups[1].Value.ToLowerInvariant() + "=" + m.Groups[2].Value);
		}
	}

	private static RelFile LoadRel(byte[] bytes)
	{
		RelFile relFile = new RelFile();
		relFile.Load(bytes, null);
		return relFile;
	}

	public static bool? BlizzardEffect(string path, byte[] bytes)
	{
		List<Dat22Category> list;
		try
		{
			RelData[] relDatas = LoadRel(bytes).RelDatas;
			list = ((relDatas != null) ? relDatas.OfType<Dat22Category>().ToList() : null) ?? new List<Dat22Category>();
		}
		catch
		{
			return null;
		}
		Dictionary<uint, Dat22Category> dictionary = new Dictionary<uint, Dat22Category>();
		foreach (Dat22Category item in list)
		{
			dictionary.TryAdd(item.NameHash, item);
		}
		if (!dictionary.ContainsKey(3506430202u))
		{
			return null;
		}
		Dictionary<uint, uint> dictionary2 = new Dictionary<uint, uint>();
		foreach (Dat22Category item2 in list)
		{
			MetaHash[] array = item2.SubCategories ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash in array)
			{
				dictionary2.TryAdd(metaHash, item2.NameHash);
			}
		}
		int num = 0;
		HashSet<uint> hashSet = new HashSet<uint>();
		uint value = 3506430202u;
		Dat22Category value2;
		while (dictionary.TryGetValue(value, out value2) && hashSet.Add(value))
		{
			if (value2.ParentOverrides != 0)
			{
				return null;
			}
			num += value2.Volume;
			if (!dictionary2.TryGetValue(value, out value))
			{
				break;
			}
		}
		return num <= -6000;
	}

	public static byte[]? BlizzardUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		RelData[] relDatas = LoadRel(reference).RelDatas;
		Dictionary<MetaHash, short> dictionary = (from c in ((relDatas != null) ? relDatas.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>()
			group c by c.NameHash).ToDictionary((IGrouping<MetaHash, Dat22Category> g) => g.Key, (IGrouping<MetaHash, Dat22Category> g) => g.First().Volume);
		RelFile relFile = LoadRel(live);
		RelData[] relDatas2 = relFile.RelDatas;
		foreach (Dat22Category item in ((relDatas2 != null) ? relDatas2.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>())
		{
			uint num = item.NameHash;
			if ((num == 3506430202u || num == 480273725 || num == 3149982308u) && dictionary.TryGetValue(num, out var value))
			{
				item.Volume = value;
			}
		}
		return relFile.Save();
	}

	public static byte[] BlizzardPatch(string path, byte[] live, byte[]? payload)
	{
		RelFile relFile = LoadRel(live);
		int num = 0;
		RelData[] relDatas = relFile.RelDatas;
		foreach (Dat22Category item in ((relDatas != null) ? relDatas.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>())
		{
			uint num2 = item.NameHash;
			if (num2 == 3506430202u || num2 == 480273725 || num2 == 3149982308u)
			{
				item.Volume = -10000;
				num++;
			}
		}
		if (num == 0)
		{
			throw FormatUnknown(path);
		}
		return relFile.Save();
	}

	internal static List<Dat22Category> Categories(byte[] bytes)
	{
		RelData[] relDatas = LoadRel(bytes).RelDatas;
		return ((relDatas != null) ? relDatas.OfType<Dat22Category>().ToList() : null) ?? new List<Dat22Category>();
	}

	internal static int? ChainVolume(List<Dat22Category> cats, uint hash)
	{
		Dictionary<uint, Dat22Category> dictionary = new Dictionary<uint, Dat22Category>();
		foreach (Dat22Category cat in cats)
		{
			dictionary.TryAdd(cat.NameHash, cat);
		}
		if (!dictionary.ContainsKey(hash))
		{
			return null;
		}
		Dictionary<uint, uint> dictionary2 = new Dictionary<uint, uint>();
		foreach (Dat22Category cat2 in cats)
		{
			MetaHash[] array = cat2.SubCategories ?? Array.Empty<MetaHash>();
			foreach (MetaHash metaHash in array)
			{
				dictionary2.TryAdd(metaHash, cat2.NameHash);
			}
		}
		int num = 0;
		HashSet<uint> hashSet = new HashSet<uint>();
		uint value = hash;
		Dat22Category value2;
		while (dictionary.TryGetValue(value, out value2) && hashSet.Add(value))
		{
			if (value2.ParentOverrides != 0)
			{
				return null;
			}
			num += value2.Volume;
			if (!dictionary2.TryGetValue(value, out value))
			{
				break;
			}
		}
		return num;
	}

	private static HashSet<uint> Subtree(List<Dat22Category> cats, IEnumerable<uint> roots)
	{
		Dictionary<uint, Dat22Category> dictionary = new Dictionary<uint, Dat22Category>();
		foreach (Dat22Category cat in cats)
		{
			dictionary.TryAdd(cat.NameHash, cat);
		}
		HashSet<uint> hashSet = new HashSet<uint>();
		Queue<uint> queue = new Queue<uint>(roots);
		while (queue.Count > 0)
		{
			uint num = queue.Dequeue();
			if (dictionary.TryGetValue(num, out var value) && hashSet.Add(num))
			{
				MetaHash[] array = value.SubCategories ?? Array.Empty<MetaHash>();
				foreach (MetaHash metaHash in array)
				{
					queue.Enqueue(metaHash);
				}
			}
		}
		return hashSet;
	}

	private static bool AllMuted(List<Dat22Category> cats, HashSet<uint> hashes)
	{
		return cats.Where((Dat22Category c) => hashes.Contains(c.NameHash)).All((Dat22Category c) => c.Volume <= -6000);
	}

	private static byte[] MuteTrees(string path, byte[] live, uint required, uint[] roots)
	{
		return SetVolumes(path, live, required, ((IEnumerable<uint>)Subtree(Categories(live), roots)).ToDictionary((Func<uint, uint>)((uint h) => h), (Func<uint, short>)((uint _) => -10000)));
	}

	private static byte[]? RestoreTrees(byte[] live, byte[]? reference, uint[] roots)
	{
		if (reference == null)
		{
			return null;
		}
		HashSet<uint> hashSet = Subtree(Categories(live), roots);
		hashSet.UnionWith(Subtree(Categories(reference), roots));
		return RestoreVolumes(live, reference, hashSet.ToArray());
	}

	public static bool? AmbienceEffect(string path, byte[] bytes)
	{
		if (!IsGameDat151(path))
		{
			if (!IsSoundsDat54(path))
			{
				return null;
			}
			return SilenceEffect(bytes);
		}
		return AmbientWorldBuried(bytes);
	}

	public static bool? AmbienceCategoriesMuted(string path, byte[] bytes)
	{
		List<Dat22Category> list;
		try
		{
			list = Categories(bytes);
		}
		catch
		{
			return null;
		}
		if (!list.Any((Dat22Category c) => (uint)c.NameHash == 2390610912u))
		{
			return null;
		}
		return AllMuted(list, Subtree(list, AmbienceCategories));
	}

	public static byte[] AmbiencePatch(string path, byte[] live, byte[]? payload)
	{
		if (!IsGameDat151(path))
		{
			if (!IsSoundsDat54(path))
			{
				return MuteTrees(path, live, 2390610912u, AmbienceCategories);
			}
			return SilencePatch(path, live);
		}
		return AmbientWorldBury(path, MusicRulesPatch(live));
	}

	public static byte[]? AmbienceUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (!IsGameDat151(path))
		{
			if (!IsSoundsDat54(path))
			{
				return RestoreTrees(live, reference, AmbienceCategories);
			}
			return SilenceUnpatch(live, reference);
		}
		byte[] array = MusicRulesUnpatch(live, reference);
		if (array == null)
		{
			return null;
		}
		return AmbientWorldUnbury(array, reference);
	}

	public static bool AmbienceVanillaExcept(string path, byte[] live, byte[] vanilla)
	{
		if (!IsSoundsDat54(path))
		{
			if (!IsGameDat151(path))
			{
				return CategoriesVanillaExcept("ambience")(path, live, vanilla);
			}
			return false;
		}
		return AmbientMixRules.SoundsVanillaExcept(live, vanilla, HitSounds.SameExceptHits);
	}

	public static bool IsGameDat151(string path)
	{
		return path.Replace('\\', '/').EndsWith("/game.dat151.rel", StringComparison.OrdinalIgnoreCase);
	}

	private static Dictionary<uint, int> MusicRuleOffsets(byte[] bytes)
	{
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		Span<byte> span = bytes.AsSpan();
		Span<byte> span2 = stackalloc byte[4];
		uint[] musicLoopRules = MusicLoopRules;
		foreach (uint num in musicLoopRules)
		{
			BitConverter.TryWriteBytes(span2, num);
			int num2 = span.IndexOf(span2);
			if (num2 >= 0 && num2 + 8 <= bytes.Length)
			{
				int num3 = num2 + 1;
				if (span.Slice(num3, span.Length - num3).IndexOf(span2) < 0)
				{
					dictionary[num] = num2 + 4;
				}
			}
		}
		return dictionary;
	}

	internal static bool? MusicRulesMuted(byte[] bytes)
	{
		Dictionary<uint, int> dictionary = MusicRuleOffsets(bytes);
		if (dictionary.Count == 0)
		{
			return null;
		}
		return dictionary.Values.All((int o) => BitConverter.ToUInt32(bytes, o) == 4061751802u);
	}

	private static byte[] MusicRulesPatch(byte[] live)
	{
		byte[] array = (byte[])live.Clone();
		foreach (int value in MusicRuleOffsets(live).Values)
		{
			BitConverter.TryWriteBytes(array.AsSpan(value, 4), 4061751802u);
		}
		return array;
	}

	private static byte[]? MusicRulesUnpatch(byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		Dictionary<uint, int> dictionary = MusicRuleOffsets(reference);
		byte[] array = (byte[])live.Clone();
		foreach (var (key, start) in MusicRuleOffsets(live))
		{
			uint value = (dictionary.TryGetValue(key, out var value2) ? BitConverter.ToUInt32(reference, value2) : 1155669136u);
			BitConverter.TryWriteBytes(array.AsSpan(start, 4), value);
		}
		return array;
	}

	private static List<BuryField> BuryFields(RelFile rel, byte[] bytes, bool withAlarms)
	{
		List<BuryField> res = new List<BuryField>();
		RelData[] array = rel.RelDatas ?? Array.Empty<RelData>();
		foreach (RelData relData in array)
		{
			int num = (int)(8 + relData.DataOffset);
			RelData relData2 = relData;
			if (!(relData2 is Dat151AmbientZone dat151AmbientZone))
			{
				if (!(relData2 is Dat151AmbientRule dat151AmbientRule))
				{
					if (relData2 is Dat151StaticEmitter dat151StaticEmitter)
					{
						Dat151StaticEmitter dat151StaticEmitter2 = dat151StaticEmitter;
						if (withAlarms || dat151StaticEmitter2.Alarm.Hash == 0)
						{
							Add(relData, BuryKind.Emitter, num + 16, dat151StaticEmitter2.Position.X, dat151StaticEmitter2.Position.Y, dat151StaticEmitter2.Position.Z);
						}
					}
				}
				else
				{
					Dat151AmbientRule dat151AmbientRule2 = dat151AmbientRule;
					Add(relData, BuryKind.Rule, num + 16, dat151AmbientRule2.Position.X, dat151AmbientRule2.Position.Y, dat151AmbientRule2.Position.Z);
				}
			}
			else
			{
				Dat151AmbientZone dat151AmbientZone2 = dat151AmbientZone;
				Add(relData, BuryKind.ZoneActivation, num + 16, dat151AmbientZone2.ActivationZoneCentre.X, dat151AmbientZone2.ActivationZoneCentre.Y, dat151AmbientZone2.ActivationZoneCentre.Z);
				Add(relData, BuryKind.ZonePositioning, num + 96, dat151AmbientZone2.PositioningZoneCentre.X, dat151AmbientZone2.PositioningZoneCentre.Y, dat151AmbientZone2.PositioningZoneCentre.Z);
			}
		}
		return res;
		void Add(RelData d, BuryKind kind, int vec, float x, float y, float z)
		{
			if (vec < 0 || vec + 12 > bytes.Length || !Same(vec, x) || !Same(vec + 4, y) || !Same(vec + 8, z))
			{
				throw new InvalidDataException($"game.dat151: {kind} {d.NameHash} - position field not found");
			}
			res.Add(new BuryField(d.NameHash, kind, vec + 8));
		}
		bool Same(int o, float v)
		{
			return BitConverter.ToInt32(bytes, o) == BitConverter.SingleToInt32Bits(v);
		}
	}

	public static bool? AmbientWorldBuried(byte[] bytes)
	{
		List<Dat151AmbientZone> list;
		try
		{
			RelData[] relDatas = LoadRel(bytes).RelDatas;
			list = ((relDatas != null) ? relDatas.OfType<Dat151AmbientZone>().ToList() : null) ?? new List<Dat151AmbientZone>();
		}
		catch
		{
			return null;
		}
		if (list.Count == 0)
		{
			return null;
		}
		return list.All((Dat151AmbientZone z) => z.ActivationZoneCentre.Z <= -5000f);
	}

	private static byte[] AmbientWorldBury(string path, byte[] live)
	{
		RelFile relFile;
		try
		{
			relFile = LoadRel(live);
		}
		catch
		{
			return live;
		}
		RelData[] relDatas = relFile.RelDatas;
		if (relDatas == null || !relDatas.OfType<Dat151AmbientZone>().Any())
		{
			return live;
		}
		List<BuryField> list;
		try
		{
			list = BuryFields(relFile, live, withAlarms: false);
		}
		catch (InvalidDataException)
		{
			throw FormatUnknown(path);
		}
		byte[] array = (byte[])live.Clone();
		foreach (BuryField item in list)
		{
			BitConverter.TryWriteBytes(array.AsSpan(item.Offset, 4), -10000f);
		}
		return array;
	}

	private static byte[]? AmbientWorldUnbury(byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		Dictionary<(uint, BuryKind), float> dictionary = new Dictionary<(uint, BuryKind), float>();
		try
		{
			RelData[] array = LoadRel(reference).RelDatas ?? Array.Empty<RelData>();
			foreach (RelData relData in array)
			{
				if (!(relData is Dat151AmbientZone dat151AmbientZone))
				{
					if (!(relData is Dat151AmbientRule dat151AmbientRule))
					{
						if (relData is Dat151StaticEmitter dat151StaticEmitter)
						{
							dictionary[(relData.NameHash, BuryKind.Emitter)] = dat151StaticEmitter.Position.Z;
						}
					}
					else
					{
						dictionary[(relData.NameHash, BuryKind.Rule)] = dat151AmbientRule.Position.Z;
					}
				}
				else
				{
					dictionary[(relData.NameHash, BuryKind.ZoneActivation)] = dat151AmbientZone.ActivationZoneCentre.Z;
					dictionary[(relData.NameHash, BuryKind.ZonePositioning)] = dat151AmbientZone.PositioningZoneCentre.Z;
				}
			}
		}
		catch
		{
			return null;
		}
		RelFile rel;
		try
		{
			rel = LoadRel(live);
		}
		catch
		{
			return null;
		}
		List<BuryField> list;
		try
		{
			list = BuryFields(rel, live, withAlarms: true);
		}
		catch (InvalidDataException)
		{
			return null;
		}
		byte[] array2 = (byte[])live.Clone();
		foreach (BuryField item in list)
		{
			if (dictionary.TryGetValue((item.Name, item.Kind), out var value))
			{
				BitConverter.TryWriteBytes(array2.AsSpan(item.Offset, 4), value);
			}
		}
		return array2;
	}

	public static bool? CollisionsEffect(string path, byte[] bytes)
	{
		List<Dat22Category> list;
		try
		{
			list = Categories(bytes);
		}
		catch
		{
			return null;
		}
		Dat22Category dat22Category = list.FirstOrDefault((Dat22Category x) => (uint)x.NameHash == 2521102148u);
		if (dat22Category == null)
		{
			return null;
		}
		if (dat22Category.Volume > -900)
		{
			return false;
		}
		return dat22Category.Volume > -6000 || AllMuted(list, Subtree(list, CollisionCategories));
	}

	public static string? CollisionsLevel(string path, byte[] bytes)
	{
		try
		{
			Dat22Category c = Categories(bytes).FirstOrDefault((Dat22Category x) => (uint)x.NameHash == 2521102148u);
			if (c == null || c.Volume > -900)
			{
				return null;
			}
			return CollisionLevels.OrderBy(((string Id, short Volume) l) => Math.Abs(l.Volume - c.Volume)).First().Id;
		}
		catch
		{
			return null;
		}
	}

	public static byte[] CollisionsPatch(string path, byte[] live, string? level)
	{
		return CollisionsPatchFrom(path, live, null, level);
	}

	public static byte[] CollisionsPatchFrom(string path, byte[] live, byte[]? reference, string? level)
	{
		(string, short) tuple = CollisionLevels.FirstOrDefault(((string Id, short Volume) l) => l.Id == level);
		if (tuple.Item1 == null)
		{
			tuple = CollisionLevels[0];
		}
		List<Dat22Category> list = Categories(live);
		List<Dat22Category> list2 = null;
		if (reference != null)
		{
			try
			{
				list2 = Categories(reference);
			}
			catch
			{
				list2 = null;
			}
			if (list2 == null || !list2.Any((Dat22Category c) => (uint)c.NameHash == 2521102148u))
			{
				list2 = null;
			}
		}
		Dictionary<uint, short> dictionary = ((IEnumerable<Dat22Category>)(list2 ?? list)).GroupBy((Func<Dat22Category, uint>)((Dat22Category c) => c.NameHash)).ToDictionary((IGrouping<uint, Dat22Category> g) => g.Key, (IGrouping<uint, Dat22Category> g) => g.First().Volume);
		if (!dictionary.TryGetValue(2521102148u, out var value))
		{
			throw FormatUnknown(path);
		}
		bool flag = tuple.Item2 <= -6000;
		int num = tuple.Item2 - value;
		Dictionary<uint, short> dictionary2 = new Dictionary<uint, short>();
		foreach (uint h in Subtree(list, CollisionCategories))
		{
			if (h == 2521102148u)
			{
				dictionary2[h] = tuple.Item2;
				continue;
			}
			int num2 = (dictionary.TryGetValue(h, out var value2) ? value2 : list.First((Dat22Category c) => (uint)c.NameHash == h).Volume) + num;
			if (flag)
			{
				num2 = Math.Min(num2, -6000);
			}
			dictionary2[h] = (short)Math.Clamp(num2, -32768, 32767);
		}
		return SetVolumes(path, live, 2521102148u, dictionary2);
	}

	public static byte[]? CollisionsUnpatch(string path, byte[] live, byte[]? reference)
	{
		return RestoreTrees(live, reference, CollisionCategories);
	}

	private static byte[] SetVolumes(string path, byte[] live, uint required, IReadOnlyDictionary<uint, short> volumes)
	{
		RelFile relFile = LoadRel(live);
		bool flag = false;
		RelData[] relDatas = relFile.RelDatas;
		foreach (Dat22Category item in ((relDatas != null) ? relDatas.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>())
		{
			if (volumes.TryGetValue(item.NameHash, out var value))
			{
				item.Volume = value;
				flag |= (uint)item.NameHash == required;
			}
		}
		if (!flag)
		{
			throw FormatUnknown(path);
		}
		return relFile.Save();
	}

	private static byte[]? RestoreVolumes(byte[] live, byte[]? reference, uint[] hashes)
	{
		if (reference == null)
		{
			return null;
		}
		RelData[] relDatas = LoadRel(reference).RelDatas;
		Dictionary<MetaHash, short> dictionary = (from c in ((relDatas != null) ? relDatas.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>()
			group c by c.NameHash).ToDictionary((IGrouping<MetaHash, Dat22Category> g) => g.Key, (IGrouping<MetaHash, Dat22Category> g) => g.First().Volume);
		RelFile relFile = LoadRel(live);
		RelData[] relDatas2 = relFile.RelDatas;
		foreach (Dat22Category item in ((relDatas2 != null) ? relDatas2.OfType<Dat22Category>() : null) ?? Enumerable.Empty<Dat22Category>())
		{
			if (Enumerable.Contains<uint>(hashes, item.NameHash) && dictionary.TryGetValue(item.NameHash, out var value))
			{
				item.Volume = value;
			}
		}
		return relFile.Save();
	}

	public static Func<string, byte[], byte[], bool> CategoriesVanillaExcept(string ownId)
	{
		(string, uint[])[] source = new (string, uint[])[5]
		{
			("blizzard", WindCategories),
			("ambience", AmbienceCategories),
			("collisions", CollisionCategories),
			("norain", RainSoundCategories),
			("thunder", ThunderSoundCategories)
		};
		uint[] roots = source.Where(((string Id, uint[] Roots) g) => g.Id != ownId).SelectMany(((string Id, uint[] Roots) g) => g.Roots).ToArray();
		return (string path, byte[] live, byte[] vanilla) =>
		{
			try
			{
				uint[] hashes = Subtree(Categories(vanilla), roots).ToArray();
				byte[] array = RestoreVolumes(live, vanilla, hashes);
				return array != null && array.AsSpan().SequenceEqual(LoadRel(vanilla).Save());
			}
			catch
			{
				return false;
			}
		};
	}

	internal static (int Major, int Minor)? DxbcShaderModel(byte[]? bc)
	{
		try
		{
			if (bc == null || bc.Length < 32 || bc[0] != 68 || bc[1] != 88 || bc[2] != 66 || bc[3] != 67)
			{
				return null;
			}
			int num = BitConverter.ToInt32(bc, 28);
			for (int i = 0; i < num; i++)
			{
				int num2 = BitConverter.ToInt32(bc, 32 + 4 * i);
				if (num2 < 0 || num2 + 12 > bc.Length)
				{
					return null;
				}
				string text = Encoding.ASCII.GetString(bc, num2, 4);
				if (!(text != "SHDR") || !(text != "SHEX"))
				{
					uint num3 = BitConverter.ToUInt32(bc, num2 + 8);
					return ((int)((num3 >> 4) & 0xF), (int)(num3 & 0xF));
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	internal static bool FitsDeclaredModel(FxcShader s)
	{
		(int, int)? tuple = DxbcShaderModel(s.ByteCode);
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 >= s.VersionMajor)
			{
				if (valueOrDefault.Item1 == s.VersionMajor)
				{
					return valueOrDefault.Item2 <= s.VersionMinor;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	internal static (byte[] Code, byte Minor) SnowStub(string path, int? screenOffset)
	{
		string text = Leaf(path).ToLowerInvariant();
		bool flag = text.EndsWith("ms.fxc", StringComparison.Ordinal);
		bool flag2 = text.EndsWith("ms0.fxc", StringComparison.Ordinal);
		if (!flag && !flag2)
		{
			return (Code: SnowStub40, Minor: 0);
		}
		return screenOffset switch
		{
			224 => (Code: flag ? SnowStubMs224 : SnowStubMs0224, Minor: (byte)1), 
			240 => (Code: flag ? SnowStubMs240 : SnowStubMs0240, Minor: (byte)1), 
			_ => throw new InvalidDataException(Loc.T("errors.otherTweaks.snowLayout", ("file", Leaf(path)))), 
		};
	}

	private static FxcFile LoadFxc(string path, byte[] bytes)
	{
		FxcFile fxcFile = new FxcFile();
		fxcFile.Load(bytes, new RpfBinaryFileEntry
		{
			Name = Leaf(path)
		});
		return fxcFile;
	}

	private static List<FxcShader> SnowShaders(FxcFile f)
	{
		return (f.Shaders ?? Array.Empty<FxcShader>()).Where((FxcShader s) => s.Type == FxcShaderType.PixelShader && s.Name == "PS_snow" && s.ByteCode != null).ToList();
	}

	public static bool? SnowEffect(string path, byte[] bytes)
	{
		List<FxcShader> list;
		try
		{
			list = SnowShaders(LoadFxc(path, bytes));
		}
		catch
		{
			return null;
		}
		if (list.Count == 0)
		{
			return null;
		}
		return list.All((FxcShader s) => s.ByteCode.AsSpan().IndexOf(SnowBlendLiteral) < 0 && FitsDeclaredModel(s));
	}

	public static bool SnowVanillaLike(string path, byte[] bytes)
	{
		try
		{
			List<FxcShader> list = SnowShaders(LoadFxc(path, bytes));
			return list.Count > 0 && list.All((FxcShader s) => VanillaSnowPs.Contains(OtherTweaksService.Sha(s.ByteCode)));
		}
		catch
		{
			return false;
		}
	}

	public static byte[]? SnowUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		FxcFile f = LoadFxc(path, reference);
		List<FxcShader> list = SnowShaders(f);
		if (list.Count == 0 || !list.All((FxcShader fxcShader2) => VanillaSnowPs.Contains(OtherTweaksService.Sha(fxcShader2.ByteCode))))
		{
			return null;
		}
		FxcFile fxcFile = LoadFxc(path, live);
		if (ScreenSizeOffset(fxcFile) != ScreenSizeOffset(f))
		{
			return null;
		}
		foreach (FxcShader s in SnowShaders(fxcFile))
		{
			FxcShader fxcShader = list.FirstOrDefault((FxcShader t) => t.Name == s.Name);
			if (fxcShader == null)
			{
				return null;
			}
			s.ByteCode = fxcShader.ByteCode;
			s.VersionMajor = fxcShader.VersionMajor;
			s.VersionMinor = fxcShader.VersionMinor;
		}
		return fxcFile.Save();
	}

	private static int? ScreenSizeOffset(FxcFile f)
	{
		return (f.Variables1 ?? Array.Empty<FxcVariable>()).Concat(f.Variables2 ?? Array.Empty<FxcVariable>()).Concat(f.GlobalVariables ?? Array.Empty<FxcVariable>()).FirstOrDefault((FxcVariable v) => v.Name1 == "globalScreenSize" || v.Name2 == "globalScreenSize")?.Offset;
	}

	public static byte[] SnowPatch(string path, byte[] live, byte[]? payload)
	{
		if (payload == null)
		{
			throw new FileNotFoundException(Loc.T("errors.otherTweaks.payloadMissing", ("file", path)));
		}
		FxcFile fxcFile = LoadFxc(path, live);
		FxcFile fxcFile2 = LoadFxc(path, payload);
		int? num = ScreenSizeOffset(fxcFile);
		if (num != ScreenSizeOffset(fxcFile2))
		{
			throw new InvalidDataException(Loc.T("errors.otherTweaks.snowLayout", ("file", Leaf(path))));
		}
		if (!(fxcFile2.Shaders ?? Array.Empty<FxcShader>()).Any((FxcShader t) => t.Type == FxcShaderType.PixelShader && t.Name == "PS_snow"))
		{
			throw FormatUnknown(path);
		}
		(byte[] Code, byte Minor) tuple = SnowStub(path, num);
		byte[] item = tuple.Code;
		byte item2 = tuple.Minor;
		int num2 = 0;
		foreach (FxcShader item3 in (fxcFile.Shaders ?? Array.Empty<FxcShader>()).Where((FxcShader s) => s.Type == FxcShaderType.PixelShader && s.Name == "PS_snow"))
		{
			item3.ByteCode = item;
			item3.VersionMajor = 4;
			item3.VersionMinor = item2;
			num2++;
		}
		if (num2 == 0)
		{
			throw FormatUnknown(path);
		}
		return fxcFile.Save();
	}

	private static XDocument DoorTuningDoc(byte[] bytes)
	{
		if (bytes.Length >= 4 && bytes[0] == 80 && bytes[1] == 83 && bytes[2] == 73 && bytes[3] == 78)
		{
			PsoFile psoFile = new PsoFile();
			psoFile.Load(bytes);
			return XDocument.Parse(PsoXml.GetXml(psoFile));
		}
		return XDocument.Parse(XmlText(bytes));
	}

	private static float? Value(XElement? e)
	{
		if (!float.TryParse((e?.Attribute("value")?.Value ?? e?.Value)?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	private static List<XElement> GateMappings(XElement root)
	{
		return root.Element("ModelToTuneMapping")?.Elements("Item").Where((XElement i) => string.Equals(i.Element("ModelName")?.Value?.Trim(), "prop_lrggate_02_ld", StringComparison.OrdinalIgnoreCase)).ToList() ?? new List<XElement>();
	}

	private static XElement? NamedTuning(XElement root, string? name)
	{
		return root.Element("NamedTuningArray")?.Elements("Item").FirstOrDefault((XElement i) => string.Equals(i.Element("Name")?.Value?.Trim(), name?.Trim(), StringComparison.OrdinalIgnoreCase));
	}

	private static bool? FastTuning(XElement root, string? tuningName)
	{
		XElement xElement = NamedTuning(root, tuningName)?.Element("Tuning");
		if (xElement == null)
		{
			return false;
		}
		float? num = Value(xElement.Element("AutoOpenRate"));
		float? num2 = Value(xElement.Element("AutoOpenRadiusModifier"));
		if (!num.HasValue && !num2.HasValue)
		{
			return null;
		}
		return num >= 1f || num2 >= 2f;
	}

	public static bool? GatesEffect(string path, byte[] bytes)
	{
		XElement root;
		try
		{
			root = DoorTuningDoc(bytes).Root;
		}
		catch
		{
			return null;
		}
		if (root?.Element("ModelToTuneMapping") == null || root.Element("NamedTuningArray") == null)
		{
			return null;
		}
		List<bool?> list = (from m in GateMappings(root)
			select FastTuning(root, m.Element("TuningName")?.Value)).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		if (list.Any((bool? f) => !f.HasValue))
		{
			return null;
		}
		if (!list.All((bool? f) => f == true))
		{
			if (!list.All((bool? f) => f == false))
			{
				return null;
			}
			return false;
		}
		return true;
	}

	public static byte[] GatesPatch(string path, byte[] live, byte[]? payload)
	{
		if (payload != null && OtherTweaksService.Sha(live) == "f052c5f3f36b869faa6381fa6fc91c1831c237ef0ab68b54e9379cd7db60e76d")
		{
			return payload;
		}
		XDocument xDocument;
		try
		{
			xDocument = DoorTuningDoc(live);
		}
		catch
		{
			throw FormatUnknown(path);
		}
		XElement xElement = xDocument.Root ?? throw FormatUnknown(path);
		XElement xElement2 = xElement.Element("NamedTuningArray") ?? throw FormatUnknown(path);
		XElement xElement3 = xElement.Element("ModelToTuneMapping") ?? throw FormatUnknown(path);
		List<XElement> list = GateMappings(xElement);
		if (list.Count == 0)
		{
			XElement xElement4 = new XElement("Item", new XElement("ModelName", "prop_lrggate_02_ld"), new XElement("TuningName", "LargeGate"));
			xElement3.Add(xElement4);
			list.Add(xElement4);
		}
		string text = list[0].Element("TuningName")?.Value?.Trim();
		XElement xElement5 = NamedTuning(xElement, "CustomDoorRange");
		if (xElement5 == null)
		{
			xElement5 = new XElement(NamedTuning(xElement, string.Equals(text, "CustomDoorRange", StringComparison.OrdinalIgnoreCase) ? "LargeGate" : text) ?? NamedTuning(xElement, "LargeGate") ?? throw FormatUnknown(path));
			xElement5.SetElementValue("Name", "CustomDoorRange");
			xElement2.Add(xElement5);
		}
		XElement? tuning = xElement5.Element("Tuning") ?? throw FormatUnknown(path);
		SetValue(tuning, "AutoOpenRadiusModifier", "4.985000");
		SetValue(tuning, "AutoOpenRate", "5.510000");
		foreach (XElement item in list)
		{
			item.SetElementValue("TuningName", "CustomDoorRange");
		}
		return DoorTuningXml(xDocument);
	}

	public static byte[]? GatesUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference != null)
		{
			XElement root = DoorTuningDoc(reference).Root;
			if (root != null)
			{
				string text = GateMappings(root).FirstOrDefault()?.Element("TuningName")?.Value?.Trim() ?? "LargeGate";
				XElement xElement = NamedTuning(root, text);
				XDocument xDocument = DoorTuningDoc(live);
				XElement root2 = xDocument.Root;
				if (root2 != null)
				{
					XElement xElement2 = root2.Element("NamedTuningArray");
					if (xElement2 != null && root2.Element("ModelToTuneMapping") != null)
					{
						List<XElement> list = GateMappings(root2);
						if (list.Count == 0)
						{
							return live;
						}
						XElement xElement3 = NamedTuning(root2, text);
						if (xElement3 == null)
						{
							if (xElement == null)
							{
								return null;
							}
							xElement2.Add(new XElement(xElement));
						}
						else if (FastTuning(root2, text) == true)
						{
							XElement xElement4 = xElement?.Element("Tuning");
							if (xElement4 != null)
							{
								XElement xElement5 = xElement3.Element("Tuning");
								if (xElement5 != null)
								{
									string[] array = new string[2] { "AutoOpenRate", "AutoOpenRadiusModifier" };
									foreach (string text2 in array)
									{
										string text3 = xElement4.Element(text2)?.Attribute("value")?.Value;
										if (text3 != null)
										{
											SetValue(xElement5, text2, text3);
										}
									}
								}
							}
						}
						foreach (XElement item in list)
						{
							item.SetElementValue("TuningName", text);
						}
						return DoorTuningXml(xDocument);
					}
				}
				return null;
			}
		}
		return null;
	}

	private static byte[] DoorTuningXml(XDocument doc)
	{
		foreach (XElement item in doc.Root.DescendantsAndSelf())
		{
			item.Attribute("itemType")?.Remove();
		}
		using MemoryStream memoryStream = new MemoryStream();
		using (XmlWriter writer = XmlWriter.Create(memoryStream, new XmlWriterSettings
		{
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			Indent = true,
			IndentChars = "  ",
			NewLineChars = "\n"
		}))
		{
			doc.Save(writer);
		}
		return memoryStream.ToArray();
	}

	private static void SetValue(XElement tuning, string name, string value)
	{
		XElement xElement = tuning.Element(name);
		if (xElement == null)
		{
			tuning.Add(xElement = new XElement(name));
		}
		xElement.SetAttributeValue("value", value);
	}

	private static bool IsPsoFile(byte[] b)
	{
		if (b.Length >= 4 && b[0] == 80 && b[1] == 83 && b[2] == 73)
		{
			return b[3] == 78;
		}
		return false;
	}

	private static List<PsoExplTag> PsoExplTags(byte[] bytes)
	{
		PsoFile psoFile = new PsoFile();
		psoFile.Load(bytes);
		PsoSchemaSection schemaSection = psoFile.SchemaSection;
		object obj;
		if (schemaSection == null)
		{
			obj = null;
		}
		else
		{
			PsoElementInfo[] entries = schemaSection.Entries;
			obj = ((entries != null) ? entries.OfType<PsoStructureInfo>().FirstOrDefault((PsoStructureInfo x) => x.IndexInfo.NameHash == MetaName.CExplosionTagData) : null);
		}
		if (obj == null)
		{
			throw new InvalidDataException("explosion: no CExplosionTagData in schema");
		}
		int structureLength = ((PsoStructureInfo)obj).StructureLength;
		PsoStructureEntryInfo psoStructureEntryInfo = ((PsoStructureInfo)obj).Entries?.FirstOrDefault((PsoStructureEntryInfo e) => e.EntryNameHash == MetaName.camShakeName);
		PsoStructureEntryInfo psoStructureEntryInfo2 = ((PsoStructureInfo)obj).Entries?.FirstOrDefault((PsoStructureEntryInfo e) => e.EntryNameHash == MetaName.camShake);
		if (structureLength <= 0 || psoStructureEntryInfo == null || psoStructureEntryInfo2 == null || psoStructureEntryInfo2.Type != PsoDataType.Float || psoStructureEntryInfo.Type != PsoDataType.String || psoStructureEntryInfo.DataOffset + 4 > structureLength || psoStructureEntryInfo2.DataOffset + 4 > structureLength)
		{
			throw new InvalidDataException("explosion: no shake fields in schema");
		}
		List<PsoDataMappingEntry> list = psoFile.DataMapSection?.Entries?.Where((PsoDataMappingEntry e) => e.NameHash == MetaName.CExplosionTagData).ToList();
		if (list == null || list.Count == 0)
		{
			throw new InvalidDataException("explosion: no CExplosionTagData blocks");
		}
		List<int> list2 = new List<int>();
		foreach (PsoDataMappingEntry item in list)
		{
			if (item.Length % structureLength != 0 || item.Offset < 0 || item.Offset + item.Length > bytes.Length)
			{
				throw new InvalidDataException("explosion: CExplosionTagData block length mismatch");
			}
			for (int num = 0; num < item.Length / structureLength; num++)
			{
				list2.Add(item.Offset + num * structureLength);
			}
		}
		List<XElement> list3 = XDocument.Parse(PsoXml.GetXml(psoFile)).Root?.Element("aExplosionTagData")?.Elements("Item").ToList() ?? throw new InvalidDataException("explosion: no aExplosionTagData");
		if (list3.Count != list2.Count)
		{
			throw new InvalidDataException("explosion: record count mismatch");
		}
		List<PsoExplTag> list4 = new List<PsoExplTag>();
		for (int num2 = 0; num2 < list3.Count; num2++)
		{
			PsoExplTag psoExplTag = new PsoExplTag(list3[num2].Element("name")?.Value?.Trim() ?? "", list2[num2] + psoStructureEntryInfo.DataOffset, list2[num2] + psoStructureEntryInfo2.DataOffset);
			ExplShake explShake = XmlShake(list3[num2]);
			ExplShake explShake2 = PsoShake(bytes, psoExplTag);
			if (explShake.Name != explShake2.Name || Math.Abs(explShake.Power - explShake2.Power) > 0.0001f)
			{
				throw new InvalidDataException("explosion: record does not match CodeWalker parse");
			}
			list4.Add(psoExplTag);
		}
		return list4;
	}

	private static ExplShake PsoShake(byte[] b, PsoExplTag t)
	{
		return new ExplShake(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(t.NameAt)), BinaryPrimitives.ReadSingleBigEndian(b.AsSpan(t.ShakeAt)));
	}

	private static void SetPsoShake(byte[] b, PsoExplTag t, ExplShake s)
	{
		BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(t.NameAt), s.Name);
		BinaryPrimitives.WriteSingleBigEndian(b.AsSpan(t.ShakeAt), s.Power);
	}

	private static uint ShakeNameHash(string? text)
	{
		string text2 = (text ?? "").Trim();
		if (text2.Length == 0)
		{
			return 0u;
		}
		if (text2.StartsWith("hash_", StringComparison.OrdinalIgnoreCase))
		{
			string text3 = text2;
			if (uint.TryParse(text3.Substring(5, text3.Length - 5), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				return result;
			}
		}
		return JenkHash.GenHash(text2.ToLowerInvariant());
	}

	private static ExplShake XmlShake(XElement item)
	{
		uint name = ShakeNameHash(item.Element("camShakeName")?.Value);
		XElement xElement = item.Element("camShake");
		return new ExplShake(name, ParsePower(xElement?.Attribute("value")?.Value ?? xElement?.Value));
	}

	private static float ParsePower(string? raw)
	{
		if (!float.TryParse(raw?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0f;
		}
		return result;
	}

	private static string XmlTextOf(string element)
	{
		int num = element.IndexOf('>');
		if (num >= 0)
		{
			int num2 = element.LastIndexOf('<');
			if (num2 > num)
			{
				int num3 = num + 1;
				return element.Substring(num3, num2 - num3);
			}
		}
		return "";
	}

	internal static List<(string Tag, ExplShake Shake)> ExplosionShakes(byte[] bytes)
	{
		if (IsPsoFile(bytes))
		{
			return (from t in PsoExplTags(bytes)
				select (Name: t.Name, PsoShake(bytes, t))).ToList();
		}
		return (XDocument.Parse(XmlText(bytes)).Root?.Element("aExplosionTagData")?.Elements("Item").ToList() ?? throw new InvalidDataException("explosion: no aExplosionTagData")).Select((XElement i) => (i.Element("name")?.Value?.Trim() ?? "", XmlShake(i))).ToList();
	}

	public static bool? ExplosionShakeEffect(string path, byte[] bytes)
	{
		List<(string, ExplShake)> list;
		try
		{
			list = ExplosionShakes(bytes);
		}
		catch
		{
			return null;
		}
		if (list.Count == 0)
		{
			return null;
		}
		return !list.Any(((string Tag, ExplShake Shake) t) => t.Shake.Shakes);
	}

	public static byte[] ExplosionShakePatch(string path, byte[] live, byte[]? payload)
	{
		try
		{
			if (IsPsoFile(live))
			{
				List<PsoExplTag> list = PsoExplTags(live);
				byte[] array = (byte[])live.Clone();
				foreach (PsoExplTag item in list)
				{
					SetPsoShake(array, item, new ExplShake(0u, 0f));
				}
				return PsoWithoutSignature(array);
			}
			if (ExplosionShakes(live).Count == 0)
			{
				throw FormatUnknown(path);
			}
			return XmlEdit(live, (string s) =>
			{
				s = XmlShakeValue.Replace(s, (Match m) => (ParsePower(m.Groups[2].Value) != 0f) ? (m.Groups[1].Value + "0.0" + m.Groups[3].Value) : m.Value);
				return XmlShakeNameFull.Replace(s, (Match m) => (ShakeNameHash(XmlTextOf(m.Value)) != 0) ? "<camShakeName />" : m.Value);
			});
		}
		catch (InvalidDataException)
		{
			throw FormatUnknown(path);
		}
		catch (XmlException)
		{
			throw FormatUnknown(path);
		}
	}

	public static byte[]? ExplosionShakeUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		try
		{
			Dictionary<string, ExplShake> want = new Dictionary<string, ExplShake>(StringComparer.OrdinalIgnoreCase);
			foreach (var (key, value) in ExplosionShakes(reference))
			{
				want.TryAdd(key, value);
			}
			if (IsPsoFile(live))
			{
				List<PsoExplTag> list = PsoExplTags(live);
				byte[] array = (byte[])live.Clone();
				bool flag = false;
				foreach (PsoExplTag item in list)
				{
					if (want.TryGetValue(item.Name, out var value2) && PsoShake(array, item) != value2)
					{
						SetPsoShake(array, item, value2);
						flag = true;
					}
				}
				return flag ? PsoWithoutSignature(array) : live;
			}
			bool unknown = false;
			byte[] array2 = XmlEdit(live, (string s) => XmlItem.Replace(s, (Match m) =>
			{
				string value3 = m.Value;
				Match match = XmlTagName.Match(value3);
				string text = ((match != null && match.Success) ? match.Groups[1].Value.Trim() : null);
				if (text == null || !want.TryGetValue(text, out var value4))
				{
					return value3;
				}
				if (XmlShake(XElement.Parse(value3)) == value4)
				{
					return value3;
				}
				string text2 = ((value4.Name == 0) ? null : (ExplShakeNames.TryGetValue(value4.Name, out string value5) ? value5 : null));
				if (value4.Name != 0 && text2 == null)
				{
					unknown = true;
					return value3;
				}
				string power = value4.Power.ToString("0.0#####", CultureInfo.InvariantCulture);
				value3 = XmlShakeValue.Replace(value3, (Match x) => x.Groups[1].Value + power + x.Groups[3].Value, 1);
				string replacement = ((text2 == null) ? "<camShakeName />" : ("<camShakeName>" + text2 + "</camShakeName>"));
				return XmlShakeNameAny.Replace(value3, replacement, 1);
			}));
			return unknown ? null : array2;
		}
		catch (InvalidDataException)
		{
			return null;
		}
		catch (XmlException)
		{
			return null;
		}
	}

	private static byte[] XmlEdit(byte[] bytes, Func<string, string> edit)
	{
		Encoding encoding;
		if (bytes.Length >= 2 && bytes[0] == byte.MaxValue && bytes[1] == 254)
		{
			encoding = Encoding.Unicode;
		}
		else
		{
			encoding = ((bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == byte.MaxValue) ? Encoding.BigEndianUnicode : Encoding.Latin1);
		}
		return encoding.GetBytes(edit(encoding.GetString(bytes)));
	}

	private static byte[] PsoWithoutSignature(byte[] bytes)
	{
		using MemoryStream memoryStream = new MemoryStream(bytes.Length);
		int i;
		int num;
		for (i = 0; i + 8 <= bytes.Length; i += num)
		{
			string text = Encoding.ASCII.GetString(bytes, i, 4);
			num = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i + 4));
			if (num < 8 || i + num > bytes.Length)
			{
				throw new InvalidDataException("explosion: broken PSO section");
			}
			bool flag;
			switch (text)
			{
			case "PSIN":
			case "PMAP":
			case "PSCH":
			case "STRF":
			case "STRS":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				memoryStream.Write(bytes, i, num);
			}
		}
		if (i != bytes.Length)
		{
			throw new InvalidDataException("explosion: trailing bytes after PSO sections");
		}
		return memoryStream.ToArray();
	}

	private static WeatherFx? ReadWeatherFx(byte[] bytes)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<(string, string, string)> list = new List<(string, string, string)>();
		try
		{
			XElement root = XDocument.Parse(XmlText(bytes)).Root;
			List<XElement> list2 = root?.Elements("WeatherTypes").ToList();
			if (root == null || list2 == null || list2.Count <= 0)
			{
				return null;
			}
			foreach (XElement item3 in root.Elements("WeatherGpuFx").SelectMany((XElement g) => g.Elements("Item")))
			{
				string text = item3.Element("Name")?.Value.Trim();
				if (!string.IsNullOrEmpty(text))
				{
					((item3.Element("driveType")?.Value.Trim() ?? "").Contains("RAIN", StringComparison.OrdinalIgnoreCase) ? hashSet : hashSet2).Add(text);
				}
			}
			foreach (XElement item4 in list2.SelectMany((XElement w) => w.Elements("Item")))
			{
				string item = item4.Element("Name")?.Value.Trim() ?? "";
				string[] rainFxTags = RainFxTags;
				foreach (string text2 in rainFxTags)
				{
					foreach (XElement item5 in item4.Elements(text2))
					{
						list.Add((item, text2, item5.Value.Trim()));
					}
				}
			}
			return new WeatherFx(hashSet, hashSet2, list);
		}
		catch (XmlException)
		{
			string text3 = TextEncoding(bytes).GetString(bytes);
			(int, int)? tuple = WeatherTypes(text3);
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault = tuple.GetValueOrDefault();
				int num2 = text3.IndexOf("<WeatherGpuFx", StringComparison.Ordinal);
				int num3 = ((num2 < 0) ? (-1) : text3.IndexOf("</WeatherGpuFx>", num2, StringComparison.Ordinal));
				int num;
				if (num2 >= 0 && num3 > num2)
				{
					Regex gpuFxItemRx = GpuFxItemRx;
					num = num2;
					foreach (Match item6 in gpuFxItemRx.Matches(text3.Substring(num, num3 - num)))
					{
						Match match2 = ItemName.Match(item6.Value);
						if (match2.Success)
						{
							Match match3 = DriveTypeRx.Match(item6.Value);
							((match3.Success && match3.Groups[1].Value.Contains("RAIN", StringComparison.OrdinalIgnoreCase)) ? hashSet : hashSet2).Add(match2.Groups[1].Value);
						}
					}
				}
				Regex weatherItem = WeatherItem;
				(num, _) = valueOrDefault;
				foreach (Match item7 in weatherItem.Matches(text3.Substring(num, valueOrDefault.Item2 - num)))
				{
					Match match5 = ItemName.Match(item7.Value);
					string item2 = (match5.Success ? match5.Groups[1].Value : "");
					foreach (Match item8 in FxTagRx.Matches(item7.Value))
					{
						list.Add((item2, Canon(item8.Groups[2].Value), item8.Groups[3].Value.Trim()));
					}
				}
				return new WeatherFx(hashSet, hashSet2, list);
			}
			return null;
		}
	}

	private static string Canon(string tag)
	{
		return RainFxTags.FirstOrDefault((string t) => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) ?? tag;
	}

	private static bool IsMainWeather(string path)
	{
		return string.Equals(path, "common/data/levels/gta5/weather.xml", StringComparison.OrdinalIgnoreCase);
	}

	public static bool IsAudioCategories(string path)
	{
		return path.Replace('\\', '/').EndsWith("/categories.dat22.rel", StringComparison.OrdinalIgnoreCase);
	}

	private static bool? NoRainFx(string path, byte[] bytes)
	{
		WeatherFx fx = ReadWeatherFx(bytes);
		if ((object)fx == null)
		{
			return null;
		}
		if (IsMainWeather(path) && !fx.HasType("RAIN"))
		{
			return null;
		}
		return !fx.Refs.Any(((string Type, string Tag, string Value) r) => fx.IsRain(r.Value));
	}

	public static bool? NoPuddlesEffect(string path, byte[] bytes)
	{
		WeatherFx fx = ReadWeatherFx(bytes);
		if ((object)fx == null)
		{
			return null;
		}
		if (IsMainWeather(path) && !fx.HasType("RAIN"))
		{
			return null;
		}
		if (fx.Refs.Any(((string Type, string Tag, string Value) r) => r.Tag == "GroundSettingName" && fx.IsRain(r.Value)))
		{
			return false;
		}
		return !IsMainWeather(path) || fx.Refs.Any(((string Type, string Tag, string Value) r) => r.Tag == "DropSettingName" && fx.IsRain(r.Value));
	}

	private static byte[] RainFxPatch(string path, byte[] live, string[] tags)
	{
		WeatherFx fx = ReadWeatherFx(live) ?? throw FormatUnknown(path);
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		(int, int) tuple = WeatherTypes(text) ?? throw FormatUnknown(path);
		Regex fxTagRx = FxTagRx;
		int item = tuple.Item1;
		string text2 = fxTagRx.Replace(text.Substring(item, tuple.Item2 - item), (Match m) => (!Enumerable.Contains(tags, Canon(m.Groups[2].Value)) || !fx.IsRain(m.Groups[3].Value)) ? m.Value : (m.Groups[1].Value + "-" + m.Groups[4].Value));
		string text3 = text.Substring(0, tuple.Item1);
		string text4 = text;
		item = tuple.Item2;
		return encoding.GetBytes(text3 + text2 + text4.Substring(item, text4.Length - item));
	}

	private static byte[]? RainFxUnpatch(byte[] live, byte[]? reference, string[] tags)
	{
		if (reference != null)
		{
			WeatherFx weatherFx = ReadWeatherFx(reference);
			if ((object)weatherFx != null)
			{
				Dictionary<(string, string), string> back = new Dictionary<(string, string), string>();
				foreach (var (text, text2, value) in weatherFx.Refs)
				{
					if (Enumerable.Contains(tags, text2) && weatherFx.IsRain(value))
					{
						back.TryAdd((text.ToUpperInvariant(), text2), value);
					}
				}
				Encoding encoding = TextEncoding(live);
				string text3 = encoding.GetString(live);
				(int, int)? tuple2 = WeatherTypes(text3);
				if (tuple2.HasValue)
				{
					(int, int) valueOrDefault = tuple2.GetValueOrDefault();
					Regex weatherItem = WeatherItem;
					int item = valueOrDefault.Item1;
					string text4 = weatherItem.Replace(text3.Substring(item, valueOrDefault.Item2 - item), (Match m) =>
					{
						Match match = ItemName.Match(m.Value);
						if (!match.Success)
						{
							return m.Value;
						}
						string type = match.Groups[1].Value.ToUpperInvariant();
						return FxTagRx.Replace(m.Value, (Match x) =>
						{
							string text7 = Canon(x.Groups[2].Value);
							string text8 = x.Groups[3].Value.Trim();
							string value2;
							return (!Enumerable.Contains(tags, text7) || (text8.Length != 0 && !(text8 == "-")) || !back.TryGetValue((type, text7), out value2)) ? x.Value : (x.Groups[1].Value + value2 + x.Groups[4].Value);
						});
					});
					string text5 = text3.Substring(0, valueOrDefault.Item1);
					string text6 = text3;
					item = valueOrDefault.Item2;
					return encoding.GetBytes(text5 + text4 + text6.Substring(item, text6.Length - item));
				}
				return null;
			}
		}
		return null;
	}

	public static byte[] NoPuddlesPatch(string path, byte[] live, byte[]? payload)
	{
		return RainFxPatch(path, live, GroundFxTags);
	}

	public static byte[]? NoPuddlesUnpatch(string path, byte[] live, byte[]? reference)
	{
		return RainFxUnpatch(live, reference, GroundFxTags);
	}

	private static bool? RainSoundMuted(byte[] bytes)
	{
		List<Dat22Category> list;
		try
		{
			list = Categories(bytes);
		}
		catch
		{
			return null;
		}
		int? num = ChainVolume(list, 973848687u);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault > -6000)
			{
				return false;
			}
			uint[] array = new uint[2] { 646232623u, 633103322u };
			foreach (uint h in array)
			{
				if (list.Any((Dat22Category c) => (uint)c.NameHash == h))
				{
					num = ChainVolume(list, h);
					if (!num.HasValue)
					{
						return null;
					}
					int valueOrDefault2 = num.GetValueOrDefault();
					if (valueOrDefault2 > -6000)
					{
						return false;
					}
				}
			}
			return true;
		}
		return null;
	}

	public static bool? NoRainEffect(string path, byte[] bytes)
	{
		if (!IsAudioCategories(path))
		{
			return NoRainFx(path, bytes);
		}
		return RainSoundMuted(bytes);
	}

	public static byte[] NoRainPatch(string path, byte[] live, byte[]? payload)
	{
		if (!IsAudioCategories(path))
		{
			return RainFxPatch(path, live, RainFxTags);
		}
		return SetVolumes(path, live, 973848687u, ((IEnumerable<uint>)RainSoundCategories).ToDictionary((Func<uint, uint>)((uint h) => h), (Func<uint, short>)((uint _) => -10000)));
	}

	public static byte[]? NoRainUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (!IsAudioCategories(path))
		{
			return RainFxUnpatch(live, reference, RainFxTags);
		}
		return RestoreVolumes(live, reference, RainSoundCategories);
	}

	private static string NormalizeWeather(string text, bool lightning, string[] tags)
	{
		if (lightning)
		{
			text = LightningAny.Replace(text, "$1$2*$2");
		}
		if (tags.Length != 0)
		{
			text = FxTagRx.Replace(text, (Match m) => (!Enumerable.Contains(tags, Canon(m.Groups[2].Value))) ? m.Value : (m.Groups[1].Value + "*" + m.Groups[4].Value));
		}
		return text;
	}

	private static Func<string, byte[], byte[], bool> WeatherVanillaExcept(bool lightning, string[] tags)
	{
		return (string path, byte[] live, byte[] vanilla) =>
		{
			try
			{
				return string.Equals(NormalizeWeather(TextEncoding(live).GetString(live), lightning, tags), NormalizeWeather(TextEncoding(vanilla).GetString(vanilla), lightning, tags), StringComparison.Ordinal);
			}
			catch
			{
				return false;
			}
		};
	}

	public static bool NoRainVanillaExcept(string path, byte[] live, byte[] vanilla)
	{
		if (!IsAudioCategories(path))
		{
			return WeatherVanillaExcept(lightning: true, Array.Empty<string>())(path, live, vanilla);
		}
		return CategoriesVanillaExcept("norain")(path, live, vanilla);
	}

	private static List<FxcShader> PuddleShaders(FxcFile f)
	{
		return (f.Shaders ?? Array.Empty<FxcShader>()).Where((FxcShader s) => s.Type == FxcShaderType.PixelShader && (s.Name == "PS_puddleMaskAndPassCombined" || s.Name == "PS_puddleTest") && s.ByteCode != null).ToList();
	}

	internal static bool? DxbcReadsTextures(byte[] bc)
	{
		try
		{
			if (bc.Length < 32 || bc[0] != 68 || bc[1] != 88 || bc[2] != 66 || bc[3] != 67)
			{
				return null;
			}
			int num = BitConverter.ToInt32(bc, 28);
			for (int i = 0; i < num; i++)
			{
				int num2 = BitConverter.ToInt32(bc, 32 + 4 * i);
				string text = Encoding.ASCII.GetString(bc, num2, 4);
				if (text != "SHDR" && text != "SHEX")
				{
					continue;
				}
				int num3 = num2 + 8;
				int num4 = BitConverter.ToInt32(bc, num3 + 4);
				int num5 = num3 + 4 * num4;
				if (num4 < 2 || num5 > bc.Length)
				{
					return null;
				}
				int num8;
				for (int j = num3 + 8; j < num5; j += 4 * num8)
				{
					uint num6 = BitConverter.ToUInt32(bc, j);
					uint num7 = num6 & 0x7FF;
					num8 = ((num7 == 53) ? BitConverter.ToInt32(bc, j + 4) : ((int)((num6 >> 24) & 0x7F)));
					if (num8 <= 0)
					{
						return null;
					}
					bool flag;
					switch (num7)
					{
					case 45u:
					case 46u:
					case 69u:
					case 70u:
					case 71u:
					case 72u:
					case 73u:
					case 74u:
					case 109u:
					case 126u:
					case 127u:
					case 128u:
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (flag)
					{
						return true;
					}
				}
				return false;
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	public static bool? PuddlesEffect(string path, byte[] bytes)
	{
		List<FxcShader> list;
		try
		{
			list = (from s in PuddleShaders(LoadFxc(path, bytes))
				where s.Name == "PS_puddleMaskAndPassCombined"
				select s).ToList();
		}
		catch
		{
			return null;
		}
		if (list.Count == 0)
		{
			return null;
		}
		foreach (FxcShader item in list)
		{
			bool? flag = DxbcReadsTextures(item.ByteCode);
			if (!flag.HasValue)
			{
				return null;
			}
			if (flag == true)
			{
				return false;
			}
		}
		return true;
	}

	public static bool PuddlesVanillaLike(string path, byte[] bytes)
	{
		try
		{
			List<FxcShader> list = PuddleShaders(LoadFxc(path, bytes));
			return list.Count > 0 && list.All((FxcShader s) => VanillaPuddlePs.Contains(OtherTweaksService.Sha(s.ByteCode)));
		}
		catch
		{
			return false;
		}
	}

	private static bool HasSampleIndex(byte[] bc)
	{
		return bc.AsSpan().IndexOf("SV_SampleIndex"u8) >= 0;
	}

	public static byte[] PuddlesPatch(string path, byte[] live, byte[]? payload)
	{
		FxcFile fxcFile = LoadFxc(path, live);
		int num = 0;
		foreach (FxcShader item in PuddleShaders(fxcFile))
		{
			bool flag = HasSampleIndex(item.ByteCode);
			bool flag2 = flag || item.VersionMajor > 4 || (item.VersionMajor == 4 && item.VersionMinor >= 1);
			FxcShader fxcShader = item;
			byte[] byteCode;
			if (item.Name == "PS_puddleMaskAndPassCombined")
			{
				if (flag)
				{
					byteCode = PuddlePass41Ms;
				}
				else
				{
					byteCode = (flag2 ? PuddlePass41 : PuddlePass40);
				}
			}
			else if (flag)
			{
				byteCode = PuddleTest41Ms;
			}
			else
			{
				byteCode = (flag2 ? PuddleTest41 : PuddleTest40);
			}
			fxcShader.ByteCode = byteCode;
			item.VersionMajor = 4;
			item.VersionMinor = (flag2 ? ((byte)1) : ((byte)0));
			if (item.Name == "PS_puddleMaskAndPassCombined")
			{
				num++;
			}
		}
		if (num == 0)
		{
			throw FormatUnknown(path);
		}
		return fxcFile.Save();
	}

	public static byte[]? PuddlesUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		if (PuddlesEffect(path, reference) != false)
		{
			return null;
		}
		FxcFile f = LoadFxc(path, reference);
		List<FxcShader> source = PuddleShaders(f);
		FxcFile fxcFile = LoadFxc(path, live);
		if (ScreenSizeOffset(fxcFile) != ScreenSizeOffset(f))
		{
			return null;
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		foreach (FxcShader s in PuddleShaders(fxcFile))
		{
			int num = (dictionary.TryGetValue(s.Name, out var value) ? value : 0);
			dictionary[s.Name] = num + 1;
			FxcShader fxcShader = source.Where((FxcShader t) => t.Name == s.Name).Skip(num).FirstOrDefault();
			if (fxcShader == null)
			{
				return null;
			}
			s.ByteCode = fxcShader.ByteCode;
			s.VersionMajor = fxcShader.VersionMajor;
			s.VersionMinor = fxcShader.VersionMinor;
		}
		return fxcFile.Save();
	}

	private static List<(string Var, double[] Vals)>? TcTable(byte[] bytes)
	{
		List<(string, double[])> list = new List<(string, double[])>();
		foreach (var item3 in TcRows(TextEncoding(bytes).GetString(bytes).Split('\n')))
		{
			Match item = item3.Row;
			List<Match> item2 = item3.Vals;
			double[] array = new double[13];
			for (int i = 0; i < 13; i++)
			{
				if (!double.TryParse(item2[i].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out array[i]))
				{
					return null;
				}
			}
			list.Add((item.Groups["var"].Value, array));
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list;
	}

	public static bool? RainSkyEffect(string path, byte[] live, byte[] vanilla)
	{
		if (live.AsSpan().SequenceEqual(vanilla))
		{
			return true;
		}
		List<(string Var, double[] Vals)> l = TcTable(live);
		List<(string Var, double[] Vals)> v = TcTable(vanilla);
		if (l == null || v == null)
		{
			return null;
		}
		if (l.Count != v.Count)
		{
			return false;
		}
		for (int i = 0; i < l.Count; i++)
		{
			if (!string.Equals(l[i].Var, v[i].Var, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}
		return Column(5) || Column(0);
		bool Column(int k)
		{
			for (int j = 0; j < l.Count; j++)
			{
				if (!(Math.Abs(l[j].Vals[k] - v[j].Vals[k]) <= 1E-06) && (k != 0 || l[j].Vals[k] != 0.0 || !NightZeroVars.Contains(l[j].Var, StringComparer.OrdinalIgnoreCase)))
				{
					return false;
				}
			}
			return true;
		}
	}

	public static byte[]? RainSkyUnpatch(string path, byte[] live, byte[]? reference)
	{
		return reference;
	}

	private static bool Silent(SoundVolume v)
	{
		return v.Effective <= -6000;
	}

	internal static HashSet<uint> SilenceTargets(RelFile sounds)
	{
		HashSet<uint> tree = SilenceCategories.ToHashSet();
		HashSet<uint> collisions = CollisionSounds.Select(((uint Sound, short Volume) x) => x.Sound).ToHashSet();
		Dictionary<uint, RelSound> dictionary = new Dictionary<uint, RelSound>();
		RelData[] relDatas = sounds.RelDatas;
		foreach (RelSound item in ((relDatas != null) ? relDatas.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
		{
			dictionary.TryAdd(item.NameHash, item);
		}
		Dictionary<uint, List<uint>> parents = new Dictionary<uint, List<uint>>();
		foreach (RelSound value4 in dictionary.Values)
		{
			MetaHash[] array = value4.ChildSoundsHashes ?? Array.Empty<MetaHash>();
			foreach (uint num2 in array)
			{
				if (num2 != 0)
				{
					if (!parents.TryGetValue(num2, out List<uint> value))
					{
						value = (parents[num2] = new List<uint>());
					}
					if (!value.Contains(value4.NameHash))
					{
						value.Add(value4.NameHash);
					}
				}
			}
		}
		HashSet<uint> own = dictionary.Values.Where((RelSound s) => tree.Contains(AmbientMixPlan.OwnCategory(s)) && !collisions.Contains(s.NameHash)).Select((Func<RelSound, uint>)((RelSound s) => s.NameHash)).ToHashSet();
		Dictionary<uint, bool> memo = new Dictionary<uint, bool>();
		HashSet<uint> hashSet = own.Where((uint h) => !UnderOwn(h, new HashSet<uint> { h })).ToHashSet();
		uint[] silenceExtraSounds = SilenceExtraSounds;
		foreach (uint num3 in silenceExtraSounds)
		{
			if (dictionary.ContainsKey(num3) && !collisions.Contains(num3) && !UnderOwn(num3, new HashSet<uint> { num3 }))
			{
				hashSet.Add(num3);
			}
		}
		return hashSet;
		bool UnderOwn(uint h, HashSet<uint> path)
		{
			if (memo.TryGetValue(h, out var value2))
			{
				return value2;
			}
			bool flag = false;
			if (parents.TryGetValue(h, out List<uint> value3))
			{
				foreach (uint item2 in value3)
				{
					if (path.Add(item2) && (own.Contains(item2) || UnderOwn(item2, path)))
					{
						flag = true;
						break;
					}
				}
			}
			memo[h] = flag;
			return flag;
		}
	}

	internal static HashSet<uint> SilenceTargetsFor(byte[] soundsDat54)
	{
		string sha = AmbientMixRules.Sha(soundsDat54);
		lock (SilenceGate)
		{
			int num = SilenceCache.FindIndex(((string Sha, HashSet<uint> Targets) c) => c.Sha == sha);
			if (num >= 0)
			{
				return SilenceCache[num].Targets;
			}
		}
		HashSet<uint> hashSet = SilenceTargets(LoadRel(soundsDat54));
		lock (SilenceGate)
		{
			SilenceCache.Insert(0, (sha, hashSet));
			if (SilenceCache.Count > 4)
			{
				SilenceCache.RemoveAt(SilenceCache.Count - 1);
			}
		}
		return hashSet;
	}

	public static bool? SilenceEffect(byte[] bytes)
	{
		HashSet<uint> hashSet;
		try
		{
			hashSet = SilenceTargetsFor(bytes);
		}
		catch
		{
			return null;
		}
		if (hashSet.Count == 0)
		{
			return null;
		}
		Dictionary<uint, SoundVolume> dictionary = AmbientMixRules.ReadVolumes(bytes, hashSet);
		if (dictionary == null || dictionary.Count <= 0)
		{
			return null;
		}
		return dictionary.Values.All(Silent);
	}

	public static byte[] SilencePatch(string path, byte[] live)
	{
		RelFile relFile = LoadRel(live);
		HashSet<uint> hashSet = SilenceTargets(relFile);
		int num = 0;
		RelData[] relDatas = relFile.RelDatas;
		foreach (RelSound item in ((relDatas != null) ? relDatas.OfType<RelSound>() : null) ?? Enumerable.Empty<RelSound>())
		{
			if (item.Header != null && hashSet.Contains(item.NameHash))
			{
				SetHeaderVolume(item.Header, -10000);
				num++;
			}
		}
		if (num == 0)
		{
			throw FormatUnknown(path);
		}
		return relFile.Save();
	}

	public static byte[]? SilenceUnpatch(byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		HashSet<uint> hashSet;
		try
		{
			hashSet = new HashSet<uint>(SilenceTargetsFor(live));
			hashSet.UnionWith(SilenceTargetsFor(reference));
		}
		catch
		{
			return null;
		}
		Dictionary<uint, SoundVolume> dictionary = AmbientMixRules.ReadVolumes(live, hashSet);
		Dictionary<uint, SoundVolume> dictionary2 = AmbientMixRules.ReadVolumes(reference, hashSet);
		if (dictionary == null || dictionary2 == null)
		{
			return null;
		}
		Dictionary<uint, SoundVolume> dictionary3 = new Dictionary<uint, SoundVolume>();
		foreach (var (key, soundVolume2) in dictionary)
		{
			if (Silent(soundVolume2) && dictionary2.TryGetValue(key, out var value) && value != soundVolume2)
			{
				dictionary3[key] = value;
			}
		}
		if (dictionary3.Count != 0)
		{
			return AmbientMixRules.SetVolumes(live, dictionary3);
		}
		return live;
	}

	private static string ModName(Match m)
	{
		Match match = ModNameAttr.Match(m.Groups["attrs"].Value);
		if (!match.Success)
		{
			return "";
		}
		return match.Groups["n"].Value.Trim();
	}

	private static bool IsLivePlaceMod(Match m)
	{
		if (m.Groups["body"].Success && ModVar.IsMatch(m.Groups["body"].Value))
		{
			return StockPlaceMods.Contains(ModName(m));
		}
		return false;
	}

	private static string EmptyModBody(string body)
	{
		int num = body.LastIndexOf('\n');
		if (num < 0)
		{
			return "";
		}
		int num2 = num + 1;
		string text = body.Substring(num2, body.Length - num2);
		if (text.Trim().Length > 0)
		{
			text = "";
		}
		return ((num > 0 && body[num - 1] == '\r') ? "\r\n" : "\n") + text;
	}

	public static bool? StockModsEffect(string path, byte[] bytes)
	{
		string input = TextEncoding(bytes).GetString(bytes);
		if (!ModRoot.IsMatch(input))
		{
			return null;
		}
		foreach (Match item in ModBlock.Matches(input))
		{
			if (IsLivePlaceMod(item))
			{
				return false;
			}
		}
		return true;
	}

	public static int StockModsLiveCount(byte[] bytes)
	{
		string input = TextEncoding(bytes).GetString(bytes);
		return Enumerable.Count(ModBlock.Matches(input), IsLivePlaceMod);
	}

	public static byte[] StockModsPatch(string path, byte[] live, byte[]? payload)
	{
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		if (!ModRoot.IsMatch(text))
		{
			throw FormatUnknown(path);
		}
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		int num = 0;
		foreach (Match item in ModBlock.Matches(text))
		{
			if (IsLivePlaceMod(item))
			{
				Group obj = item.Groups["body"];
				stringBuilder.Append(text, num, obj.Index - num).Append(EmptyModBody(obj.Value));
				num = obj.Index + obj.Length;
			}
		}
		if (num == 0)
		{
			return live;
		}
		stringBuilder.Append(text, num, text.Length - num);
		return encoding.GetBytes(stringBuilder.ToString());
	}

	internal static byte[]? EmptyNamedMods(byte[] live, IReadOnlySet<string> names, out int found, out int emptied)
	{
		found = (emptied = 0);
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		if (!ModRoot.IsMatch(text))
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		int num = 0;
		foreach (Match item in ModBlock.Matches(text))
		{
			if (names.Contains(ModName(item)))
			{
				found++;
				Group obj = item.Groups["body"];
				if (obj.Success && ModVar.IsMatch(obj.Value))
				{
					stringBuilder.Append(text, num, obj.Index - num).Append(EmptyModBody(obj.Value));
					num = obj.Index + obj.Length;
					emptied++;
				}
			}
		}
		if (num == 0)
		{
			return live;
		}
		stringBuilder.Append(text, num, text.Length - num);
		return encoding.GetBytes(stringBuilder.ToString());
	}

	public static byte[]? StockModsUnpatch(string path, byte[] live, byte[]? reference)
	{
		if (reference == null)
		{
			return null;
		}
		string input = TextEncoding(reference).GetString(reference);
		if (!ModRoot.IsMatch(input))
		{
			return null;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in ModBlock.Matches(input))
		{
			if (IsLivePlaceMod(item))
			{
				dictionary.TryAdd(ModName(item), item.Groups["body"].Value);
			}
		}
		Encoding encoding = TextEncoding(live);
		string text = encoding.GetString(live);
		if (!ModRoot.IsMatch(text))
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		int num = 0;
		foreach (Match item2 in ModBlock.Matches(text))
		{
			Group obj = item2.Groups["body"];
			if (obj.Success && !ModVar.IsMatch(obj.Value))
			{
				string text2 = ModName(item2);
				if (StockPlaceMods.Contains(text2) && dictionary.TryGetValue(text2, out var value))
				{
					stringBuilder.Append(text, num, obj.Index - num).Append(value);
					num = obj.Index + obj.Length;
				}
			}
		}
		if (num == 0)
		{
			return live;
		}
		stringBuilder.Append(text, num, text.Length - num);
		return encoding.GetBytes(stringBuilder.ToString());
	}
}
