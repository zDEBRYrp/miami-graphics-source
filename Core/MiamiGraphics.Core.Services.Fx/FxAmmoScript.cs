using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxAmmoScript
{
	public const int Version = 8;

	public const string Tick = "MG_AMMO_TICK";

	public const string Track = "MG_AMMO_TRACK";

	public const string Mag = "MG_AMMO_MAG";

	public const int FallbackGta = 60;

	public const int FallbackMajestic = 38;

	public const string Stay = "mgStay";

	private const int AskMs = 1000;

	private static readonly string[] Functions = new string[7] { "MG_AMMO_START", "MG_AMMO_TICK", "MG_AMMO_DRAW", "MG_AMMO_GLYPH", "MG_AMMO_ICON", "MG_AMMO_TRACK", "MG_AMMO_MAG" };

	private const string Hook = "this.MG_AMMO_START();";

	public const string Clip = "mgAmmoMC";

	public const int Depth = 1048000;

	private const int WeaponIcon = 2;

	private const int Reticle = 14;

	private const int Onscreen = 7;

	private const int Hidden = 8;

	private const double StagePerPx = 2.0 / 3.0;

	private const double BaseScale = 0.75;

	private const double MidY = 3.68;

	private const int HoldMs = 1200;

	private const int FadeInMs = 80;

	private const int FadeOutMs = 150;

	public static readonly IReadOnlyList<(string Ch, double Adv, string Path)> Glyphs = new (string, double, string)[11]
	{
		("0", 6.571, "M 4.565 7.04 Q 4 7.36 3.285 7.36 Q 2.571 7.36 2.005 7.04 Q 1.44 6.72 1.109 6.187 Q 0.779 5.653 0.608 5.013 Q 0.437 4.373 0.437 3.68 Q 0.437 2.987 0.608 2.347 Q 0.779 1.707 1.109 1.179 Q 1.44 0.651 2.005 0.331 Q 2.571 0.011 3.285 0.011 Q 4 0.011 4.565 0.331 Q 5.131 0.651 5.461 1.179 Q 5.792 1.707 5.963 2.347 Q 6.133 2.987 6.133 3.68 Q 6.133 4.373 5.963 5.013 Q 5.792 5.653 5.461 6.187 Q 5.131 6.72 4.565 7.04 L 4.565 7.04 M 4.864 3.68 Q 4.864 2.965 4.72 2.411 Q 4.576 1.856 4.208 1.488 Q 3.84 1.12 3.285 1.12 Q 2.731 1.12 2.363 1.488 Q 1.995 1.856 1.851 2.411 Q 1.707 2.965 1.707 3.68 Q 1.707 4.8 2.091 5.525 Q 2.475 6.251 3.285 6.251 Q 4.096 6.251 4.48 5.525 Q 4.864 4.8 4.864 3.68 L 4.864 3.68"),
		("1", 4.053, "M 3.296 7.232 L 2.048 7.232 L 2.048 1.739 L 0.885 2.944 L 0.16 2.187 L 2.208 0.117 L 3.296 0.117 L 3.296 7.232"),
		("2", 6.347, "M 5.685 7.232 L 0.533 7.232 L 0.533 6.251 Q 2.763 4.565 3.568 3.749 Q 4.373 2.933 4.373 2.208 Q 4.373 1.685 3.995 1.403 Q 3.616 1.12 3.083 1.12 Q 1.909 1.12 1.163 1.973 L 0.437 1.152 Q 0.896 0.597 1.595 0.304 Q 2.293 0.011 3.061 0.011 Q 4.149 0.011 4.896 0.597 Q 5.643 1.184 5.643 2.208 Q 5.643 3.125 4.875 4.032 Q 4.107 4.939 2.528 6.133 L 5.685 6.133 L 5.685 7.232"),
		("3", 6.123, "M 2.944 7.36 Q 2.037 7.36 1.339 7.04 Q 0.64 6.72 0.256 6.208 L 0.928 5.387 Q 1.269 5.781 1.803 6.016 Q 2.336 6.251 2.901 6.251 Q 3.595 6.251 3.989 5.957 Q 4.384 5.664 4.384 5.163 Q 4.384 4.16 2.805 4.16 Q 2.091 4.16 1.984 4.171 L 1.984 3.051 Q 2.112 3.061 2.805 3.061 Q 3.467 3.061 3.867 2.827 Q 4.267 2.592 4.267 2.123 Q 4.267 1.643 3.861 1.381 Q 3.456 1.12 2.827 1.12 Q 1.781 1.12 0.992 1.909 L 0.352 1.131 Q 1.301 0.011 2.944 0.011 Q 4.107 0.011 4.811 0.528 Q 5.515 1.045 5.515 1.931 Q 5.515 2.592 5.051 3.024 Q 4.587 3.456 3.968 3.563 Q 4.576 3.616 5.099 4.075 Q 5.621 4.533 5.621 5.291 Q 5.621 6.208 4.891 6.784 Q 4.16 7.36 2.944 7.36 L 2.944 7.36"),
		("4", 6.187, "M 4.939 7.232 L 3.691 7.232 L 3.691 5.621 L 0.299 5.621 L 0.299 4.619 L 3.221 0.117 L 4.939 0.117 L 4.939 4.523 L 5.888 4.523 L 5.888 5.621 L 4.939 5.621 L 4.939 7.232 M 3.691 4.523 L 3.691 1.237 L 1.525 4.523 L 3.691 4.523"),
		("5", 6.4, "M 3.243 7.36 Q 1.525 7.36 0.597 6.261 L 1.312 5.408 Q 2.059 6.251 3.232 6.251 Q 3.893 6.251 4.293 5.893 Q 4.693 5.536 4.693 5.003 Q 4.693 4.427 4.304 4.08 Q 3.915 3.733 3.264 3.733 Q 2.357 3.733 1.707 4.352 L 0.821 4.096 L 0.821 0.117 L 5.483 0.117 L 5.483 1.216 L 2.069 1.216 L 2.069 3.275 Q 2.688 2.656 3.68 2.656 Q 4.619 2.656 5.285 3.28 Q 5.952 3.904 5.952 4.949 Q 5.952 6.048 5.2 6.704 Q 4.448 7.36 3.243 7.36 L 3.243 7.36"),
		("6", 6.411, "M 3.371 7.36 Q 2.613 7.36 2.037 7.067 Q 1.461 6.773 1.12 6.261 Q 0.779 5.749 0.608 5.104 Q 0.437 4.459 0.437 3.691 Q 0.437 2.08 1.259 1.045 Q 2.08 0.011 3.573 0.011 Q 4.811 0.011 5.621 0.8 L 5.035 1.749 Q 4.437 1.12 3.573 1.12 Q 2.72 1.12 2.208 1.803 Q 1.696 2.485 1.696 3.467 Q 1.696 3.605 1.707 3.669 Q 1.973 3.275 2.496 2.976 Q 3.019 2.677 3.616 2.677 Q 4.629 2.677 5.312 3.28 Q 5.995 3.883 5.995 4.971 Q 5.995 5.984 5.269 6.672 Q 4.544 7.36 3.371 7.36 L 3.371 7.36 M 3.307 6.251 Q 3.968 6.251 4.352 5.872 Q 4.736 5.493 4.736 5.013 Q 4.736 4.395 4.32 4.069 Q 3.904 3.744 3.275 3.744 Q 2.827 3.744 2.411 3.973 Q 1.995 4.203 1.717 4.587 Q 1.781 5.269 2.165 5.76 Q 2.549 6.251 3.307 6.251 L 3.307 6.251"),
		("7", 5.675, "M 2.656 7.232 L 1.291 7.232 L 3.979 1.216 L 0.288 1.216 L 0.288 0.117 L 5.419 0.117 L 5.419 0.981 L 2.656 7.232"),
		("8", 6.347, "M 0.448 5.408 Q 0.448 4.757 0.901 4.277 Q 1.355 3.797 2.048 3.563 Q 1.387 3.349 0.976 2.933 Q 0.565 2.517 0.565 1.877 Q 0.565 1.408 0.795 1.035 Q 1.024 0.661 1.403 0.448 Q 1.781 0.235 2.235 0.123 Q 2.688 0.011 3.179 0.011 Q 3.669 0.011 4.117 0.123 Q 4.565 0.235 4.949 0.448 Q 5.333 0.661 5.563 1.035 Q 5.792 1.408 5.792 1.877 Q 5.792 3.083 4.299 3.563 Q 4.992 3.797 5.445 4.277 Q 5.899 4.757 5.899 5.408 Q 5.899 6.325 5.115 6.843 Q 4.331 7.36 3.179 7.36 Q 2.027 7.36 1.237 6.843 Q 0.448 6.325 0.448 5.408 L 0.448 5.408 M 3.179 3.072 Q 3.467 3.019 3.733 2.928 Q 4 2.837 4.261 2.608 Q 4.523 2.379 4.523 2.069 Q 4.523 1.632 4.144 1.376 Q 3.765 1.12 3.179 1.12 Q 2.581 1.12 2.203 1.376 Q 1.824 1.632 1.824 2.069 Q 1.824 2.379 2.091 2.608 Q 2.357 2.837 2.624 2.928 Q 2.891 3.019 3.179 3.072 L 3.179 3.072 M 3.179 6.251 Q 3.787 6.251 4.213 5.973 Q 4.64 5.696 4.64 5.248 Q 4.64 4.768 4.144 4.475 Q 3.648 4.181 3.179 4.128 Q 2.901 4.16 2.592 4.272 Q 2.283 4.384 1.995 4.645 Q 1.707 4.907 1.707 5.248 Q 1.707 5.696 2.128 5.973 Q 2.549 6.251 3.179 6.251 L 3.179 6.251"),
		("9", 6.411, "M 2.827 7.349 Q 1.579 7.349 0.789 6.56 L 1.365 5.621 Q 1.963 6.24 2.827 6.24 Q 3.733 6.24 4.219 5.552 Q 4.704 4.864 4.704 3.904 L 4.704 3.691 Q 4.427 4.085 3.904 4.389 Q 3.381 4.693 2.795 4.693 Q 1.781 4.693 1.093 4.085 Q 0.405 3.477 0.405 2.389 Q 0.405 1.376 1.136 0.688 Q 1.867 0 3.029 0 Q 4.032 0 4.709 0.517 Q 5.387 1.035 5.675 1.84 Q 5.963 2.645 5.963 3.68 Q 5.963 5.28 5.141 6.315 Q 4.32 7.349 2.827 7.349 L 2.827 7.349 M 3.125 3.616 Q 3.584 3.616 4 3.392 Q 4.416 3.168 4.683 2.784 Q 4.629 2.112 4.24 1.611 Q 3.851 1.109 3.093 1.109 Q 2.443 1.109 2.059 1.493 Q 1.675 1.877 1.675 2.347 Q 1.675 2.965 2.091 3.291 Q 2.507 3.616 3.125 3.616 L 3.125 3.616"),
		("/", 3.36, "M 0.832 7.445 L 0 7.445 L 2.528 -0.096 L 3.36 -0.096 L 0.832 7.445")
	};

	public const double SpaceAdv = 1.333;

	public const string IconPath = "M 2.75 16.8 Q 2.6 16.8 2.45 16.7 Q 2.35 16.55 2.35 16.4 L 2.3 13.9 L 2.3 7.95 Q 2.5 7.35 2.8 6.75 Q 2.8 6.7 2.8 5.9 Q 2.8 4.75 2.8 4.7 L 3.85 0.35 Q 3.9 0.2 4.05 0.1 Q 4.2 0 4.35 0.05 Q 4.55 0.1 4.65 0.25 Q 4.65 0.3 4.7 0.35 Q 4.75 0.55 5.1 2.35 Q 5.65 4.75 5.65 4.8 L 5.65 6.75 Q 5.95 7.35 6.15 7.95 L 6.15 13.9 L 6.1 16.4 Q 6.1 16.55 6 16.7 Q 5.85 16.8 5.7 16.8 L 2.75 16.8 M 15.3 18.05 L 12.35 18.05 Q 12.2 18.05 12.05 17.9 Q 11.95 17.8 11.95 17.6 Q 11.95 17.45 12.05 17.3 Q 12.2 17.2 12.35 17.2 L 15.3 17.2 Q 15.5 17.2 15.6 17.3 Q 15.7 17.45 15.7 17.6 Q 15.7 17.8 15.6 17.9 Q 15.5 18.05 15.3 18.05 L 15.3 18.05 M 12.35 16.8 Q 12.2 16.8 12.1 16.7 Q 11.95 16.55 11.95 16.4 L 11.9 13.9 L 11.9 7.95 Q 12.1 7.35 12.45 6.75 Q 12.45 6.65 12.4 5.75 Q 12.4 4.8 12.45 4.7 L 13.45 0.35 Q 13.5 0.2 13.65 0.1 Q 13.8 0 13.95 0.05 Q 14.15 0.1 14.25 0.25 Q 14.25 0.3 14.3 0.35 Q 14.35 0.55 14.7 2.1 Q 15.25 4.75 15.25 4.8 L 15.25 6.75 Q 15.55 7.35 15.8 7.95 L 15.8 13.9 L 15.7 16.4 Q 15.7 16.55 15.6 16.7 Q 15.5 16.8 15.3 16.8 Q 15.3 16.8 15.3 16.8 L 12.35 16.8 M 10.5 18.05 L 7.55 18.05 Q 7.4 18.05 7.25 17.9 Q 7.15 17.8 7.15 17.6 Q 7.15 17.45 7.25 17.3 Q 7.4 17.2 7.55 17.2 L 10.5 17.2 Q 10.65 17.2 10.8 17.3 Q 10.9 17.45 10.9 17.6 Q 10.9 17.8 10.8 17.9 Q 10.65 18.05 10.5 18.05 L 10.5 18.05 M 7.55 16.8 Q 7.4 16.8 7.25 16.7 Q 7.15 16.55 7.15 16.4 L 7.1 13.9 L 7.1 7.95 Q 7.3 7.35 7.6 6.75 Q 7.6 6.7 7.6 5.8 Q 7.6 4.75 7.6 4.7 L 8.65 0.35 Q 8.7 0.2 8.85 0.1 Q 9 0 9.15 0.05 Q 9.35 0.1 9.45 0.25 Q 9.45 0.3 9.5 0.35 Q 9.55 0.55 9.95 2.35 Q 10.45 4.75 10.45 4.8 L 10.45 6.75 Q 10.75 7.35 10.95 7.95 L 10.95 13.9 L 10.95 16.4 Q 10.9 16.55 10.8 16.7 Q 10.65 16.8 10.5 16.8 L 7.55 16.8 M 5.7 18.05 L 2.75 18.05 Q 2.6 18.05 2.45 17.9 Q 2.35 17.8 2.35 17.6 Q 2.35 17.45 2.45 17.3 Q 2.6 17.2 2.75 17.2 L 5.7 17.2 Q 5.85 17.2 6 17.3 Q 6.1 17.45 6.1 17.6 Q 6.1 17.8 6 17.9 Q 5.85 18.05 5.7 18.05 L 5.7 18.05";

	public const double IconGap = 1.5;

	public const double IconScale = 2.0 / 3.0;

	public const double IconDy = -2.4;

	public const double IconAdv = 12.0;

	private static readonly Regex OwnWrapper = new Regex("[ \\t]*function (INITIALISE|READY)\\((\\w+)\\)\\s*\\{\\s*super\\.\\1\\(\\2\\);\\s*this\\.MG_AMMO_START\\(\\);\\s*\\}[ \\t]*\\r?\\n?");

	public static readonly IReadOnlyList<(string Weapon, int Gta, int Majestic)> MajesticClips = new (string, int, int)[314]
	{
		("WEAPON_ADVANCEDRIFLE", 60, 38),
		("WEAPON_ASSAULTRIFLE", 60, 38),
		("WEAPON_ASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_ASSAULTSHOTGUN", 32, 10),
		("WEAPON_ASSAULTSMG", 60, 38),
		("WEAPON_BISCUITASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_BISCUITCARBINERIFLE_MK2", 60, 38),
		("WEAPON_BISCUITGUSENBERG", 50, 38),
		("WEAPON_BISCUITHEAVYRIFLE", 60, 38),
		("WEAPON_BISCUITHEAVYSHOTGUN", 12, 8),
		("WEAPON_BISCUITHEAVYSHOTGUN", 30, 8),
		("WEAPON_BISCUITTACTICALRIFLE", 60, 38),
		("WEAPON_BISCUITTECPISTOL", 60, 60),
		("WEAPON_BONUSASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_BONUSCARBINERIFLE_MK2", 60, 38),
		("WEAPON_BONUSGUSENBERG", 50, 38),
		("WEAPON_BONUSHEAVYRIFLE", 60, 38),
		("WEAPON_BONUSHEAVYSHOTGUN", 12, 8),
		("WEAPON_BONUSHEAVYSHOTGUN", 30, 8),
		("WEAPON_BONUSTACTICALRIFLE", 60, 38),
		("WEAPON_BONUSTECPISTOL", 60, 60),
		("WEAPON_BRANDNEWASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_BRANDNEWCARBINERIFLE_MK2", 60, 38),
		("WEAPON_BRANDNEWGUSENBERG", 50, 38),
		("WEAPON_BRANDNEWHEAVYRIFLE", 60, 38),
		("WEAPON_BRANDNEWHEAVYSHOTGUN", 12, 8),
		("WEAPON_BRANDNEWHEAVYSHOTGUN", 30, 8),
		("WEAPON_BRANDNEWREDASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_BRANDNEWREDCARBINERIFLE_MK2", 60, 38),
		("WEAPON_BRANDNEWREDGUSENBERG", 50, 38),
		("WEAPON_BRANDNEWREDHEAVYRIFLE", 60, 38),
		("WEAPON_BRANDNEWREDHEAVYSHOTGUN", 12, 8),
		("WEAPON_BRANDNEWREDHEAVYSHOTGUN", 30, 8),
		("WEAPON_BRANDNEWREDTACTICALRIFLE", 60, 38),
		("WEAPON_BRANDNEWREDTECPISTOL", 60, 60),
		("WEAPON_BRANDNEWTACTICALRIFLE", 60, 38),
		("WEAPON_BRANDNEWTECPISTOL", 60, 60),
		("WEAPON_BULLPUPRIFLE", 60, 38),
		("WEAPON_BULLPUPRIFLE_MK2", 60, 38),
		("WEAPON_CANDYASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_CANDYCARBINERIFLE_MK2", 60, 38),
		("WEAPON_CANDYHEAVYSHOTGUN", 12, 8),
		("WEAPON_CANDYHEAVYSHOTGUN", 30, 8),
		("WEAPON_CANDYMACHINEPISTOL", 20, 15),
		("WEAPON_CARBINERIFLE", 60, 38),
		("WEAPON_CARBINERIFLE_MK2", 60, 38),
		("WEAPON_CHROMEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_CHROMECARBINERIFLE_MK2", 60, 38),
		("WEAPON_CHROMEGUSENBERG", 50, 38),
		("WEAPON_CHROMEHEAVYRIFLE", 60, 38),
		("WEAPON_CHROMEHEAVYSHOTGUN", 12, 8),
		("WEAPON_CHROMEHEAVYSHOTGUN", 30, 8),
		("WEAPON_CHROMETACTICALRIFLE", 60, 38),
		("WEAPON_CHROMETECPISTOL", 60, 60),
		("WEAPON_COMBATMG", 200, 125),
		("WEAPON_COMBATPDW", 60, 38),
		("WEAPON_COMPACTRIFLE", 60, 38),
		("WEAPON_COSMICASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_COSMICCARBINERIFLE_MK2", 60, 38),
		("WEAPON_COSMICHEAVYRIFLE", 60, 38),
		("WEAPON_COSMICHEAVYSHOTGUN", 12, 8),
		("WEAPON_COSMICSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_COSMICTACTICALRIFLE", 60, 38),
		("WEAPON_COSMICTECPISTOL", 60, 60),
		("WEAPON_CRIMSONEASSAULTRIFLE", 60, 38),
		("WEAPON_CRIMSONEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_CRIMSONEBULLPUPRIFLE", 60, 38),
		("WEAPON_CRIMSONECARBINERIFLE_MK2", 60, 38),
		("WEAPON_CRIMSONEGUSENBERG", 50, 38),
		("WEAPON_CRIMSONEMACHINEPISTOL", 20, 15),
		("WEAPON_CRIMSONEVINTAGEPISTOL", 14, 9),
		("WEAPON_CROSSHEAVYSHOTGUN", 12, 8),
		("WEAPON_CROSSSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_CROSSTECPISTOL", 60, 60),
		("WEAPON_DARKGOLDHEAVYRIFLE", 60, 38),
		("WEAPON_DARKGOLDHEAVYSHOTGUN", 12, 8),
		("WEAPON_DARKGOLDSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_DARKGOLDTECPISTOL", 60, 60),
		("WEAPON_DMVRADARMAJ", 20, 15),
		("WEAPON_FIREASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_FIRECARBINERIFLE_MK2", 60, 38),
		("WEAPON_FIREGUSENBERG", 50, 38),
		("WEAPON_FIREHEAVYRIFLE", 60, 38),
		("WEAPON_FIREHEAVYSHOTGUN", 12, 8),
		("WEAPON_FIREHEAVYSHOTGUN", 30, 8),
		("WEAPON_FIRETACTICALRIFLE", 60, 38),
		("WEAPON_FIRETECPISTOL", 60, 60),
		("WEAPON_FLAMEASSAULTRIFLE", 60, 38),
		("WEAPON_FLAMEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_FLAMEBULLPUPRIFLE", 60, 38),
		("WEAPON_FLAMECARBINERIFLE_MK2", 60, 38),
		("WEAPON_FLAMEGUSENBERG", 50, 38),
		("WEAPON_FLAMEMACHINEPISTOL", 20, 15),
		("WEAPON_FLOWERSASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_FLOWERSCARBINERIFLE_MK2", 60, 38),
		("WEAPON_FLOWERSGUSENBERG", 50, 38),
		("WEAPON_FLOWERSHEAVYRIFLE", 60, 38),
		("WEAPON_FLOWERSHEAVYSHOTGUN", 12, 8),
		("WEAPON_FLOWERSHEAVYSHOTGUN", 30, 8),
		("WEAPON_FLOWERSTACTICALRIFLE", 60, 38),
		("WEAPON_FLOWERSTECPISTOL", 60, 60),
		("WEAPON_FROZENASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_FROZENCARBINERIFLE_MK2", 60, 38),
		("WEAPON_FROZENGUSENBERG", 50, 38),
		("WEAPON_FROZENHEAVYRIFLE", 60, 38),
		("WEAPON_FROZENHEAVYSHOTGUN", 12, 8),
		("WEAPON_FROZENHEAVYSHOTGUN", 30, 8),
		("WEAPON_FROZENTACTICALRIFLE", 60, 38),
		("WEAPON_FROZENTECPISTOL", 60, 60),
		("WEAPON_GHOSTASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_GHOSTCARBINERIFLE_MK2", 60, 38),
		("WEAPON_GHOSTGUSENBERG", 50, 38),
		("WEAPON_GHOSTHEAVYRIFLE", 60, 38),
		("WEAPON_GHOSTHEAVYSHOTGUN", 12, 8),
		("WEAPON_GHOSTHEAVYSHOTGUN", 30, 8),
		("WEAPON_GHOSTTACTICALRIFLE", 60, 38),
		("WEAPON_GHOSTTECPISTOL", 60, 60),
		("WEAPON_GOTHICASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_GOTHICCARBINERIFLE_MK2", 60, 38),
		("WEAPON_GOTHICGUSENBERG", 50, 38),
		("WEAPON_GOTHICHEAVYRIFLE", 60, 38),
		("WEAPON_GOTHICHEAVYSHOTGUN", 12, 8),
		("WEAPON_GOTHICHEAVYSHOTGUN", 30, 8),
		("WEAPON_GOTHICTACTICALRIFLE", 60, 38),
		("WEAPON_GOTHICTECPISTOL", 60, 60),
		("WEAPON_GRILLSASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_GRILLSCARBINERIFLE_MK2", 60, 38),
		("WEAPON_GRILLSGUSENBERG", 50, 38),
		("WEAPON_GRILLSHEAVYRIFLE", 60, 38),
		("WEAPON_GRILLSHEAVYSHOTGUN", 12, 8),
		("WEAPON_GRILLSHEAVYSHOTGUN", 30, 8),
		("WEAPON_GRILLSTACTICALRIFLE", 60, 38),
		("WEAPON_GRILLSTECPISTOL", 60, 60),
		("WEAPON_GUSENBERG", 50, 38),
		("WEAPON_HEAVYPISTOL", 36, 22),
		("WEAPON_HEAVYRIFLE", 60, 38),
		("WEAPON_HEAVYSHOTGUN", 12, 8),
		("WEAPON_HEAVYSHOTGUN", 30, 8),
		("WEAPON_ICEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_ICECARBINERIFLE_MK2", 60, 38),
		("WEAPON_ICEDASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_ICEDCARBINERIFLE_MK2", 60, 38),
		("WEAPON_ICEDHEAVYRIFLE", 60, 38),
		("WEAPON_ICEDHEAVYSHOTGUN", 12, 8),
		("WEAPON_ICEDHEAVYSHOTGUN", 30, 8),
		("WEAPON_ICEDIVENTSPECIALCARBINEMK2", 60, 38),
		("WEAPON_ICEDSPECIALCARBINEMK2", 60, 38),
		("WEAPON_ICEDTACTICALRIFLE", 60, 38),
		("WEAPON_ICEDTECPISTOL", 60, 60),
		("WEAPON_ICEHEAVYSHOTGUN", 12, 8),
		("WEAPON_ICEHEAVYSHOTGUN", 30, 8),
		("WEAPON_ICEMACHINEPISTOL", 20, 15),
		("WEAPON_INFINITEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_INFINITECARBINERIFLE_MK2", 60, 38),
		("WEAPON_INFINITEGUSENBERG", 50, 38),
		("WEAPON_INFINITEHEAVYRIFLE", 60, 38),
		("WEAPON_INFINITEHEAVYSHOTGUN", 12, 8),
		("WEAPON_INFINITEHEAVYSHOTGUN", 30, 8),
		("WEAPON_INFINITETACTICALRIFLE", 60, 38),
		("WEAPON_INFINITETECPISTOL", 60, 60),
		("WEAPON_JAPASSAULTRIFLE", 60, 38),
		("WEAPON_JAPASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_JAPBULLPUPRIFLE", 60, 38),
		("WEAPON_JAPCARBINERIFLE_MK2", 60, 38),
		("WEAPON_JAPGUSENBERG", 50, 38),
		("WEAPON_JAPMACHINEPISTOL", 20, 15),
		("WEAPON_JAPVINTAGEPISTOL", 14, 9),
		("WEAPON_KATANAASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_KATANACARBINERIFLE_MK2", 60, 38),
		("WEAPON_KATANAGUSENBERG", 50, 38),
		("WEAPON_KATANAHEAVYRIFLE", 60, 38),
		("WEAPON_KATANAHEAVYSHOTGUN", 12, 8),
		("WEAPON_KATANAHEAVYSHOTGUN", 30, 8),
		("WEAPON_KATANATACTICALRIFLE", 60, 38),
		("WEAPON_KATANATECPISTOL", 60, 60),
		("WEAPON_LOVEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_LOVECARBINERIFLE_MK2", 60, 38),
		("WEAPON_LOVEGUSENBERG", 50, 38),
		("WEAPON_LOVEHEAVYRIFLE", 60, 38),
		("WEAPON_LOVEHEAVYSHOTGUN", 12, 8),
		("WEAPON_LOVEHEAVYSHOTGUN", 30, 8),
		("WEAPON_LOVETACTICALRIFLE", 60, 38),
		("WEAPON_LOVETECPISTOL", 60, 60),
		("WEAPON_MACHINEPISTOL", 20, 15),
		("WEAPON_MAJESTICGUSENBERG", 50, 38),
		("WEAPON_MG", 100, 68),
		("WEAPON_MHUNTERASSAULTRIFLE", 60, 38),
		("WEAPON_MHUNTERASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_MHUNTERBULLPUPRIFLE", 60, 38),
		("WEAPON_MHUNTERCARBINERIFLE_MK2", 60, 38),
		("WEAPON_MHUNTERGUSENBERG", 50, 38),
		("WEAPON_MHUNTERMACHINEPISTOL", 20, 15),
		("WEAPON_MHUNTERVINTAGEPISTOL", 14, 9),
		("WEAPON_MICROSMG", 30, 20),
		("WEAPON_MILITARYRIFLE", 45, 38),
		("WEAPON_MINISMG", 30, 25),
		("WEAPON_NEONASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_NEONCARBINERIFLE_MK2", 60, 38),
		("WEAPON_NEONGUSENBERG", 50, 38),
		("WEAPON_NEONHEAVYRIFLE", 60, 38),
		("WEAPON_NEONHEAVYSHOTGUN", 12, 8),
		("WEAPON_NEONHEAVYSHOTGUN", 30, 8),
		("WEAPON_NEONTACTICALRIFLE", 60, 38),
		("WEAPON_NEONTECPISTOL", 60, 60),
		("WEAPON_NUTSCRACKERASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_NUTSCRACKERCARBINERIFLE_MK2", 60, 38),
		("WEAPON_NUTSCRACKERHEAVYSHOTGUN", 12, 8),
		("WEAPON_NUTSCRACKERHEAVYSHOTGUN", 30, 8),
		("WEAPON_NUTSCRACKERMACHINEPISTOL", 20, 15),
		("WEAPON_NYGIFTASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_NYGIFTCARBINERIFLE_MK2", 60, 38),
		("WEAPON_NYGIFTGUSENBERG", 50, 38),
		("WEAPON_NYGIFTHEAVYRIFLE", 60, 38),
		("WEAPON_NYGIFTHEAVYSHOTGUN", 12, 8),
		("WEAPON_NYGIFTHEAVYSHOTGUN", 30, 8),
		("WEAPON_NYGIFTTACTICALRIFLE", 60, 38),
		("WEAPON_NYGIFTTECPISTOL", 60, 60),
		("WEAPON_OKOASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_OKOCARBINERIFLE_MK2", 60, 38),
		("WEAPON_OKOHEAVYRIFLE", 60, 38),
		("WEAPON_OKOHEAVYSHOTGUN", 12, 8),
		("WEAPON_OKOSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_OKOTACTICALRIFLE", 60, 38),
		("WEAPON_OKOTECPISTOL", 60, 60),
		("WEAPON_OSIRISASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_OSIRISCARBINERIFLE_MK2", 60, 38),
		("WEAPON_OSIRISHEAVYSHOTGUN", 12, 8),
		("WEAPON_OSIRISHEAVYSHOTGUN", 30, 8),
		("WEAPON_OSIRISMACHINEPISTOL", 20, 15),
		("WEAPON_PIRATEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_PIRATECARBINERIFLE_MK2", 60, 38),
		("WEAPON_PIRATEGUSENBERG", 50, 38),
		("WEAPON_PIRATEHEAVYRIFLE", 60, 38),
		("WEAPON_PIRATEHEAVYSHOTGUN", 12, 8),
		("WEAPON_PIRATEHEAVYSHOTGUN", 30, 8),
		("WEAPON_PIRATETACTICALRIFLE", 60, 38),
		("WEAPON_PIRATETECPISTOL", 60, 60),
		("WEAPON_PUMPKINASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_PUMPKINCARBINERIFLE_MK2", 60, 38),
		("WEAPON_PUMPKINHEAVYSHOTGUN", 12, 8),
		("WEAPON_PUMPKINHEAVYSHOTGUN", 30, 8),
		("WEAPON_PUMPKINMACHINEPISTOL", 20, 15),
		("WEAPON_REDSKULLHEAVYSHOTGUN", 12, 8),
		("WEAPON_REDSKULLSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_RWAVEASSAULTRIFLE", 60, 38),
		("WEAPON_RWAVEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_RWAVEBULLPUPRIFLE", 60, 38),
		("WEAPON_RWAVECARBINERIFLE_MK2", 60, 38),
		("WEAPON_RWAVEGUSENBERG", 50, 38),
		("WEAPON_RWAVEMACHINEPISTOL", 20, 15),
		("WEAPON_RWAVEVINTAGEPISTOL", 14, 9),
		("WEAPON_SAKURAASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_SAKURACARBINERIFLE_MK2", 60, 38),
		("WEAPON_SAKURAGUSENBERG", 50, 38),
		("WEAPON_SAKURAHEAVYRIFLE", 60, 38),
		("WEAPON_SAKURAHEAVYSHOTGUN", 12, 8),
		("WEAPON_SAKURAHEAVYSHOTGUN", 30, 8),
		("WEAPON_SAKURATACTICALRIFLE", 60, 38),
		("WEAPON_SAKURATECPISTOL", 60, 60),
		("WEAPON_SKETCHASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_SKETCHCARBINERIFLE_MK2", 60, 38),
		("WEAPON_SKETCHHEAVYRIFLE", 60, 38),
		("WEAPON_SKETCHHEAVYSHOTGUN", 12, 8),
		("WEAPON_SKETCHHEAVYSHOTGUN", 30, 8),
		("WEAPON_SKETCHSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_SKETCHTACTICALRIFLE", 60, 38),
		("WEAPON_SKETCHTECPISTOL", 60, 60),
		("WEAPON_SMG", 60, 60),
		("WEAPON_SMG_MK2", 60, 38),
		("WEAPON_SNAKEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_SNAKECARBINERIFLE_MK2", 60, 38),
		("WEAPON_SNAKEGUSENBERG", 50, 38),
		("WEAPON_SNAKEHEAVYRIFLE", 60, 38),
		("WEAPON_SNAKEHEAVYSHOTGUN", 12, 8),
		("WEAPON_SNAKEHEAVYSHOTGUN", 30, 8),
		("WEAPON_SNAKETACTICALRIFLE", 60, 38),
		("WEAPON_SNAKETECPISTOL", 60, 60),
		("WEAPON_SNSPISTOL", 12, 8),
		("WEAPON_SPECIALCARBINE", 60, 38),
		("WEAPON_SPECIALCARBINE_MK2", 60, 38),
		("WEAPON_TACTICALRIFLE", 60, 38),
		("WEAPON_TREEASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_TREECARBINERIFLE_MK2", 60, 38),
		("WEAPON_TREEHEAVYSHOTGUN", 12, 8),
		("WEAPON_TREEHEAVYSHOTGUN", 30, 8),
		("WEAPON_TREEMACHINEPISTOL", 20, 15),
		("WEAPON_TRIBALASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_TRIBALCARBINERIFLE_MK2", 60, 38),
		("WEAPON_TRIBALHEAVYRIFLE", 60, 38),
		("WEAPON_TRIBALHEAVYSHOTGUN", 12, 8),
		("WEAPON_TRIBALHEAVYSHOTGUN", 30, 8),
		("WEAPON_TRIBALSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_TRIBALTACTICALRIFLE", 60, 38),
		("WEAPON_TRIBALTECPISTOL", 60, 60),
		("WEAPON_UFOASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_UFOCARBINERIFLE_MK2", 60, 38),
		("WEAPON_UFOHEAVYSHOTGUN", 12, 8),
		("WEAPON_UFOHEAVYSHOTGUN", 30, 8),
		("WEAPON_UFOMACHINEPISTOL", 20, 15),
		("WEAPON_VELVETASSAULTSHOTGUN", 32, 10),
		("WEAPON_VELVETCARBINERIFLE_MK2", 60, 38),
		("WEAPON_VELVETHEAVYRIFLE", 60, 38),
		("WEAPON_VELVETHEAVYSHOTGUN", 12, 8),
		("WEAPON_VELVETSPECIALCARBINE_MK2", 60, 38),
		("WEAPON_VELVETTECPISTOL", 60, 60),
		("WEAPON_VINTAGEPISTOL", 14, 9),
		("WEAPON_WHITEXASSAULTRIFLE_MK2", 60, 38),
		("WEAPON_WHITEXCARBINERIFLE_MK2", 60, 38),
		("WEAPON_WHITEXGUSENBERG", 50, 38),
		("WEAPON_WHITEXHEAVYRIFLE", 60, 38),
		("WEAPON_WHITEXHEAVYSHOTGUN", 12, 8),
		("WEAPON_WHITEXHEAVYSHOTGUN", 30, 8),
		("WEAPON_WHITEXTACTICALRIFLE", 60, 38),
		("WEAPON_WHITEXTECPISTOL", 60, 60)
	};

	public static string VersionTag => "MG_AMMO_V" + 8;

	public static bool HasAmmo(byte[]? gfx)
	{
		return ReticleBuilderService.TryGetSwfBodyText(gfx)?.Contains("MG_AMMO_TICK", StringComparison.Ordinal) ?? false;
	}

	public static bool HasCurrentAmmo(byte[]? gfx)
	{
		string text = ReticleBuilderService.TryGetSwfBodyText(gfx);
		if (text != null && text.Contains("MG_AMMO_TICK", StringComparison.Ordinal))
		{
			return text.Contains(VersionTag, StringComparison.Ordinal);
		}
		return false;
	}

	public static int Align(int x)
	{
		if (x <= 8)
		{
			if (x >= -8)
			{
				return 1;
			}
			return 2;
		}
		return 0;
	}

	public static string Strip(string s)
	{
		s = OwnWrapper.Replace(s, "");
		string[] functions = Functions;
		foreach (string text in functions)
		{
			s = RemoveFunction(s, "function " + text + "(");
		}
		string[] source = s.Split('\n');
		if (source.Any((string l) => l.Trim() == "this.MG_AMMO_START();"))
		{
			s = string.Join("\n", source.Where((string l) => l.Trim() != "this.MG_AMMO_START();"));
		}
		return s;
	}

	public static string Patch(string s, FxAmmoPart part)
	{
		s = Strip(s);
		if (!s.Contains("class ", StringComparison.Ordinal))
		{
			throw new FxException("ammoScript");
		}
		bool flag = InsertHook(ref s, "INITIALISE", atEnd: true);
		InsertHook(ref s, "setupComponent", atEnd: false);
		int num = s.LastIndexOf('}');
		if (num < 0)
		{
			throw new FxException("ammoScript");
		}
		StringBuilder stringBuilder = new StringBuilder();
		if (!flag)
		{
			stringBuilder.Append("   function INITIALISE(mc)\n   {\n      super.INITIALISE(mc);\n      this.MG_AMMO_START();\n   }\n");
		}
		stringBuilder.Append(Code(part));
		return s.Substring(0, num) + stringBuilder?.ToString() + s.Substring(num);
	}

	private static bool InsertHook(ref string s, string fn, bool atEnd)
	{
		Match match = Regex.Match(s, "function " + fn + "\\(\\w*\\)\\s*\\{");
		if (!match.Success)
		{
			return false;
		}
		int num = match.Index + match.Length;
		if (atEnd)
		{
			int num2 = 1;
			int i;
			for (i = num; i < s.Length; i++)
			{
				if (num2 <= 0)
				{
					break;
				}
				if (s[i] == '{')
				{
					num2++;
				}
				else if (s[i] == '}')
				{
					num2--;
				}
			}
			if (num2 != 0)
			{
				return false;
			}
			int num3 = i - 1;
			int num4 = s.LastIndexOf('\n', num3 - 1) + 1;
			num = ((s.AsSpan(num4, num3 - num4).Trim().Length == 0) ? num4 : num3);
			s = s.Substring(0, num) + "      this.MG_AMMO_START();\n" + s.Substring(num);
			return true;
		}
		s = s.Substring(0, num) + "\n      this.MG_AMMO_START();" + s.Substring(num);
		return true;
	}

	private static string F(double v)
	{
		return Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
	}

	internal static string Code(FxAmmoPart part)
	{
		double num = 0.75 * part.Size;
		double v = (double)part.X * (2.0 / 3.0);
		double v2 = (double)part.Y * (2.0 / 3.0) - 3.68 * num;
		int num2 = Align(part.X);
		int num3 = int.Parse(part.Colour.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		string text = num2 switch
		{
			0 => "_mgP.x + " + F(v), 
			1 => "_mgP.x + " + F(v) + " - a.mgW * " + F(num / 2.0), 
			_ => "_mgP.x + " + F(v) + " - a.mgW * " + F(num), 
		};
		string text2 = ((part.Show == "shot") ? ("         var _mgDt = getTimer() - a.mgAt;\n         if(_mgDt < " + 80 + ")\n         {\n            _mgAl = _mgDt / " + 80 + " * 100;\n         }\n         else if(_mgDt < " + 1280 + ")\n         {\n            _mgAl = 100;\n         }\n         else if(_mgDt < " + 1430 + ")\n         {\n            _mgAl = 100 - (_mgDt - " + 1280 + ") / " + 150 + " * 100;\n         }\n") : "         if(_mgOn)\n         {\n            _mgAl = 100;\n         }\n");
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("   function MG_AMMO_START()\n   {\n      var _mgC = this.TIMELINE;\n      if(_mgC == undefined || _mgC.mgAmmoMC != undefined)\n      {\n         return undefined;\n      }\n      var _mgA = _mgC.createEmptyMovieClip(\"mgAmmoMC\"," + 1048000 + ");\n      _mgA.createEmptyMovieClip(\"mgText\",1);\n      _mgA.createEmptyMovieClip(\"mgIcon\",2);\n      _mgA._alpha = 0;\n      _mgA._xscale = " + F(num * 100.0) + ";\n      _mgA._yscale = " + F(num * 100.0) + ";\n      _mgA.mgVer = \"" + VersionTag + "\";\n      _mgA.mgKey = \"\";\n      _mgA.mgHas = false;\n      _mgA.mgAt = 0;\n      _mgA.mgW = 0;\n      _mgA.mgAsk = -" + 1000 + ";\n      _mgA.mgMem = {};\n      _mgA.mgMag = {};\n      _mgA.filters = [new flash.filters.DropShadowFilter(1.5,90,0,0.4,2,2,1,1,false,false,false)];\n      var _mgR = this;\n      _mgA.onEnterFrame = function()\n      {\n         _mgR.MG_AMMO_TICK(this);\n      };\n   }\n   function MG_AMMO_TICK(a)\n   {\n      var _mgRc = this.COMPONENT_ARRAY[" + 14 + "];\n      var _mgRt = _mgRc._mc.TIMELINE;\n      var _mgOn = false;\n      if((_mgRc._status == " + 7 + " || _mgRc._status == " + 8 + ") && _mgRt.CONTENT != undefined && _mgRt.CONTENT._visible != false)\n      {\n         _mgOn = true;\n      }\n      var _mgP = {x:this.screenWidth / 2,y:this.screenHeight / 2};\n      var _mgM = _mgRt.CONTENT.reticleMC;\n      var _mgT = _mgM.reticle;\n      if(_mgT == undefined)\n      {\n         _mgT = _mgM;\n      }\n      if(_mgRc._status == " + 7 + " && _mgT != undefined)\n      {\n         _mgP = {x:0,y:0};\n         _mgT.localToGlobal(_mgP);\n         this.TIMELINE.globalToLocal(_mgP);\n      }\n      a._x = Math.round(" + text + ");\n      a._y = Math.round(_mgP.y + " + F(v2) + ");\n      var _mgW = this.COMPONENT_ARRAY[" + 2 + "]._mc.TIMELINE;\n      if(_mgW == undefined)\n      {\n         if(_mgOn && getTimer() - a.mgAsk >= " + 1000 + ")\n         {\n            a.mgAsk = getTimer();\n            this.ACTIVATE_COMPONENT(" + 2 + ");\n         }\n      }\n      else\n      {\n         if(_mgW.mgStay == undefined)\n         {\n            _mgW.mgStay = _mgW.REMOVE;\n            _mgW.REMOVE = function()\n            {\n               if(this._HUD.COMPONENT_ARRAY[this._enumID]._status == " + 8 + ")\n               {\n                  return undefined;\n               }\n               this.mgStay();\n            };\n         }\n         if(_mgW.IS_AIMING == true)\n         {\n            _mgOn = true;\n         }\n      }\n      var _mgClip = \"\";\n      var _mgRest = \"\";\n      if(_mgW != undefined)\n      {\n         _mgClip = String(_mgW.clipCountText.text);\n         _mgRest = String(_mgW.ammoText.text);\n      }\n      if(_mgClip == \"undefined\" || _mgClip == \"-1\" || _mgClip == \"-2\")\n      {\n         _mgClip = \"\";\n      }\n      if(_mgRest == \"undefined\" || _mgRest == \"-1\" || _mgRest == \"-2\")\n      {\n         _mgRest = \"\";\n      }\n      if(_mgClip == \"\")\n      {\n         _mgClip = _mgRest;\n         _mgRest = \"\";\n      }\n      else if(_mgRest != \"\" && !isNaN(Number(_mgClip)) && !isNaN(Number(_mgRest)))\n      {\n         var _mgSum = Number(_mgClip) + Number(_mgRest);\n         _mgClip = String(this.MG_AMMO_TRACK(a,_mgW.weaponId,Number(_mgClip),_mgSum));\n         _mgRest = String(_mgSum);\n      }\n      var _mgKey = String(_mgW.weaponId) + \":\" + _mgClip + \":\" + _mgRest;\n      if(_mgKey != a.mgKey)\n      {\n         a.mgKey = _mgKey;\n         a.mgHas = _mgClip != \"\";\n         if(a.mgHas)\n         {\n            this.MG_AMMO_DRAW(a,_mgClip,_mgRest);\n            a.mgAt = getTimer();\n         }\n      }\n      var _mgAl = 0;\n      if(a.mgHas && this.weaponWheelActive != true)\n      {\n" + text2 + "      }\n      a._alpha = _mgAl;\n   }\n   function MG_AMMO_DRAW(a, clip, rest)\n   {\n      var _mgT = a.mgText;\n      _mgT.clear();\n      var _mgX = 0;\n      var _mgI = 0;\n      while(_mgI < clip.length)\n      {\n         _mgX += this.MG_AMMO_GLYPH(_mgT,clip.charAt(_mgI),_mgX," + num3 + ",100);\n         _mgI += 1;\n      }\n");
		if (part.Total)
		{
			stringBuilder.Append("      if(rest != \"\")\n      {\n         var _mgS = \" / \" + rest;\n         _mgI = 0;\n         while(_mgI < _mgS.length)\n         {\n            _mgX += this.MG_AMMO_GLYPH(_mgT,_mgS.charAt(_mgI),_mgX," + num3 + ",50);\n            _mgI += 1;\n         }\n      }\n");
		}
		stringBuilder.Append("      var _mgN = a.mgIcon;\n      _mgN.clear();\n");
		if (part.Icon)
		{
			stringBuilder.Append("      this.MG_AMMO_ICON(_mgN," + num3 + ");\n      _mgN._x = _mgX + " + F(1.5) + ";\n      _mgN._y = " + F(-2.4) + ";\n      _mgN._xscale = " + F(66.66666666666666) + ";\n      _mgN._yscale = " + F(66.66666666666666) + ";\n      _mgX += " + F(13.5) + ";\n");
		}
		stringBuilder.Append("      a.mgW = _mgX;\n   }\n   function MG_AMMO_GLYPH(mc, ch, px, colour, alpha)\n   {\n");
		foreach (var (text3, v3, path) in Glyphs)
		{
			stringBuilder.Append("      if(ch == \"" + text3 + "\")\n      {\n         mc.beginFill(colour,alpha);\n");
			AppendPath(stringBuilder, path, "px + ", "         ");
			stringBuilder.Append("         mc.endFill();\n         return " + F(v3) + ";\n      }\n");
		}
		stringBuilder.Append("      if(ch == \" \")\n      {\n         return " + F(1.333) + ";\n      }\n      return 0;\n   }\n   function MG_AMMO_ICON(mc, colour)\n   {\n      mc.beginFill(colour,100);\n");
		AppendPath(stringBuilder, "M 2.75 16.8 Q 2.6 16.8 2.45 16.7 Q 2.35 16.55 2.35 16.4 L 2.3 13.9 L 2.3 7.95 Q 2.5 7.35 2.8 6.75 Q 2.8 6.7 2.8 5.9 Q 2.8 4.75 2.8 4.7 L 3.85 0.35 Q 3.9 0.2 4.05 0.1 Q 4.2 0 4.35 0.05 Q 4.55 0.1 4.65 0.25 Q 4.65 0.3 4.7 0.35 Q 4.75 0.55 5.1 2.35 Q 5.65 4.75 5.65 4.8 L 5.65 6.75 Q 5.95 7.35 6.15 7.95 L 6.15 13.9 L 6.1 16.4 Q 6.1 16.55 6 16.7 Q 5.85 16.8 5.7 16.8 L 2.75 16.8 M 15.3 18.05 L 12.35 18.05 Q 12.2 18.05 12.05 17.9 Q 11.95 17.8 11.95 17.6 Q 11.95 17.45 12.05 17.3 Q 12.2 17.2 12.35 17.2 L 15.3 17.2 Q 15.5 17.2 15.6 17.3 Q 15.7 17.45 15.7 17.6 Q 15.7 17.8 15.6 17.9 Q 15.5 18.05 15.3 18.05 L 15.3 18.05 M 12.35 16.8 Q 12.2 16.8 12.1 16.7 Q 11.95 16.55 11.95 16.4 L 11.9 13.9 L 11.9 7.95 Q 12.1 7.35 12.45 6.75 Q 12.45 6.65 12.4 5.75 Q 12.4 4.8 12.45 4.7 L 13.45 0.35 Q 13.5 0.2 13.65 0.1 Q 13.8 0 13.95 0.05 Q 14.15 0.1 14.25 0.25 Q 14.25 0.3 14.3 0.35 Q 14.35 0.55 14.7 2.1 Q 15.25 4.75 15.25 4.8 L 15.25 6.75 Q 15.55 7.35 15.8 7.95 L 15.8 13.9 L 15.7 16.4 Q 15.7 16.55 15.6 16.7 Q 15.5 16.8 15.3 16.8 Q 15.3 16.8 15.3 16.8 L 12.35 16.8 M 10.5 18.05 L 7.55 18.05 Q 7.4 18.05 7.25 17.9 Q 7.15 17.8 7.15 17.6 Q 7.15 17.45 7.25 17.3 Q 7.4 17.2 7.55 17.2 L 10.5 17.2 Q 10.65 17.2 10.8 17.3 Q 10.9 17.45 10.9 17.6 Q 10.9 17.8 10.8 17.9 Q 10.65 18.05 10.5 18.05 L 10.5 18.05 M 7.55 16.8 Q 7.4 16.8 7.25 16.7 Q 7.15 16.55 7.15 16.4 L 7.1 13.9 L 7.1 7.95 Q 7.3 7.35 7.6 6.75 Q 7.6 6.7 7.6 5.8 Q 7.6 4.75 7.6 4.7 L 8.65 0.35 Q 8.7 0.2 8.85 0.1 Q 9 0 9.15 0.05 Q 9.35 0.1 9.45 0.25 Q 9.45 0.3 9.5 0.35 Q 9.55 0.55 9.95 2.35 Q 10.45 4.75 10.45 4.8 L 10.45 6.75 Q 10.75 7.35 10.95 7.95 L 10.95 13.9 L 10.95 16.4 Q 10.9 16.55 10.8 16.7 Q 10.65 16.8 10.5 16.8 L 7.55 16.8 M 5.7 18.05 L 2.75 18.05 Q 2.6 18.05 2.45 17.9 Q 2.35 17.8 2.35 17.6 Q 2.35 17.45 2.45 17.3 Q 2.6 17.2 2.75 17.2 L 5.7 17.2 Q 5.85 17.2 6 17.3 Q 6.1 17.45 6.1 17.6 Q 6.1 17.8 6 17.9 Q 5.85 18.05 5.7 18.05 L 5.7 18.05", "", "      ");
		stringBuilder.Append("      mc.endFill();\n   }\n   function MG_AMMO_TRACK(a, w, c, t)\n   {\n      if(w != a.mgTW || a.mgM == undefined)\n      {\n         if(a.mgM != undefined)\n         {\n            a.mgMem[String(a.mgTW)] = [a.mgM,a.mgTT];\n         }\n         var _mgE = a.mgMem[String(w)];\n         if(_mgE != undefined && _mgE[1] == t)\n         {\n            a.mgM = _mgE[0];\n         }\n         else\n         {\n            a.mgM = Math.min(this.MG_AMMO_MAG(a,w,c),t);\n         }\n         a.mgRel = -1;\n      }\n      else if(c != a.mgTC || t != a.mgTT)\n      {\n         var _mgD = a.mgTT - t;\n         if(_mgD > 0)\n         {\n            if(c == a.mgTC - _mgD)\n            {\n               if(a.mgRel > 0 && c < t)\n               {\n                  a.mgMag[String(w) + \"_\" + String(a.mgRelS)] = a.mgRel - t + c;\n               }\n               a.mgRel = -1;\n               a.mgM = c;\n            }\n            else\n            {\n               a.mgM = Math.max(a.mgM - _mgD,c);\n            }\n         }\n         else if(_mgD == 0 && c > a.mgTC)\n         {\n            a.mgM = Math.min(this.MG_AMMO_MAG(a,w,c),t);\n            a.mgRel = t;\n            a.mgRelS = c;\n         }\n      }\n      a.mgTW = w;\n      a.mgTC = c;\n      a.mgTT = t;\n      return a.mgM;\n   }\n   function MG_AMMO_MAG(a, w, s)\n   {\n      var _mgK = String(w) + \"_\" + String(s);\n      if(a.mgMag[_mgK] != undefined)\n      {\n         return a.mgMag[_mgK];\n      }\n      var _mgT = {};\n");
		foreach (var (weapon, num4, num5) in MajesticClips)
		{
			stringBuilder.Append("      _mgT[\"" + WeaponHash(weapon) + "_" + num4 + "\"] = " + num5 + ";\n");
		}
		stringBuilder.Append("      if(_mgT[_mgK] != undefined)\n      {\n         return _mgT[_mgK];\n      }\n      if(s == " + 60 + ")\n      {\n         return " + 38 + ";\n      }\n      return s;\n   }\n");
		return stringBuilder.ToString();
	}

	internal static int WeaponHash(string weapon)
	{
		return (int)JenkHash.GenHash(weapon.ToLowerInvariant());
	}

	private static void AppendPath(StringBuilder sb, string path, string xPrefix, string indent)
	{
		string[] array = path.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		int num = 0;
		while (num < array.Length)
		{
			switch (array[num])
			{
			case "M":
				sb.Append(indent + "mc.moveTo(" + X(array[num + 1]) + "," + array[num + 2] + ");\n");
				num += 3;
				break;
			case "L":
				sb.Append(indent + "mc.lineTo(" + X(array[num + 1]) + "," + array[num + 2] + ");\n");
				num += 3;
				break;
			case "Q":
				sb.Append(indent + "mc.curveTo(" + X(array[num + 1]) + "," + array[num + 2] + "," + X(array[num + 3]) + "," + array[num + 4] + ");\n");
				num += 5;
				break;
			default:
				throw new InvalidDataException("контур: " + array[num]);
			}
		}
		string X(string v)
		{
			if (xPrefix.Length != 0)
			{
				return xPrefix + v;
			}
			return v;
		}
	}

	private static string RemoveFunction(string s, string signature)
	{
		for (int i = 0; i < 4; i++)
		{
			int num = s.IndexOf(signature, StringComparison.Ordinal);
			if (num < 0)
			{
				return s;
			}
			int num2 = s.IndexOf('{', num);
			if (num2 < 0)
			{
				return s;
			}
			int num3 = 0;
			int num4 = -1;
			for (int j = num2; j < s.Length; j++)
			{
				if (s[j] == '{')
				{
					num3++;
				}
				else if (s[j] == '}' && --num3 == 0)
				{
					num4 = j;
					break;
				}
			}
			if (num4 < 0)
			{
				return s;
			}
			int num5 = num;
			while (num5 > 0 && (s[num5 - 1] == ' ' || s[num5 - 1] == '\t'))
			{
				num5--;
			}
			int k;
			for (k = num4 + 1; k < s.Length && (s[k] == '\r' || s[k] == '\n'); k++)
			{
			}
			s = s.Substring(0, num5) + s.Substring(k);
		}
		return s;
	}
}
